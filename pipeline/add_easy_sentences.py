"""补 3 门“每天 8 句”的超轻入门课。

- 轻松入门 01：2–3 词，A0，30 天 × 8 句
- 轻松入门 02：4 词，A0，30 天 × 8 句
- 轻松入门 03：5–6 词，A1，30 天 × 8 句

只选 1000 高频词以内的句子的核心词，避免生词和长句，让每天打开都没有负担。
"""
import collections
import json
import re
import shutil
import sys
from datetime import datetime
from pathlib import Path

ROOT = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT))
import add_extra_sentences as A

SOURCE = ROOT / "data" / "decks_source.json"
PAIRS = ROOT / "data" / "tatoeba_eng_cmn.jsonl"
HEAD_PATH = ROOT / "data" / "easy01_head.json"

DECKS = [
    dict(lo=2, hi=3, n=240, id="easy-01", title="轻松入门 01 · 每天 8 句",
         level="A0", accent="lime", parts=[(2, 2, 80), (3, 3, 160)],
         subtitle="30 天 × 8 句；2–3 词，最短的日常句，先让嘴巴习惯英语。"),
    dict(lo=4, hi=4, n=240, id="easy-02", title="轻松入门 02 · 每天 8 句",
         level="A0", accent="sky", parts=[(4, 4, 240)],
         subtitle="30 天 × 8 句；四词完整句，开始加人物、对象和地点。"),
    dict(lo=5, hi=6, n=240, id="easy-03", title="轻松入门 03 · 每天 8 句",
         level="A1", accent="coral", parts=[(5, 5, 120), (6, 6, 120)],
         subtitle="30 天 × 8 句；五到六词，把日常动作说完整，仍然只碰高频词。"),
]

# 这些词会把“轻松入门”拉回教材味，直接过滤。
ACADEMIC = re.compile(r"\b(above|below|page|chapter|paragraph|exercise|textbook|grammar)\b", re.I)

BE_FORMS = {
    "am", "is", "are", "was", "were", "be", "been", "being",
    "i'm", "it's", "that's", "this's", "what's", "who's", "where's",
    "how's", "when's", "why's", "he's", "she's", "we're", "they're",
    "you're", "there's", "here's",
}
BE_CONTRACTIONS = {"i'm", "it's", "that's", "what's", "who's", "where's", "how's",
                   "when's", "why's", "he's", "she's", "we're", "they're", "you're",
                   "there's", "here's"}
WH_CONTRACTIONS = {"what's", "who's", "where's", "how's", "when's", "why's"}
SUBJECTS = {"i", "you", "we", "they", "he", "she", "it"}
AUX_MODAL = {"can", "could", "will", "would", "shall", "should", "may", "might", "must",
             "do", "does", "did", "have", "has", "had"}
NATURAL_2 = {"agree", "know", "see", "understand", "remember", "forgot", "forget",
             "win", "lose", "lost", "tried", "promise", "swear", "refuse", "quit"}
IMPERATIVE_VERBS = {
    "be", "come", "go", "sit", "stand", "wake", "hurry", "help", "see", "thank",
    "excuse", "look", "listen", "watch", "calm", "slow", "turn", "stop", "wait",
    "give", "call", "try", "keep", "follow", "open", "close", "put", "take",
    "have", "get", "let", "make", "hold", "lie", "sleep", "feel", "cheer",
    "grow", "pick", "put", "read", "write", "walk", "run", "come", "smile",
}
IMPERATIVE_TAILS = {
    "me", "you", "it", "him", "her", "us", "them",
    "in", "out", "up", "down", "on", "off", "over", "away", "back", "home",
    "here", "there", "again", "ahead", "around", "inside", "outside",
    "left", "right", "well", "better", "care", "fun", "quiet", "careful",
    "happy", "nice", "kind", "safe", "strong", "patient", "still", "loud",
    "slowly", "quickly", "first", "now", "later", "today", "tomorrow",
}
FRAG_START = {
    "because", "although", "though", "if", "when", "while", "unless", "since",
    "after", "before", "until", "as", "so", "but", "and", "or", "then",
}
FORMULAS = {
    "no problem", "of course", "not bad", "no way", "why not", "what's up",
    "me too", "same here", "all right", "that's it", "this is it", "so do i",
    "my pleasure", "good luck", "well done", "nice work", "good job",
    "good morning", "good afternoon", "good evening", "good night",
    "happy birthday", "thank you", "see you", "good idea", "great idea",
    "no idea", "how's it going", "long time no see", "nice weather today",
    "beautiful day", "good to see you", "nice to see you", "glad to see you",
}
FRAGMENT_END = {"a", "an", "the", "my", "your", "his", "her", "our", "their",
                "this", "that", "these", "those", "to", "of", "for", "with",
                "from", "at", "in", "on", "by", "about", "not", "no"}
