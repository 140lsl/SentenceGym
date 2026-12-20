"""统一切块：一条规则跑全部内置句。
输出 pipeline/data/chunks.json：
  sentences[] 每句带 sk（骨架编号）、chunks（块+角色）
  skeletons[] 由数据自动归纳出来的骨架（含例句数）
  blocks[]    由数据自动汇总的积木（按角色、出现次数）
"""
import json, glob, os, re, collections

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
LEX = json.load(open(os.path.join(ROOT, 'pipeline/data/lexicon_expand.json'), encoding='utf-8'))['details']

AUX = {'am','is','are','was','were','be','been','being','do','does','did','have','has','had',
       'will','would','shall','should','can','could','may','might','must',
       "don't","doesn't","didn't","isn't","aren't","wasn't","weren't","can't","couldn't",
       "won't","wouldn't","shouldn't","mustn't","haven't","hasn't","hadn't"}
SUBJ_PRONOUNS = {'i','you','he','she','it','we','they'}
SUBJ_ONLY = {'i','you','he','she','we','they'}
IMP_VERBS = {
    'be','do','take','come','look','go','try','feel','get','keep','wait','stop',
    'open','hold','call','turn','listen','wake','lie','hurry','close','give','make',
    'let','tell','sit','stand','run','walk','put','bring','read','write','eat',
    'drink','sleep','help','show','find','leave','start','use','clean','wash',
    'speak','talk','watch','play','work','study','buy','sell','pay','send','meet',
    'love','like','need','want','have','say','ask','answer','remember','forget',
    'enjoy','finish','begin','learn','see','hear','watch','know','think','move',
    'stay','live','rest','smile','laugh','sing','dance','jump','swim','drive',
    'ride','fly','cook','build','carry','choose','follow','join','share','spend',
    'save','change','check','count','draw','fill','grow','hide','introduce',
    'invite','keep','meet','notice','offer','order','pass','plan','practice',
    'prepare','pull','push','reach','repeat','return','serve','set','shop',
    'shut','sign','sound','spell','stand','stay','step','stick','study','suggest',
    'support','talk','taste','teach','thank','think','throw','touch','travel',
    'treat','trust','turn','understand','visit','vote','wait','walk','want',
    'warn','wash','watch','wear','welcome','wish','wonder','work','worry','write',
}
NEG = {'not','never'}
PREPS = {'in','on','at','for','to','from','with','by','about','after','before','during','under',
         'near','into','over','around','through','without','like','until','since','of','against','between'}
CLAUSE = {'before','after','when','while','if','because','although','though','since','until','unless','that','who','which','where','whose','whom'}
TIME_NOUNS = {'today','tonight','tomorrow','yesterday','morning','afternoon','evening','night',
              'week','month','year','monday','tuesday','wednesday','thursday','friday','saturday',
              'sunday','spring','summer','autumn','fall','winter','noon','midnight'}
ADV_TIME = {'now','soon','later','again','already','still','yet','early','then','today','tonight','tomorrow','yesterday'}
ADV_FREQ = {'usually','often','always','sometimes','never','seldom','rarely','normally','also','just','still'}
ADJ = {'hot','cold','warm','cool','sunny','cloudy','rainy','windy','late','busy','free','ready',
       'open','closed','full','empty','quiet','noisy','wet','dry','tired','happy','sick','hungry',
       'expensive','cheap','good','bad','fine','nice','clean','dirty','safe','easy','hard','difficult',
       'important','possible','different','same','sure','sorry','afraid','right','wrong','long','short',
       'big','small','new','old','young','tall','strong','weak','heavy','light','fast','slow','born',
       'consistent','effective','used','interested','worried','glad','proud','fond','aware'}
DET = {'a','an','the','my','your','his','her','our','their','this','that','these','those','some','any','no','every','each','two','three','one'}

ROLE_ORDER = ['who','verb','obj','comp','manner','place','time']
ROLE_CN = {'who':'主语','verb':'谓语','obj':'宾语','comp':'补语','manner':'方式','place':'地点','time':'时间'}

def w(tok):
    return tok.strip('.,!?;:"“”()').lower()

def strip_end(txt):
    return re.sub(r"[.,!?;:\"“”]+$", "", txt).strip()

def verb_pos(x):
    d = LEX.get(x)
    return isinstance(d, dict) and (d.get('pos', '') == '动词' or d.get('pos', '').startswith('v') or '动' in d.get('pos', ''))

def noun_pos(x):
    d = LEX.get(x)
    return isinstance(d, dict) and ('名' in d.get('pos', '') or d.get('pos', '') in ('n', 'n.'))

def is_verb(tok, prev=None, nxt=None):
    x = w(tok)
    if x in AUX:
        return True
    if prev is not None and (w(prev) in DET or w(prev) in ADJ):
        return False
    if verb_pos(x) or (x.endswith('s') and len(x) > 3 and verb_pos(x[:-1])):
        return True
    if nxt is not None and x.endswith('s') and w(nxt) in PREPS:
        return True
    if LEX.get(x) is None and re.search(r"(ing|ed)$", x) and len(x) > 4:
        return True
    return False

