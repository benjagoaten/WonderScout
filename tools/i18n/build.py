import json, sys, os, re
d = sys.argv[1]; out = sys.argv[2]
keys = json.load(open(os.path.join(d,'keys.json'), encoding='utf-8'))
ph = re.compile(r'\{(\d+)(?::[^}]*)?\}')
ok = True
for f in sorted(os.listdir(d)):
    if not f.endswith('.txt') or f == 'keys_list.txt': continue
    code = f[:-4]; m = {}
    for ln, line in enumerate(open(os.path.join(d,f), encoding='utf-8').read().split('\n')):
        if not line.strip(): continue
        n, _, t = line.partition('|')
        i = int(n); k = keys[i]
        lead = k[:len(k)-len(k.lstrip())]
        if lead and not t.startswith(' '): t = lead + t
        # placeholders must match
        if sorted(set(x for x in ph.findall(k))) != sorted(set(x for x in ph.findall(t))):
            print(f'{code} #{i}: placeholders differ: {k!r} -> {t!r}'); ok = False
        if t.count('{') != t.count('}'): print(f'{code} #{i}: braces'); ok = False
        if k in m: print(f'{code} #{i}: duplicate')
        m[k] = t
    os.makedirs(out, exist_ok=True)
    json.dump(m, open(os.path.join(out, code + '.json'), 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
    print(code, len(m))
print('OK' if ok else 'PROBLEMS')
