#!/usr/bin/env python3
"""生成 Resources/words/band4.json —— 四级全量词表。

两个来源互补：
1. pipeline/data/cet4_ecdict.json —— 考纲口径（ECDICT tag=cet4，3805 词），
   提供音标/词性/中文释义/词频，把有道词书漏收的高中基础词补齐。
2. pipeline/data/_src/cet4.zip 内的 CET4_2.json —— 有道四级词书（3739 词），
   提供更口语化的释义和例句，这类数据 ECDICT 没有。

合并规则：词集取两边并集（宁可多不可漏）；音标/释义/例句优先用有道的，
有道没有的再用 ECDICT。排序按当代语料库词频，高频词先学。

用法：python pipeline/gen_cet4.py
"""

import json
import re
import sys
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
SRC_ZIP = ROOT / "pipeline" / "data" / "_src" / "cet4.zip"
ECDICT_FILE = ROOT / "pipeline" / "data" / "cet4_ecdict.json"
OUT_FILE = ROOT / "Resources" / "words" / "band4.json"

BACKSLASH_N = chr(92) + "n"

POS_MAP = {
    "n": "n.", "v": "v.", "vt": "v.", "vi": "v.",
    "adj": "adj.", "adv": "adv.", "prep": "prep.",
    "pron": "pron.", "conj": "conj.", "num": "num.",
    "int": "int.", "aux": "aux.", "art": "art.", "det": "det.",
}

POS_TOKEN = re.compile(
    r"(?<![A-Za-z])(?:vt|vi|adj|adv|prep|pron|conj|num|int|aux|art|det|ad)(?:&[a-z]+)*(?![A-Za-z])"
)


def norm_pos(raw: str) -> str:
    head = (raw or "").split("&")[0].strip().lower()
    return POS_MAP.get(head, "")


def clean_zh(text: str) -> str:
    text = (text or "").replace("\u200b", "").replace(BACKSLASH_N, "\n").strip()
    text = re.sub(r"\s+", " ", text)
    # 1) 整体删「v&vi」这种组合词性
    text = re.sub(r"(?<![A-Za-z])[a-z]{1,3}(?:&[a-z]{1,3})+(?![A-Za-z])", "", text)
    # 2) 删单个词性缩写
    text = POS_TOKEN.sub("", text)
    # 3) 中文后直接粘着的词性：「一般的n将军」「n.；紧张」
    text = re.sub(r"(?<=[\u4e00-\u9fff])(?:vt|vi|adj|adv|ad|n|v|a)\.?(?=[\u4e00-\u9fff（(])", "", text)
    # 4) 开头的词性：「v；做，干」「n. 紧张」「v(can的过去式)」「n自行车」
    text = re.sub(r"^(?:vt|vi|adj|adv|ad|n|v|a)\.?(?=[；;，,\s（(]|[\u4e00-\u9fff])", "", text)
    text = re.sub(r"^[&；，,\s]+", "", text)
    text = re.sub(r"\s{2,}", " ", text)
    return text.strip(" ;；,，")


def is_pos_only(text: str) -> bool:
    """清洗后只剩一个词性缩写（如 `v`、`n.`）的条目要丢掉，否则拼接会出现「v；做」。"""
    t = (text or "").strip().strip(".").lower()
    return t in {"vt", "vi", "adj", "adv", "ad", "n", "v", "a", "aux",
                 "prep", "pron", "conj", "num", "int", "art", "det"}


def clean_en(text: str) -> str:
    text = (text or "").replace("\u200b", "").replace("’", "'").strip()
    return re.sub(r"\s+", " ", text)


def phonetic(raw: str, word: str = "") -> str:
    """音标只留第一个变体：`hæv; (also, as before 'to') hæf` → `/hæv/`。"""
    raw = (raw or "").strip()
    if not raw:
        return ""
    raw = raw.strip("/[]")
    raw = re.sub(r"\([^)]*\)", "", raw)
    raw = re.split(r"[;,]", raw)[0].strip()
    if not raw:
        return ""
    # 源库会把 it 标成 /aɪ ti/（字母拼读），短词遇到空格音标宁可不显示
    if " " in raw:
        if len(word) <= 3:
            return ""
        raw = raw.split(" ")[0]
    return f"/{raw}/"


