"""把 OPUS 的 OpenSubtitles（字幕）英中句对转成 jsonl。

字幕是逐句对齐、口语短句，最适合场景课；但夹杂 HTML 标签、歌词符号、
全大写、说话人标签，需要清洗。这里只做「成句」过滤，主题匹配交给
match_tatoeba.py 的锚点与打分逻辑。
"""
import json
import re
import zipfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
SRC = HERE / "data" / "_src" / "opensubs" / "en-zh.zip"
OUT = HERE / "data" / "opensubs_eng_cmn.jsonl"

TAG = re.compile(r"<[^>]+>|\{[^}]*\}")
MUSIC = re.compile(r"[♪♫♬]|\[[^\]]{0,20}\]")
SPEAKER = re.compile(r"^\s*[-–—]\s*")
CJK = re.compile(r"[\u4e00-\u9fff]")
JUNK = re.compile(r"(http|www\.|@|\bsubtitle|\bsubtitles|\bopensubtitles)", re.I)


def clean(s: str) -> str:
    s = TAG.sub(" ", s)
    s = MUSIC.sub(" ", s)
    s = SPEAKER.sub("", s)
    s = s.replace("\u00a0", " ").replace("？", "?").replace("！", "!")
    s = s.replace("，", ",").replace("。", ".")
    s = re.sub(r"\s+", " ", s).strip()
    if s and not re.search(r"[.!?]$", s):
        s += "."
    return s


def ok(e: str, c: str) -> bool:
    if not e or not c or JUNK.search(e) or JUNK.search(c):
        return False
    if e.isupper() or not re.search(r"[a-zA-Z]{2}", e):
        return False
    wc = len(e.split())
    if not 4 <= wc <= 13:
        return False
    if not 2 <= len(c) <= 44:
        return False
    cc = len(CJK.findall(c))
    if cc < 3:
        return False
    if not (0.45 <= cc / max(wc, 1) <= 2.2):
        return False
    if c.count(".") > 1 or c.count("?") > 1:
        return False
    if re.search(r"(^|\s)(i|you|we|he|she|they)\s*:", e, re.I):
        return False
    return True


def main() -> int:
    z = zipfile.ZipFile(SRC)
    names = z.namelist()
    en_name = next(n for n in names if n.endswith(".en"))
    zh_name = next(n for n in names if n.endswith(".zh"))

    seen, rows = set(), []
    with z.open(en_name) as fe, z.open(zh_name) as fz:
        for i, (le, lz) in enumerate(zip(fe, fz)):
            e = clean(le.decode("utf-8", "ignore"))
            c = clean(lz.decode("utf-8", "ignore"))
            if not ok(e, c):
                continue
            key = (e.lower(), c)
            if key in seen:
                continue
            seen.add(key)
            rows.append({"e": e, "c": c, "src": "opensubs", "id": f"opensubs-{i}"})

    OUT.write_text("\n".join(json.dumps(r, ensure_ascii=False) for r in rows) + "\n", encoding="utf-8")
    print(f"OpenSubtitles 可用句对 {len(rows)} → {OUT.name}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
