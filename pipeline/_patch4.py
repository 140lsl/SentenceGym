p = 'pipeline/chunk_all.py'
s = open(p, encoding='utf-8').read()

# 句首时间短语：This morning / Last night / Every day → 单独成块
s = s.replace("""    vs = None
    for i, t in enumerate(toks):""",
"""    lead_time = None
    if len(toks) >= 3 and w(toks[0]) in ('this','last','next','every','that') and w(toks[1]) in TIME_NOUNS:
        lead_time = toks[0] + ' ' + toks[1]
        toks = toks[2:]
    vs = None
    for i, t in enumerate(toks):""")

s = s.replace("""    chunks = [(strip_end(' '.join(subj)), 'who'), (strip_end(' '.join(toks[vs:ve+1])), 'verb')]
    if adv:""",
"""    chunks = []
    if lead_time:
        chunks.append((strip_end(lead_time), 'time'))
    chunks += [(strip_end(' '.join(subj)), 'who'), (strip_end(' '.join(toks[vs:ve+1])), 'verb')]
    if adv:""")

# 主语里的 also / just / still 也当副词
s = s.replace("""ADV_FREQ = {'usually','often','always','sometimes','never','seldom','rarely','normally'}""",
"""ADV_FREQ = {'usually','often','always','sometimes','never','seldom','rarely','normally','also','just','still'}""")
open(p, 'w', encoding='utf-8').write(s)
print('patched v4')