def pick_sentence(word: str, sentences: list) -> tuple[str, str]:
    """挑一条含该词的例句。优先完整句（大写开头、句末有标点）、6-14 个词。"""
    stem = word.lower().rstrip("e")
    word_l = word.lower()
    pool = []
    for s in sentences or []:
        en = clean_en(s.get("sContent", ""))
        zh = clean_zh(s.get("sCn", ""))
        if not en:
            continue
        tokens = re.findall(r"[A-Za-z']+", en.lower())
        if not (4 <= len(tokens) <= 20):
            continue
        if not any(t == word_l or t.startswith(stem) for t in tokens):
            continue
        complete = en[0].isupper() and en[-1] in ".!?\"'"
        comfortable = 6 <= len(tokens) <= 14
        pool.append((not complete, not comfortable, len(tokens), en, zh))

    if pool:
        pool.sort(key=lambda x: (x[0], x[1], x[2]))
        return pool[0][3], pool[0][4]

    for s in sentences or []:
        en = clean_en(s.get("sContent", ""))
        zh = clean_zh(s.get("sCn", ""))
        if en and 4 <= len(re.findall(r"[A-Za-z']+", en)) <= 20:
            return en, zh
    return "", ""


def load_youdao() -> dict:
    """有道四级词书：返回 {word: {i,p,z,e,ez,rank}}。"""
    if not SRC_ZIP.exists():
        print(f"没有 {SRC_ZIP}，只用 ECDICT 数据（例句会全缺）", file=sys.stderr)
        return {}
    with zipfile.ZipFile(SRC_ZIP) as z:
        name = next(n for n in z.namelist() if n.endswith(".json"))
        lines = [l for l in z.read(name).decode("utf-8").splitlines() if l.strip()]

    result = {}
    for line in lines:
        rec = json.loads(line)
        word = (rec.get("headWord") or "").strip().lower()
        if not word or word in result:
            continue
        content = rec["content"]["word"]["content"]
        trans = content.get("trans") or []

        pos, meaning = "", ""
        if trans:
            pos = norm_pos(trans[0].get("pos", ""))
            parts = []
            for t in trans[:3]:
                piece = clean_zh(t.get("tranCn", ""))
                if piece and not is_pos_only(piece):
                    parts.append(piece)
            meaning = "；".join(parts[:2])

        en, zh = pick_sentence(word, (content.get("sentence") or {}).get("sentences"))
        result[word] = {
            "i": phonetic(content.get("usphone") or content.get("ukphone") or "", word),
            "p": pos, "z": meaning, "e": en, "ez": zh,
            "rank": rec.get("wordRank") or 0,
        }
    return result


def main() -> int:
    ecdict = {}
    freq = {}
    if ECDICT_FILE.exists():
        payload = json.loads(ECDICT_FILE.read_text(encoding="utf-8"))
        ecdict = payload.get("words", {})
        freq = payload.get("freq", {})
    else:
        print(f"缺少 {ECDICT_FILE}，先跑 build_cet4_ecdict.py", file=sys.stderr)

    youdao = load_youdao()
    if not ecdict and not youdao:
        print("两个源都没有，退出", file=sys.stderr)
        return 1

    rows = []
    for word in set(ecdict) | set(youdao):
        if not re.fullmatch(r"[a-z][a-z' -]*", word) or len(word) > 24:
            continue
        e = ecdict.get(word, {})
        y = youdao.get(word, {})

        # 有道的数据更口语、有例句，优先；缺的用 ECDICT 兜底
        item = {
            "w": word,
            "i": y.get("i") or e.get("i", ""),
            "p": y.get("p") or e.get("p", ""),
            "z": y.get("z") or e.get("z", ""),
            "e": y.get("e", ""),
            "ez": y.get("ez", ""),
            "_f": e.get("f") or freq.get(word) or 10 ** 9,
            "_r": y.get("rank") or 10 ** 9,
        }
        if not item["z"]:
            continue
        rows.append(item)

    # 有词频的按词频；没词频的排在后面，按字数、字母序稳定排列
    rows.sort(key=lambda r: (r["_f"], r["_r"], len(r["w"]), r["w"]))

    words = [{
        "w": r["w"], "i": r["i"], "p": r["p"], "z": r["z"],
        "e": r["e"], "ez": r["ez"], "r": idx,
    } for idx, r in enumerate(rows, start=1)]

    payload = {
        "band": 4,
        "label": "四级词汇",
        "note": "四级全量：考纲 3805 词（ECDICT tag=cet4）与有道词书 3739 词的并集，"
                "按当代语料库词频排序。r 为四级序号，课程按它切课。",
        "words": words,
    }
    OUT_FILE.write_text(json.dumps(payload, ensure_ascii=False, indent=1), encoding="utf-8")

    print(f"生成 {OUT_FILE}")
    print(f"  {len(words)} 词 | 有音标 {sum(1 for w in words if w['i'])} "
          f"| 有例句 {sum(1 for w in words if w['e'])} "
          f"| 考纲独有 {sum(1 for r in rows if r['w'] in ecdict and r['w'] not in youdao)}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
