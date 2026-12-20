#!/usr/bin/env python3
"""
句场内置卡组生成器

输入：人类可读的句子数据（英文|中文|Hint），用内置词典自动逐词精标
（音标/词性/释义/语法点），输出句场可直接加载的外置卡组 JSON。

设计目的：把 480 句精标数据从 .cs 硬编码里解放出来，变成可维护、可生成、
可校验的 JSON 资源。生成的应用端零依赖——所有音标词性直接写死在 JSON 里。

用法：
    python pipeline/gen_decks.py              # 从 data/decks_source.json 生成
    python pipeline/gen_decks.py --validate   # 只校验已有输出
"""
import argparse
import json
import re
from pathlib import Path

ROOT = Path(__file__).parent
DATA = ROOT / "data"
OUT_DIR = ROOT / ".." / "Resources" / "decks"

# ---------- 词典 ----------

def load_lexicon():
    raw_ph = json.loads((DATA / "lexicon_base.json").read_text(encoding="utf-8"))["phonetic"]
    raw_det = json.loads((DATA / "details_base.json").read_text(encoding="utf-8"))
    extra = json.loads((DATA / "lexicon_extra.json").read_text(encoding="utf-8"))
    # 统一小写 key（C# 里是 OrdinalIgnoreCase，Python 需手动规范化）
    ph = {}
    for w, ipa in raw_ph.items():
        ph.setdefault(w.strip().lower(), ipa)
    det = {}
    for w, v in raw_det.items():
        det.setdefault(w.strip().lower(), {"pos": v["pos"], "mean": v["mean"]})
    # 全词表释义补充（覆盖 190 句高频实词）
    full_det = DATA / "details_full.json"
    if full_det.exists():
        for w, v in json.loads(full_det.read_text(encoding="utf-8")).items():
            det[w.strip().lower()] = {"pos": v[0], "mean": v[1]}
    # 展开分场景的扩展音标表
    for group in extra.values():
        for w, ipa in group.items():
            ph.setdefault(w.strip().lower(), ipa)
    # 应用全词表补充（覆盖 190 句所有词）
    full = DATA / "lexicon_full.json"
    if full.exists():
        for w, ipa in json.loads(full.read_text(encoding="utf-8")).items():
            ph.setdefault(w.strip().lower(), ipa)
    # 扩写补充词典（四级考纲 3805 词 + 人工补齐的缩写/专名）
    expand = DATA / "lexicon_expand.json"
    if expand.exists():
        e = json.loads(expand.read_text(encoding="utf-8"))
        for w, ipa in e.get("phonetic", {}).items():
            ph.setdefault(w.strip().lower(), ipa)
        for w, v in e.get("details", {}).items():
            det.setdefault(w.strip().lower(), {"pos": v["pos"], "mean": v["mean"]})
    # 四级全量词表作为最后兜底：band1–3 的例句里会出现少量未进 expand 的常用词
    band4_path = ROOT / ".." / "Resources" / "words" / "band4.json"
    if band4_path.exists():
        pos_map = {
            "n.": "名词", "v.": "动词", "adj.": "形容词", "adv.": "副词",
            "pron.": "代词", "prep.": "介词", "conj.": "连词", "num.": "数词",
            "art.": "冠词", "aux.": "助动词", "int.": "感叹词", "modal": "情态动词",
            "abbr.": "缩写",
        }
        band4 = json.loads(band4_path.read_text(encoding="utf-8"))
        for word in band4.get("words", []):
            key = word.get("w", "").strip().lower()
            if not key:
                continue
            ph.setdefault(key, word.get("i", ""))
            if word.get("z"):
                det.setdefault(key, {
                    "pos": pos_map.get(word.get("p", ""), word.get("p", "")),
                    "mean": word["z"],
                })
    # 缩写词直接映射（I'm -> 整词音标）
    contractions = {
        "i'm": "/aɪm/", "it's": "/ɪts/", "i'd": "/aɪd/", "i've": "/aɪv/",
        "i'll": "/aɪl/", "what's": "/wʌts/", "let's": "/lets/", "that's": "/ðæts/",
        "there's": "/ðerz/", "he's": "/hiːz/", "she's": "/ʃiːz/", "you're": "/jʊr/",
        "we're": "/wɪr/", "they're": "/ðer/", "don't": "/doʊnt/", "doesn't": "/ˈdʌznt/",
        "isn't": "/ˈɪznt/", "aren't": "/ɑːrnt/", "can't": "/kænt/", "won't": "/woʊnt/",
        "couldn't": "/ˈkʊdnt/", "wouldn't": "/ˈwʊdnt/", "shouldn't": "/ˈʃʊdnt/",
        "here's": "/hɪrz/", "haven't": "/ˈhævnt/", "hasn't": "/ˈhæznt/",
        "you'll": "/jʊl/", "we'll": "/wɪl/", "where's": "/werz/", "wasn't": "/ˈwɑːznt/",
    }
    for w, ipa in contractions.items():
        ph[w] = ipa
    # 专有名词音标（带标点时靠 clean 匹配）
    proper = {
        "lily": "/ˈlɪli/", "tom": "/tɑːm/", "smith": "/smɪθ/", "john": "/dʒɑːn/",
        "mary": "/ˈmeri/", "english": "/ˈɪŋɡlɪʃ/", "chengdu": "/ˌtʃʌŋˈduː/",
        "beijing": "/ˌbeɪˈdʒɪŋ/", "atm": "/ˌeɪ tiː ˈem/",
    }
    for w, ipa in proper.items():
        ph[w] = ipa
    return ph, det


