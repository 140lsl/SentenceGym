import json, os, glob

ROOT = r'E:\tool\SentenceGym'
chunks = json.load(open(os.path.join(ROOT, 'pipeline/data/chunks.json'), encoding='utf-8'))

# 课程标题与句数
decks = []
titles = {}
for f in sorted(glob.glob(os.path.join(ROOT, 'Resources/decks/*.json'))):
    d = json.load(open(f, encoding='utf-8'))
    did = d.get('Id')
    titles[did] = d.get('Title', did)
    decks.append({'id': did, 'title': d.get('Title', did), 'n': len(d['Sentences'])})

for s in chunks['sentences']:
    s['deckTitle'] = titles.get(s['deck'], s['deck'])

data = {'stats': chunks['stats'], 'skeletons': chunks['skeletons'],
        'blocks': chunks['blocks'], 'sentences': chunks['sentences'], 'decks': decks}

tpl = open(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'template.html'), encoding='utf-8').read()
payload = json.dumps(data, ensure_ascii=False, separators=(',', ':'))
html = tpl.replace('__DATA__', payload)
out = r'E:\tool\拆句工作台.html'
open(out, 'w', encoding='utf-8').write(html)
print('written', out, os.path.getsize(out), 'bytes')
print('structured', chunks['stats']['structured'], 'complex', chunks['stats']['complex'])
