#!/usr/bin/env python3
"""
用开源语料（Tatoeba，CC-BY 2.0 FR）给场景课匹配句子。

- 中文关键词定主题，英文关键词加权，每课挑 20 句替换原有的手写补充句
- 质量门槛：长度、词表覆盖率（无生词）、人名/敏感内容过滤、中英双重去重
- 考试课不参与匹配：Tatoeba 是日常口语语料，句法训练句在开源库里几乎没有，
  硬匹配会把 "while 回家路上" 当成对比从句，反而误导

用法：
    python pipeline/match_tatoeba.py            # 生成选句
    python pipeline/match_tatoeba.py --report    # 只看各课可选句量
"""
import argparse
import json
import re
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).parent))
import gen_decks as G  # noqa: E402
import zhconv  # noqa: E402

DATA = Path(__file__).parent / "data"
PAIRS = DATA / "tatoeba_eng_cmn.jsonl"
OUT = DATA / "oss_expansions"
ORIGIN = DATA / "decks_source.bak.json"

# ---------------- 场景主题词 ----------------

DECK_KW = {
    "scene-greeting": (
        ["你好", "您好", "认识", "再见", "谢谢", "欢迎", "好久不见", "最近", "介绍", "早上好", "晚安", "保重"],
        ["hello", "hi", "nice to meet", "how are you", "goodbye", "see you", "thank", "welcome", "long time no see", "how have you been", "good morning", "good night", "take care"],
    ),
    "scene-shopping": (
        ["买", "价格", "多少钱", "贵", "便宜", "商店", "超市", "尺码", "衣服", "衬衫", "裤子", "鞋", "付", "打折", "退货", "颜色", "试穿", "购物"],
        ["buy", "price", "cost", "expensive", "cheap", "store", "shop", "size", "shirt", "shoes", "pay", "discount", "return", "color", "try on", "how much"],
    ),
    "scene-food": (
        ["吃", "餐厅", "菜单", "点菜", "咖啡", "茶", "晚饭", "午饭", "早饭", "饿", "好吃", "饮料", "服务员", "做饭", "味道", "辣", "菜"],
        ["eat", "restaurant", "menu", "order", "coffee", "tea", "dinner", "lunch", "breakfast", "hungry", "delicious", "drink", "cook", "taste", "spicy", "meal"],
    ),
    "scene-transport": (
        ["公交车", "火车", "车站", "机票", "飞机", "出租车", "打车", "地图", "路", "开车", "走路", "地铁", "到站", "航班", "座位"],
        ["bus", "train", "station", "ticket", "airport", "flight", "taxi", "map", "road", "drive", "walk", "subway", "get off", "plane", "seat"],
    ),
    "scene-hotel": (
        ["酒店", "宾馆", "房间", "预订", "入住", "退房", "行李", "钥匙", "空调", "热水", "前台", "住宿"],
        ["hotel", "room", "book", "reservation", "check in", "check out", "luggage", "key", "air conditioner", "hot water", "front desk"],
    ),
    "scene-health": (
        ["医生", "医院", "药", "生病", "感冒", "头疼", "发烧", "疼", "咳嗽", "护士", "看病", "体温", "过敏", "病人"],
        ["doctor", "hospital", "medicine", "sick", "ill", "cold", "headache", "fever", "pain", "cough", "nurse", "see a doctor", "temperature", "allergic", "patient"],
    ),
    "scene-bank": (
        ["银行", "钱", "账户", "取款", "存款", "现金", "信用卡", "汇率", "转账", "余额", "利息", "贷款"],
        ["bank", "money", "account", "withdraw", "deposit", "cash", "credit card", "exchange rate", "transfer", "balance", "interest", "loan"],
    ),
    "scene-work": (
        ["工作", "上班", "公司", "会议", "老板", "同事", "面试", "工资", "加班", "简历", "项目", "客户", "办公室", "辞职"],
        ["work", "job", "office", "meeting", "boss", "colleague", "interview", "salary", "overtime", "resume", "project", "client", "deadline"],
    ),
    "scene-weather": (
        ["天气", "下雨", "下雪", "热", "冷", "晴", "风", "温度", "伞", "云", "季节"],
        ["weather", "rain", "snow", "hot", "cold", "sunny", "wind", "temperature", "umbrella", "cloud", "season"],
    ),
    "scene-phones": (
        ["电话", "手机", "号码", "短信", "留言", "打给", "接电话", "信号", "充电", "回电话"],
        ["phone", "call", "number", "message", "voicemail", "text", "signal", "charge", "ring"],
    ),
}

