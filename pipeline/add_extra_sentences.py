"""从 Tatoeba 英中语料补充 12 门进阶课。

原则：
- 只用已有词汇表里能查到的词（专名允许大写），保证词条覆盖；
- 5–7 词各拆成“陈述 / 问答”两门，8–12、13–15 词各一门；
- 全部去重、过滤敏感/残句/多句拼接，中文统一转简体；
- 每门 300 句，课内按词长、句首排序，整体由短到长。
"""
import collections
import html
import json
import re
import shutil
import sys
import unicodedata
from datetime import datetime
from pathlib import Path

ROOT = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT))
import gen_decks as G
import zhconv
from match_tatoeba import BAD, ODD

SOURCE = ROOT / "data" / "decks_source.json"
PAIRS = ROOT / "data" / "tatoeba_eng_cmn.jsonl"

# 主题词过滤：保留日常、学习、旅行、工作等中性话题，避免宗教/政治/暴力/成人内容。
SENSITIVE = re.compile(
    r"\b(god|jesus|christ|church|bible|pray|president|government|election|vote|"
    r"senator|parliament|congress|war|army|soldier|military|gun|rifle|weapon|"
    r"prison|jail|drug|drunk|smok|gambl|terror|refugee|immigrant|racist|slave|"
    r"sex|naked|kiss|marry|divorce|pregnan|suicide|dead|death|die|"
    r"gay|homosexual|lesbian|brothel|member of a party|political party|communist)\b",
    re.I,
)
NEG_EN = re.compile(
    r"\b(not|never|no|none|nothing|nobody|nowhere|neither|nor|n't|cannot|can't|"
    r"don't|doesn't|didn't|isn't|aren't|wasn't|weren't|won't|wouldn't|shouldn't|"
    r"couldn't|mustn't|haven't|hasn't|hadn't)\b", re.I)
NEG_ZH = re.compile(r"(不能|不会|不可以|不要|没有|不是|不对|不在|不再|从未|从不|绝不|尚未|无法|没|未)")
PERFECT = re.compile(
    r"\b(have|has|had)\s+(?:been|done|seen|gone|had|made|taken|given|written|spoken|"
    r"broken|chosen|driven|eaten|fallen|felt|found|got|gotten|heard|held|kept|known|"
    r"left|lost|met|paid|read|run|said|sent|shown|slept|stood|taught|told|thought|"
    r"understood|won|worn)\b", re.I)
PAST_MARK = re.compile(
    r"\b(was|were|did|yesterday|last|ago|went|saw|said|told|made|took|got|knew|"
    r"thought|found|gave|left|felt|became|brought|began|kept|held|wrote|stood|"
    r"heard|meant|met|ran|paid|sat|spoke|grew|lost|fell|sent|built|understood|"
    r"drew|broke|spent|rose|drove|bought|wore|chose|ate|threw|caught|taught)\b",
    re.I)
WH_WORDS = {
    "what", "where", "when", "who", "whose", "why", "how", "which",
    "whatever", "wherever", "whenever", "whoever",
}
Q_AUX = {
    "am", "is", "are", "was", "were", "do", "does", "did", "have", "has", "had",
    "can", "could", "will", "would", "shall", "should", "may", "might", "must",
    "can't", "cannot", "don't", "doesn't", "didn't", "isn't", "aren't", "wasn't",
    "weren't", "won't", "wouldn't", "shouldn't", "couldn't", "haven't", "hasn't",
    "hadn't",
}
TIME_CLAUSE = re.compile(
    r"\b(when|while|after|before|until)\s+(?:i|you|he|she|it|we|they|the|a|an|this|that|these|those|then|now)\b",
    re.I,
)


ALLOWED_EN = re.compile(r"[A-Za-z0-9' .,!?;:\-]+")
AUX = {
    "am", "is", "are", "was", "were", "be", "been", "being", "do", "does", "did",
    "have", "has", "had", "will", "would", "shall", "should", "can", "could",
    "may", "might", "must",
}

# 词频越低越靠前；1–300 的骨架词最优先，词表外的词给一个高罚分。
RANK = {}
for band in ("band1", "band2", "band3", "band4"):
    data = json.loads((ROOT.parent / "Resources" / "words" / f"{band}.json").read_text(encoding="utf-8"))
    for item in data["words"]:
        RANK.setdefault(item["w"].lower(), len(RANK) + 1)


