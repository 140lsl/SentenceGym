#!/usr/bin/env python3
"""把全部内置句库课程补到至少 300 句。

原则：
- 不新造翻译。优先从已经人工精修过的句库里，按课程难度、长度和主题
  选句，中文和提示直接继承，避免再出现机器补句的错译。
- 每门课原有句子永远排在最前，后来补的句子排在后面。
- 同一句不会在同一门课里出现两次；同一句也不会被重复补进两门课，
  先保证增量部分不互相复制。原课之间本来就有的公共短句不强行删除。
"""
from __future__ import annotations

import json
import math
import re
from pathlib import Path

ROOT = Path(__file__).parent
SOURCE = ROOT / "data" / "decks_source.json"
TARGET = 300

LEVEL_RANK = {"A0": 0, "A1": 1, "A2": 2, "B1": 3, "B2": 4}
LENGTH_TARGET = {"A0": 4.5, "A1": 5.5, "A2": 7.2, "B1": 9.2, "B2": 11.5}


# 课程主题词。只用来排序，不够时仍然允许用同难度的通用句补齐。
TOPICS = {
    "starter-02-daily": "get up morning breakfast lunch dinner work home sleep day evening eat go start finish",
    "starter-03-questions": "what where when who why how which question ask answer do can is are",
    "starter-04-past": "yesterday last was were went did had saw bought ate finished",
    "starter-05-link": "and but because will so then also or if before after",
    "basics-01-things": "this that these those color red blue green on in under table book phone bag",
    "basics-02-home": "family mother father sister brother home house room kitchen bedroom door window clean cook",
    "basics-03-food": "eat drink food breakfast lunch dinner rice noodle water tea coffee hungry order menu",
    "basics-04-out": "go school park station bus train left right near far street map",
    "basics-05-feel": "happy sad tired hungry thirsty angry need help feel okay sick afraid",
    "scene-greeting": "hello hi morning name meet nice goodbye see welcome thank sorry excuse",
    "scene-shopping": "buy price much cheap expensive size color try pay card cash shop store bag",
    "scene-food": "menu order food eat drink restaurant coffee tea bill table soup rice noodle",
    "scene-transport": "bus train taxi station ticket airport flight map left right far go",
    "scene-hotel": "hotel room check key book stay night bag service floor bed",
    "scene-health": "doctor hospital sick pain headache fever medicine pharmacy hurt feel cold",
    "scene-bank": "bank account money card cash change pay withdraw deposit dollar exchange",
    "scene-work": "work job office meeting boss colleague interview project email busy start",
    "scene-weather": "weather rain snow hot cold warm sunny wind cloud umbrella today",
    "scene-phones": "phone call message text number speak leave ring voicemail",
    "exam-upgrade": "study exam test question answer learn practice grammar writing reading",
    "exam-cet": "research society education technology development important increase effect",
    "exam-kaoyan": "analysis theory research significant however therefore whereas concept",
    "basics-words-01": "make take get give find think know come want use work",
    "basics-words-04": "action express explain decide choose change happen improve",
}


def norm(text: str) -> str:
    return re.sub(r"[^a-z0-9 ]", "", text.lower()).strip()


def words(text: str) -> list[str]:
    return [w for w in re.findall(r"[A-Za-z][A-Za-z'-]*", text)]


def parse_line(line: str):
    parts = line.split("|")
    if len(parts) < 2:
        return None
    en = parts[0].strip()
    zh = parts[1].strip()
    hint = parts[2] if len(parts) > 2 else ""
    if not en or not zh:
        return None
    return en, zh, hint


def level_gap(a: str, b: str) -> int:
    return abs(LEVEL_RANK.get(a, 1) - LEVEL_RANK.get(b, 1))


def source_pref(target_id: str, source_id: str) -> int:
    if target_id.startswith("scene-") and source_id == target_id:
        return 6
    if target_id.startswith("scene-") and source_id.startswith("extra-"):
        return 2
    if target_id.startswith("starter-") or target_id.startswith("basics-"):
        if source_id.startswith("easy-"):
            return 7
        if source_id in {"extra-01-five-say", "extra-02-five-ask", "extra-03-six-say"}:
            return 5
        if source_id.startswith("starter-") or source_id.startswith("basics-"):
            return 2
    if target_id.startswith("exam-"):
        if source_id.startswith("extra-1"):
            return 6
        if source_id.startswith("exam-"):
            return 3
    if target_id.startswith("basics-words-"):
        if source_id.startswith("extra-13") or source_id.startswith("extra-14"):
            return 7
        if source_id.startswith("extra-15"):
            return 3
    return 0


