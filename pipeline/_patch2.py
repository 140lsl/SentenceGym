p = 'pipeline/chunk_all.py'
s = open(p, encoding='utf-8').read()

s = s.replace("""AUX = {'am','is','are','was','were','be','been','being','do','does','did','have','has','had',
       'will','would','shall','should','can','could','may','might','must'}""",
"""AUX = {'am','is','are','was','were','be','been','being','do','does','did','have','has','had',
       'will','would','shall','should','can','could','may','might','must',
       "don't","doesn't","didn't","isn't","aren't","wasn't","weren't","can't","couldn't",
       "won't","wouldn't","shouldn't","mustn't","haven't","hasn't","hadn't"}""")

s = s.replace("""CLAUSE = {'before','after','when','while','if','because','although','though','since','until','unless','that','who','which'}""",
"""CLAUSE = {'before','after','when','while','if','because','although','though','since','until','unless','that','who','which','where','whose','whom'}""")

# 尾部时间短语 + be 句名词补语
s = s.replace("""def split_tail(rest):
    out = []
    i = 0""",
"""def split_tail(rest, verb_text=''):
    out = []
    # 先摘掉尾部时间短语（last night / this week / every day）
    time_tail = None
    if len(rest) >= 2 and w(rest[-1]) in TIME_NOUNS and w(rest[-2]) in ('last','next','this','every','that','one'):
        time_tail = ' '.join(rest[-2:])
        rest = rest[:-2]
    elif len(rest) >= 1 and w(rest[-1]) in TIME_NOUNS and w(rest[-1]) not in {'day'}:
        time_tail = rest[-1]
        rest = rest[:-1]
    is_be = w(verb_text.split()[0]) in {'am','is','are','was','were','be','been'} if verb_text else False
    i = 0""")

s = s.replace("""    head = rest[i:cut]
    if head:
        if len(head) == 1 and (w(head[0]) in ADJ or verb_pos(w(head[0])))::""",
"""    head = rest[i:cut]
    if head:
        if is_be and len(head) == 1:
            out.append((' '.join(head), 'comp'))
        elif len(head) == 1 and (w(head[0]) in ADJ or verb_pos(w(head[0]))):""")

# 上述替换里多写了一个冒号，做一次兜底修正
s = s.replace("""        if is_be and len(head) == 1:
            out.append((' '.join(head), 'comp'))
        elif len(head) == 1 and (w(head[0]) in ADJ or verb_pos(w(head[0])))::""",
"""        if is_be and len(head) == 1:
            out.append((' '.join(head), 'comp'))
        elif len(head) == 1 and (w(head[0]) in ADJ or verb_pos(w(head[0]))):""")

s = s.replace("""        seg = rest[j:k]
        out.append((' '.join(seg), prep_role(seg)))
        j = k
    return out""",
"""        seg = rest[j:k]
        out.append((' '.join(seg), prep_role(seg)))
        j = k
    if time_tail:
        out.append((time_tail, 'time'))
    return out""")

# 主语末尾的频度/时间副词拆到谓语后
s = s.replace("""    chunks = [(strip_end(' '.join(subj)), 'who'), (strip_end(' '.join(toks[vs:ve+1])), 'verb')]
    chunks += [(strip_end(c), r) for c, r in split_tail(toks[ve+1:])]
    return {'sk': 'todo', 'chunks': chunks}""",
"""    adv = None
    while len(subj) > 1 and w(subj[-1]) in (ADV_FREQ | ADV_TIME):
        adv = subj[-1] if adv is None else subj[-1] + ' ' + adv
        subj = subj[:-1]
    chunks = [(strip_end(' '.join(subj)), 'who'), (strip_end(' '.join(toks[vs:ve+1])), 'verb')]
    if adv:
        role = 'manner' if w(adv.split()[0]) in ADV_FREQ else 'time'
        chunks.append((strip_end(adv), role))
    chunks += [(strip_end(c), r) for c, r in split_tail(toks[ve+1:], ' '.join(toks[vs:ve+1]))]
    return {'sk': 'todo', 'chunks': chunks}""")

# 一句里出现两句 → 复合句
s = s.replace("""    if ',' in raw or ';' in raw or any(f' {c} ' in low for c in ('because','although','though','unless')):""",
"""    if raw.count('. ') >= 1 or raw.count('? ') >= 1 or ',' in raw or ';' in raw or any(f' {c} ' in low for c in ('because','although','though','unless')):""")

open(p, 'w', encoding='utf-8').write(s)
print('patched v2')
