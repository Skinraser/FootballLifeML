import json,sqlite3,os,glob,csv
D=os.path.dirname(os.path.abspath(__file__))
O=json.load(open(D+'/opta-leagues.json'))
opta={l['country'].lower():l for l in O['leagues']}
nat={int(r['fl26_id']):r for r in csv.DictReader(open('data/nations.csv'))}
alias={"côte d'ivoire":["ivory coast","cote d'ivoire"],"korea republic":["south korea"],"usa":["united states","usa"],"congo":["congo","republic of the congo"],"dr congo":["dr congo","congo dr","democratic republic of the congo"],"türkiye":["turkey"],"turkey":["turkey"],"china pr":["china"],"ir iran":["iran"],"iran":["iran"]}
top={}
for f in glob.glob('data/structures/*.json'):
    d=json.load(open(f))
    for l in d.get('leagues',[]):
        if l.get('level')==1: top.setdefault(d['country'],[]).extend(l.get('source',[]))
db=sqlite3.connect(os.path.expanduser('~/Library/Application Support/FL26CareerMode/world.fl26db'))
rows=[]
for gid,src in top.items():
    n=nat.get(gid); 
    if not n or n['confederation']=='OFC': continue
    nm=n['name'].lower(); o=None
    for k in [nm]+alias.get(nm,[]):
        if k in opta: o=opta[k]; break
    q=f"select (select avg(level) from (select level from player where club_id=cl.id order by level desc limit 16)) from club cl join competition c on c.id=cl.competition_id where c.name in ({','.join('?'*len(src))})"
    v=[r[0] for r in db.execute(q,src).fetchall() if r[0]]
    if len(v)<4: continue
    rows.append(dict(code=n['code'],name=n['name'],conf=n['confederation'],m=sum(v)/len(v),opta=o['rating'] if o else None,clubs=len(v)))
ref=[r for r in rows if r['opta'] and r['conf']!='CAF']
n=len(ref); mx=sum(r['opta'] for r in ref)/n; my=sum(r['m'] for r in ref)/n
b=sum((r['opta']-mx)*(r['m']-my) for r in ref)/sum((r['opta']-mx)**2 for r in ref); a=my-b*mx
res=[r['m']-(a+b*r['opta']) for r in ref]; sd=(sum(x*x for x in res)/n)**.5
print(f"fit on {n} non-CAF leagues: mean16 = {a:.2f} + {b:.3f}*opta, residual sd {sd:.2f}")
for c in ['UEFA','AFC','CONMEBOL','CONCACAF']:
    rr=[r['m']-(a+b*r['opta']) for r in ref if r['conf']==c]; print(f"  {c}: {len(rr)} leagues, mean residual {sum(rr)/len(rr):+.2f}")
print(f"\n{'CAF':22}{'opta':>6}{'now':>7}{'fit':>7}{'diff':>7}")
for r in sorted([r for r in rows if r['conf']=='CAF'],key=lambda r:-(r['opta'] or 0)):
    p=a+b*r['opta'] if r['opta'] else None
    r['fit']=p
    print(f"{r['name'][:21]:22}{(r['opta'] or 0):6.1f}{r['m']:7.1f}{(p or 0):7.1f}{(r['m']-p if p else 0):+7.1f}")
json.dump({'a':a,'b':b,'sd':sd,'rows':rows},open(D+'/fit.json','w'),ensure_ascii=False)
