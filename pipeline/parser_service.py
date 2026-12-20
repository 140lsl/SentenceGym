# -*- coding: utf-8 -*-
"""依存句法解析 sidecar：从 stdin 读一行 JSON，往 stdout 写一行 JSON。

请求：{"text": "The old man was very tired.", "id": 1}
响应：{"id":1, "tokens":[{...}], "clauses":[{...}], "structure":"主系表", "ms": 12}
"""
import json
import sys
import time

import spacy

# 成分名映射（UD 依存标签 -> 中文教学成分）；ROOT / acomp / ccomp 在 role_for 里按词性再细分
DEP_ROLE = {
    "nsubj": "主语",
    "nsubjpass": "主语",
    "csubj": "主语从句",
    "csubjpass": "主语从句",
    "dobj": "宾语",
    "obj": "宾语",
    "iobj": "间接宾语",
    "dative": "间接宾语",
    "attr": "表语",
    "amod": "定语",
    "nummod": "定语（数量）",
    "quantmod": "定语（数量）",
    "poss": "定语（所属）",
    "nmod": "定语",
    "det": "限定词",
    "predet": "限定词",
    "advmod": "状语",
    "npadvmod": "状语",
    "tmod": "状语（时间）",
    "obl": "状语（介词短语）",
    "advcl": "状语从句",
    "acl": "定语从句",
    "relcl": "定语从句",
    "mark": "从句引导词",
    "aux": "助动词",
    "auxpass": "助动词（被动）",
    "cop": "系动词",
    "cc": "并列连词",
    "conj": "并列成分",
    "prep": "介词",
    "case": "介词",
    "pobj": "介词宾语",
    "pcomp": "补语（介词）",
    "expl": "引导词",
    "punct": "标点",
    "compound": "复合词",
    "flat": "专名",
    "fixed": "固定搭配",
    "neg": "否定词",
    "parataxis": "并列句",
    "discourse": "话语标记",
    "oprd": "宾语补足语",
    "xcomp": "补语",
    "dep": "其他",
    "intj": "感叹词",
}

POS_CN = {
    "NOUN": "名词", "PROPN": "专有名词", "VERB": "动词", "AUX": "助动词",
    "ADJ": "形容词", "ADV": "副词", "PRON": "代词", "DET": "限定词",
    "ADP": "介词", "CCONJ": "并列连词", "SCONJ": "从属连词", "PART": "助词",
    "NUM": "数词", "PUNCT": "标点", "INTJ": "感叹词", "SYM": "符号", "X": "其他",
}

CLAUSE_DEP = {
    "advcl": "状语从句",
    "ccomp": "宾语从句",
    "relcl": "定语从句",
    "acl": "定语从句",
    "csubj": "主语从句",
}

# 使役 / 感官动词后的 ccomp、acomp 其实是宾语补足语
CAUSATIVE = {"make", "let", "have", "get", "keep", "find", "see", "hear", "watch", "feel", "help", "leave", "set"}

# 短语动词 / 多词介词 / 组合连词：按词元序列匹配，命中后整段标同一个 phrase
PHRASAL_VERBS = [
    ("look", "forward", "to"), ("look", "after"), ("look", "for"), ("look", "into"), ("look", "up"),
    ("give", "up"), ("give", "in"), ("give", "away"),
    ("take", "care", "of"), ("take", "off"), ("take", "on"), ("take", "up"),
    ("put", "off"), ("put", "on"), ("put", "up", "with"),
    ("turn", "on"), ("turn", "off"), ("turn", "up"),
    ("pick", "up"), ("find", "out"), ("get", "up"), ("wake", "up"), ("carry", "out"),
    ("come", "up", "with"), ("deal", "with"), ("depend", "on"), ("rely", "on"),
    ("focus", "on"), ("lead", "to"), ("result", "in"), ("belong", "to"), ("consist", "of"),
    ("pay", "attention", "to"), ("make", "sure"), ("be", "able", "to"),
    ("be", "supposed", "to"), ("use", "to"), ("would", "like", "to"), ("have", "to"),
    ("had", "better"),
]

