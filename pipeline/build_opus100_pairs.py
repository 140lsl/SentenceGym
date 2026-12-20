"""把 opus-100（en-zh，100 万句对）转成课程可用的 jsonl。

opus-100 混合了字幕、新闻、TED 等来源，字幕部分会带重复片段
（"for my mu for my mu my muscular"），因此过滤要更狠：
词数 4–13、中文字符数合理、无重复词组、无 HTML/歌词/说话人标签。
"""
import json
import re
from pathlib import Path

import pyarrow.parquet as pq

HERE = Path(__file__).resolve().parent
SRC = HERE / "data" / "_src" / "opus100" / "en-zh-train.parquet"
OUT = HERE / "data" / "opus100_eng_cmn.jsonl"

TAG = re.compile(r"<[^>]+>|\{[^}]*\}|\[[^\]]{0,20}\]")
MUSIC = re.compile(r"[♪♫♬]")
CJK = re.compile(r"[\u4e00-\u9fff]")
JUNK = re.compile(r"(http|www\.|@|\bsubtitle|\bopensubtitles|\bfor my mu\b)", re.I)


def clean(s: str) -> str:
    s = TAG.sub(" ", s or "")
    s = MUSIC.sub(" ", s)
    s = s.replace("\u00a0", " ").replace("？", "?").replace("！", "!")
    s = s.replace("，", ",").replace("。", ".")
    s = re.sub(r"\s+", " ", s).strip()
    s = re.sub(r"^[-–—]\s*", "", s)
    if s and not re.search(r"[.!?]$", s):
        s += "."
    return s


def repeated(e: str) -> bool:
    """字幕常见的叠词残片：连续 3 个词重复出现。"""
    toks = re.findall(r"[a-z']+", e.lower())
    for n in (2, 3):
        for i in range(len(toks) - 2 * n + 1):
            if toks[i:i + n] == toks[i + n:i + 2 * n] == toks[i + 2 * n:i + 3 * n]:
                return True
    if re.search(r"\b(\w+)\s+\1\s+\1\b", e, re.I):
        return True
    return False


TAIL = {"of", "to", "with", "for", "and", "or", "but", "the", "a", "an", "in", "on",
        "at", "by", "my", "your", "his", "her", "their", "our", "is", "are", "was", "were"}


def ok(e: str, c: str) -> bool:
    if not e or not c or JUNK.search(e) or JUNK.search(c):
        return False
    if e.isupper() or not re.search(r"[a-zA-Z]{2}", e):
        return False
    if "..." in e or ".." in e or '"' in e or ":" in e or " - " in e:
        return False
    if not e[0].isupper():
        return False
    if re.search(r"\bl\b", e) or re.search(r"\w{15,}", e):
        return False
    wc = len(e.split())
    if not 5 <= wc <= 13:
        return False
    last = re.findall(r"[a-zA-Z']+", e)
    if last and last[-1].lower() in TAIL:
        return False
    cc = len(CJK.findall(c))
    if cc < 4 or len(c) > 44:
        return False
    if not (0.45 <= cc / max(wc, 1) <= 2.2):
        return False
    if c.count(".") > 1 or c.count("?") > 1:
        return False
    if "..." in c or "…" in c:
        return False
    if repeated(e):
        return False
    return True


def main() -> int:
    pf = pq.ParquetFile(SRC)
    seen, rows = set(), []
    for batch in pf.iter_batches(batch_size=50000, columns=["translation"]):
        for d in batch.to_pylist():
            t = d["translation"] or {}
            e = clean(t.get("en", ""))
            c = clean(t.get("zh", ""))
            if not ok(e, c):
                continue
            key = (e.lower(), c)
            if key in seen:
                continue
            seen.add(key)
            rows.append({"e": e, "c": c, "src": "opus100", "id": f"opus100-{len(rows)}"})

    OUT.write_text("\n".join(json.dumps(r, ensure_ascii=False) for r in rows) + "\n", encoding="utf-8")
    print(f"opus-100 可用句对 {len(rows)} → {OUT.name}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
