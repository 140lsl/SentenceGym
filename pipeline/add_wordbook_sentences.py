"""从词书例句（learn_extras + band4）补 3 门高翻译质量课程。

这批句子来自有道 CET4 词书，中文翻译比 Tatoeba 稳定；只取 5–15 词、
全词可查、无敏感内容、与现有句库不重复的例句。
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

DECKS = [
    dict(lo=5, hi=7, n=300, id="extra-13-wordbook-short", title="扩展 13 · 词书短句",
         level="A2", accent="lime", subtitle="CET4 词书里的短例句，翻译稳，先把常见搭配练熟。"),
    dict(lo=8, hi=10, n=300, id="extra-14-wordbook-mid", title="扩展 14 · 词书进阶",
         level="A2", accent="coral", subtitle="词书中句，补一般现在时、过去时和常见从句。"),
    dict(lo=11, hi=15, n=300, id="extra-15-wordbook-long", title="扩展 15 · 词书长句",
         level="B1", accent="purple", subtitle="词书长句，练完整叙述和书面表达。"),
]


def load_pairs():
    pairs = []
    extras = json.loads((ROOT.parent / "Resources" / "words" / "learn_extras.json").read_text(encoding="utf-8"))
    for info in extras["words"].values():
        for e, c in info.get("s", []):
            pairs.append((e, c))
    band4 = json.loads((ROOT.parent / "Resources" / "words" / "band4.json").read_text(encoding="utf-8"))
    for item in band4["words"]:
        if item.get("e") and item.get("ez"):
            pairs.append((item["e"], item["ez"]))
    return pairs


def main() -> None:
    source = json.loads(SOURCE.read_text(encoding="utf-8"))
    new_ids = {d["id"] for d in DECKS}
    existing = set()
    for d in source["decks"]:
        if d["id"] in new_ids:
            continue
        for item in d["sentences"]:
            existing.add(A.word_key(item.split("|")[0]))

    pools = collections.defaultdict(list)
    skipped = collections.Counter()
    seen = set(existing)
    for raw_e, raw_c in load_pairs():
        e = A.clean_english(raw_e)
        c = A.clean_chinese(raw_c)
        if not A.quality(e, c):
            skipped["quality"] += 1
            continue
        key = A.word_key(e)
        if key in seen:
            skipped["dup"] += 1
            continue
        wc = len(e.split())
        seen.add(key)
        tokens = e.split()
        proper = sum(1 for t in tokens[1:] if t[0].isupper() and t != "I")
        verbs = sum(1 for t in tokens if "动词" in (A.G.lookup(t)[1] or ""))
        rank_avg = sum(A.RANK.get(t.strip(".,!?;:\"'").lower(), 5000) for t in tokens) / wc
        ratio_err = abs(len(c) / wc - 1.8)
        pools[wc].append(dict(e=e, c=c, key=key, wc=wc, proper=proper, verbs=verbs,
                              rank_avg=rank_avg, ratio_err=ratio_err))

    print("候选池：", {k: len(v) for k, v in sorted(pools.items())})
    print("跳过：", dict(skipped))

    used = set()
    new_decks = []
    for spec in DECKS:
        pool = [r for n in range(spec["lo"], spec["hi"] + 1) for r in pools[n]]
        pool.sort(key=lambda r: (r["proper"], r["rank_avg"], -r["verbs"], r["ratio_err"], r["e"].lower()))
        chosen = []
        first_count = collections.Counter()
        for r in pool:
            if len(chosen) >= spec["n"]:
                break
            if r["key"] in used:
                continue
            first = r["e"].split()[0].lower()
            if first_count[first] >= 40:
                continue
            chosen.append(r)
            used.add(r["key"])
            first_count[first] += 1
        if len(chosen) < spec["n"]:
            for r in pool:
                if len(chosen) >= spec["n"]:
                    break
                if r["key"] not in used:
                    chosen.append(r)
                    used.add(r["key"])
        if len(chosen) < spec["n"]:
            raise SystemExit(f"{spec['id']} 只凑到 {len(chosen)} 句")
        chosen.sort(key=lambda r: (r["wc"], r["rank_avg"], r["e"].lower()))
        sentences = [f"{r['e']}|{r['c']}|{A.hint(r['e'])}" for r in chosen]
        new_decks.append({
            "id": spec["id"],
            "title": spec["title"],
            "subtitle": spec["subtitle"],
            "level": spec["level"],
            "accent": spec["accent"],
            "sentences": sentences,
        })
        print(f"{spec['id']}: {len(chosen)} 句，{spec['title']}")

    backup_dir = ROOT / "data" / "backups"
    backup_dir.mkdir(exist_ok=True)
    stamp = datetime.now().strftime("%Y%m%d-%H%M%S")
    shutil.copy2(SOURCE, backup_dir / f"decks_source-wordbook-{stamp}.json")

    new_ids = {d["id"] for d in new_decks}
    kept = [d for d in source["decks"] if d["id"] not in new_ids]
    source["decks"] = kept + new_decks
    SOURCE.write_text(json.dumps(source, ensure_ascii=False, indent=2), encoding="utf-8")

    total = sum(len(d["sentences"]) for d in source["decks"])
    print(f"完成：{len(source['decks'])} 课 / {total} 句")
    print(f"新增：{len(new_decks)} 课 / {sum(len(d['sentences']) for d in new_decks)} 句")


if __name__ == "__main__":
    main()