# ---------------- 考试句型 ----------------

EXAM_PAT = {
    "exam-upgrade": [
        (r"there (is|are)", "there be 句型表示“有、存在”。"),
        (r"be going to", "be going to 表计划或预测。"),
        (r"will ", "will + 动词原形表将来。"),
        (r"(have|has) (.+ed|been)", "现在完成时 have/has + 过去分词，强调已完成。"),
        (r"if ", "if 引导条件状语从句，主句常用将来时。"),
        (r"when ", "when 引导时间状语从句。"),
        (r"because", "because 引导原因状语从句。"),
        (r"(can|could|should|must) ", "情态动词 + 动词原形，表能力、建议或义务。"),
        (r"(more|less) .+ than", "比较级 + than 表示两者比较。"),
        (r"(the most|the best|the worst)", "最高级表示三者以上的比较。"),
        (r"as .+ as", "as + 形容词/副词 + as 表示同级比较。"),
        (r"it takes", "It takes sb. + 时间 + to do 做某事花费多久。"),
        (r"let's|let us", "Let's + 动词原形，提出建议。"),
        (r"like (to|.+ing)", "like 后接不定式或动名词，表示爱好。"),
    ],
    "exam-cet": [
        (r"not only", "not only...but also 不仅……而且……，置句首时前句倒装。"),
        (r"the (more|less|better|easier|harder)", "the + 比较级，the + 比较级，表示越……越……。"),
        (r"only (by|when|after|then|in this way)", "only + 状语置句首，主句部分倒装。"),
        (r"it (is|was) .{0,40}that", "It is/was...that 强调句型，强调中间成分。"),
        (r"there is (no doubt|little)", "There is no doubt that 毫无疑问；There is little 几乎没有。"),
        (r"so .{0,30}that", "so + 形容词/副词 + that 引导结果状语从句。"),
        (r"such .{0,30}that", "such + 名词短语 + that 引导结果状语从句。"),
        (r"(should|must|can) be .{0,18}ed", "情态动词 + be + 过去分词构成被动语态。"),
        (r"it is (necessary|important|essential)", "It is + 形容词 + that 从句，从句常用虚拟语气 (should) do。"),
        (r"look forward to", "look forward to 中 to 是介词，后接名词或动名词。"),
        (r"would rather", "would rather A than B 宁愿A也不愿B。"),
        (r"not until", "not until 直到……才；置句首时主句倒装。"),
        (r"no matter", "no matter what/how 引导让步状语从句。"),
        (r"with the (development|rapid)", "with 复合结构作状语，表示“随着……”。"),
    ],
    "exam-kaoyan": [
        (r"(had i|were i|should you|had it not)", "省略 if 的虚拟条件句，把 had/were/should 提前构成倒装。"),
        (r"(hardly|scarcely|no sooner)", "hardly/scarcely...when、no sooner...than 一……就……，主句倒装。"),
        (r"such (is|was|are)", "such 置句首的倒装，强调程度之高。"),
        (r"(little did|rarely|seldom)", "否定副词置句首，主句部分倒装。"),
        (r"given (that|the)", "given 作介词/连词，表示“考虑到、鉴于”。"),
        (r"whereas|while ", "whereas/while 表对比，意为“而、然而”。"),
        (r"(nonetheless|nevertheless|notwithstanding)", "书面转折词，表示“尽管如此”。"),
        (r"(having|faced|compared) ", "分词短语作状语，表示时间、条件或让步。"),
        (r"not only", "not only 置句首时前句倒装，强调递进。"),
        (r"the (more|less|better)", "the + 比较级，the + 比较级，表示越……越……。"),
        (r"only (by|when|after|then|in this way)", "only + 状语置句首，主句部分倒装。"),
        (r"it (is|was) .{0,40}that", "It is/was...that 强调句型。"),
    ],
}

