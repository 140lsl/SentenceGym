p = 'pipeline/chunk_all.py'
s = open(p, encoding='utf-8').read()
s = s.replace("""def is_main_verb(tok):
    x = w(tok)
    if x in AUX:
        return False
    d = LEX.get(x)
    if isinstance(d, dict) and (d.get('pos','') == '动词' or d.get('pos','').startswith('v')):
        return True
    return bool(re.search(r"(ing|ed)$", x) and len(x) > 4)""",
"""def is_main_verb(tok):
    x = w(tok)
    if x in AUX:
        return False
    if verb_pos(x):
        return True
    if x.endswith('s') and len(x) > 3 and verb_pos(x[:-1]):
        return True
    return LEX.get(x) is None and bool(re.search(r"(ing|ed)$", x) and len(x) > 4)""")
s = s.replace("""        if is_verb(t) and i > 0:""",
              """        if is_verb(t, toks[i-1] if i else None) and i > 0:""")
s = s.replace("""            while j < len(toks) and not is_verb(toks[j]):""",
              """            while j < len(toks) and not is_verb(toks[j], toks[j-1] if j else None):""")
s = s.replace("""            if rest and is_verb(rest[0]):""",
              """            if rest and is_main_verb(rest[0]):""")
open(p, 'w', encoding='utf-8').write(s)
print('patched')
