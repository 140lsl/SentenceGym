#!/usr/bin/env python3
"""从 ECDICT 抽出四级考纲全量（tag 含 cet4），生成 pipeline/data/cet4_ecdict.json。

为什么需要这一步：
- 有道四级词书（CET4_2）只收「教材生词」3739 条，漏掉了 state / media / budget
  这类高中已学、但新闻里极常见的词，它们同样在四级考纲内。
- ECDICT 用考试大纲打标签，tag=cet4 才是考纲口径（3805 词），但文件 66MB
  不适合放进仓库，所以在这抽出 3805 条精简成 ~400KB 的中间文件。

前置：把 ecdict.csv 放到 pipeline/data/_src/ecdict.csv
      （https://github.com/skywind3000/ECDICT 根目录，约 66MB）

用法：python pipeline/build_cet4_ecdict.py
"""

import csv
import json
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
SRC = ROOT / "pipeline" / "data" / "_src" / "ecdict.csv"
OUT = ROOT / "pipeline" / "data" / "cet4_ecdict.json"

# ECDICT 的换行是字面的「反斜杠 + n」，这里显式构造避开各层转义
BACKSLASH_N = chr(92) + "n"

POS_MAP = {
    "n": "n.", "v": "v.", "vt": "v.", "vi": "v.",
    "a": "adj.", "adj": "adj.", "ad": "adv.", "adv": "adv.",
    "prep": "prep.", "pron": "pron.", "conj": "conj.",
    "num": "num.", "int": "int.", "aux": "aux.", "art": "art.",
}


def clean_translation(text: str) -> tuple[str, str]:
    """取第一行主释义；丢掉 [计] [医] 这类领域行；义项最多留 4 个。"""
    text = (text or "").replace(BACKSLASH_N, "\n")
    lines = [l.strip() for l in text.split("\n") if l.strip()]
    lines = [l for l in lines if not l.startswith("[")]
    if not lines:
        return "", ""

    main = lines[0]
    pos, body = "", main
    m = re.match(r"^([a-zA-Z]+)\.\s*(.*)$", main)
    if m:
        pos = POS_MAP.get(m.group(1).lower(), "")
        body = m.group(2)
    parts = [p.strip() for p in re.split(r"[,，;；]", body) if p.strip()]
    return pos, "，".join(parts[:4])


def clean_phonetic(raw: str) -> str:
    text = (raw or "").strip().replace("ә", "ə")   # 西里尔字母 ә 混进来了
    return f"/{text}/" if text else ""


def main() -> int:
    if not SRC.exists():
        print(f"缺少 {SRC}，先从 ECDICT 仓库下载 ecdict.csv 放进去", file=sys.stderr)
        return 1

    csv.field_size_limit(10 ** 8)
    words = {}
    freq = {}
    with open(SRC, encoding="utf-8", newline="") as handle:
        for row in csv.DictReader(handle):
            word = row["word"]
            if not re.fullmatch(r"[a-z]+", word or ""):
                continue
            try:
                value = int(row["frq"])
            except (TypeError, ValueError):
                value = 0
            # 词频表覆盖常见词（不限考试标签）：be / the 这类词不在四级考纲里，
            # 但排序时同样要按真实词频排，否则会被甩到四千名以外
            if value and value <= 30000:
                freq[word] = value

            if "cet4" not in (row["tag"] or "").split():
                continue
            pos, meaning = clean_translation(row["translation"])
            words[word] = {
                "i": clean_phonetic(row["phonetic"]),
                "p": pos,
                "z": meaning,
                "f": value,
            }

    payload = {
        "source": "ECDICT (tag=cet4)",
        "note": "四级考纲全量：音标/词性/中文释义/当代语料库词频。有道词书漏收的词靠它补齐。freq 供排序用。",
        "words": dict(sorted(words.items())),
        "freq": dict(sorted(freq.items(), key=lambda kv: kv[1])),
    }
    OUT.write_text(json.dumps(payload, ensure_ascii=False, indent=0), encoding="utf-8")
    print(f"生成 {OUT}：四级词 {len(words)}，词频表 {len(freq)}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