PHONETIC, DETAILS = load_lexicon()

# 词性推断（兜底）：按词形和常见词判断
FUNCTION_WORDS = {
    "the": "冠词", "a": "冠词", "an": "冠词",
    "i": "代词", "you": "代词", "he": "代词", "she": "代词", "it": "代词",
    "we": "代词", "they": "代词", "me": "代词", "him": "代词", "her": "代词",
    "us": "代词", "them": "代词", "my": "代词", "your": "代词", "our": "代词",
    "their": "代词", "this": "代词", "that": "代词", "these": "代词", "those": "代词",
    "is": "动词", "am": "动词", "are": "动词", "was": "动词", "were": "动词",
    "be": "动词", "been": "动词", "have": "动词", "has": "动词", "had": "动词",
    "do": "动词", "does": "动词", "did": "动词", "will": "情态动词", "would": "情态动词",
    "can": "情态动词", "could": "情态动词", "should": "情态动词", "must": "情态动词",
    "may": "情态动词", "might": "情态动词",
    "in": "介词", "on": "介词", "at": "介词", "to": "介词", "for": "介词",
    "with": "介词", "from": "介词", "by": "介词", "of": "介词", "about": "介词",
    "and": "连词", "but": "连词", "or": "连词", "so": "连词", "because": "连词",
    "if": "连词", "than": "连词", "that": "连词",
    "not": "副词", "no": "限定词", "very": "副词", "too": "副词", "just": "副词",
    "now": "副词", "here": "副词", "there": "副词", "well": "副词",
    "how": "副词", "what": "代词", "where": "副词", "when": "副词", "why": "副词",
    "who": "代词", "which": "代词",
}

def guess_pos(word):
    w = word.strip(".,?!;:\"'()").lower()
    if w in FUNCTION_WORDS:
        return FUNCTION_WORDS[w]
    if w in DETAILS:
        return DETAILS[w]["pos"]
    # 词形兜底
    if w.endswith("ly"): return "副词"
    if w.endswith(("ing", "ed")): return "动词"
    if w.endswith(("tion", "ment", "ness", "ity", "er", "or", "ist")): return "名词"
    if w.endswith(("ful", "ous", "ive", "able", "al", "less")): return "形容词"
    if w.isdigit(): return "数词"
    return "名词"  # 保守默认

def guess_grammar(word, index, tokens):
    """按位置推断句法成分（简单启发式，够答案页展示）。"""
    w = word.strip(".,?!;:\"'()").lower()
    if index == 0:
        if w in ("how", "what", "where", "when", "why", "who", "which"):
            return "疑问词，引导问句"
        if w in ("the", "a", "an"):
            return "主语的限定词"
        if w in ("i", "you", "he", "she", "it", "we", "they"):
            return "主语"
        if w in FUNCTION_WORDS and FUNCTION_WORDS[w] in ("动词", "情态动词"):
            return "句首助动词，构成疑问/倒装"
        return "主语"
    if w in FUNCTION_WORDS:
        pos = FUNCTION_WORDS[w]
        if pos == "动词" or pos == "情态动词": return "谓语"
        if pos == "介词": return "介词短语"
        if pos == "连词": return "连接成分"
        if pos == "冠词": return "限定词"
    if w.endswith("ing") and index > 0: return "动名词/现在分词"
    return ""

