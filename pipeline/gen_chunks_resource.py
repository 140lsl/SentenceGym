"""把 pipeline/data/chunks.json 转成应用可直读的 Resources/chunks.json（PascalCase，与 Deck 序列化风格一致）。"""
import json, glob, os

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
src = json.load(open(os.path.join(ROOT, 'pipeline/data/chunks.json'), encoding='utf-8'))

titles = {}
for f in sorted(glob.glob(os.path.join(ROOT, 'Resources/decks/*.json'))):
    d = json.load(open(f, encoding='utf-8'))
    titles[d.get('Id')] = d.get('Title', d.get('Id'))

sentences = []
for s in src['sentences']:
    sentences.append({
        'En': s['en'], 'Zh': s['zh'], 'Deck': s['deck'],
        'DeckTitle': titles.get(s['deck'], s['deck']),
        'Sk': s['sk'],
        'Chunks': [{'Text': c[0], 'Role': c[1]} for c in s['chunks']],
    })

blocks = [{'En': b['en'], 'Role': b['role'], 'N': b['n'], 'Decks': b['decks']} for b in src['blocks']]
skeletons = [{'Sk': k['sk'], 'Name': k['name'], 'Count': k['count']} for k in src['skeletons']]

out = {'Sentences': sentences, 'Blocks': blocks, 'Skeletons': skeletons, 'Stats': src['stats']}
path = os.path.join(ROOT, 'Resources/chunks.json')
json.dump(out, open(path, 'w', encoding='utf-8'), ensure_ascii=False)
print('written', path, os.path.getsize(path), 'bytes')
print(out['Stats'])