MULTIWORD_PREPS = [
    ("because", "of"), ("in", "front", "of"), ("instead", "of"), ("according", "to"),
    ("due", "to"), ("prior", "to"), ("next", "to"),
    ("along", "with"), ("together", "with"), ("in", "spite", "of"),
    ("on", "behalf", "of"), ("in", "terms", "of"),
]

COMBO_CONJ = [
    ("as", "soon", "as"), ("as", "long", "as"), ("as", "far", "as"),
    ("even", "though"), ("so", "that"), ("such", "as"),
]

RELATIVE_WORDS = {"that", "which", "who", "whom", "whose", "where", "when", "why"}


def role_for(tok):
    dep = tok.dep_
    if dep == "ROOT":
        if tok.pos_ in ("VERB", "AUX"):
            return "谓语"
        if tok.pos_ == "ADJ":
            return "表语"
        return "谓语"
    if dep == "aux" and tok.tag_ == "TO":
        return "不定式标记"
    if dep == "acomp":
        if tok.head.lemma_ == "be":
            return "表语"
        if tok.head.lemma_ in CAUSATIVE:
            return "宾语补足语"
        return "补语"
    if dep == "ccomp":
        if tok.head.lemma_ in CAUSATIVE:
            return "宾语补足语"
        return "宾语从句"
    return DEP_ROLE.get(dep, dep)


def fix_causative_objects(tokens):
    """make/let/see 等使役、感官动词后的 nsubj 其实是宾语。"""
    for t in tokens:
        if t["dep"] != "ccomp":
            continue
        head = tokens[t["head"]] if 0 <= t["head"] < len(tokens) else None
        if head is None or head["lemma"] not in CAUSATIVE:
            continue
        for c in tokens:
            if c["head"] == t["i"] and c["dep"] in ("nsubj", "nsubjpass"):
                c["role"] = "宾语"


def _word(t):
    return {t["lemma"].lower(), t["text"].lower()}


PATTERNS = (
    [("verb", p, " ".join(p)) for p in PHRASAL_VERBS]
    + [("prep", p, " ".join(p)) for p in MULTIWORD_PREPS]
    + [("conj", p, " ".join(p)) for p in COMBO_CONJ]
)
PATTERNS.sort(key=lambda item: len(item[1]), reverse=True)


def apply_phrases(tokens):
    """把 look forward to / because of 这类多词单位圈出来，纠正中间词被误标成状语的问题。"""
    used = set()
    for i in range(len(tokens)):
        if i in used:
            continue
        for kind, pattern, canon in PATTERNS:
            if i + len(pattern) > len(tokens):
                continue
            if any(i + k in used for k in range(len(pattern))):
                continue
            if not all(pattern[k] in _word(tokens[i + k]) for k in range(len(pattern))):
                continue

            span = list(range(i, i + len(pattern)))
            for j in span:
                tokens[j]["phrase"] = canon
                used.add(j)

            first = tokens[i]
            if kind == "verb":
                if first["dep"] in ("ROOT", "relcl", "advcl", "ccomp", "conj", "parataxis", "xcomp"):
                    first["role"] = "谓语"
                    first["dep"] = "ROOT" if first["dep"] == "ROOT" else first["dep"]
                for j in span[1:]:
                    tokens[j]["role"] = "短语动词"
                for c in tokens:
                    if c["head"] == span[-1] and c["dep"] == "pcomp":
                        c["role"] = "宾语（动名词）"
            elif kind == "prep":
                first["role"] = "介词"
                for j in span[1:]:
                    tokens[j]["role"] = "介词（组合）"
            else:
                first["role"] = "连词（组合）"
                for j in span[1:]:
                    tokens[j]["role"] = "连词（组合）"
            break


def apply_coordination(tokens):
    """并列成分继承中心词的成分：and/or/but 后面的名词、动词别只剩“并列成分”。"""
    for t in tokens:
        if t["dep"] != "conj":
            continue
        head = tokens[t["head"]] if 0 <= t["head"] < len(tokens) else None
        if head is None:
            continue
        t["role"] = "谓语" if head["role"] == "ROOT" else head["role"]