DECKS = [
    dict(length=5, kind="say", n=300, id="extra-01-five-say", title="扩展 01 · 五词陈述",
         level="A1", accent="lime", subtitle="最短的完整句，先把主语和谓语说顺。"),
    dict(length=5, kind="ask", n=300, id="extra-02-five-ask", title="扩展 02 · 五词问答",
         level="A1", accent="sky", subtitle="五词疑问句，练助动词提前和疑问词。"),
    dict(length=6, kind="say", n=300, id="extra-03-six-say", title="扩展 03 · 六词日常",
         level="A1", accent="coral", subtitle="六词陈述句，加一点时间、地点和对象。"),
    dict(length=6, kind="ask", n=300, id="extra-04-six-ask", title="扩展 04 · 六词问句",
         level="A1", accent="yellow", subtitle="六词问答，练日常提问和否定。"),
    dict(length=7, kind="say", n=300, id="extra-05-seven-say", title="扩展 05 · 七词生活",
         level="A1", accent="purple", subtitle="七词陈述句，开始出现连接词和较长的宾语。"),
    dict(length=7, kind="ask", n=300, id="extra-06-seven-ask", title="扩展 06 · 七词追问",
         level="A1", accent="lime", subtitle="七词问句，练特殊疑问词和简短追问。"),
    dict(length=8, kind="mix", n=300, id="extra-07-eight-link", title="扩展 07 · 八词连接",
         level="A2", accent="sky", subtitle="八词句，and / but / because 开始变多。"),
    dict(length=9, kind="mix", n=300, id="extra-08-nine-story", title="扩展 08 · 九词叙事",
         level="A2", accent="coral", subtitle="九词句，能说一小段正在发生的事。"),
    dict(length=10, kind="mix", n=300, id="extra-09-ten-think", title="扩展 09 · 十词表达",
         level="A2", accent="yellow", subtitle="十词句，练想法、原因和计划。"),
    dict(length=11, kind="mix", n=300, id="extra-10-eleven-grow", title="扩展 10 · 十一词展开",
         level="A2", accent="purple", subtitle="十一词句，把时间、地点、原因说完整。"),
    dict(length=12, kind="mix", n=300, id="extra-11-twelve-view", title="扩展 11 · 十二词观点",
         level="B1", accent="lime", subtitle="十二词句，开始出现观点和较长的从句。"),
    dict(length=(13, 15), kind="mix", n=300, id="extra-12-long-run", title="扩展 12 · 十三到十五词",
         level="B1", accent="sky", subtitle="长句收尾，练从句、插入信息和完整叙述。"),
]


def clean_english(raw: str) -> str:
    s = html.unescape(raw)
    s = unicodedata.normalize("NFKC", s)
    s = s.replace("’", "'").replace("‘", "'").replace("“", '"').replace("”", '"')
    s = re.sub(r"\s+", " ", s).strip().strip('"')
    if not s:
        return s
    # 句首小写统一成大写；I 仍然是 I。
    if s[0].islower():
        s = s[0].upper() + s[1:]
    return s


def clean_chinese(raw: str) -> str:
    c = html.unescape(raw.strip())
    c = zhconv.convert(c, "zh-cn")
    c = re.sub(r"\s+", "", c)
    c = c.replace("|", "")
    # 中文里保留全角标点；NFKC 会把，。？！全部压成半角，所以这里不做 NFKC。
    c = c.translate(str.maketrans({",": "，", "?": "？", "!": "！", ":": "：", ";": "；", "(": "（", ")": "）"}))
    if c and c[-1] == ".":
        c = c[:-1] + "。"
    if c and c[-1] not in "。！？":
        c += "。"
    return c


def word_key(e: str) -> str:
    return re.sub(r"[^a-z0-9 ]", "", e.lower()).strip()


def lookup_all_known(e: str) -> bool:
    for token in e.split():
        clean = token.strip(".,!?;:\"'")
        if clean == "I":
            continue
        ipa, pos, mean, infl = G.lookup(clean)
        if not ipa and not mean:
            return False
    return True


def has_verb(e: str) -> bool:
    for token in e.split():
        ipa, pos, mean, infl = G.lookup(token)
        if pos and "动词" in pos:
            return True
        if token.lower().strip(".,!?") in AUX:
            return True
    return False


def question_ok(e: str) -> bool:
    """去掉“You see what I mean?”这类缺助动词的口语句，只留标准问句。"""
    if not e.endswith("?"):
        return True
    low = e.lower()
    words = re.findall(r"[a-z']+", low)
    if not words:
        return False
    first = words[0]
    if first in {"but", "and", "so", "then"} and len(words) > 1:
        first = words[1]
    if first in WH_WORDS or first in Q_AUX:
        return True
    # 附加问句：..., are you? / ..., right? / ..., and you?
    if re.search(r",\s*(?:is|are|was|were|do|does|did|have|has|had|can|could|will|would|should|may|might|must|aren't|isn't|don't|doesn't|didn't|won't|wouldn't|shouldn't|couldn't)\s+(?:i|you|he|she|it|we|they)\b.*\?$", low):
        return True
    if re.search(r",\s*(?:right|correct|yes|no|okay|ok|and you|and yours)\s*\?$", low):
        return True
    return False