# 缩写与专有名词的词性/释义
SPECIAL = {
    "hi": ("感叹词", "嗨；你好"), "hello": ("感叹词", "你好"), "hey": ("感叹词", "嘿"),
    "thanks": ("名词", "谢谢"), "please": ("副词", "请"), "ok": ("感叹词", "好的"),
    "i'm": ("代词+动词", "我是"), "it's": ("代词+动词", "它是"), "i'd": ("代词+情态动词", "我会/我想"),
    "i've": ("代词+动词", "我已经"), "i'll": ("代词+情态动词", "我将"), "what's": ("代词+动词", "什么是"),
    "let's": ("祈使", "让我们"), "that's": ("代词+动词", "那是"), "there's": ("存在句", "有"),
    "he's": ("代词+动词", "他是"), "she's": ("代词+动词", "她是"), "you're": ("代词+动词", "你是"),
    "we're": ("代词+动词", "我们是"), "they're": ("代词+动词", "他们是"), "don't": ("助动词否定", "不"),
    "doesn't": ("助动词否定", "不"), "isn't": ("系动词否定", "不是"), "aren't": ("系动词否定", "不是"),
    "can't": ("情态动词否定", "不能"), "won't": ("情态动词否定", "将不"), "couldn't": ("情态动词否定", "不能"),
    "wouldn't": ("情态动词否定", "不会"), "shouldn't": ("情态动词否定", "不应该"), "here's": ("存在句", "这是"),
    "haven't": ("助动词否定", "没有"), "hasn't": ("助动词否定", "没有"),
    "you'll": ("代词+情态动词", "你将"), "we'll": ("代词+情态动词", "我们将"),
    "where's": ("疑问词+动词", "在哪里"), "wasn't": ("助动词否定", "不是；没有"),
    "lily": ("名词", "莉莉（人名）"), "tom": ("名词", "汤姆（人名）"), "smith": ("名词", "史密斯（姓氏）"),
    "john": ("名词", "约翰（人名）"), "mary": ("名词", "玛丽（人名）"), "english": ("名词", "英语"),
    "chengdu": ("名词", "成都"), "beijing": ("名词", "北京"), "atm": ("名词", "自动取款机"),
}

# 不规则变形：屈折形式 -> 原形。只收最常出现的一批，宁可查不到也不瞎猜。
IRREGULAR = {
    "was": "be", "were": "be", "been": "be", "being": "be",
    "had": "have", "has": "have", "did": "do", "done": "do", "does": "do",
    "went": "go", "gone": "go", "said": "say", "made": "make",
    "took": "take", "taken": "take", "came": "come", "got": "get", "gotten": "get",
    "gave": "give", "given": "give", "found": "find", "thought": "think",
    "told": "tell", "became": "become", "left": "leave", "felt": "feel",
    "brought": "bring", "began": "begin", "begun": "begin", "kept": "keep",
    "held": "hold", "wrote": "write", "written": "write", "stood": "stand",
    "heard": "hear", "meant": "mean", "met": "meet", "ran": "run",
    "paid": "pay", "sat": "sit", "spoke": "speak", "spoken": "speak",
    "led": "lead", "grew": "grow", "grown": "grow", "lost": "lose",
    "fell": "fall", "fallen": "fall", "sent": "send", "built": "build",
    "understood": "understand", "drew": "draw", "drawn": "draw",
    "broke": "break", "broken": "break", "spent": "spend", "cut": "cut",
    "rose": "rise", "risen": "rise", "drove": "drive", "driven": "drive",
    "bought": "buy", "wore": "wear", "worn": "wear", "chose": "choose",
    "chosen": "choose", "ate": "eat", "eaten": "eat", "drank": "drink",
    "drunk": "drink", "sang": "sing", "sung": "sing", "swam": "swim",
    "threw": "throw", "thrown": "throw", "flew": "fly", "flown": "fly",
    "slept": "sleep", "taught": "teach", "caught": "catch", "fought": "fight",
    "sold": "sell", "shot": "shoot", "won": "win", "forgot": "forget",
    "forgotten": "forget", "hid": "hide", "hidden": "hide", "hung": "hang",
    "children": "child", "men": "man", "women": "woman", "feet": "foot",
    "teeth": "tooth", "mice": "mouse", "lives": "life", "knives": "knife",
}


