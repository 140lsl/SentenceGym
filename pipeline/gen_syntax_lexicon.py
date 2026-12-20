# -*- coding: utf-8 -*-
"""
从 cet4 词书释义里抽出「词 → 词性」映射，写成 Resources/grammar/syntax_lexicon.json。

成分分析最怕两件事：词不认识（只能按后缀瞎猜）、词性猜错（this 被当成限定词）。
四级 3739 词的词性够把常见句子的骨架撑起来，所以单独抽一份纯词性表，
让 SyntaxAnalyzer 在核心词表没命中时还能问它一句「这个词是什么词性」。

只存词性，不存释义——释义归 VocabStore，词典职责不重叠。

用法：python pipeline/gen_syntax_lexicon.py
"""
import io
import json
import os

BASE = os.path.dirname(os.path.abspath(__file__))
SRC = os.path.join(BASE, "..", "Resources", "words", "learn_extras.json")
BANDS = [os.path.join(BASE, "..", "Resources", "words", f"band{i}.json") for i in (1, 2, 3, 4)]
OUT = os.path.join(BASE, "..", "Resources", "grammar", "syntax_lexicon.json")

# 词书里的词性缩写 → 分析器统一标签
POS_MAP = {
    "n": "N", "noun": "N",
    "v": "V", "vt": "V", "vi": "V", "verb": "V",
    "adj": "ADJ", "a": "ADJ", "adjective": "ADJ",
    "adv": "ADV", "ad": "ADV", "adverb": "ADV",
    "prep": "PREP", "preposition": "PREP",
    "conj": "CONJ", "conjunction": "CONJ",
    "pron": "PRON", "pronoun": "PRON",
    "art": "ART", "article": "ART",
    "num": "NUM", "number": "NUM",
    "aux": "AUX", "modal": "MODAL",
    "int": "INT", "interj": "INT",
}


def split_pos(raw):
    """'v&vi' / 'n/adj' / 'vt.' 这类写法拆成单个缩写。"""
    text = (raw or "").lower().replace("&", "/").replace("，", "/").replace(",", "/")
    out = []
    for part in text.split("/"):
        key = part.strip().strip(".").strip()
        if key:
            out.append(key)
    return out


def main():
    with io.open(SRC, encoding="utf-8") as f:
        data = json.load(f)

    words = {}
    for word, entry in data.get("words", {}).items():
        tags = []
        for item in entry.get("t") or []:
            for key in split_pos(item[0] if item else ""):
                tag = POS_MAP.get(key)
                if tag and tag not in tags:
                    tags.append(tag)
        if tags:
            words[word] = tags

    # 四级词书只收 3739 词，tell / thank 这类高频动词反而不在里面：
    # 再用四档词表的 p 字段（"v." / "n." 这种）补一层，能补 800 多词。
    for path in BANDS:
        if not os.path.exists(path):
            continue
        with io.open(path, encoding="utf-8") as f:
            band = json.load(f)
        for item in band.get("words", []):
            word = (item.get("w") or "").strip().lower()
            if not word or word in words:
                continue
            tags = []
            for key in split_pos(item.get("p")):
                tag = POS_MAP.get(key)
                if tag and tag not in tags:
                    tags.append(tag)
            if tags:
                words[word] = tags

    payload = {
        "note": "CET4 3739 词的词性映射，供成分分析在核心词表未命中时兜底。只存词性，不含释义。",
        "words": words,
    }
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    with io.open(OUT, "w", encoding="utf-8") as f:
        json.dump(payload, f, ensure_ascii=False, separators=(",", ":"))

    print(f"写出 {len(words)} 词 → {OUT}")


if __name__ == "__main__":
    main()