def choose(target: dict, pool: list[dict], need: int, used_added: set[str]) -> list[dict]:
    level = target["level"]
    target_keys = {norm(parse_line(s)[0]) for s in target["sentences"] if parse_line(s)}
    topic = TOPICS.get(target["id"], "")
    topic_words = set(topic.split())
    scored = []
    for c in pool:
        if c["key"] in target_keys:
            continue
        if c["source_id"] == target["id"]:
            continue
        if c["words"] < 3 or c["words"] > 18:
            continue
        score = 0.0
        score -= 3.4 * level_gap(level, c["level"])
        score -= 1.9 * abs(c["words"] - LENGTH_TARGET.get(level, 6))
        hit = len(topic_words & set(c["tokens"]))
        score += min(hit, 4) * 8
        score += source_pref(target["id"], c["source_id"])
        # 已补进别的课：先不选，实在不够再放开。
        if c["key"] in used_added:
            score -= 80
        scored.append((score, c))
    scored.sort(key=lambda x: (-x[0], x[1]["words"], x[1]["key"]))
    picked = []
    picked_keys = set()
    for score, c in scored:
        if c["key"] in used_added or c["key"] in picked_keys:
            continue
        picked.append(c)
        picked_keys.add(c["key"])
        if len(picked) >= need:
            break
    if len(picked) < need:
        for _, c in scored:
            if c["key"] in target_keys or c["key"] in picked_keys:
                continue
            picked.append(c)
            picked_keys.add(c["key"])
            if len(picked) >= need:
                break
    if len(picked) < need:
        raise SystemExit(f"{target['id']}: only {len(picked)} candidates, need {need}")
    return picked


def dedupe_decks(decks: list[dict]) -> list[tuple[str, int, int]]:
    """同一门课里同一句英文只保留第一次出现，避免补量后重复。"""
    changed = []
    for d in decks:
        seen = set()
        kept = []
        for s in d["sentences"]:
            parsed = parse_line(s)
            key = norm(parsed[0]) if parsed else ""
            if not key or key in seen:
                continue
            seen.add(key)
            kept.append(s)
        removed = len(d["sentences"]) - len(kept)
        if removed:
            d["sentences"] = kept
            changed.append((d["id"], removed, len(kept)))
    return changed


def main():
    source = json.loads(SOURCE.read_text(encoding="utf-8"))
    decks = source["decks"]
    deduped = dedupe_decks(decks)
    pool = []
    for d in decks:
        for s in d["sentences"]:
            parsed = parse_line(s)
            if not parsed:
                continue
            en, zh, hint = parsed
            toks = {t.lower().strip("'-") for t in words(en)}
            pool.append({
                "en": en,
                "zh": zh,
                "hint": hint,
                "key": norm(en),
                "words": len(words(en)),
                "level": d["level"],
                "source_id": d["id"],
                "tokens": toks,
            })

    used_added: set[str] = set()
    expanded = []
    for d in decks:
        if len(d["sentences"]) >= TARGET:
            continue
        need = TARGET - len(d["sentences"])
        picked = choose(d, pool, need, used_added)
        for c in picked:
            # 补练句只借原句和译文；不再把原课里的通用提示复制 240 遍。
            d["sentences"].append(f"{c['en']}|{c['zh']}|")
            used_added.add(c["key"])
        expanded.append((d["id"], len(d["sentences"]), need))

    SOURCE.write_text(json.dumps(source, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"deduped decks={len(deduped)}, removed={sum(n for _, n, _ in deduped)}")
    print(f"expanded decks={len(expanded)}, added={sum(n for _, _, n in expanded)}")
    for deck_id, total, need in expanded:
        print(f"  {deck_id}: +{need} -> {total}")


if __name__ == "__main__":
    main()