# ---------------- Hint 规则（场景课通用） ----------------

HINT_RULES = [
    (r"\bi'?d like\b|i would like", "I'd like = I would like，礼貌地表达想要。"),
    (r"\bthere (is|are|was|were)\b", "there be 句型表示“有、存在”。"),
    (r"\b(am|is|are|was|were)\s+going to\b", "be going to 表计划或预测，后接动词原形。"),
    (r"\bused to\b", "used to do 表示过去常常（现在不再）。"),
    (r"\blook forward to\b", "look forward to 中 to 是介词，后接名词或动名词。"),
    (r"\bbe good at\b", "be good at 后接名词或动名词，表示擅长。"),
    (r"\bbe interested in\b", "be interested in 对……感兴趣。"),
    (r"\btoo\b.+\bto\b", "too + 形容词 + to do 表示“太……而不能”。"),
    (r"\bso\b.+\bthat\b", "so + 形容词/副词 + that 引导结果状语从句。"),
    (r"\bnot only\b", "not only...but also 不仅……而且……。"),
    (r"\bthe (more|less|better|easier|harder)\b", "the + 比较级，the + 比较级，越……越……。"),
    (r"\b(more|less|fewer)\b.+\bthan\b", "比较级 + than 表示两者比较。"),
    (r"\b(the most|the best|the worst|the cheapest|the coldest)\b", "最高级表示三者以上的比较。"),
    (r"\bas\b.+\bas\b", "as + 形容词/副词 + as 表示同级比较。"),
    (r"\bif\b", "if 引导条件状语从句。"),
    (r"\bbecause\b", "because 引导原因状语从句。"),
    (r"\balthough\b|\bthough\b", "although/though 引导让步状语从句，不与 but 连用。"),
    (r"\bnot until\b", "not until 直到……才。"),
    (r"\beither\b.+\bor\b", "either...or 要么……要么……。"),
    (r"\bneither\b.+\bnor\b", "neither...nor 既不……也不……。"),
    (r"\bit takes\b", "It takes sb. + 时间 + to do 做某事花费多久。"),
    (r"\bmake (me|him|her|us|them|it)\b", "make + 宾语 + 形容词/动词原形，表示“使……”。"),
    (r"\bhelp (me|him|her|us|them)\b", "help sb. (to) do / with sth. 帮助某人做某事。"),
    (r"\bwhat about\b", "What about...? 用于提出建议或询问看法。"),
    (r"\bwhy don't\b|\bwhy not\b", "Why don't we/you...? 用于提出建议。"),
    (r"\bwill\b", "will + 动词原形表将来。"),
]

PP_IRREG = (
    "been|got|lost|done|gone|made|seen|taken|given|written|spoken|bought|brought|"
    "thought|found|told|heard|left|kept|put|sent|paid|come|become|begun|drunk|"
    "eaten|fallen|felt|fought|forgotten|held|hit|hurt|known|laid|led|let|meant|"
    "met|read|said|sat|sold|spent|stood|taught|understood|won|worn|woken|chosen|"
    "driven|ridden|risen|shaken|stolen|sworn|torn|shown|grown|thrown|blown|flown|"
    "drawn|slept|caught|built|dealt|fed|fled|hung|lent|lit|shot|shut|sought|spent|"
    "spread|stuck|stung|struck|swept|wept|wound"
)
PP_NOT_VERB = {"bed", "red", "shed", "seed", "need", "speed", "feed", "weed", "deed", "breed", "indeed"}

CONTRA = {
    "there's": "there is", "it's": "it is", "i'm": "i am", "don't": "do not",
    "doesn't": "does not", "didn't": "did not", "can't": "cannot", "won't": "will not",
    "i'd": "i would", "you'd": "you would", "we'd": "we would",
    "you're": "you are", "we're": "we are", "they're": "they are",
    "he's": "he is", "she's": "she is", "that's": "that is", "let's": "let us",
    "isn't": "is not", "aren't": "are not", "haven't": "have not", "hasn't": "has not",
    "couldn't": "could not", "wouldn't": "would not", "shouldn't": "should not",
    "i'll": "i will", "you'll": "you will", "we'll": "we will", "they'll": "they will",
    "i've": "i have", "you've": "you have", "we've": "we have", "they've": "they have",
}