CLEAN_BAD = re.compile(
    r"\b(get out|get a room|shut up|look down on|go away|get lost|hate|fight|"
    r"punch|slap|kick|kill|gun|knife|stupid|idiot|fool|damn|hell)\b", re.I)
BAD_PHRASES = (
    "why would there be", "what would there be", "is this not so",
    "that book is a new book", "this is a can", "i want to be you",
    "go on home", "get on home", "open fire", "hold fire", "get away",
    "come down here", "get down here", "get with it", "what to do",
    "you come here", "i want you", "talk is cheap", "what is health",
    "is it all there", "i feel for you", "can i get by you", "he should have come",
)
ZH_FIX = {
    "Hold on.": "等一下。",
    "Try some.": "尝一点。",
    "Feel this.": "感受一下这个。",
    "Come quick!": "快来！",
}


def natural_gate(e: str) -> bool:
    norm = re.sub(r"[^a-z' ]", "", e.lower()).strip()
    if norm in FORMULAS:
        return True
    words = re.findall(r"[a-z']+", e.lower())
    if not words:
        return False
    first = words[0]

    # 从句片段不当独立句："Because it is there." / "If it rains."
    if first in FRAG_START:
        if not (e.endswith("?") and any(w in A.WH_WORDS for w in words[:3])):
            return False

    if len(words) == 2:
        second = words[1]
        if first in BE_CONTRACTIONS:
            return second not in AUX_MODAL and second not in {"not", "no"}
        if first in WH_CONTRACTIONS:
            return True
        if first in {"let's", "don't"}:
            return second not in AUX_MODAL and second not in BE_FORMS and second not in FRAGMENT_END
        if first in {"have", "do", "be"} and second in SUBJECTS:
            return False
        if first in IMPERATIVE_VERBS:
            if second in {"to", "from", "at", "for", "of", "with", "by", "about"}:
                return False
            return second not in AUX_MODAL and second not in BE_FORMS
        if first in SUBJECTS:
            if second in AUX_MODAL or second in BE_FORMS:
                return False
            return second in NATURAL_2
        return False

    if words[-1] in FRAGMENT_END and not e.endswith("?"):
        return False
    # 情态动词 + 光杆及物动词常常是残句："I can do." / "I can make."
    if re.search(r"\b(can|could|will|would|should|must|may|might)\s+(do|make|take|give|get|put)$", e, re.I):
        return False
    # 入门课不碰完成时；"have to" 另算。
    if re.search(r"\b(should|would|could|might|must|may)\s+have\s+\w+", e, re.I):
        return False
    if re.search(r"\b(have|has|had)\s+(?:been|done|seen|gone|had|made|taken|given|written|spoken|broken|chosen|driven|eaten|fallen|felt|found|got|gotten|heard|held|kept|known|left|lost|met|paid|read|run|said|sent|shown|slept|stood|taught|told|thought|understood|won|worn)\b", e, re.I):
        return False
    return True


def easy_quality(e: str, c: str, max_avg_rank: int = 500) -> bool:
    words = e.split()
    wc = len(words)
    if not 2 <= wc <= 6:
        return False
    if not e.endswith((".", "!", "?")) or not c:
        return False
    if "..." in e or ".." in e or "|" in e or "|" in c:
        return False
    if ";" in e or ":" in e:
        return False
    if re.search(r"[.!?]\s+[A-Z]", e):
        return False
    if re.search(r"[。！？]\s*[\u4e00-\u9fff]", c):
        return False
    if re.search(r"[\[\]{}<>_@#$%^&*+=~`\\/]", e + c):
        return False
    if not A.ALLOWED_EN.fullmatch(e):
        return False
    if re.search(r"\d", e + c) or re.search(r"[A-Za-z]", c):
        return False
    if re.search(r"\b[A-Z]{2,}\b", e):
        return False
    if A.BAD.search(e) or A.ODD.search(e) or A.SENSITIVE.search(e) or ACADEMIC.search(e):
        return False
    norm = re.sub(r"[^a-z' ]", "", e.lower()).strip()
    if CLEAN_BAD.search(e) or any(p in norm for p in BAD_PHRASES):
        return False
    if not A.question_ok(e):
        return False
    if e.endswith("?") != c.endswith("？"):
        return False
    if bool(A.NEG_EN.search(e)) != bool(A.NEG_ZH.search(c)):
        return False
    if not A.has_verb(e) and norm not in FORMULAS:
        return False
    if not A.lookup_all_known(e):
        return False
    if not natural_gate(e):
        return False
    if not 0.5 <= len(c) / wc <= 4.5:
        return False
    avg = sum(A.RANK.get(t.strip(".,!?;:\"'").lower(), 5000) for t in words) / wc
    return avg <= max_avg_rank


