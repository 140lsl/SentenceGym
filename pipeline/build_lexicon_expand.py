#!/usr/bin/env python3
"""
生成扩写用的补充词典 pipeline/data/lexicon_expand.json。

来源：pipeline/data/cet4_ecdict.json（ECDICT 四级考纲 3805 词，带音标与中文释义）
      + pipeline/data/lexicon_manual.json（人工补齐的缩写、专名、功能词）

gen_decks.py 会把它叠在内置词典之上：内置优先，缺的再用这里补。
"""
import json
import re
from pathlib import Path

DATA = Path(__file__).parent / "data"
OUT = DATA / "lexicon_expand.json"

POS_MAP = {
    "n.": "名词", "v.": "动词", "adj.": "形容词", "adv.": "副词",
    "prep.": "介词", "conj.": "连词", "num.": "数词", "pron.": "代词",
    "art.": "冠词", "aux.": "助动词", "int.": "感叹词", "det.": "限定词",
}


def tidy_mean(raw: str) -> str:
    """ECDICT 的释义是一长串逗号分隔义项，取前两条，避免词卡被撑爆。"""
    parts = [p.strip() for p in re.split(r"[,，;；]", raw) if p.strip()]
    keep = parts[:2]
    text = "；".join(keep)
    return text[:24]


def main() -> int:
    words = json.loads((DATA / "cet4_ecdict.json").read_text(encoding="utf-8"))["words"]
    phonetic, details = {}, {}

    for w, v in words.items():
        key = w.strip().lower()
        if not key:
            continue
        ipa = (v.get("i") or "").strip()
        if ipa and not ipa.startswith("/"):
            ipa = f"/{ipa.strip('/')}/"
        if ipa:
            phonetic[key] = ipa
        pos = POS_MAP.get((v.get("p") or "").strip(), "")
        mean = tidy_mean(v.get("z") or "")
        if pos or mean:
            details[key] = {"pos": pos, "mean": mean}

    manual = DATA / "lexicon_manual.json"
    if manual.exists():
        m = json.loads(manual.read_text(encoding="utf-8"))
        for w, v in m.get("phonetic", {}).items():
            phonetic.setdefault(w.lower(), v)
        for w, v in m.get("details", {}).items():
            key = w.lower()
            cur = details.get(key)
            # 考纲词典里可能只有空壳条目（词性/释义都空），人工条目要能覆盖它
            if not cur or not cur.get("pos") or not cur.get("mean"):
                details[key] = {"pos": v[0], "mean": v[1]}

    # 内置高频词表（band1-3，1055 词）：四级考纲外的日常词从这里补
    band_dir = Path(__file__).parent.parent / "Resources" / "words"
    for name in ("band1.json", "band2.json", "band3.json"):
        f = band_dir / name
        if not f.exists():
            continue
        data = json.loads(f.read_text(encoding="utf-8"))
        for entry in data.get("words", []):
            g = entry.get("w", "")
            key = g.strip().lower()
            if not key:
                continue
            if entry.get("i"):
                phonetic.setdefault(key, entry["i"])
            pos = POS_MAP.get((entry.get("p") or "").strip(), (entry.get("p") or "").strip())
            mean = (entry.get("z") or "").strip()
            if pos or mean:
                details.setdefault(key, {"pos": pos, "mean": mean})

    OUT.write_text(
        json.dumps({"phonetic": phonetic, "details": details}, ensure_ascii=False, indent=1),
        encoding="utf-8",
    )
    print(f"音标 {len(phonetic)} 条，释义 {len(details)} 条 → {OUT.name}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