BAD = re.compile(r"(fuck|shit|bitch|damn|sex|porn|kill|murder|rape|suicide|nigger)", re.I)
NEED_OBJECT = {"drop", "put", "take", "give", "make", "bring", "carry", "keep", "hold",
               "send", "show", "tell", "meet", "find", "get", "need", "want", "like",
               "love", "hate", "eat", "drink", "read", "write", "open", "close", "buy",
               "sell", "pay", "call", "help", "wait", "stay", "leave", "do", "say"}
ODD = re.compile(
    r"(pregnan|insane|stupid|idiot|shut up|pray|sweep|naked|kiss|marry|divorce|"
    r"die\b|dead\b|gun|prison|arrest|police|broke into|steal|stole|rob\b|"
    r"hate|damn|sexy|bedroom|toilet|drunk|smok|gambl|curse|swear|"
    r"ever want to see you again|want you out of|right now i have|"
    r"rejected|drawing a bird|stranger|destroyed by|won't see you again|not see you again|"
    r"no reason to see you|may not receive|senator|parliament|debate|campaign|"
    r"initiative|resolution|delegation|committee|framework|implementation|sustainable|"
    r"human rights|political|economic|feathered|survive with me)", re.I)


def norm_tokens(s: str):
    s = s.lower()
    for k, v in CONTRA.items():
        s = s.replace(k, v)
    return set(re.findall(r"[a-z']+", s))


def known(token):
    c = token.strip(".,?!;:\"'()").lower()
    if not c or c.isdigit():
        return True
    if c in G.DETAILS or c in G.PHONETIC or c in G.SPECIAL:
        return True
    return any(b in G.DETAILS or b in G.PHONETIC or b in G.SPECIAL
               for b in G.lemma_candidates(c))


def quality(e, c, lo=5, hi=14):
    wc = len(e.split())
    if not (lo <= wc <= hi):
        return False
    if not (3 <= len(c) <= 44) or not re.search(r"[\u4e00-\u9fff]", c):
        return False
    if not re.search(r"[.!?]$", e) or BAD.search(e) or re.search(r"(http|@|www\.)", e):
        return False
    if re.search(r"\d", e):
        return False
    # 一句里塞了两句（字幕拼接）
    if re.search(r"[!?]\s+[A-Z]|\.\s+[A-Z]", e):
        return False
    # 结尾挂在及物动词上，说明被截断
    last = re.findall(r"[A-Za-z']+", e)
    if last and last[-1].lower() in NEED_OBJECT:
        return False
    # 粘连词（"ofmother" / "hereto"）一般查不到词典
    if not known_all(e):
        return False
    toks = e.split()
    unknown = [t for t in toks if not t[0].isupper() and not known(t)]
    return len(unknown) <= 1


def cp_hits(e, c, kc, ke):
    low = e.lower()
    hc = sum(1 for k in kc if k in c)
    he = sum(1 for k in ke if re.search(r"(?<![a-z])" + re.escape(k) + r"(?![a-z])", low))
    return hc, he


def known_all(e):
    return all(known(t) for t in e.split() if not t[0].isupper())


PHRASE = {
    "scene-greeting": [r"nice to meet", r"good to see", r"see you", r"thank you for", r"welcome", r"how are you",
                       r"glad to", r"happy to", r"wish you", r"congratulat", r"take care", r"hope you",
                       r"nice talking", r"have a nice", r"long time no see", r"pleased to", r"my name is",
                       r"let me introduce"],
    "scene-shopping": [r"how much", r"i'?d like", r"do you have", r"can i try", r"too expensive", r"in cash", r"by card", r"size"],
    "scene-food": [r"i'?d like", r"could i", r"a table for", r"the menu", r"recommend", r"i'?m allergic", r"anything else"],
    "scene-transport": [r"how do i get", r"how long does", r"the next train", r"one ticket", r"take me to", r"get off", r"miss"],
    "scene-hotel": [r"i'?d like a room", r"reservation", r"check in", r"check out", r"wake-up call", r"room service", r"the key"],
    "scene-health": [r"i have a", r"it hurts", r"i feel", r"appointment", r"how often", r"take this medicine", r"allergic"],
    "scene-bank": [r"open an account", r"withdraw", r"deposit", r"exchange", r"balance", r"credit card", r"interest"],
    "scene-work": [r"i work", r"meeting", r"deadline", r"day off", r"salary", r"apply for", r"boss", r"colleague"],
    "scene-weather": [r"forecast", r"how'?s the weather", r"it'?s", r"rain", r"cold", r"hot"],
    "scene-phones": [r"speak to", r"call back", r"leave a message", r"wrong number", r"hold on", r"the line is busy", r"text me"],
}

