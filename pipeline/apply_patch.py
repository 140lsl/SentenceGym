"""把重写后的例句回填到 Resources/words/band*.json。

用法：python pipeline/apply_patch.py
patch 文件格式：[[词, 英文例句, 中文译文], ...]
"""
import json
import glob
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
WORDS = os.path.join(ROOT, "Resources", "words")
TMP = os.path.join(ROOT, "pipeline", "tmp")


def quality_ok(word, example):
    """与 Services/VocabStore.CanCloze 的判定保持一致。"""
    if not example or not word:
        return False
    if len(example.split()) < 4:
        return False
    return re.search(r"\b" + re.escape(word) + r"\b", example, re.I) is not None


def main():
    patches = {}
    for path in sorted(glob.glob(os.path.join(TMP, "patch_band*.json"))):
        for word, en, zh in json.load(open(path, encoding="utf-8")):
            patches[word.lower()] = (en.strip(), zh.strip())
    print(f"patch 条目：{len(patches)}")

    hit, miss, still_bad = 0, [], []
    for path in sorted(glob.glob(os.path.join(WORDS, "band*.json"))):
        data = json.load(open(path, encoding="utf-8"))
        for item in data["words"]:
            key = item["w"].lower()
            if key in patches:
                item["e"], item["ez"] = patches[key]
                hit += 1
            if not quality_ok(item["w"], item.get("e", "")):
                still_bad.append((os.path.basename(path), item["w"], item.get("e", "")))
        json.dump(data, open(path, "w", encoding="utf-8"), ensure_ascii=False, indent=2)

    used = set()
    for path in sorted(glob.glob(os.path.join(WORDS, "band*.json"))):
        for item in json.load(open(path, encoding="utf-8"))["words"]:
            used.add(item["w"].lower())
    miss = [w for w in patches if w not in used]

    print(f"回填成功：{hit}，patch 未命中：{len(miss)} {miss[:10]}")
    print(f"回填后仍不合格：{len(still_bad)}")
    for row in still_bad[:20]:
        print("  ", row)
    return 0


if __name__ == "__main__":
    sys.exit(main())