def lemma_candidates(word):
    """给出屈折形式可能的原形，用于查不到词条时的回退。"""
    out = []
    if word in IRREGULAR:
        out.append(IRREGULAR[word])
    if word.endswith("ies") and len(word) > 4:
        out.append(word[:-3] + "y")
    if word.endswith("ied") and len(word) > 4:
        out.append(word[:-3] + "y")
    if word.endswith("ing") and len(word) > 4:
        out.append(word[:-3])
        out.append(word[:-3] + "e")
        if len(word) > 5 and word[-4] == word[-5]:
            out.append(word[:-4])          # running -> run
    if word.endswith("ed") and len(word) > 3:
        out.append(word[:-2])
        out.append(word[:-1])
    if word.endswith("est") and len(word) > 5:
        out.append(word[:-3])
        out.append(word[:-2])
    if word.endswith("er") and len(word) > 4:
        out.append(word[:-2])
        out.append(word[:-1])
    if word.endswith("es") and len(word) > 3:
        out.append(word[:-2])
        out.append(word[:-1])
    if word.endswith("s") and not word.endswith("ss") and len(word) > 3:
        out.append(word[:-1])
    return [c for c in out if c and c != word]


def lookup(raw):
    """查一个词的音标/词性/释义，处理标点、缩写与屈折变形。

    返回 (音标, 词性, 释义, 变形说明)。查不到原形时留空，不硬猜。
    """
    low = raw.lower()
    clean = raw.strip(".,?!;:\"'()").lower()
    # 缩写先查（带撇号的整词）
    ipa = PHONETIC.get(low) or PHONETIC.get(clean)
    if low in SPECIAL:
        pos, mean = SPECIAL[low]
        return ipa, pos, mean, ""
    if clean in DETAILS:
        return ipa, DETAILS[clean]["pos"], DETAILS[clean]["mean"], ""
    if clean in SPECIAL:
        pos, mean = SPECIAL[clean]
        return ipa, pos, mean, ""
    # 屈折变形回退到原形词条
    for base in lemma_candidates(clean):
        if base in DETAILS:
            b = DETAILS[base]
            return ipa or PHONETIC.get(base, ""), b["pos"], b["mean"], f"{base} 的变形"
        if base in SPECIAL:
            pos, mean = SPECIAL[base]
            return ipa or PHONETIC.get(base, ""), pos, mean, f"{base} 的变形"
        if base in PHONETIC and ipa is None:
            ipa = PHONETIC[base]
    return ipa, guess_pos(raw), "", ""


COMPARATIVES = {
    "better", "more", "less", "worse", "easier", "harder", "bigger", "longer",
    "sooner", "older", "younger", "cheaper", "stronger", "faster", "slower",
    "higher", "lower", "warmer", "colder", "busier", "earlier", "later",
}

# 词典首义未必是句中义：这几个高频词按上下文改释义，避免词卡给出误导答案。
CONTEXT_MEANING = {
    "issue": ("名词", "问题；议题"),
    "issues": ("名词", "问题（复数）"),
    "set": ("动词", "设置；确定"),
    "fix": ("动词", "修理；安装"),
    "break": ("动词", "打破；休息"),
    "trip": ("名词", "旅行；行程"),
    "side": ("名词", "一侧；方面"),
    "back": ("名词/副词", "背部；向后"),
    "past": ("名词/形容词", "过去；过去的"),
    "clear": ("形容词/动词", "晴朗的；清除"),
    "dark": ("形容词", "黑暗的；天黑的"),
}