# 主题锚点：句子必须命中至少一个，防止“Is the milk cold”混进天气课
ANCHOR = {
    "scene-greeting": [r"meet", r"see you", r"welcome", r"thank", r"goodbye", r"morning", r"evening", r"how are you",
                       r"glad", r"happy", r"\bwish\b", r"\bhope\b", r"congratulat", r"take care", r"regards", r"pleasant",
                       r"pleased", r"honou?r", r"introduce", r"my name", r"greet", r"afternoon", r"long time",
                       r"nice talking", r"have a nice"],
    "scene-shopping": [r"price", r"cost", r"buy", r"shop", r"store", r"size", r"shoe", r"dress", r"discount", r"pay"],
    "scene-food": [r"eat", r"restaurant", r"menu", r"coffee", r"tea", r"lunch", r"dinner", r"breakfast", r"hungry", r"meal"],
    "scene-transport": [r"train\b", r"bus\b", r"station", r"taxi", r"ticket", r"airport", r"flight", r"subway"],
    "scene-hotel": [r"hotel", r"reservation", r"check in", r"check out", r"luggage", r"suite",
                    r"room service", r"front desk", r"single room", r"double room", r"air conditioning",
                    r"book a room", r"reserve a room", r"wake-up call", r"\bstay\b", r"\bguest\b",
                    r"\blobby\b", r"\breception\b", r"\bvacanc(y|ies)\b", r"\bblanket\b", r"\btowel\b",
                    r"\broom\b"],
    "scene-health": [r"doctor", r"medicine", r"patient", r"hospital", r"nurse", r"fever", r"headache", r"pain", r"allergic", r"sick", r"ill\b"],
    "scene-bank": [r"bank\b", r"account", r"loan", r"interest", r"deposit", r"withdraw", r"cash", r"credit card"],
    "scene-work": [r"work", r"office", r"boss", r"meeting", r"company", r"job\b", r"colleague", r"deadline"],
    "scene-weather": [r"weather", r"rain", r"snow", r"forecast", r"temperature", r"season", r"wind", r"sunny", r"cloud", r"humid"],
    "scene-phones": [r"phone", r"call", r"number", r"message", r"signal"],
}


def _expand(e):
    s = e
    for k, v in CONTRA.items():
        s = re.sub(r"\b" + re.escape(k) + r"\b", v, s, flags=re.I)
    return s


def _is_verb(word):
    """词典标成动词、或压根没收录的 -ed 词按过去式处理；标成形容词的（tired）不算。"""
    w = word.strip(".,?!;:").lower()
    for cand in [w] + list(G.lemma_candidates(w)):
        d = G.DETAILS.get(cand)
        if not d:
            continue
        pos = str(d.get("pos", ""))
        if "动词" in pos or pos.lower().startswith("v"):
            return True
        if "形容词" in pos or pos.lower().startswith("adj"):
            return False
    return True


def _is_adj(word):
    w = word.strip(".,?!;:").lower()
    for cand in [w] + list(G.lemma_candidates(w)):
        d = G.DETAILS.get(cand)
        if d:
            pos = str(d.get("pos", ""))
            if "形容词" in pos or pos.lower().startswith("adj"):
                return True
    return False


def _is_pp(word):
    w = word.strip(".,?!;:").lower()
    if w in PP_NOT_VERB:
        return False
    return bool(re.fullmatch(PP_IRREG, w)) or bool(re.fullmatch(r"\w{3,}ed", w))


