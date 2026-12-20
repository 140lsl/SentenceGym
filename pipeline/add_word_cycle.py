# -*- coding: utf-8 -*-
"""把 band1–band3 的 1054 个基础词例句接进「基础加练」。

词表来源：Resources/words/band1.json、band2.json、band3.json
输出：四门词汇循环课，直接合并进 pipeline/data/decks_source.json

用法：
    python pipeline/add_word_cycle.py
    python pipeline/gen_decks.py
"""
import json
import re
import shutil
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
WORDS_DIR = ROOT / "Resources" / "words"
SRC = ROOT / "pipeline" / "data" / "decks_source.json"
BACKUP = ROOT / "pipeline" / "data" / "decks_source.before_word_cycle.bak.json"

# 纯语法词放后面：先让学习者用「help / friend / feel」这类有实义的词开口，
# 避免第一句就是 “The bus is late.”（目标词 the）这种提示很虚的句子。
FUNCTION_WORDS = {
    "a", "an", "the", "be", "am", "is", "are", "was", "were", "been", "being",
    "do", "does", "did", "done", "have", "has", "had", "having",
    "will", "would", "shall", "should", "can", "could", "may", "might", "must",
    "i", "you", "he", "she", "it", "we", "they", "me", "him", "us", "them",
    "my", "your", "his", "her", "its", "our", "their", "mine", "yours", "hers", "ours", "theirs",
    "this", "that", "these", "those", "here", "there",
    "where", "when", "why", "how", "what", "who", "whom", "whose", "which",
    "and", "or", "but", "so", "because", "if", "though", "although", "while", "than", "as",
    "of", "to", "in", "on", "at", "by", "for", "with", "from", "about",
    "into", "over", "under", "between", "through", "during", "before", "after",
    "up", "down", "out", "off", "not", "no", "yes",
    "very", "too", "also", "just", "only", "even", "still", "yet", "already",
}


def read_band(name):
    data = json.loads((WORDS_DIR / f"{name}.json").read_text(encoding="utf-8"))
    words = data.get("words", [])
    seen = set()
    unique = []
    for word in words:
        key = word["w"].strip().lower()
        if not key or key in seen:
            continue
        if not word.get("e") or not word.get("ez"):
            continue
        seen.add(key)
        unique.append(word)
    # 由简入难：先实义词、再语法词；同一组内按例句词数稳定排序，先短句、后长句
    unique.sort(key=lambda w: (w["w"].strip().lower() in FUNCTION_WORDS, len(w["e"].split())))
    return unique


def sentence_line(word):
    english = " ".join(word["e"].split())
    chinese = " ".join(word["ez"].split())
    # 只取第一个义项，避免提示太长；保留词性，方便知道这个词在句中的身份
    meaning = re.split(r"[；;]", word.get("z", ""))[0].strip()
    hint = f"词汇循环：{word['w']}（{word.get('p', '')}）{meaning}"
    # 源数据没有竖线，这里再兜底清理，防止破坏 English|Chinese|Hint 格式
    english = english.replace("|", "｜")
    chinese = chinese.replace("|", "｜")
    hint = hint.replace("|", "｜")
    return f"{english}|{chinese}|{hint}"


def make_deck(deck_id, title, subtitle, level, accent, words):
    return {
        "id": deck_id,
        "title": title,
        "subtitle": subtitle,
        "level": level,
        "accent": accent,
        "sentences": [sentence_line(word) for word in words],
    }


def main():
    band1 = read_band("band1")
    band2 = read_band("band2")
    band3 = read_band("band3")
    band2_a, band2_b = band2[:340], band2[340:]

    decks = [
        make_deck(
            "basics-words-01",
            "基础加练 · 词汇 01",
            "最高频 224 词 · 224 句，句短、词熟，先把常用词练成条件反射",
            "A1",
            "lime",
            band1,
        ),
        make_deck(
            "basics-words-02",
            "基础加练 · 词汇 02",
            "日常高频 340 词 · 340 句，短句起步，换个场景再见到同一个词",
            "A1",
            "sky",
            band2_a,
        ),
        make_deck(
            "basics-words-03",
            "基础加练 · 词汇 03",
            "日常高频 340 词 · 340 句，句子渐长，继续把词和句子绑在一起",
            "A1",
            "coral",
            band2_b,
        ),
        make_deck(
            "basics-words-04",
            "基础加练 · 词汇 04",
            "表达与动作 150 词 · 150 句，从短句到长句，把动词和常用表达接上",
            "A2",
            "purple",
            band3,
        ),
    ]

    total_words = sum(len(deck["sentences"]) for deck in decks)
    assert total_words == 1054, f"词数不对：{total_words}"

    source = json.loads(SRC.read_text(encoding="utf-8"))
    if not BACKUP.exists():
        shutil.copy2(SRC, BACKUP)
        print(f"已备份 {BACKUP.name}")

    cycle_ids = {deck["id"] for deck in decks}
    existing = [deck["id"] for deck in source["decks"] if deck["id"] in cycle_ids]
    if existing:
        print("检测到已有词汇循环，先移除旧版本再合并：", ", ".join(existing))
        source["decks"] = [deck for deck in source["decks"] if deck["id"] not in cycle_ids]

    # 源文件顺序：入门 → 基础加练 → 词汇循环 → 场景/考试
    starter = [deck for deck in source["decks"] if deck["id"].startswith("starter-")]
    basics = [deck for deck in source["decks"] if deck["id"].startswith("basics-")
              and not deck["id"].startswith("basics-words-")]
    rest = [deck for deck in source["decks"] if not deck["id"].startswith(("starter-", "basics-"))]
    source["decks"] = starter + basics + decks + rest
    SRC.write_text(json.dumps(source, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")

    print(f"已合并 {len(decks)} 门词汇循环课，共 {total_words} 句 / {total_words} 个基础词")
    for deck in decks:
        print(f"  {deck['id']}: {len(deck['sentences'])} 句 · {deck['title']}")
    print(f"现在 decks_source.json 共 {len(source['decks'])} 门课")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())

