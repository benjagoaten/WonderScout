import re, html, glob, json, sys, os
root = sys.argv[1]
keys = []
def add(k):
    if k and k.strip() and k not in keys and re.search(r'[A-Za-zÆØÅæøå]', k): keys.append(k)

def cs_unescape(s):
    return s.replace('\\"','"').replace('\\n','\n').replace('\\\\','\\')

lit = re.compile(r'(?<![\w$@])"((?:[^"\\]|\\.)*)"')
def region(src, start):
    # from index after '(' to matching ')'
    depth=1; i=start; instr=False
    while i < len(src):
        c=src[i]
        if instr:
            if c=='\\': i+=2; continue
            if c=='"': instr=False
        else:
            if c=='"': instr=True
            elif c=='(': depth+=1
            elif c==')':
                depth-=1
                if depth==0: return src[start:i]
        i+=1
    return src[start:]
def first_arg(r):
    depth=0; instr=False
    for i,c in enumerate(r):
        if instr:
            if c=='\\': continue
            if c=='"' and r[i-1]!='\\': instr=False
        else:
            if c=='"': instr=True
            elif c in '({': depth+=1
            elif c in ')}': depth-=1
            elif c==',' and depth==0: return r[:i]
    return r

files = [f for f in glob.glob(os.path.join(root,'**','*.cs'), recursive=True) if '\\obj\\' not in f and '/obj/' not in f and 'Cli' not in f]
for f in files:
    src = open(f, encoding='utf-8').read()
    for m in re.finditer(r'\bL\.(T|F)\(', src):
        r = region(src, m.end())
        if m.group(1)=='F': r = first_arg(r)
        for s in lit.findall(r): add(cs_unescape(s))

# XAML
for f in glob.glob(os.path.join(root,'FM27YouthRadar.App','*.xaml')):
    src = open(f, encoding='utf-8').read()
    for m in re.finditer(r"\{l:T '((?:[^'\\]|\\.)*)'\}", src):
        k = html.unescape(m.group(1)).replace("\\'", "'").replace('\\\\','\\')
        add(k)

core = os.path.join(root,'FM27YouthRadar.Core')
att = open(os.path.join(core,'Models','Attributes.cs'),encoding='utf-8').read()
for m in re.finditer(r'new\(Attr\.\w+,\s*"([^"]+)"', att): add(m.group(1))
pm = re.search(r'Danish\s*=\s*\{?[^"]*((?:"[^"]*",?\s*)+)', att)
for s in re.findall(r'"([^"]+)"', pm.group(1)): add(s)
dev = open(os.path.join(core,'Analysis','DevelopmentAdvisor.cs'),encoding='utf-8').read()
for m in re.finditer(r'new\("([^"]+)",\s*"[^"]+",\s*(?:Attackers|new\[\])[\s\S]*?,\s*"([^"]+)"\),', dev):
    add(m.group(1)); add(m.group(2))
add("Svageste fod")
for s in ['Venstre fod er kun "{0}"; to gode ben gør ham sværere at læse','Højre fod er kun "{0}"; to gode ben gør ham sværere at læse']: add(s)
app = os.path.join(root,'FM27YouthRadar.App')
tm = open(os.path.join(app,'Services','ThemeManager.cs'),encoding='utf-8').read()
for m in re.finditer(r'new ThemeOption\("\w+",\s*"([^"]+)",\s*"([^"]+)"', tm): add(m.group(1)); add(m.group(2))
add("Min klub"); add("Vælg din klub herunder")
pr = open(os.path.join(app,'ViewModels','MainViewModel.Presets.cs'),encoding='utf-8').read()
for m in re.finditer(r'new\("([^"]+)",\s*\n', pr): add(m.group(1))
mv = open(os.path.join(app,'ViewModels','MainViewModel.cs'),encoding='utf-8').read()
for m in re.finditer(r'G\("([^"]+)", AttrGroup', mv): add(m.group(1))
hr = open(os.path.join(app,'Services','HtmlReport.cs'),encoding='utf-8').read()
for arr in re.findall(r'new\[\] \{([^}]+)\}', hr):
    for s in re.findall(r'"([^"]+)"', arr): add(s)
wc = open(os.path.join(app,'MainWindow.Welcome.cs'),encoding='utf-8').read()
for m in re.finditer(r'new\(\d, \(\) => \w+, "([^"]+)",\s*"([^"]+)"\)', wc): add(m.group(1)); add(m.group(2))
json.dump(keys, open(sys.argv[2],'w',encoding='utf-8'), ensure_ascii=False, indent=0)
print(len(keys))
# tour steps (MainWindow.Welcome.cs)
