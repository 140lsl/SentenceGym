"""把 pipeline/tmp/new_*.json 的新词合并进 Resources/words/band*.json。

规则：
- 已有词跳过（按 w 小写判重），不覆盖原有释义与例句。
- 默认归入第 2 档（生活常用词）；ADVANCED 里的词归第 3 档（进阶表达词）。
- 合并后逐条复查出题质量：例句 ≥4 词、且能匹配到该词或其屈折形态。
"""
import json
import glob
import os
import re

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
WORDS = os.path.join(ROOT, "Resources", "words")
TMP = os.path.join(ROOT, "pipeline", "tmp")

# 偏书面 / 进阶表达，归第 3 档
ADVANCED = {
    "absolutely", "necessarily", "particularly", "practically", "properly", "otherwise",
    "therefore", "however", "though", "whether", "despite", "beyond", "within", "toward",
    "among", "besides", "official", "standard", "industry", "method", "period", "project",
    "quality", "detail", "aware", "anxious", "average", "complex", "confident", "elderly",
    "equal", "exact", "formal", "independent", "international", "obvious", "plain",
    "pleasant", "recent", "regular", "responsible", "strict", "widen", "broad", "central",
    "brief", "capable", "efficient", "essential", "frequent", "gradual", "individual",
    "involve", "maintain", "obtain", "purchase", "reduce", "regard", "remain", "reveal",
}

IRREGULAR_FORMS = {
    "be": ["is", "are", "am", "was", "were", "been"],
    "blow": ["blows", "blew", "blown"], "shoot": ["shoots", "shot"],
    "swing": ["swings", "swung"], "dig": ["digs", "dug"],
    "fight": ["fights", "fought"], "hide": ["hides", "hid", "hidden"],
    "ring": ["rings", "rang", "rung"],
    "have": ["has", "had"], "do": ["does", "did", "done"], "go": ["goes", "went", "gone"],
    "say": ["says", "said"], "make": ["makes", "made"], "get": ["gets", "got"],
    "take": ["takes", "took", "taken"], "come": ["comes", "came"], "see": ["sees", "saw", "seen"],
    "know": ["knows", "knew", "known"], "give": ["gives", "gave", "given"],
    "find": ["finds", "found"], "think": ["thinks", "thought"], "tell": ["tells", "told"],
    "feel": ["feels", "felt"], "leave": ["leaves", "left"], "bring": ["brings", "brought"],
    "keep": ["keeps", "kept"], "write": ["writes", "wrote", "written"],
    "speak": ["speaks", "spoke", "spoken"], "run": ["runs", "ran"], "pay": ["pays", "paid"],
    "meet": ["meets", "met"], "buy": ["buys", "bought"], "sell": ["sells", "sold"],
    "send": ["sends", "sent"], "build": ["builds", "built"], "lose": ["loses", "lost"],
    "eat": ["eats", "ate", "eaten"], "drink": ["drinks", "drank", "drunk"],
    "sit": ["sits", "sat"], "stand": ["stands", "stood"], "understand": ["understands", "understood"],
    "begin": ["begins", "began", "begun"], "break": ["breaks", "broke", "broken"],
    "choose": ["chooses", "chose", "chosen"], "forget": ["forgets", "forgot", "forgotten"],
    "teach": ["teaches", "taught"], "catch": ["catches", "caught"], "spend": ["spends", "spent"],
    "grow": ["grows", "grew", "grown"], "drive": ["drives", "drove", "driven"],
    "wear": ["wears", "wore", "worn"], "win": ["wins", "won"], "fall": ["falls", "fell", "fallen"],
    "hold": ["holds", "held"], "hear": ["hears", "heard"], "mean": ["means", "meant"],
    "become": ["becomes", "became"],
}


def forms(word):
    """与 VocabStore.TryBlank 对齐的候选形态。"""
    w = word.lower()
    out = [w] + IRREGULAR_FORMS.get(w, [])
    if len(w) >= 2:
        last = w[-1]
        cons_y = w.endswith("y") and w[-2] not in "aeiou"
        out.append(w[:-1] + "ies" if cons_y else w + "s")
        if last in "sxzo" or w.endswith("ch") or w.endswith("sh"):
            out.append(w + "es")
        out.append(w + ("d" if w.endswith("e") else "ed"))
        if cons_y:
            out.append(w[:-1] + "ied")
        out.append(w + last + "ed")
        if w.endswith("ie"):
            out.append(w[:-2] + "ying")
        elif w.endswith("e") and len(w) > 2:
            out.append(w[:-1] + "ing")
        out.append(w + "ing")
        out.append(w + last + "ing")
    return out


def matched_form(word, example):
    best = None
    for form in forms(word):
        if len(form) < 2:
            continue
        m = re.search(r"\b" + re.escape(form) + r"\b", example, re.I)
        if m and (best is None or m.start() < best.start()):
            best = m
    return best


def main():
    existing = {}
    files = {1: "band1.json", 2: "band2.json", 3: "band3.json"}
    books = {}
    for band, name in files.items():
        path = os.path.join(WORDS, name)
        books[band] = json.load(open(path, encoding="utf-8"))
        for item in books[band]["words"]:
            existing[item["w"].lower()] = band

    incoming, dup, added = {}, [], {2: 0, 3: 0}
    for path in sorted(glob.glob(os.path.join(TMP, "new_*.json"))):
        for item in json.load(open(path, encoding="utf-8")):
            key = item["w"].lower()
            if key in existing:
                dup.append(key)
                continue
            if key in incoming:
                continue
            incoming[key] = item

    rejected = []
    for key, item in incoming.items():
        if len(item.get("e", "").split()) < 4 or not matched_form(item["w"], item["e"]):
            rejected.append((item["w"], item.get("e", "")))
            continue
        band = 3 if key in ADVANCED else 2
        books[band]["words"].append(item)
        added[band] += 1

    for band, name in files.items():
        path = os.path.join(WORDS, name)
        json.dump(books[band], open(path, "w", encoding="utf-8"), ensure_ascii=False, indent=2)

    total = sum(len(b["words"]) for b in books.values())
    print(f"新词接受 {sum(added.values())}（第2档 +{added[2]}，第3档 +{added[3]}）")
    print(f"与已有词重复跳过 {len(dup)}：{dup[:12]}")
    print(f"质量不合格剔除 {len(rejected)}")
    for row in rejected:
        print("  ", row)
    print(f"词条总数：{total}")


if __name__ == "__main__":
    main()