def quality(e: str, c: str) -> bool:
    words = e.split()
    wc = len(words)
    if not 5 <= wc <= 15:
        return False
    if not e.endswith((".", "!", "?")) or not c:
        return False
    if "..." in e or ".." in e or "|" in e or "|" in c:
        return False
    if re.search(r"[\[\]{}<>_@#$%^&*+=~`\\/]", e + c):
        return False
    if not ALLOWED_EN.fullmatch(e):
        return False
    if re.search(r"\d", e + c):
        return False
    if re.search(r"[A-Za-z]", c):
        return False
    if len(c) < 3 or len(c) > 60:
        return False
    if BAD.search(e) or ODD.search(e) or SENSITIVE.search(e):
        return False
    if not question_ok(e):
        return False
    if "Tatoeba" in e or "tatoeba" in e:
        return False
    if not lookup_all_known(e):
        return False
    if not has_verb(e):
        return False
    # 问句必须英中同时是问号；否则多半是语料标点或翻译错配。
    if e.endswith("?") != c.endswith("？"):
        return False
    # 英中否定极性不一致，通常是“can / can't”这类反义错配。
    if bool(NEG_EN.search(e)) != bool(NEG_ZH.search(c)):
        return False
    ratio = len(c) / max(wc, 1)
    if not 0.5 <= ratio <= 4.5:
        return False
    return True


def hint(e: str) -> str:
    low = e.lower().strip()
    if "?" in e:
        if low.startswith(("what ", "where ", "when ", "who ", "whose ", "why ", "how ", "which ")):
            return "特殊疑问句：疑问词开头，后面接一般疑问语序。"
        if low.startswith(("do ", "does ", "did ")):
            return "一般疑问句：Do/Does/Did 放句首，后面的动词回原形。"
        if low.startswith(("is ", "are ", "was ", "were ", "can ", "could ", "will ", "would ", "should ", "may ", "might ")):
            return "一般疑问句：把 be 或情态动词提到主语前面。"
        return "疑问句：先找疑问词，再找主语和谓语。"
    if NEG_EN.search(e):
        return "否定句：句中有 not / no / never 等否定词，先看助动词或 be。"
    first = low.split()[0]
    if first in {"be", "please", "let's", "never", "always", "ask", "carry", "open", "close", "turn", "take", "put", "give", "look", "listen", "come", "go", "sit", "stand", "wait", "help", "tell", "show", "try", "keep", "make", "let", "do"}:
        return "祈使句：动词开头，主语 you 省略。"
    if re.search(r"\b(have|has|had)\s+to\b", low):
        return "have to = 必须；后面跟动词原形，不是完成时。"
    if "there is " in low or "there are " in low or "there was " in low or "there were " in low:
        return "There be 句型：先说“有”，再讲具体的人或物。"
    if " because " in low:
        return "原因从句：because 后面接完整的主语和谓语。"
    if low.startswith("if ") or " if " in low:
        return "条件从句：if 后面说条件，主句说结果。"
    if TIME_CLAUSE.search(low):
        return "时间从句：先找时间连接词，再分主句和从句。"
    if any(low.startswith(x) or f" {x}" in low for x in ("can ", "could ", "would ", "should ", "must ", "may ", "might ")):
        return "情态动词：后面一定跟动词原形。"
    if " will " in low or " going to " in low:
        return "将来时：will 或 be going to 后面跟动词原形。"
    if PERFECT.search(low):
        return "完成时：have/has/had 后面跟过去分词。"
    if PAST_MARK.search(low):
        return "过去时：注意动词过去式，或 was/were/did 的搭配。"
    m = re.search(r"\bto\s+([a-z']+)", low)
    if m:
        ipa, pos, mean, infl = G.lookup(m.group(1))
        if pos and "动词" in pos:
            return "to + 动词原形：先找 to，再找它后面的动作。"
    if any(x in low for x in (" and ", " but ", " or ", " so ")):
        return "连接词：and 并列、but 转折、or 选择、so 结果。"
    if low.split()[0] in {"open", "close", "turn", "take", "put", "give", "look", "listen", "come", "go", "sit", "stand", "wait", "help", "tell", "show", "try", "keep", "make", "let"}:
        return "祈使句：动词开头，主语 you 省略。"
    return "先找主语和谓语，再看时间、地点或对象。"


