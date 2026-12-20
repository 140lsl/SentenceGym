# -*- coding: utf-8 -*-
"""补齐基础加练新增词汇的音标与释义。"""
import json
import shutil
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
DATA = ROOT / "pipeline" / "data"
EXTRA = DATA / "lexicon_extra.json"
EXPAND = DATA / "lexicon_expand.json"

NEW_PHONETIC = {
    "brown": "/braʊn/",
    "bedroom": "/ˈbedruːm/",
    "bedrooms": "/ˈbedruːmz/",
    "four": "/fɔːr/",
    "white": "/waɪt/",
    "green": "/ɡriːn/",
    "girl": "/ɡɜːrl/",
    "sofa": "/ˈsoʊfə/",
    "trash": "/træʃ/",
    "banana": "/bəˈnɑːnə/",
    "bananas": "/bəˈnɑːnəz/",
    "juice": "/dʒuːs/",
    "front": "/frʌnt/",
    "ten-minute": "/ˌten ˈmɪnɪt/",
    "excited": "/ɪkˈsaɪtɪd/",
}

NEW_DETAILS = {
    "brown": {"pos": "形容词", "mean": "棕色的；褐色"},
    "bedroom": {"pos": "名词", "mean": "卧室"},
    "bedrooms": {"pos": "名词", "mean": "卧室（复数）"},
    "four": {"pos": "数词", "mean": "四"},
    "white": {"pos": "形容词", "mean": "白色的"},
    "green": {"pos": "形容词", "mean": "绿色的"},
    "girl": {"pos": "名词", "mean": "女孩"},
    "sofa": {"pos": "名词", "mean": "沙发"},
    "trash": {"pos": "名词", "mean": "垃圾"},
    "banana": {"pos": "名词", "mean": "香蕉"},
    "bananas": {"pos": "名词", "mean": "香蕉（复数）"},
    "juice": {"pos": "名词", "mean": "果汁"},
    "front": {"pos": "名词", "mean": "前面；前部"},
    "ten-minute": {"pos": "形容词", "mean": "十分钟的"},
    "excited": {"pos": "形容词", "mean": "兴奋的；期待的"},
    "noodles": {"pos": "名词", "mean": "面条（复数）"},
    "sweet": {"pos": "形容词", "mean": "甜的"},
}


def main():
    for path in (EXTRA, EXPAND):
        backup = path.with_suffix(path.suffix + ".before_basics.bak")
        if not backup.exists():
            shutil.copy2(path, backup)

    extra = json.loads(EXTRA.read_text(encoding="utf-8"))
    extra.setdefault("basics", {}).update(NEW_PHONETIC)
    EXTRA.write_text(json.dumps(extra, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")

    expand = json.loads(EXPAND.read_text(encoding="utf-8"))
    expand.setdefault("phonetic", {}).update(NEW_PHONETIC)
    expand.setdefault("details", {}).update(NEW_DETAILS)
    EXPAND.write_text(json.dumps(expand, ensure_ascii=False, indent=1) + "\n", encoding="utf-8")

    print(f"已补齐 {len(NEW_PHONETIC)} 个音标、{len(NEW_DETAILS)} 条释义")


if __name__ == "__main__":
    main()