def apply_relative(tokens):
    """关系从句里关系代词和另一个主语并存时，关系代词多半是宾语，不是第二个主语。"""
    for t in tokens:
        if t["dep"] != "relcl":
            continue
        children = [c for c in tokens if c["head"] == t["i"]]
        subs = [c for c in children if c["dep"] in ("nsubj", "nsubjpass")]
        objs = [c for c in children if c["dep"] in ("dobj", "obj")]
        pronouns = [c for c in subs if c["pos"] in ("PRON", "DET", "ADJ")
                    and c["text"].lower() in RELATIVE_WORDS]
        if pronouns and len(subs) > 1 and not objs:
            p = pronouns[0]
            p["dep"] = "dobj"
            p["role"] = "宾语"
            p["head"] = t["i"]
            p["headText"] = t["text"]
        for c in children:
            if c["text"].lower() == "whose":
                c["role"] = "定语（所属）"


def apply_mark_preps(tokens):
    """until midnight / before lunch 里的 until、before 是介词，不是从句引导词。"""
    for t in tokens:
        if t["dep"] != "mark":
            continue
        if any(c["head"] == t["i"] and c["dep"] == "pobj" for c in tokens):
            t["role"] = "介词"


def apply_special(tokens, text, notes):
    """祈使句、疑问句、there be、强调句、被动语态这些整句特征。"""
    root = next((t for t in tokens if t["dep"] == "ROOT"), None)
    if any(t["dep"] == "nsubjpass" for t in tokens):
        notes.append("被动语态：be + 过去分词")
    if root is not None:
        has_root_subject = any(c["head"] == root["i"] and c["dep"] in ("nsubj", "nsubjpass", "expl")
                               for c in tokens)
        if root["pos"] == "VERB" and not has_root_subject and not text.rstrip().endswith("?"):
            notes.append("祈使句：省略主语 you")
    if text.rstrip().endswith("?"):
        notes.append("疑问句：注意助动词前置 / 倒装")
    if any(t["dep"] == "expl" and t["text"].lower() == "there" for t in tokens):
        notes.append("there be 句型")
    if (tokens and tokens[0]["text"].lower() == "it" and len(tokens) > 2
            and tokens[1]["lemma"] == "be"):
        that = next((t for t in tokens if t["text"].lower() == "that" and t["i"] >= 3
                     and t["dep"] in ("nsubj", "mark", "dobj", "obj")), None)
        if that is not None and tokens[2]["pos"] in ("NOUN", "PROPN", "PRON"):
            notes.append("强调句：It is ... that ...")
        elif that is not None and tokens[2]["pos"] == "ADJ":
            notes.append("形式主语 it：that 从句才是真正的主语")


def mark_uncertain(tokens, notes):
    """同一谓语挂两个主语，基本是模型把宾语/关系代词标错了，先把词标黄。"""
    flagged = False
    for t in tokens:
        if t["dep"] not in ("nsubj", "nsubjpass"):
            continue
        siblings = [c for c in tokens
                    if c["head"] == t["head"] and c["dep"] in ("nsubj", "nsubjpass")]
        if len(siblings) > 1:
            for s in siblings:
                s["uncertain"] = True
            flagged = True
    if flagged:
        notes.append("同一谓语出现多个主语，关系代词可能被误标，标黄的词待确认")


def introducer_for(tokens, verb):
    if verb["dep"] == "relcl":
        for c in tokens:
            if c["head"] == verb["i"] and c["pos"] in ("PRON", "DET", "ADJ", "ADV") \
                    and c["text"].lower() in RELATIVE_WORDS:
                return c["text"]
    for c in tokens:
        if c["head"] == verb["i"] and c["dep"] == "mark":
            return c["text"]
    return "—"


