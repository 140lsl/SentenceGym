# -*- coding: utf-8 -*-
r"""评测：同一批句子分别跑「裸模型」和「模型 + 规则后处理」，对比关键现象通过率。

用法：.venv\Scripts\python.exe -X utf8 eval\eval_parser.py
"""
import sys
from pathlib import Path

import spacy

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from parser_service import parse  # noqa: E402

CASES = []


def add(text, role=None, clause=None, note=None, structure=None):
    CASES.append({"text": text, "role": role, "clause": clause, "note": note, "structure": structure})


# ---- 短语动词 / 多词介词（30）----
add("I look forward to hearing from you.", role=("forward", "短语动词"))
add("She looks after her sister.", role=("after", "短语动词"))
add("We are looking for a new house.", role=("for", "短语动词"))
add("The police looked into the case.", role=("into", "短语动词"))
add("Please turn off the light.", role=("off", "短语动词"))
add("He gave up smoking.", role=("up", "短语动词"))
add("They put off the meeting.", role=("off", "短语动词"))
add("She picked up the book.", role=("up", "短语动词"))
add("I found out the truth.", role=("out", "短语动词"))
add("We carry out the plan.", role=("out", "短语动词"))
add("She came up with a good idea.", role=("with", "短语动词"))
add("We deal with the problem.", role=("with", "短语动词"))
add("It depends on the weather.", role=("on", "短语动词"))
add("We focus on grammar.", role=("on", "短语动词"))
add("The road leads to the station.", role=("to", "短语动词"))
add("The accident resulted in delays.", role=("in", "短语动词"))
add("This book belongs to me.", role=("to", "短语动词"))
add("The team consists of five people.", role=("of", "短语动词"))
add("Pay attention to the details.", role=("attention", "短语动词"))
add("Make sure the door is locked.", role=("sure", "短语动词"))
add("She is able to swim.", role=("able", "短语动词"))
add("I used to live here.", role=("to", "短语动词"))
add("I would like to go.", role=("like", "短语动词"))
add("You have to finish it.", role=("to", "短语动词"))
add("We stayed home because of the rain.", role=("of", "介词（组合）"))
add("He sat in front of me.", role=("front", "介词（组合）"))
add("She drank tea instead of coffee.", role=("of", "介词（组合）"))
add("According to the map, it is far.", role=("to", "介词（组合）"))
add("As far as I know, he is right.", role=("far", "连词（组合）"))
add("Due to the storm, we stayed in.", role=("to", "介词（组合）"))

# ---- 关系从句（20）----
add("The book that you lent me is good.", role=("that", "宾语"), clause=("定语从句", "lent"))
add("The man who called you is my brother.", role=("who", "主语"), clause=("定语从句", "called"))
add("The girl whom I met is a doctor.", role=("whom", "宾语"), clause=("定语从句", "met"))
add("The house which we bought is old.", role=("which", "宾语"), clause=("定语从句", "bought"))
add("The reason why he left is unknown.", role=("why", "状语"), clause=("定语从句", "left"))
add("The place where we met is gone.", role=("where", "状语"), clause=("定语从句", "met"))
add("The day when we met was rainy.", role=("when", "状语"), clause=("定语从句", "met"))
add("The boy whose father is a teacher is here.", role=("whose", "定语（所属）"), clause=("定语从句", "teacher"))
add("I know the man who lives next door.", role=("who", "主语"), clause=("定语从句", "lives"))
add("The film that we watched was boring.", role=("that", "宾语"), clause=("定语从句", "watched"))
add("This is the pen that I lost.", role=("that", "宾语"), clause=("定语从句", "lost"))
add("The woman who wrote the book is famous.", role=("who", "主语"), clause=("定语从句", "wrote"))
add("The city which I visited is beautiful.", role=("which", "宾语"), clause=("定语从句", "visited"))
add("The students who passed the exam are happy.", role=("who", "主语"), clause=("定语从句", "passed"))
add("The letter that he sent arrived.", role=("that", "宾语"), clause=("定语从句", "sent"))
add("The teacher whom we respect retired.", role=("whom", "宾语"), clause=("定语从句", "respect"))
add("The tree which stands there is old.", role=("which", "主语"), clause=("定语从句", "stands"))
add("The reason that he gave was weak.", role=("that", "宾语"), clause=("定语从句", "gave"))
add("The house whose roof is red is mine.", role=("whose", "定语（所属）"), clause=("定语从句", "red"))
add("The time when we arrived was late.", role=("when", "状语"), clause=("定语从句", "arrived"))