def prep_role(seg):
    p = w(seg[0])
    inner = [w(x) for x in seg[1:]]
    if any(x in TIME_NOUNS for x in inner):
        return 'time'
    if p == 'to' and inner and (verb_pos(inner[0]) or inner[0].endswith('ing')):
        return 'comp'
    if p in ('by', 'with', 'without', 'like'):
        return 'manner'
    if p in ('in','on','at','under','near','into','over','around','through','between','to','from','against'):
        return 'place'
    return 'obj'

def split_tail(rest, verb_text=''):
    out = []
    # 先摘掉尾部时间短语（last night / this week / every day）
    time_tail = None
    if len(rest) >= 2 and w(rest[-1]) in TIME_NOUNS and w(rest[-2]) in ('last','next','this','every','that','one'):
        time_tail = ' '.join(rest[-2:])
        rest = rest[:-2]
    elif len(rest) >= 1 and w(rest[-1]) in TIME_NOUNS and w(rest[-1]) not in {'day'}:
        time_tail = rest[-1]
        rest = rest[:-1]
    is_be = any(w(t) in {'am','is','are','was','were','be','been','being'} for t in verb_text.split()) if verb_text else False
    i = 0
    while i < len(rest) and (w(rest[i]) in ADV_FREQ or w(rest[i]) in ADV_TIME):
        out.append((' '.join(rest[i:i+1]), 'manner' if w(rest[i]) in ADV_FREQ else 'time'))
        i += 1
    cut = len(rest)
    for j in range(i, len(rest)):
        if w(rest[j]) in PREPS:
            cut = j
            break
    head = rest[i:cut]
    if head:
        if is_be and len(head) == 1:
            out.append((' '.join(head), 'comp'))
        elif len(head) == 1 and (w(head[0]) in ADJ or verb_pos(w(head[0]))):
            out.append((' '.join(head), 'comp'))
        elif noun_pos(w(head[-1])) or w(head[-1]) not in LEX:
            out.append((' '.join(head), 'obj'))
        elif w(head[0]) in ADJ:
            out.append((' '.join(head), 'comp'))
        else:
            out.append((' '.join(head), 'obj'))
    j = cut
    while j < len(rest):
        k = j + 1
        while k < len(rest) and w(rest[k]) not in PREPS:
            k += 1
        seg = rest[j:k]
        out.append((' '.join(seg), prep_role(seg)))
        j = k
    if time_tail:
        out.append((time_tail, 'time'))
    return out

def parse(sentence):
    raw = sentence.strip()
    if not raw:
        return None
    low = raw.lower()
    if raw.count('. ') >= 1 or raw.count('? ') >= 1 or ',' in raw or ';' in raw or any(f' {c} ' in low for c in ('because','although','though','unless')):
        return {'sk': 'complex', 'chunks': []}
    toks = raw.split()
    if len(toks) < 3 or len(toks) > 16:
        return {'sk': 'complex', 'chunks': []}
    if any(w(t) in CLAUSE for t in toks[1:]) and len(toks) > 5:
        return {'sk': 'complex', 'chunks': []}

    first = w(toks[0])
    second = w(toks[1]) if len(toks) > 1 else ''
    if (first in IMP_VERBS and second not in AUX
            and not (first in {'do', 'have'} and second in SUBJ_ONLY)
            and not is_verb(toks[1], toks[0], toks[2] if len(toks) > 2 else None)):
        chunks = [(strip_end(toks[0]), 'verb')]
        chunks += [(strip_end(c), r) for c, r in split_tail(toks[1:], toks[0])]
        return {'sk': 'imperative', 'chunks': chunks}

    if first == 'there' and len(toks) > 2 and second in ('is','are','was','were','has','have','will'):
        chunks = [(strip_end(toks[0] + ' ' + toks[1]), 'verb')]
        chunks += [(strip_end(c), r) for c, r in split_tail(toks[2:])]
        return {'sk': 'there', 'chunks': chunks}

    if first in AUX or first in {'what','where','when','who','why','how','which'}:
        i = 0
        lead = None
        if first in {'what','where','when','who','why','how','which'}:
            lead = toks[0]
            i = 1
        if i < len(toks) and w(toks[i]) in AUX:
            aux = toks[i]
            j = i + 1
            while j < len(toks) and not is_verb(toks[j], toks[j-1] if j else None):
                j += 1
            subj = toks[i+1:j]
            if not subj:
                return {'sk': 'complex', 'chunks': []}
            chunks = []
            if lead:
                chunks.append((strip_end(lead), 'comp'))
            chunks.append((strip_end(aux), 'verb'))
            chunks.append((strip_end(' '.join(subj)), 'who'))
            rest = toks[j:]
            if rest and (verb_pos(w(rest[0])) or w(rest[0]) in AUX or is_verb(rest[0])):
                chunks.append((strip_end(rest[0]), 'verb'))
                rest = rest[1:]
            chunks += [(strip_end(c), r) for c, r in split_tail(rest)]
            return {'sk': 'question', 'chunks': chunks}
        return {'sk': 'complex', 'chunks': []}

    lead_time = None
    if len(toks) >= 3 and w(toks[0]) in ('this','last','next','every','that') and w(toks[1]) in TIME_NOUNS:
        lead_time = toks[0] + ' ' + toks[1]
        toks = toks[2:]
    vs = None
    for i, t in enumerate(toks):
        if i == 0:
            continue
        if is_verb(t, toks[i-1], toks[i+1] if i + 1 < len(toks) else None):
            vs = i
            break
    if vs is None:
        return {'sk': 'complex', 'chunks': []}
    subj = toks[:vs]
    if len(subj) > 6:
        return {'sk': 'complex', 'chunks': []}
    ve = vs
    while ve + 1 < len(toks) and (w(toks[ve+1]) in AUX or w(toks[ve+1]) in NEG):
        ve += 1
    if ve + 1 < len(toks) and (verb_pos(w(toks[ve+1])) or w(toks[ve+1]) in AUX or re.search(r"(ing|ed)$", w(toks[ve+1]))):
        ve += 1
    adv = None
    while len(subj) > 1 and w(subj[-1]) in (ADV_FREQ | ADV_TIME):
        adv = subj[-1] if adv is None else subj[-1] + ' ' + adv
        subj = subj[:-1]
    chunks = []
    if lead_time:
        chunks.append((strip_end(lead_time), 'time'))
    chunks += [(strip_end(' '.join(subj)), 'who'), (strip_end(' '.join(toks[vs:ve+1])), 'verb')]
    if adv:
        role = 'manner' if w(adv.split()[0]) in ADV_FREQ else 'time'
        chunks.append((strip_end(adv), role))
    chunks += [(strip_end(c), r) for c, r in split_tail(toks[ve+1:], ' '.join(toks[vs:ve+1]))]
    return {'sk': 'todo', 'chunks': chunks}

