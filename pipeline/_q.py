import json, random
d = json.load(open('pipeline/data/chunks.json', encoding='utf-8'))
m = {s['en']: s for s in d['sentences']}
for k in ["You don't need to call me.", 'Knowledge is power.', 'I usually go to bed at ten.',
          'I finished my homework last night.']:
    s = m.get(k)
    if s:
        print(k, '=>', s['sk'], ' '.join('[%s]%s' % (c[1], c[0]) for c in s['chunks']))
random.seed(11)
ss = [s for s in d['sentences'] if s['sk'] != 'complex']
for s in random.sample(ss, 12):
    print('   ', ' '.join('[%s]%s' % (c[1], c[0]) for c in s['chunks']))