def hint_for(e, exam_note=None):
    if exam_note:
        return exam_note
    x = _expand(e)
    low = x.lower().strip()

    if low.endswith("?"):
        if re.match(r"(how|what) about\b", low):
            return "How/What about...? 用于提出建议或询问看法。"
        if re.match(r"why don'?t|why not\b", low):
            return "Why don't we/you...? 用于提出建议。"
        if re.match(r"(at what|what|where|when|why|who|whose|which|how)\b", low):
            return "特殊疑问句：疑问词置句首，其余部分用陈述语序。"
        if re.match(r"(do|does|did)\s", low):
            return "一般疑问句：助动词 do/does/did 提到主语前，动词用原形。"
        if re.match(r"(is|are|was|were|am)\s", low):
            return "一般疑问句：be 动词提到句首。"
        if re.match(r"(have|has|had)\s", low):
            return "一般疑问句：have/has 提到主语前，动词用过去分词。"
        if re.match(r"(can|could|would|will|shall|may|might|must|should)\s", low):
            return "一般疑问句：情态动词提到句首，后接动词原形。"
        return "一般疑问句，助动词或 be 动词提到主语前。"

    if re.match(r"(do not|never|please|let us)\b", low):
        return "祈使句：用动词原形开头，表示请求、劝告或禁止。"

    for pat, note in HINT_RULES:
        if re.search(pat, low, re.I):
            return note
    return tense_hint(x)


def tense_hint(e):
    """固定句型之外的兜底：先判时态，再判三单/情态，尽量避免千篇一律。"""
    low = _expand(e).lower()
    words = re.findall(r"[a-z']+", low)

    if re.search(r"\b(have|has)\s+(not\s+)?(\w+)\b", low):
        m = re.search(r"\b(have|has)\s+(not\s+)?(\w+)\b", low)
        if _is_pp(m.group(3)):
            return "现在完成时 have/has + 过去分词，强调已经完成或持续。"
    if re.search(r"\bhad\s+(\w+)\b", low):
        m = re.search(r"\bhad\s+(\w+)\b", low)
        if _is_pp(m.group(1)):
            return "过去完成时 had + 过去分词，表示过去的过去。"
    if re.search(r"\b(have|has|had)\s+to\b", low):
        if re.search(r"\bhad\s+to\b", low):
            return "have to 的过去式 had to，表示过去不得不做。"
        return "have to + 动词原形，表示“不得不”，比 must 更口语。"
    if re.search(r"\b(am|is|are|was|were)\s+going to\b", low):
        return "be going to + 动词原形，表示计划或预测。"
    if re.search(r"\b(am|is|are)\s+\w+ing\b", low):
        return "现在进行时 be + 现在分词，表示此刻正在进行。"
    if re.search(r"\b(was|were)\s+\w+ing\b", low):
        return "过去进行时 was/were + 现在分词，表示过去某时正在进行。"
    m = re.search(r"\b(am|is|are|was|were)\s+(" + PP_IRREG + r"|\w{3,}ed)\b", low)
    if m:
        if _is_adj(m.group(2)):
            return "主系表结构 be + 形容词，描述状态或感受。"
        return "被动语态 be + 过去分词，表示“被……”；也可理解为描述状态。"
    if re.search(r"\bwill\b", low):
        return "一般将来时 will + 动词原形。"
    if re.search(r"\b(was|were)\b", low):
        return "一般过去时，be 动词用 was/were，描述过去的状态。"
    if re.search(r"\b(should|can|could|must|may|might|would)\b", low):
        return "情态动词 + 动词原形，表达能力、建议或推测。"
    past = [w for w in words if w.endswith("ed") and w not in PP_NOT_VERB and len(w) > 3 and _is_verb(w)]
    if past and not re.match(r"(to|do|does|did)\b", low):
        return "一般过去时，描述已经发生的事，注意动词过去式。"
    if re.search(r"\bhad\b", low):
        return "一般过去时，描述已经发生的事，注意动词过去式。"
    if re.search(r"\b(did|went|came|got|made|took|saw|said|told|found|bought|gave|wrote|"
                 r"thought|knew|felt|kept|held|brought|began|ran|sat|stood|spoke|met|sent|"
                 r"built|lost|fell|grew|drew|broke|chose|drove|ate|drank|sang|swam|flew|"
                 r"slept|taught|caught|fought|sold|won|forgot|left|heard|read|spent|paid|"
                 r"became|rang|wore|threw|shook|hid|hung)\b", low):
        return "一般过去时，描述已经发生的事，注意动词过去式。"
    if re.search(r"\b(he|she|it)\s+\w+s\b", low) or re.search(r"\b(the|my|his|her|this|that)\s+\w+\s+\w+s\b", low):
        return "一般现在时，主语是第三人称单数时动词加 -s。"
    return "一般现在时，表示习惯、事实或状态。"