def context_patch(word, index, tokens, mean, pos):
    """按句内上下文纠正词义/词性。"""
    nxt = tokens[index + 1].strip(".,?!;:\"'()").lower() if index + 1 < len(tokens) else ""
    prv = tokens[index - 1].strip(".,?!;:\"'()").lower() if index > 0 else ""
    if word == "there" and nxt in ("is", "are", "was", "were", "has", "have"):
        return "有（there be 存在句）", "副词"
    if word == "much" and nxt in COMPARATIVES:
        return "……得多（修饰比较级）", "副词"
    if word == "no" and nxt in ("one", "longer", "more", "doubt", "denying"):
        return mean or "没有", pos
    if word in ("rain", "rains", "rained", "raining"):
        return "下雨", "动词"
    if word in ("book", "books") and prv == "to":
        return "预订", "动词"
    if word == "get" and nxt == "up":
        return "起床；起身", "动词"
    if word == "up" and prv == "get":
        return "起（床）", "副词"
    if word == "soup":
        return "汤", "名词"
    if word == "have" and prv in ("i'll", "we'll"):
        return "要；点（餐）", "动词"
    if word == "like" and prv == "you" and index >= 2 and tokens[index - 2].strip(".,?!;:\"'()").lower() == "would":
        return "想要", "动词"
    if word == "here" and nxt == "you" and index + 2 < len(tokens) and tokens[index + 2].strip(".,?!;:\"'()").lower() == "are":
        return "给你（递东西）", "副词"
    if word in ("clean", "cleaned", "cleaning"):
        return "打扫；弄干净", "动词"
    if word in ("fix", "fixed", "fixing"):
        return "修理；安装", "动词"
    if word in CONTEXT_MEANING:
        return CONTEXT_MEANING[word][1], CONTEXT_MEANING[word][0]
    if word == "course" and prv == "of":
        return "当然（of course）", "名词"
    if word == "special" and prv == "today's":
        return "今日特餐；特色菜", "名词"
    if word == "repeat":
        return "重复；再说一遍", "动词"
    if word == "slow" and nxt == "down":
        return "放慢；减速", "动词"
    return mean, pos


def annotate(english):
    """把一句英文逐词精标。"""
    tokens = english.split()
    words = []
    for i, raw in enumerate(tokens):
        clean = raw.strip(".,?!;:\"'()").lower()
        ipa, pos, mean, infl = lookup(raw)
        mean, pos = context_patch(clean, i, tokens, mean, pos)
        grammar = guess_grammar(raw, i, tokens)
        if infl and not grammar:
            grammar = infl
        words.append({
            "Text": raw.strip(".,?!;:\"'()") or raw,
            "Phonetic": ipa,
            "PartOfSpeech": pos,
            "Meaning": mean,
            "Grammar": grammar,
        })
    return words

# ---------- 生成 ----------

def build_deck(source):
    sentences = []
    for i, item in enumerate(source["sentences"], 1):
        parts = item.split("|")
        english, chinese = parts[0].strip(), parts[1].strip()
        hint = parts[2].strip() if len(parts) > 2 else ""
        sid = f"{source['id']}-{i:04d}"
        sentences.append({
            "Id": sid,
            "English": english,
            "Chinese": chinese,
            "Hint": hint,
            "Words": annotate(english),
        })
    return {
        "Id": source["id"],
        "Title": source["title"],
        "Subtitle": source.get("subtitle", ""),
        "Level": source.get("level", "A2"),
        "AccentKey": source.get("accent", "violet"),
        "IsCustom": False,
        "Sentences": sentences,
    }

def coverage_report(decks):
    total, with_ipa, with_mean = 0, 0, 0
    missing = []
    for d in decks:
        for s in d["Sentences"]:
            for w in s["Words"]:
                total += 1
                if w["Phonetic"]: with_ipa += 1
                else: missing.append(w["Text"])
                if w["Meaning"]: with_mean += 1
    print(f"词条总数: {total}")
    print(f"有音标: {with_ipa} ({with_ipa*100//max(total,1)}%)")
    print(f"有释义: {with_mean} ({with_mean*100//max(total,1)}%)")
    if missing:
        from collections import Counter
        print("缺音标高频词:", Counter(missing).most_common(20))
    return total, with_ipa, with_mean

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--validate", action="store_true")
    args = ap.parse_args()
    OUT_DIR.mkdir(parents=True, exist_ok=True)

    if args.validate:
        decks = []
        for f in sorted(OUT_DIR.glob("*.json")):
            d = json.loads(f.read_text(encoding="utf-8"))
            decks.append(d)
            print(f"{f.name}: {d['Title']} - {len(d['Sentences'])} 句")
        print(f"共 {len(decks)} 个卡组")
        coverage_report(decks)
        return 0

    src_file = DATA / "decks_source.json"
    source = json.loads(src_file.read_text(encoding="utf-8"))
    decks = [build_deck(s) for s in source["decks"]]
    for d in decks:
        out = OUT_DIR / (d["Id"] + ".json")
        out.write_text(json.dumps(d, ensure_ascii=False, indent=2), encoding="utf-8")
        print(f"生成 {out.name}: {len(d['Sentences'])} 句")
    print()
    coverage_report(decks)
    return 0

if __name__ == "__main__":
    raise SystemExit(main())
