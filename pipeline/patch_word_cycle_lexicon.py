# -*- coding: utf-8 -*-
"""补齐词汇循环例句里剩余的支持词，写进 lexicon_manual.json 后重建 expand 词典。"""
import json
import shutil
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
DATA = ROOT / "pipeline" / "data"
MANUAL = DATA / "lexicon_manual.json"

NEW_PHONETIC = {
    "smoking": "/ˈsmoʊkɪŋ/",
    "sugar": "/ˈsʊɡər/",
    "app": "/æp/",
    "blew": "/bluː/",
    "yuan": "/juˈɑːn/",
    "children": "/ˈtʃɪldrən/",
    "chinese": "/ˈtʃaɪˈniːz/",
    "stopped": "/ˈstɑːpt/",
    "fully": "/ˈfʊli/",
    "thirty": "/ˈθɜːrti/",
    "smile": "/smaɪl/",
    "sold": "/soʊld/",
    "sunday": "/ˈsʌndeɪ/",
    "sundays": "/ˈsʌndeɪz/",
    "swung": "/swʌŋ/",
    "trapped": "/ˈtræpt/",
    "tuesday": "/ˈtuːzdeɪ/",
    "warmly": "/ˈwɔːrmli/",
    "wet": "/wet/",
    "wifi": "/ˈwaɪfaɪ/",
    "windy": "/ˈwɪndi/",
    "second": "/ˈsekənd/",
    "politely": "/pəˈlaɪtli/",
    "cartoons": "/kɑːrˈtuːnz/",
    "click": "/klɪk/",
    "conversation": "/ˌkɑːnvərˈseɪʃən/",
    "dragged": "/dræɡd/",
    "dug": "/dʌɡ/",
    "earlier": "/ˈɜːrliər/",
    "fluently": "/ˈfluːəntli/",
    "fragile": "/frəˈdʒaɪl/",
    "he'll": "/hiːl/",
    "honestly": "/ˈɑːnɪstli/",
    "hopped": "/ˈhɑːpt/",
    "hugged": "/hʌɡd/",
    "kilos": "/ˈkɪloʊz/",
    "knew": "/nuː/",
    "nodded": "/ˈnɑːdɪd/",
    "panic": "/ˈpænɪk/",
    "paperwork": "/ˈpeɪpərwɜːrk/",
    "person's": "/ˈpɜːrsənz/",
    "retake": "/ˌriːˈteɪk/",
    "zero": "/ˈzɪroʊ/",
    "rang": "/ræŋ/",
    "sofa": "/ˈsoʊfə/",
    "seven": "/ˈsevn/",
    "bedroom": "/ˈbedruːm/",
    "bedrooms": "/ˈbedruːmz/",
    "white": "/waɪt/",
    "trash": "/træʃ/",
    "tv": "/ˌtiː ˈviː/",
    "noodles": "/ˈnuːdlz/",
    "sweet": "/swiːt/",
    "ten-minute": "/ˌten ˈmɪnɪt/",
    "teeth": "/tiːθ/",
    "anna": "/ˈænə/",
    "whose": "/huːz/",
}

NEW_DETAILS = {
    "smoking": ["名词", "吸烟"],
    "sugar": ["名词", "糖"],
    "app": ["名词", "应用程序"],
    "blew": ["动词", "吹（blow 的过去式）"],
    "yuan": ["名词", "元（人民币）"],
    "children": ["名词", "孩子们"],
    "chinese": ["形容词", "中国的；中国人"],
    "stopped": ["动词", "停止（stop 的过去式）"],
    "fully": ["副词", "完全地"],
    "thirty": ["数词", "三十"],
    "smile": ["名词/动词", "微笑"],
    "sold": ["动词", "卖（sell 的过去式）"],
    "sunday": ["名词", "星期日"],
    "sundays": ["名词", "星期日（复数）"],
    "swung": ["动词", "摆动（swing 的过去式）"],
    "trapped": ["动词", "被困（trap 的过去式/过去分词）"],
    "tuesday": ["名词", "星期二"],
    "warmly": ["副词", "温暖地"],
    "wet": ["形容词", "湿的"],
    "wifi": ["名词", "无线网络"],
    "windy": ["形容词", "有风的"],
    "second": ["数词", "第二"],
    "politely": ["副词", "礼貌地"],
    "cartoons": ["名词", "动画片（复数）"],
    "click": ["动词/名词", "点击"],
    "conversation": ["名词", "会话；交谈"],
    "dragged": ["动词", "拖（drag 的过去式）"],
    "dug": ["动词", "挖（dig 的过去式）"],
    "earlier": ["副词", "更早地"],
    "fluently": ["副词", "流利地"],
    "fragile": ["形容词", "易碎的"],
    "he'll": ["代词+情态动词", "他将"],
    "honestly": ["副词", "诚实地；说实话"],
    "hopped": ["动词", "跳（hop 的过去式）"],
    "hugged": ["动词", "拥抱（hug 的过去式）"],
    "kilos": ["名词", "公斤（复数）"],
    "knew": ["动词", "知道（know 的过去式）"],
    "nodded": ["动词", "点头（nod 的过去式）"],
    "panic": ["名词/动词", "恐慌"],
    "paperwork": ["名词", "文书工作"],
    "person's": ["名词", "人的（所有格）"],
    "retake": ["动词/名词", "重拍；重修"],
    "zero": ["数词", "零"],
    "rang": ["动词", "响（ring 的过去式）"],
    "sofa": ["名词", "沙发"],
    "seven": ["数词", "七"],
    "bedroom": ["名词", "卧室"],
    "bedrooms": ["名词", "卧室（复数）"],
    "white": ["形容词", "白色的"],
    "trash": ["名词", "垃圾"],
    "tv": ["名词", "电视"],
    "noodles": ["名词", "面条（复数）"],
    "sweet": ["形容词", "甜的"],
    "ten-minute": ["形容词", "十分钟的"],
    "teeth": ["名词", "牙齿（复数）"],
    "anna": ["名词", "安娜（人名）"],
    "whose": ["代词", "谁的"],
}


def main():
    manual = json.loads(MANUAL.read_text(encoding="utf-8"))
    backup = MANUAL.with_suffix(MANUAL.suffix + ".before_word_cycle.bak")
    if not backup.exists():
        shutil.copy2(MANUAL, backup)

    for key, value in NEW_PHONETIC.items():
        manual.setdefault("phonetic", {}).setdefault(key, value)
    for key, value in NEW_DETAILS.items():
        manual.setdefault("details", {}).setdefault(key, value)
    MANUAL.write_text(json.dumps(manual, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")

    print(f"已写入 {len(NEW_PHONETIC)} 个音标、{len(NEW_DETAILS)} 条释义到 lexicon_manual.json")


if __name__ == "__main__":
    main()
