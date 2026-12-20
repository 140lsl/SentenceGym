p = 'pipeline/chunk_all.py'
s = open(p, encoding='utf-8').read()
s = s.replace("""    is_be = w(verb_text.split()[0]) in {'am','is','are','was','were','be','been'} if verb_text else False""",
"""    is_be = any(w(t) in {'am','is','are','was','were','be','been','being'} for t in verb_text.split()) if verb_text else False""")
s = s.replace("""                joined = re.sub(r'[^a-z]', '', ''.join(c[0] for c in ch).lower())
                target = re.sub(r'[^a-z]', '', s['English'].lower())
                if joined != target or len(ch) < 2:""",
"""                got = sorted(x for c in ch for x in re.findall(r'[a-z]+', c[0].lower()))
                want = sorted(re.findall(r'[a-z]+', s['English'].lower()))
                if got != want or len(ch) < 2:""")
open(p, 'w', encoding='utf-8').write(s)
print('patched v3')
