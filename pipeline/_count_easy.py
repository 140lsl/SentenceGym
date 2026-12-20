import json, re, sys, collections
sys.path.insert(0, r'E:\tool\SentenceGym\pipeline')
import add_extra_sentences as A

src = json.load(open('pipeline/data/decks_source.json', encoding='utf-8'))
seen = {A.word_key(s.split('|')[0]) for d in src['decks'] for s in d['sentences']}


def easy_q(e, c, max_avg):
    wc = len(e.split())
    if not 2 <= wc <= 6:
        return False
    if not e.endswith(('.', '!', '?')) or not c:
        return False
    if '...' in e or '..' in e or '|' in e + c:
        return False
    if ';' in e or ':' in e:
        return False
    if re.search(r'[.!?]\s+[A-Z]', e):
        return False
    if re.search(r'[。！？]\s*[\u4e00-\u9fff]', c):
        return False
    if re.search(r'[\[\]{}<>_@#$%^&*+=~`\\/]', e + c):
        return False
    if not A.ALLOWED_EN.fullmatch(e):
        return False
    if re.search(r'\d', e + c) or re.search(r'[A-Za-z]', c):
        return False
    if re.search(r'\b[A-Z]{2,}\b', e):
        return False
    if A.BAD.search(e) or A.ODD.search(e) or A.SENSITIVE.search(e):
        return False
    if not A.question_ok(e):
        return False
    if e.endswith('?') != c.endswith('？'):
        return False
    if bool(A.NEG_EN.search(e)) != bool(A.NEG_ZH.search(c)):
        return False
    if not A.lookup_all_known(e):
        return False
    if not A.has_verb(e):
        return False
    if not 0.5 <= len(c) / wc <= 4.5:
        return False
    tokens = e.split()
    avg = sum(A.RANK.get(t.strip(".,!?;:\"'").lower(), 5000) for t in tokens) / wc
    if avg > max_avg:
        return False
    return True

for limit in (500, 700, 900, 1200):
    bins = collections.Counter()
    seen_now = set(seen)
    for line in open('pipeline/data/tatoeba_eng_cmn.jsonl', encoding='utf-8'):
        r = json.loads(line)
        e = A.clean_english(r.get('e', ''))
        c = A.clean_chinese(r.get('c', ''))
        if not easy_q(e, c, limit):
            continue
        k = A.word_key(e)
        if k in seen_now:
            continue
        seen_now.add(k)
        bins[len(e.split())] += 1
    print(limit, dict(bins), '2-3', bins[2] + bins[3], '4', bins[4], '5-6', bins[5] + bins[6])