def subtree_indices(tokens, root_i):
    """返回某个词为根的子树（按词序）。"""
    children = {}
    for i, t in enumerate(tokens):
        children.setdefault(t["head"], []).append(i)
    out = []

    def walk(i):
        out.append(i)
        for c in children.get(i, []):
            walk(c)

    walk(root_i)
    return sorted(out)


def structure_of(tokens):
    roles = {t["role"] for t in tokens}
    if "系动词" in roles or "表语" in roles:
        return "主系表"
    if "宾语补足语" in roles:
        return "主谓宾补"
    if "间接宾语" in roles and "宾语" in roles:
        return "主谓双宾"
    if "宾语" in roles:
        if "宾语从句" in roles:
            return "主谓宾（含从句）"
        return "主谓宾"
    if "状语从句" in roles or "定语从句" in roles:
        return "主谓（带从句）"
    if "补语" in roles:
        return "主谓（+补语）"
    if "谓语" in roles:
        return "主谓"
    return "其他"


def parse(nlp, text, apply_rules=True):
    t0 = time.perf_counter()
    doc = nlp(text)
    tokens = []
    for tok in doc:
        tokens.append({
            "i": tok.i,
            "text": tok.text,
            "lemma": tok.lemma_,
            "pos": tok.pos_,
            "posCn": POS_CN.get(tok.pos_, tok.pos_),
            "tag": tok.tag_,
            "dep": tok.dep_,
            "head": tok.head.i,
            "headText": tok.head.text,
            "role": role_for(tok),
            "phrase": "",
            "uncertain": False,
        })

    notes = []
    if apply_rules:
        fix_causative_objects(tokens)
        apply_phrases(tokens)
        apply_coordination(tokens)
        apply_relative(tokens)
        apply_mark_preps(tokens)
        apply_special(tokens, text, notes)
        mark_uncertain(tokens, notes)
    else:
        fix_causative_objects(tokens)

    # 去重并保持顺序
    notes = list(dict.fromkeys(notes))

    clauses = []
    for tok in doc:
        if tok.dep_ in CLAUSE_DEP and not (tok.dep_ == "ccomp" and tok.head.lemma_ in CAUSATIVE):
            span = subtree_indices(tokens, tok.i)
            clauses.append({
                "kind": CLAUSE_DEP.get(tok.dep_, tok.dep_),
                "introducer": introducer_for(tokens, tokens[tok.i]),
                "span": " ".join(tokens[i]["text"] for i in span
                                 if tokens[i]["dep"] != "punct"),
                "start": span[0],
                "end": span[-1],
            })

    structure = structure_of(tokens)
    if "强调句" in " ".join(notes):
        structure = "强调句（It is ... that ...）"
        clauses = []
    elif "形式主语" in " ".join(notes):
        structure = "主系表（含主语从句）"
    elif "there be" in " ".join(notes):
        structure = "there be 句型"
    elif "疑问句" in " ".join(notes):
        structure = "疑问句（倒装）"
    elif "祈使句" in " ".join(notes):
        structure = "祈使句"

    return {
        "tokens": tokens,
        "clauses": clauses,
        "structure": structure,
        "notes": notes,
        "ms": round((time.perf_counter() - t0) * 1000, 1),
        "model": "spacy-en_core_web_sm",
    }


def main():
    nlp = spacy.load("en_core_web_sm")
    nlp("warm up the parser.")
    sys.stdout.write(json.dumps({"ready": True}) + "\n")
    sys.stdout.flush()

    for line in sys.stdin:
        line = line.strip().lstrip("\ufeff")
        if not line:
            continue
        try:
            req = json.loads(line)
            text = (req.get("text") or "").strip()
            if not text:
                resp = {"id": req.get("id"), "ok": False, "error": "empty text"}
            else:
                resp = {"id": req.get("id"), "ok": True}
                resp.update(parse(nlp, text))
        except Exception as exc:  # noqa: BLE001
            resp = {"ok": False, "error": str(exc)}
        sys.stdout.write(json.dumps(resp, ensure_ascii=False) + "\n")
        sys.stdout.flush()


if __name__ == "__main__":
    main()