SOURCES = [
    DATA / "tatoeba_eng_cmn.jsonl",
    DATA / "opus100_eng_cmn.jsonl",
]


def load_pairs():
    rows, seen = [], set()
    for path in SOURCES:
        if not path.exists():
            continue
        with open(path, encoding="utf-8") as f:
            for line in f:
                d = json.loads(line)
                e = re.sub(r"\s+", " ", d["e"]).strip()
                c = zhconv.convert(re.sub(r"\s+", " ", d["c"]).strip(), "zh-cn")
                key = e.lower()
                if key in seen:
                    continue
                seen.add(key)
                rows.append({
                    "e": e, "c": c,
                    "src": d.get("src", "tatoeba"),
                    "cmn_id": d.get("cmn_id"), "eng_id": d.get("eng_id"),
                    "rid": d.get("id"),
                })
    return rows


def originals():
    d = json.loads(ORIGIN.read_text(encoding="utf-8"))
    return {x["id"]: x["sentences"] for x in d["decks"]}


def cn_sim(a, b):
    """中文字符二元组相似度，用来拦“同一句的不同译法”。"""
    def bg(s):
        s = re.sub(r"[^\u4e00-\u9fff]", "", s)
        return {s[i:i + 2] for i in range(len(s) - 1)} or {s}
    ba, bb = bg(a), bg(b)
    return len(ba & bb) / max(len(ba | bb), 1)


def names_in(e):
    """句中出现的人名数（含句首人名，排除 I / The 这类正常起句词）。"""
    STARTERS = {
        "i", "the", "this", "that", "these", "those", "my", "we", "you", "he", "she",
        "it", "there", "no", "yes", "excuse", "please", "thank", "thanks", "what",
        "how", "where", "when", "why", "who", "which", "do", "does", "did", "can",
        "could", "would", "will", "shall", "is", "are", "was", "were", "let", "don",
        "never", "sorry", "hello", "hi", "good", "nice", "here", "if", "as", "on",
        "in", "at", "for", "after", "before", "some", "many", "all", "not", "one",
        "two", "be", "have", "has", "today", "tomorrow", "yesterday", "winter",
        "summer", "autumn", "spring", "hot", "cold", "during", "buying", "leaving",
    }
    count = 0
    for i, t in enumerate(e.split()):
        w = t.strip(".,?!;:\"'()")
        if not w[:1].isupper() or w == "I":
            continue
        if i == 0 and w.lower() in STARTERS:
            continue
        count += 1
    return count