# ---- 并列（15）----
add("She likes apples, bananas and oranges.", role=("oranges", "宾语"))
add("He sings and dances.", role=("dances", "谓语"))
add("The teacher and the students are here.", role=("students", "主语"))
add("I bought a book and a pen.", role=("pen", "宾语"))
add("We can stay or leave.", role=("leave", "谓语"))
add("She is smart and kind.", role=("kind", "表语"))
add("He ran fast but missed the bus.", role=("missed", "谓语"))
add("The room is small but clean.", role=("clean", "表语"))
add("Tom, Jack and I went out.", role=("Jack", "主语"))
add("She writes songs and sings them.", role=("sings", "谓语"))
add("The cat and the dog are friends.", role=("dog", "主语"))
add("I saw him and her.", role=("her", "宾语"))
add("We ate rice and fish.", role=("fish", "宾语"))
add("He opened the door and turned on the light.", role=("turned", "谓语"))
add("The plan is simple and effective.", role=("effective", "表语"))

# ---- 特殊句型（15）----
add("Open the window.", note="祈使句")
add("Please sit down.", note="祈使句")
add("Where is the station?", note="疑问句")
add("Are you ready?", note="疑问句")
add("There is a book on the table.", note="there be")
add("There are many reasons for this.", note="there be")
add("It was Tom that broke the window.", note="强调句")
add("It is important that we practice.", note="形式主语")
add("The window was broken by Tom.", note="被动语态")
add("The report was published last week.", note="被动语态")
add("Do not open the door.", note="祈使句")
add("How old are you?", note="疑问句")
add("What time does the train leave?", note="疑问句")
add("Please close the door.", note="祈使句")
add("There was a meeting yesterday.", note="there be")

# ---- 从句类型（10）----
add("I stayed at home because it was raining.", clause=("状语从句", "because"))
add("I think that he is right.", clause=("宾语从句", "that"))
add("The man who called you is my brother.", clause=("定语从句", "who"))
add("What he said is true.", clause=("主语从句", "What"))
add("I know when he will come.", clause=("宾语从句", "when"))
add("She left before the meeting ended.", clause=("状语从句", "before"))
add("He asked whether we were ready.", clause=("宾语从句", "whether"))
add("Although it rained, we went out.", clause=("状语从句", "Although"))
add("If you work hard, you will succeed.", clause=("状语从句", "If"))
add("The man whom you met is my uncle.", clause=("定语从句", "whom"))

# ---- 结构与综合（10）----
add("She gave me a beautiful gift yesterday.", structure="主谓双宾")
add("The old man was very tired after the long trip.", structure="主系表")
add("He made the room clean.", structure="主谓宾补")
add("The book that you lent me last week is interesting.", clause=("定语从句", "that"))
add("I am looking forward to the holiday.", role=("forward", "短语动词"))
add("In spite of the rain, we went out.", role=("spite", "介词（组合）"))
add("He is used to getting up early.", role=("to", "短语动词"))
add("This is the house where I was born.", role=("where", "状语"))
add("It was Mary that called you.", structure="强调句")
add("The teacher and the students are here.", role=("students", "主语"))


def find_token(tokens, word):
    for t in tokens:
        if t["text"].lower() == word.lower() or t["lemma"].lower() == word.lower():
            return t
    return None


def check(result, case):
    failures = []
    if case["role"]:
        word, expected = case["role"]
        token = find_token(result["tokens"], word)
        if token is None:
            failures.append(f"找不到词 {word}")
        elif token["role"] != expected:
            failures.append(f"{word}={token['role']}，期望 {expected}")
    if case["clause"]:
        kind, part = case["clause"]
        if not any(c["kind"] == kind and part.lower() in c["span"].lower() for c in result["clauses"]):
            failures.append(f"没有 {kind}「{part}」")
    if case["note"]:
        if not any(case["note"] in n for n in result["notes"]):
            failures.append(f"没有提示「{case['note']}」")
    if case["structure"]:
        if case["structure"] not in result["structure"]:
            failures.append(f"结构={result['structure']}，期望含 {case['structure']}")
    return failures


def main():
    nlp = spacy.load("en_core_web_sm")
    nlp("warm up.")

    baseline_pass = rules_pass = total = 0
    rule_failures = []

    for case in CASES:
        total += 1
        raw = parse(nlp, case["text"], apply_rules=False)
        ruled = parse(nlp, case["text"], apply_rules=True)
        if not check(raw, case):
            baseline_pass += 1
        fails = check(ruled, case)
        if not fails:
            rules_pass += 1
        else:
            rule_failures.append((case["text"], fails))

    print(f"用例：{total} 句")
    print(f"裸模型通过：{baseline_pass}/{total} = {baseline_pass / total:.1%}")
    print(f"加规则通过：{rules_pass}/{total} = {rules_pass / total:.1%}")
    print(f"提升：{rules_pass - baseline_pass} 句\n")

    if rule_failures:
        print("仍未通过：")
        for text, fails in rule_failures:
            print(f"- {text}\n    {'；'.join(fails)}")


if __name__ == "__main__":
    main()