def canon(roles):
    seen = []
    for r in roles:
        if r in ROLE_ORDER and r not in seen:
            seen.append(r)
    seen.sort(key=ROLE_ORDER.index)
    return ' · '.join(ROLE_CN[r] for r in seen)

def main():
    sents = []
    for f in sorted(glob.glob(os.path.join(ROOT, 'Resources/decks/*.json'))):
        d = json.load(open(f, encoding='utf-8'))
        deck = d.get('Id') or os.path.basename(f).replace('.json', '')
        for s in d['Sentences']:
            p = parse(s['English'])
            if p is None:
                continue
            ch = p['chunks']
            sk = p['sk']
            if sk != 'complex':
                got = sorted(x for c in ch for x in re.findall(r'[a-z]+', c[0].lower()))
                want = sorted(re.findall(r'[a-z]+', s['English'].lower()))
                if got != want or len(ch) < 2:
                    sk, ch = 'complex', []
                else:
                    roles = [r for _, r in ch]
                    sk = ('q:' if sk == 'question' else '') + canon(roles)
            sents.append({'deck': deck, 'en': s['English'], 'zh': s['Chinese'], 'sk': sk, 'chunks': ch})

    groups = collections.defaultdict(list)
    for s in sents:
        groups[s['sk']].append(s)
    skeletons = [{'sk': k, 'name': ('疑问 · ' + k[2:]) if k.startswith('q:') else ('存在句 · ' + k if k == 'there' else k),
                  'count': len(v)} for k, v in sorted(groups.items(), key=lambda kv: -len(kv[1])) if k != 'complex']

    blocks = collections.defaultdict(collections.Counter)
    origin = {}
    deckuse = collections.defaultdict(set)
    for s in sents:
        if s['sk'] == 'complex':
            continue
        for txt, role in s['chunks']:
            k = txt.lower()
            if 1 <= len(k.split()) <= 6 and len(k) < 45:
                blocks[role][k] += 1
                origin.setdefault(k, txt)
                deckuse[k].add(s['deck'])
    bl = []
    for role in ROLE_ORDER:
        for k, c in blocks[role].most_common(60):
            bl.append({'en': origin[k], 'role': role, 'n': c, 'decks': len(deckuse[k])})

    stats = {'total': len(sents),
             'structured': sum(1 for s in sents if s['sk'] != 'complex'),
             'complex': sum(1 for s in sents if s['sk'] == 'complex'),
             'blocks': len(bl), 'skeletons': len(skeletons)}
    out = {'sentences': sents, 'skeletons': skeletons, 'blocks': bl, 'stats': stats}
    json.dump(out, open(os.path.join(ROOT, 'pipeline/data/chunks.json'), 'w', encoding='utf-8'),
              ensure_ascii=False)
    print(stats)
    for g in skeletons[:10]:
        print(f"  {g['count']:4d}  {g['name'][:44]}")
    for s in sents[:5]:
        print(' ', s['sk'], '|', ' || '.join(f"{c[0]}[{c[1]}]" for c in s['chunks']) or s['en'])

main()
