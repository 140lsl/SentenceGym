"""把 Tatoeba 开源选句并入课程源数据。

规则：场景课 = 原始 10 句（decks_source.bak.json）+ 开源补充 20 句；
考试课保持现有 60 句手写句型训练句（开源口语语料不适合）。
只重建 scenes 的补充段，不改原句顺序，保证句子 Id 前 10 条不变。
"""
import json
from pathlib import Path

DATA = Path(__file__).resolve().parent / "data"
REGEN = DATA / "decks_source.json"
BAK = DATA / "decks_source.bak.json"
OSS = DATA / "oss_expansions"


def main() -> int:
    orig = json.loads(BAK.read_text(encoding="utf-8"))
    current = json.loads(REGEN.read_text(encoding="utf-8"))

    oss = {}
    for f in sorted(OSS.glob("*.json")):
        oss.update(json.loads(f.read_text(encoding="utf-8")))

    cur_by_id = {d["id"]: d for d in current["decks"]}
    out = {"decks": []}
    for deck in orig["decks"]:
        d = dict(deck)
        if deck["id"] in oss:
            d["sentences"] = list(deck["sentences"]) + list(oss[deck["id"]])
        else:
            d["sentences"] = list(cur_by_id[deck["id"]]["sentences"])
        out["decks"].append(d)

    backup = DATA / "decks_source_r1.bak.json"
    if not backup.exists():
        backup.write_text(REGEN.read_text(encoding="utf-8"), encoding="utf-8")

    REGEN.write_text(json.dumps(out, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    total = sum(len(x["sentences"]) for x in out["decks"])
    print(f"卡组 {len(out['decks'])}  句子 {total}")
    for x in out["decks"]:
        print(f"  {x['id']:<16} {len(x['sentences'])}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