def pick(rows, deck, count):
    """挑句：主题打分 + 中英双重去噪。"""
    orig = originals().get(deck, [])
    orig_norm = [norm_tokens(s.split("|")[0]) for s in orig]
    orig_cn = [s.split("|")[1] for s in orig]
    kc, ke = DECK_KW[deck]

    scored = []
    for r in rows:
        lo, hi = (5, 12) if deck == "scene-greeting" else (6, 11)
        if not quality(r["e"], r["c"], lo, hi):
            continue
        if re.search(r"tatoeba", r["e"], re.I):
            continue
        if ODD.search(r["e"]) or r["e"].endswith("!"):
            continue
        if re.search(r"(administer|furthermore|consequently|notwithstanding)", r["e"], re.I):
            continue
        if names_in(r["e"]) >= 1:
            continue
        if r["e"].count(",") > 1:
            continue
        # 生词零容忍；问候课候选少，放宽到 1 个
        if not known_all(r["e"]) and deck != "scene-greeting":
            continue
        hc, he = cp_hits(r["e"], r["c"], kc, ke)
        if hc == 0 or he == 0:
            continue
        if not any(re.search(a, r["e"], re.I) for a in ANCHOR.get(deck, [r"."])):
            continue
        wc = len(r["e"].split())
        bonus = 2 if 6 <= wc <= 10 else 0
        if r["src"] == "tatoeba":
            bonus += 2
        pidx = None
        for i, p in enumerate(PHRASE.get(deck, [])):
            if re.search(p, r["e"], re.I):
                bonus += 4
                pidx = i
                break
        scored.append((hc * 3 + he * 2 + bonus, r, pidx))

    scored.sort(key=lambda x: (-x[0], len(x[1]["e"])))
    orig_e = {o.split("|")[0] for o in orig}
    scored = [(s, r, p) for s, r, p in scored if r["e"] not in orig_e]

    selected, used_sets, used_cn = [], list(orig_norm), list(orig_cn)
    phrase_counts, lead_counts, thank, luggage = {}, {}, 0, 0
    room = 0
    cap = 10 if deck == "scene-greeting" else 5
    for s, r, pidx in scored:
        t = norm_tokens(r["e"])
        if any(len(t & u) / max(len(t | u), 1) > 0.5 for u in used_sets):
            continue
        if any(cn_sim(r["c"], u) > 0.5 for u in used_cn):
            continue
        if pidx is not None and phrase_counts.get(pidx, 0) >= cap:
            continue
        lead = " ".join(r["e"].split()[:2]).lower()
        if lead_counts.get(lead, 0) >= cap:
            continue
        if thank >= (8 if deck == "scene-greeting" else 4) and re.search(r"\bthank", r["e"], re.I):
            continue
        if luggage >= 3 and re.search(r"\bluggage", r["e"], re.I):
            continue
        if room >= 8 and re.search(r"\broom", r["e"], re.I):
            continue
        selected.append({**r, "hint": hint_for(r["e"])})
        used_sets.append(t)
        used_cn.append(r["c"])
        if pidx is not None:
            phrase_counts[pidx] = phrase_counts.get(pidx, 0) + 1
        lead_counts[lead] = lead_counts.get(lead, 0) + 1
        if re.search(r"\bthank", r["e"], re.I):
            thank += 1
        if re.search(r"\bluggage", r["e"], re.I):
            luggage += 1
        if re.search(r"\broom", r["e"], re.I):
            room += 1
        if len(selected) >= count:
            break

    # 候选池偏小的课（问候、住宿）再放宽一次重复上限，避免少量重复拉不满
    if len(selected) < count:
        for s, r, pidx in scored:
            t = norm_tokens(r["e"])
            if r["e"] in {x["e"] for x in selected}:
                continue
            if any(len(t & u) / max(len(t | u), 1) > 0.5 for u in used_sets):
                continue
            if any(cn_sim(r["c"], u) > 0.5 for u in used_cn):
                continue
            if re.search(r"\bthank", r["e"], re.I) and thank >= 8:
                continue
            if room >= 8 and re.search(r"\broom", r["e"], re.I):
                continue
            if pidx is not None and phrase_counts.get(pidx, 0) >= cap + 4:
                continue
            selected.append({**r, "hint": hint_for(r["e"])})
            used_sets.append(t)
            used_cn.append(r["c"])
            if pidx is not None:
                phrase_counts[pidx] = phrase_counts.get(pidx, 0) + 1
            if len(selected) >= count:
                break
    return selected, len(scored)


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--report", action="store_true")
    args = ap.parse_args()

    rows = load_pairs()
    print("语料句对", len(rows))
    OUT.mkdir(parents=True, exist_ok=True)

    decks = sorted(DECK_KW)
    attribution = []
    for deck in decks:
        count = 50
        sel, avail = pick(rows, deck, count)
        print(f"{deck:<16} 可选 {avail:>5}  选中 {len(sel):>2}/{count}")
        if args.report:
            continue
        items = [f'{s["e"]}|{s["c"]}|{s["hint"]}' for s in sel]
        (OUT / f"{deck}.json").write_text(
            json.dumps({deck: items}, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        attribution += [{"deck": deck, "eng": s["e"], "src": s["src"],
                         "cmn_id": s["cmn_id"], "eng_id": s["eng_id"]} for s in sel]

    if not args.report:
        (DATA / "oss_sources.json").write_text(
            json.dumps(attribution, ensure_ascii=False, indent=1), encoding="utf-8")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
