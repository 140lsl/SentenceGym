# -*- coding: utf-8 -*-
"""补齐入门阶梯新增词汇的音标与释义。"""
import json
import shutil
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
DATA = ROOT / "pipeline" / "data"
EXTRA = DATA / "lexicon_extra.json"
EXPAND = DATA / "lexicon_expand.json"

NEW_PHONETIC = {
    "seven": "/ˈsevn/",
    "mother": "/ˈmʌðər/",
    "bike": "/baɪk/",
    "anna": "/ˈænə/",
    "red": "/red/",
    "teeth": "/tiːθ/",
    "vegetables": "/ˈvedʒtəblz/",
    "tv": "/ˌtiː ˈviː/",
    "eight": "/eɪt/",
    "sit": "/sɪt/",
    "sad": "/sæd/",
    "lot": "/lɑːt/",
    "whose": "/huːz/",
}

NEW_DETAILS = {
    "seven": {"pos": "数词", "mean": "七"},
    "anna": {"pos": "名词", "mean": "安娜（人名）"},
    "red": {"pos": "形容词", "mean": "红色的；红色"},
    "teeth": {"pos": "名词", "mean": "牙齿（复数）"},
    "vegetables": {"pos": "名词", "mean": "蔬菜（复数）"},
    "tv": {"pos": "名词", "mean": "电视"},
    "eight": {"pos": "数词", "mean": "八"},
    "lot": {"pos": "名词", "mean": "许多；大量（a lot of）"},
    "whose": {"pos": "代词", "mean": "谁的"},
}


def main():
    for path in (EXTRA, EXPAND):
        backup = path.with_suffix(path.suffix + ".before_starter.bak")
        if not backup.exists():
            shutil.copy2(path, backup)

    extra = json.loads(EXTRA.read_text(encoding="utf-8"))
    extra.setdefault("starter", {}).update(NEW_PHONETIC)
    EXTRA.write_text(json.dumps(extra, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")

    expand = json.loads(EXPAND.read_text(encoding="utf-8"))
    expand.setdefault("phonetic", {}).update(NEW_PHONETIC)
    expand.setdefault("details", {}).update(NEW_DETAILS)
    EXPAND.write_text(json.dumps(expand, ensure_ascii=False, indent=1) + "\n", encoding="utf-8")

    print(f"已补齐 {len(NEW_PHONETIC)} 个音标、{len(NEW_DETAILS)} 条释义")


if __name__ == "__main__":
    main()