def main() -> None:
    source = json.loads(SOURCE.read_text(encoding="utf-8"))
    old_decks = source["decks"]
    old_keys = set()
    for d in old_decks:
        for item in d["sentences"]:
            old_keys.add(word_key(item.split("|")[0]))

    pools = collections.defaultdict(list)
    skipped = collections.Counter()
    seen = set(old_keys)
    for line in PAIRS.open(encoding="utf-8"):
        row = json.loads(line)
        e = clean_english(row.get("e", ""))
        c = clean_chinese(row.get("c", ""))
        if not quality(e, c):
            skipped["quality"] += 1
            continue
        key = word_key(e)
        if key in seen:
            skipped["dup"] += 1
            continue
        wc = len(e.split())
        seen.add(key)
        tokens = e.split()
        proper = sum(1 for t in tokens[1:] if t[0].isupper() and t != "I")
        verbs = sum(1 for t in tokens if "动词" in (G.lookup(t)[1] or ""))
        rank_avg = sum(RANK.get(t.strip(".,!?;:\"'").lower(), 5000) for t in tokens) / wc
        ratio_err = abs(len(c) / wc - 1.8)
        pools[wc].append(
            dict(e=e, c=c, key=key, wc=wc, proper=proper, verbs=verbs,
                 rank_avg=rank_avg, ratio_err=ratio_err, q=("?" in e))
        )

    print("候选池：", {k: len(v) for k, v in sorted(pools.items())})
    print("跳过：", dict(skipped))

    used = set()
    new_decks = []
    for spec in DECKS:
        lo = spec["length"][0] if isinstance(spec["length"], tuple) else spec["length"]
        hi = spec["length"][1] if isinstance(spec["length"], tuple) else spec["length"]
        pool = [r for n in range(lo, hi + 1) for r in pools[n]]
        if spec["kind"] == "say":
            primary = [r for r in pool if not r["q"]]
            secondary = [r for r in pool if r["q"]]
        elif spec["kind"] == "ask":
            primary = [r for r in pool if r["q"]]
            secondary = [r for r in pool if not r["q"]]
        else:
            primary = pool
            secondary = []

        def rank(r):
            return (r["proper"], r["rank_avg"], -r["verbs"], r["ratio_err"], r["e"].lower())

        primary.sort(key=rank)
        secondary.sort(key=rank)
        chosen = []
        first_count = collections.Counter()

        def take_from(rows, limit):
            nonlocal chosen
            for r in rows:
                if len(chosen) >= limit:
                    return
                if r["key"] in used:
                    continue
                first = r["e"].split()[0].lower()
                if first_count[first] >= 40:
                    continue
                chosen.append(r)
                used.add(r["key"])
                first_count[first] += 1

        take_from(primary, spec["n"])
        if len(chosen) < spec["n"]:
            take_from(secondary, spec["n"])
        if len(chosen) < spec["n"]:
            # 极端情况下放宽句首配额，仍然保证不重复。
            for r in sorted(primary + secondary, key=rank):
                if len(chosen) >= spec["n"]:
                    break
                if r["key"] not in used:
                    chosen.append(r)
                    used.add(r["key"])
        if len(chosen) < spec["n"]:
            raise SystemExit(f"{spec['id']} 只凑到 {len(chosen)} 句，少于 {spec['n']}")

        chosen.sort(key=lambda r: (r["wc"], r["proper"], r["e"].lower()))
        sentences = [f"{r['e']}|{r['c']}|{hint(r['e'])}" for r in chosen]
        new_decks.append({
            "id": spec["id"],
            "title": spec["title"],
            "subtitle": spec["subtitle"],
            "level": spec["level"],
            "accent": spec["accent"],
            "sentences": sentences,
        })
        print(f"{spec['id']}: {len(chosen)} 句，{spec['title']}")

    # 备份并保留原有课程，只替换同 id 的扩展课（可重复运行）。
    backup_dir = ROOT / "data" / "backups"
    backup_dir.mkdir(exist_ok=True)
    stamp = datetime.now().strftime("%Y%m%d-%H%M%S")
    shutil.copy2(SOURCE, backup_dir / f"decks_source-{stamp}.json")

    new_ids = {d["id"] for d in new_decks}
    kept = [d for d in old_decks if d["id"] not in new_ids]
    source["decks"] = kept + new_decks
    SOURCE.write_text(json.dumps(source, ensure_ascii=False, indent=2), encoding="utf-8")

    total_sentences = sum(len(d["sentences"]) for d in source["decks"])
    print(f"完成：{len(source['decks'])} 课 / {total_sentences} 句")
    print(f"新增：{len(new_decks)} 课 / {sum(len(d['sentences']) for d in new_decks)} 句")


if __name__ == "__main__":
    main()
