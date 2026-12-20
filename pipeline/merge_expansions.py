#!/usr/bin/env python3
"""
把 pipeline/data/expansions/*.json 里的补充句子追加进 decks_source.json。

规则：
- 只追加，不改动原有句子的先后顺序（原有句子的 Id 由序号生成，顺序一变进度就错位）
- 按英文原句去重：已存在的句子跳过
- 每条的格式与原有数据一致：英文|中文|Hint
"""
import json
import sys
from pathlib import Path

DATA = Path(__file__).parent / "data"
EXP = DATA / "expansions"
SRC = DATA / "decks_source.json"


def main() -> int:
    src = json.loads(SRC.read_text(encoding="utf-8"))
    extra = {}
    for f in sorted(EXP.glob("*.json")):
        part = json.loads(f.read_text(encoding="utf-8"))
        for deck_id, items in part.items():
            extra.setdefault(deck_id, []).extend(items)

    unknown = set(extra) - {d["id"] for d in src["decks"]}
    if unknown:
        print("卡组 id 不在 decks_source 里:", unknown)
        return 1

    for deck in src["decks"]:
        items = deck["sentences"]
        seen = {s.split("|")[0].strip().lower() for s in items}
        added = 0
        for raw in extra.get(deck["id"], []):
            parts = raw.split("|")
            if len(parts) < 2:
                print(f"格式错误（缺中文）: {raw}")
                return 1
            key = parts[0].strip().lower()
            if key in seen:
                continue
            seen.add(key)
            items.append("|".join(p.strip() for p in parts))
            added += 1
        print(f"{deck['id']:<18} {len(items)-added:>3} → {len(items):>3} (+{added})")

    SRC.write_text(json.dumps(src, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print("总计", sum(len(d["sentences"]) for d in src["decks"]), "句")
    return 0


if __name__ == "__main__":
    sys.exit(main())
