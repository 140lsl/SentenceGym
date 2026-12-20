import json, glob, re, collections, os

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
PREPS = ['in','on','at','for','to','from','with','by','about','after','before','during',
         'under','near','into','over','around','through','without','like','until','since']
TIME = {'tonight','tomorrow','today','yesterday','now','soon','later','morning','afternoon',
        'evening','night','week','month','year','monday','tuesday','wednesday','thursday',
        'friday','saturday','sunday','summer','winter','spring','autumn','noon','midnight'}
MANNER = {'by','with','without','like'}
PLACE = {'in','on','at','under','near','into','over','around','through'}

def role_of(seg):
    p = seg[0]
    rest = [w.strip('.,!?;:"“”()').lower() for w in seg[1:]]
    if p in TIME or any(w in TIME for w in rest[:2]):
        return 'time'
    if p in MANNER:
        return 'manner'
    if p in PLACE:
        return 'place'
    return 'obj'

cnt = collections.defaultdict(collections.Counter)
orig = {}
for f in glob.glob(os.path.join(ROOT, 'Resources/decks/*.json')):
    d = json.load(open(f, encoding='utf-8'))
    for s in d['Sentences']:
        toks = s['English'].split()
        i = 0
        while i < len(toks):
            w = toks[i].strip('.,!?;:"“”()').lower()
            if w in PREPS and i + 1 < len(toks):
                j = i + 1
                while j < len(toks) and toks[j].strip('.,!?;:"“”()').lower() not in PREPS:
                    j += 1
                seg = toks[i:j]
                txt = ' '.join(x.strip('.,!?;:"“”()') for x in seg)
                words = txt.split()
                if 2 <= len(words) <= 5 and "'" not in txt:
                    cnt[role_of([x.lower() for x in seg])][txt.lower()] += 1
                    orig.setdefault(txt.lower(), txt)
                i = j
            else:
                i += 1

out = []
for role in ['manner', 'place', 'time', 'obj']:
    for k, c in cnt[role].most_common(30):
        if c >= 2:
            out.append({'en': orig[k], 'role': role, 'count': c})
json.dump(out, open(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'blocks_pp.json'),
                    'w', encoding='utf-8'), ensure_ascii=False, indent=1)
for role in ['manner', 'place', 'time', 'obj']:
    print(role, '|', ' · '.join(f"{b['en']}({b['count']})" for b in out if b['role'] == role)[:600])
