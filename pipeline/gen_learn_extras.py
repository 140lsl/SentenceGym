# -*- coding: utf-8 -*-
"""
从有道 CET4 词书（pipeline/data/_src/cet4.zip）抽取「学习卡辅助信息」，
写成 Resources/words/learn_extras.json。

只抽学习页真正会展示的字段，键名压到最短，避免整份文件膨胀：
  s  例句 [[en, zh], ...]        最多 3 条
  p  短语搭配 [[en, zh], ...]    最多 6 条
  y  同近义词 [[pos, cn, [w...]]] 最多 2 组
  a  反义词 [w, ...]             最多 4 个
  r  同根词 [[pos, [[w, cn], ...]]]
  m  记忆法（词根/联想）          一条字符串
  x  真题句 [来源, 句子]          1 条
  t  全部释义 [[pos, cn], ...]   多义项，学习页展开用

用法：python pipeline/gen_learn_extras.py
"""
import io
import json
import os
import re
import zipfile

BASE = os.path.dirname(os.path.abspath(__file__))
SRC = os.path.join(BASE, "data", "_src", "cet4.zip")
OUT = os.path.join(BASE, "..", "Resources", "words", "learn_extras.json")

CLEAN_SPACE = re.compile(r"\s+")


def clean(text, limit=0):
    if text is None:
        return ""
    s = CLEAN_SPACE.sub(" ", str(text)).strip()
    # 词书里大量全角空格与多余标点
    s = s.replace("\u3000", " ").replace("\xa0", " ")
    s = re.sub(r"\s*([,，;；:：])\s*", r"\1", s)
    # 英文句子里的冒号后面要留一个空格，否则 her:he 会粘成一个词，句读都乱了
    s = re.sub(r":(?=[A-Za-z])", ": ", s)
    if limit and len(s) > limit:
        s = s[: limit - 1].rstrip() + "…"
    return s.strip()


def pick_sentences(node, keep=3):
    out = []
    for item in (node or {}).get("sentences", [])[: keep * 2]:
        en = clean(item.get("sContent"))
        if not en or len(en) < 6 or len(en) > 110:
            continue
        zh = clean(item.get("sCn"), 60)
        out.append([en, zh])
        if len(out) >= keep:
            break
    return out


def pick_phrases(node, keep=6):
    out = []
    for item in (node or {}).get("phrases", []):
        en = clean(item.get("pContent"), 40)
        zh = clean(item.get("pCn"), 24)
        if not en or not zh:
            continue
        if en.lower() == zh.lower():
            continue
        out.append([en, zh])
        if len(out) >= keep:
            break
    return out


def pick_synos(node, keep_groups=2, keep_words=4):
    out = []
    for group in (node or {}).get("synos", [])[:keep_groups]:
        pos = clean(group.get("pos"), 6)
        cn = clean(group.get("tran"), 24)
        words = [clean(w.get("w"), 18) for w in (group.get("hwds") or [])]
        words = [w for w in words if w][:keep_words]
        if not words:
            continue
        out.append([pos, cn, words])
    return out


def pick_antos(node, keep=4):
    words = [clean(a.get("hwd"), 18) for a in (node or {}).get("anto", [])]
    return [w for w in words if w][:keep]


def pick_rels(node, keep_groups=3, keep_words=3):
    out = []
    for group in (node or {}).get("rels", [])[:keep_groups]:
        pos = clean(group.get("pos"), 6)
        words = []
        for w in (group.get("words") or [])[:keep_words]:
            hwd = clean(w.get("hwd"), 18)
            tran = clean(w.get("tran"), 20)
            if hwd:
                words.append([hwd, tran])
        if words:
            out.append([pos, words])
    return out


POS_NOISE = re.compile(r"^[A-Za-z][A-Za-z&./]*[.\s]*")


def strip_pos_noise(cn):
    """词书的 tranCn 常把词性粘在中文前面（「v&vi是，在」「aux 帮助」），清掉它只剩意思。"""
    text = cn
    for _ in range(2):
        m = POS_NOISE.match(text)
        if not m:
            break
        rest = text[m.end():].lstrip()
        if rest and ("一" <= rest[0] <= "鿿"):
            text = rest
        else:
            break
    return text.strip()


def pick_trans(node, keep=4):
    out = []
    for item in (node or []):
        pos = clean(item.get("pos"), 6)
        cn = strip_pos_noise(clean(item.get("tranCn"), 40))
        if cn:
            out.append([pos, cn])
        if len(out) >= keep:
            break
    return out


def pick_exam_sentence(node):
    for item in (node or {}).get("sentences", [])[:6]:
        text = clean(item.get("sContent"), 120)
        if not text or len(text) < 20:
            continue
        info = item.get("sourceInfo") or {}
        year = clean(info.get("year"), 10)
        kind = clean(info.get("type"), 10)
        label = " ".join(x for x in (year, kind) if x) or "四级真题"
        return [label, text]
    return None


def main():
    zf = zipfile.ZipFile(SRC)
    raw = zf.read("CET4_2.json").decode("utf-8")
    lines = [l for l in raw.split("\n") if l.strip()]

    words = {}
    for line in lines:
        try:
            row = json.loads(line)
            content = row["content"]["word"]["content"]
        except Exception:
            continue
        head = clean(row.get("headWord")).lower()
        if not head:
            continue

        entry = {}
        s = pick_sentences(content.get("sentence"))
        if s:
            entry["s"] = s
        p = pick_phrases(content.get("phrase"))
        if p:
            entry["p"] = p
        y = pick_synos(content.get("syno"))
        if y:
            entry["y"] = y
        a = pick_antos(content.get("antos"))
        if a:
            entry["a"] = a
        r = pick_rels(content.get("relWord"))
        if r:
            entry["r"] = r
        m = clean((content.get("remMethod") or {}).get("val"), 80)
        if m:
            entry["m"] = m
        x = pick_exam_sentence(content.get("realExamSentence"))
        if x:
            entry["x"] = x
        t = pick_trans(content.get("trans"))
        if t:
            entry["t"] = t

        if entry:
            words[head] = entry

    payload = {
        "source": "有道 CET4 词书（CET4_2.json）",
        "note": "学习卡辅助信息：例句/短语/同近义/反义/同根/记忆法/真题句/多义项",
        "words": words,
    }
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    with io.open(OUT, "w", encoding="utf-8") as f:
        json.dump(payload, f, ensure_ascii=False, separators=(",", ":"))

    size = os.path.getsize(OUT) / 1024 / 1024
    stat = {k: sum(1 for v in words.values() if k in v) for k in "spyarmxt"}
    print(f"词条 {len(words)}　文件 {size:.2f} MB")
    print("字段覆盖：", stat)


if __name__ == "__main__":
    main()
