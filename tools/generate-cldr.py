from pathlib import Path
import json,re,uuid,hashlib
R=Path(__file__).resolve().parents[1]
def write(name,s):
 p=R/name;p.write_bytes(b'\xef\xbb\xbf'+s.rstrip().replace('\n','\r\n').encode())
 if not p.with_suffix('.cs.meta').exists():p.with_suffix('.cs.meta').write_text('fileFormatVersion: 2\nguid: '+uuid.uuid4().hex+'\n',encoding='utf-8')
def atom(s):
 m=re.fullmatch(r'([nivwftec])(?: % (\d+))? (!=|=) ([0-9.,]+)',s);assert m,s
 var,mod,op,vals=m.groups(); terms=[]
 for val in vals.split(','):
  if '..' in val:
   lo,hi=val.split('..'); test=f'({var} >= {lo} && {var} <= {hi})'
  else:test=f'{var} is {val}'
  if mod:test=re.sub(r'\b'+var+r'\b',f'(n % {mod})',test)
  elif var in 'ni':test=re.sub(r'\b'+var+r'\b','n',test)
  else:
   # Count is an integer, with no fractional digits or compact exponent.
   a=0;parts=val.split('..');test='true' if (int(parts[0])<=a<=int(parts[-1])) else 'false'
  terms.append(test)
 expr=' || '.join(terms)
 if op=='!=':expr='!('+expr+')'
 return expr
def simplify(x):
 for _ in range(8):
  x=x.replace('!(true)','false').replace('!(false)','true')
  x=re.sub(r'\(true\)', 'true',x);x=re.sub(r'\(false\)','false',x)
 return x
def expression(s):
 ors=[]
 for branch in s.split(' or '):
  terms=[simplify(atom(a)) for a in branch.split(' and ')]
  if 'false' in terms:continue
  terms=[x for x in terms if x!='true']
  if not terms:return 'true'
  ors.append(' && '.join('('+t+')' for t in dict.fromkeys(terms)))
 return ' || '.join('('+b+')' for b in dict.fromkeys(ors)) or 'false'
data=json.loads((R/'Documentation~/cldr49-cardinals.json').read_bytes())['supplemental']['plurals-type-cardinal'];groups={}
for tag,rows in data.items():
 rules=tuple((k.removeprefix('pluralRule-count-'),expression(v.split('@')[0].strip()) if v.split('@')[0].strip() else 'true') for k,v in rows.items())
 groups.setdefault(rules,[]).append(tag)
# Integer predicates are periodic after the largest direct n/i comparison.
# Cover one complete million-residue period plus the finite prefix. Keep the
# category list in the key: decimal-only categories still define Smart branches.
shared={}
for rules,tags in groups.items():
    compiled=[]
    for category,expr in rules:
        expression_py=expr.replace(' is ', ' == ').replace('&&',' and ').replace('||',' or ')
        expression_py=re.sub(r'!(?!=)', ' not ',expression_py).replace('true','True').replace('false','False')
        compiled.append((category,compile(expression_py.strip(),'<cldr49>','eval')))
    # These are exactly the finite-prefix and periodic operands in CLDR 49.
    period=max([int(m) for _,e in rules for m in re.findall(r'n % (\d+)',e)] or [1])
    prefix=max([int(m) for _,e in rules for m in re.findall(r'(?<![%\w])n (?:is|>=|<=) (\d+)',e)] or [0])+1
    signature=bytearray()
    environment={'__builtins__':{}}
    for n in range(prefix+period):
        for i,(category,code) in enumerate(compiled):
            if eval(code,environment,{'n':n}):signature.append(i);break
    # Compare different periods on a canonical window only for groups with the
    # same category names. The canonical max period is 1,000,000 in CLDR 49.
    canonical=bytearray(signature[:prefix])
    while len(canonical)<1000100:canonical.extend(signature[prefix:prefix+period])
    key=(tuple(k for k,_ in rules),hashlib.sha256(canonical[:1000100]).digest())
    if key in shared:shared[key][1].extend(tags)
    else:shared[key]=[rules,list(tags)]
groups={rules:tags for rules,tags in shared.values()}
lines=['// Generated from CLDR 49 cardinal rules by tools/generate-cldr.py. Do not edit.','using System;','', 'namespace RiseOn.Localization {','    internal static class CldrRules {','        internal static int Rule(string tag) {','            var full = LocalePolicy.Normalize(tag);','            if (full is "pt-PT") return '+str(next(i for i,(rules,tags) in enumerate(groups.items()) if 'pt-PT' in tags))+';','            return full.Split(\'-\')[0] switch {']
for i,(rules,tags) in enumerate(groups.items()):lines.append('                '+' or '.join('"'+x+'"' for x in tags if x!='pt-PT')+' => '+str(i)+',')
lines+=['                _ => throw new NotSupportedException("Unsupported CLDR 49 cardinal rule: " + tag + ". Add its CLDR rule before declaring this language." )','            };','        }','        internal static string[] Categories(int rule) => rule switch {']
for i,(rules,tags) in enumerate(groups.items()):lines.append('            '+str(i)+' => new[] { '+', '.join('"'+k+'"' for k,_ in rules)+' },')
lines+=['            _ => throw new ArgumentOutOfRangeException(nameof(rule))','        };','        internal static string Category(int rule, decimal n) => rule switch {']
for i,(rules,tags) in enumerate(groups.items()):
 expr='"other"'
 for k,e in reversed(rules):
  if k=='other' or e=='false':continue
  expr=e+' ? "'+k+'" : '+expr
 lines.append('            '+str(i)+' => '+expr+',')
lines+=['            _ => throw new ArgumentOutOfRangeException(nameof(rule))','        };','    }','}'];write('Runtime/Formatting/CldrRules.cs','\n'.join(lines))
p=R/'Runtime/Formatting/CldrProvider.cs';s=p.read_text(encoding='utf-8-sig');start=s.index('        internal static string[] Categories(')
s=s[:start]+'''        internal static string[] Categories(string tag) => CldrRules.Categories(CldrRules.Rule(tag));
        internal static string Category(string tag, decimal n) {
            if (n < 0 || n != decimal.Truncate(n)) throw new ArgumentOutOfRangeException(nameof(n));
            return CldrRules.Category(CldrRules.Rule(tag), n);
        }
    }
}''';write('Runtime/Formatting/CldrProvider.cs',s.replace('\r\n','\n'))
print(len(data),'locales',len(groups),'shared integer rules')
