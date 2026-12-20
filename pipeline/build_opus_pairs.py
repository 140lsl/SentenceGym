"""把 OPUS 的 InfoFinland（infopankki）英中句对转成 jsonl。

infopankki 是段落级对齐，英中句子经常一长一短，直接入课会中英不对应。
这里只保留长度比例合理、单句、无页眉噪声的行，宁缺毋滥。
"""
import json
import re
import zipfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
SRC = HERE / "data" / "_src" / "opus" / "OPUS-infopankki.zip"
OUT = HERE / "data" / "opus_eng_cmn.jsonl"

NOISE = re.compile(r"(_|\bFinnish\b|\bSwedish\b|\bEnglish\b|Tel\.|www\.|@)", re.I)


def clean(s: str) -> str:
    s = s.replace("\u00a0", " ").replace("？", "?").replace("！", "!").strip()
    return re.sub(r"\s+", " ", s)


def ok(e: str, c: str) -> bool:
    if not e or not c or NOISE.search(e):
        return False
    if not re.search(r"[.!?]$", e):
        return False
    wc = len(e.split())
    if not 4 <= wc <= 14:
        return False
    cc = len(re.findall(r"[\u4e00-\u9fff]", c))
    # 中文≈英文词数×1.6；比例失衡说明是段落合并或漏译
    if not (0.55 <= cc / max(wc, 1) <= 2.1):
        return False
    if c.count("。") > 1:
        return False
    return True


def main() -> int:
    z = zipfile.ZipFile(SRC)
    en = z.read("infopankki.en-zh.en").decode("utf-8").splitlines()
    zh = z.read("infopankki.en-zh.zh").decode("utf-8").splitlines()

    seen, rows = set(), []
    for i, (e, c) in enumerate(zip(en, zh)):
        e, c = clean(e), clean(c)
        if not ok(e, c):
            continue
        key = (e.lower(), c)
        if key in seen:
            continue
        seen.add(key)
        rows.append({"e": e, "c": c, "src": "infopankki", "id": f"infopankki-{i}"})

    OUT.write_text("\n".join(json.dumps(r, ensure_ascii=False) for r in rows) + "\n", encoding="utf-8")
    print(f"infopankki 可用句对 {len(rows)} / {len(en)} → {OUT.name}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