def main() -> None:
    source = json.loads(SOURCE.read_text(encoding="utf-8"))
    new_ids = {spec["id"] for spec in DECKS}
    existing = set()
    for d in source["decks"]:
        if d["id"] in new_ids:
            continue
        for item in d["sentences"]:
            existing.add(A.word_key(item.split("|")[0]))

    head_items = json.loads(HEAD_PATH.read_text(encoding="utf-8"))
    if len(head_items) != 80:
        raise SystemExit(f"easy01_head.json 需要 80 句，当前 {len(head_items)} 句")

    pools = collections.defaultdict(list)
    skipped = collections.Counter()
    seen = set(existing)
    for item in head_items:
        seen.add(A.word_key(item["en"]))
    for line in PAIRS.open(encoding="utf-8"):
        row = json.loads(line)
        e = A.clean_english(row.get("e", ""))
        c = A.clean_chinese(row.get("c", ""))
        if not easy_quality(e, c):
            skipped["quality"] += 1
            continue
        key = A.word_key(e)
        if key in seen:
            skipped["dup"] += 1
            continue
        wc = len(e.split())
        seen.add(key)
        tokens = e.split()
        rank_avg = sum(A.RANK.get(t.strip(".,!?;:\"'").lower(), 5000) for t in tokens) / wc
        pools[wc].append(dict(e=e, c=c, key=key, wc=wc, rank_avg=rank_avg))

    print("候选池：", {k: len(v) for k, v in sorted(pools.items())})
    print("跳过：", dict(skipped))

    used = set()
    new_decks = []
    for spec in DECKS:
        pool = [r for n in range(spec["lo"], spec["hi"] + 1) for r in pools[n]]
        chosen = []
        first_count = collections.Counter()

        # 轻松入门 01 的前 80 句是人工精修的首周/首十天线，固定排在最前；
        # 其余 160 句再从语料池补足，保证 240 句仍然是 30 天 × 8 句。
        if spec["id"] == "easy-01":
            for item in head_items:
                e = item["en"].strip()
                row = dict(
                    e=e,
                    c=item["zh"].strip(),
                    key=A.word_key(e),
                    wc=len(e.split()),
                    rank_avg=0.0,
                    hint=item.get("hint", ""),
                )
                chosen.append(row)
                used.add(row["key"])
                first_count[e.split()[0].lower()] += 1

        def take_from(rows, limit):
            for r in rows:
                if len(chosen) >= limit:
                    return
                if r["key"] in used:
                    continue
                first = r["e"].split()[0].lower()
                if first_count[first] >= 30:
                    continue
                chosen.append(r)
                used.add(r["key"])
                first_count[first] += 1

        if spec["id"] == "easy-01":
            # 前 80 句固定；剩余 160 句从 2–3 词池里按词频补足，总数仍是 240。
            pool.sort(key=lambda r: (r["wc"], r["rank_avg"], r["e"].lower()))
            take_from(pool, spec["n"])
        else:
            for plo, phi, pn in spec["parts"]:
                sub = [r for n in range(plo, phi + 1) for r in pools[n]]
                sub.sort(key=lambda r: (r["wc"], r["rank_avg"], r["e"].lower()))
                take_from(sub, len(chosen) + pn)

        if len(chosen) < spec["n"]:
            pool.sort(key=lambda r: (r["wc"], r["rank_avg"], r["e"].lower()))
            take_from(pool, spec["n"])
        if len(chosen) < spec["n"]:
            raise SystemExit(f"{spec['id']} 只凑到 {len(chosen)} 句")

        # 轻松入门 01 的 head 已经按场景排好，不能再按词数重排。
        if spec["id"] != "easy-01":
            chosen.sort(key=lambda r: (r["wc"], r["rank_avg"], r["e"].lower()))
        sentences = [
            f"{r['e']}|{ZH_FIX.get(r['e'], r['c'])}|{r.get('hint') or A.hint(r['e'])}"
            for r in chosen
        ]
        new_decks.append({
            "id": spec["id"],
            "title": spec["title"],
            "subtitle": spec["subtitle"],
            "level": spec["level"],
            "accent": spec["accent"],
            "sentences": sentences,
        })
        print(f"\n{spec['id']}: {len(chosen)} 句 / {chosen[0]['wc']}–{chosen[-1]['wc']} 词")
        for r in chosen[:6]:
            print(f"  {r['e']} | {r['c']}")

    backup_dir = ROOT / "data" / "backups"
    backup_dir.mkdir(exist_ok=True)
    stamp = datetime.now().strftime("%Y%m%d-%H%M%S")
    shutil.copy2(SOURCE, backup_dir / f"decks_source-easy-{stamp}.json")

    kept = [d for d in source["decks"] if d["id"] not in new_ids]
    source["decks"] = kept + new_decks
    SOURCE.write_text(json.dumps(source, ensure_ascii=False, indent=2), encoding="utf-8")

    total = sum(len(d["sentences"]) for d in source["decks"])
    print(f"\n完成：{len(source['decks'])} 课 / {total} 句")
    print(f"新增：{len(new_decks)} 课 / {sum(len(d['sentences']) for d in new_decks)} 句")


if __name__ == "__main__":
    main()
