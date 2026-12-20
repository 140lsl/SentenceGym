import json, glob, re, collections, os

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
lex = json.load(open(os.path.join(ROOT, 'pipeline/data/lexicon_expand.json'), encoding='utf-8'))
DETAILS = lex.get('details', lex)

PREPS = {'in','on','at','for','to','from','with','by','about','of','after','before',
         'during','under','near','into','over','around','through','without','like','until','since'}
TIME = {'tonight','tomorrow','today','yesterday','now','soon','later','morning','afternoon',
        'evening','night','week','month','year','monday','tuesday','wednesday','thursday',
        'friday','saturday','sunday','summer','winter','spring','autumn','time','noon','midnight'}
MANNER_PREP = {'by','with','without','like'}
PLACE_PREP = {'in','on','at','under','near','into','over','around','through'}
ADJ_LIKE = {'hot','cold','warm','cool','sunny','cloudy','rainy','windy','late','busy','free',
            'ready','open','closed','full','empty','quiet','noisy','wet','dry','tired','happy'}

def is_verb(w):
    d = DETAILS.get(w.lower())
    if isinstance(d, dict):
        p = d.get('pos', '')
        return p in ('动词', 'v', 'v.', 'vt', 'vi') or '动' in p or p.startswith('v')
    if isinstance(d, list) and d:
        pos = d[0]
        if isinstance(pos, list):
            return any(p in ('v', '动词', 'vt', 'vi') for p in pos)
        if isinstance(pos, str):
            return pos in ('v', '动词', 'vt', 'vi') or 'v.' in pos
    return False

def clean(tok):
    return tok.strip('.,!?;:"“”()').lower()

def tokens(s):
    return [t for t in s.split() if clean(t)]

def role_of_prep(p, follow):
    if p in TIME or any(f in TIME for f in follow[:2]):
        return 'time'
    if p in MANNER_PREP:
        return 'manner'
    if p in PLACE_PREP:
        return 'place'
    if p in ('for', 'of', 'about'):
        return 'obj'
    return 'obj'

def chunk_sentence(s):
    toks = tokens(s)
    if len(toks) < 4:
        return []
    # 找第一个介词作为切点（跳过句首）
    cut = None
    for i, t in enumerate(toks[1:], start=1):
        if clean(t) in PREPS:
            cut = i
            break
    chunks = []
    head = toks[:cut] if cut else toks
    # 头部分：主语 / 谓语 / 宾语
    vi = None
    for i, t in enumerate(head):
        if is_verb(clean(t)):
            vi = i
            break
    if vi is None or vi == 0:
        return []
    subj = head[:vi]
    if len(subj) > 5:
        return []
    chunks.append((' '.join(subj), 'who'))
    # 动词组：助动词 + 主动词
    vj = vi + 1
    AUX = {'is','are','was','were','am','be','has','have','had','do','does','did','will','would',
           'can','could','may','might','must','should','not',"n't",'been','being'}
    while vj < len(head) and (clean(head[vj]) in AUX or clean(head[vj]) == 'not'):
        vj += 1
    if vj == vi + 1 and clean(head[vi]) in AUX and vi + 1 < len(head):
        vj = vi + 2
    chunks.append((' '.join(head[vi:vj]), 'verb'))
    rest = head[vj:]
    if rest:
        role = 'comp' if (len(rest) == 1 and clean(rest[0]) in ADJ_LIKE) else 'obj'
        chunks.append((' '.join(rest), role))
    # 尾部介词短语：按介词再切
    if cut:
        i = cut
        while i < len(toks):
            j = i + 1
            while j < len(toks) and clean(toks[j]) not in PREPS:
                j += 1
            seg = toks[i:j]
            p = clean(seg[0])
            chunks.append((' '.join(seg), role_of_prep(p, [clean(x) for x in seg[1:]])))
            i = j
    return chunks

cnt = collections.defaultdict(lambda: collections.Counter())
examples = {}
for f in glob.glob(os.path.join(ROOT, 'Resources/decks/*.json')):
    d = json.load(open(f, encoding='utf-8'))
    for s in d['Sentences']:
        for en, role in chunk_sentence(s['English']):
            k = en.lower()
            if 2 <= len(k.split()) <= 6:
                cnt[role][k] += 1
                examples.setdefault(k, en)

blocks = []
for role in ['who','verb','obj','comp','manner','place','time']:
    for k, c in cnt[role].most_common(40):
        if c >= 2:
            blocks.append({'en': examples[k], 'role': role, 'count': c})

out = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'blocks_demo.json')
json.dump(blocks, open(out, 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
print('block total', len(blocks))
for r in ['who','verb','obj','comp','manner','place','time']:
    sample = [b['en'] + f"({b['count']})" for b in blocks if b['role'] == r][:12]
    print(r, '|', ' · '.join(sample))
