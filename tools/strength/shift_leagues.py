import json,sqlite3,os,glob,csv,math,datetime,sys
D=os.path.dirname(os.path.abspath(__file__))
A=["offensive_awareness","ball_control","dribbling","tight_possession","low_pass","lofted_pass","finishing","heading","place_kicking","curl","speed","acceleration","kicking_power","jump","physical_contact","balance","stamina","defensive_awareness","ball_winning","aggression","gk_awareness","gk_catching","gk_clearing","gk_reflexes","gk_reach"]
OUT,GK=A[:20],A[20:]
def level(p,pos): return max(40,round(sum(p[c] for c in GK)/5)-8) if pos==0 else round(sum(sorted((p[c] for c in OUT),reverse=True)[:10])/10)
T={r['code']:r for r in json.load(open(D+'/league-targets.json'))}
nat={r['code']:int(r['fl26_id']) for r in csv.DictReader(open('data/nations.csv'))}
srcs={}
for f in glob.glob('data/structures/*.json'):
    d=json.load(open(f))
    for l in d.get('leagues',[]): srcs.setdefault(d['country'],set()).update(l.get('source',[]))
db=sqlite3.connect(os.path.expanduser('~/Library/Application Support/FL26CareerMode/world.fl26db'))
now=datetime.datetime.now().strftime('%Y-%m-%d %H:%M:%S')
total=0
for code,r in T.items():
    d=math.floor(r['t1']-r['m']+0.5)
    if d==0: print(f"{code} 0"); continue
    s=sorted(srcs[nat[code]])
    clubs=[x[0] for x in db.execute(f"select cl.id from club cl join competition c on c.id=cl.competition_id where c.name in ({','.join('?'*len(s))})",s)]
    log=[];n=0
    for row in db.execute(f"select id,registered_position,level,{','.join(A)} from player where club_id in ({','.join(map(str,clubs))})").fetchall():
        pid,pos,old=row[:3]; p=dict(zip(A,row[3:])); q={k:min(99,max(40,x+d)) for k,x in p.items()}; nl=level(q,pos)
        db.execute(f"update player set {','.join(k+'=?' for k in A)}, level=? where id=?",[q[k] for k in A]+[nl,pid]); n+=1
        log+=[(now,'league strength','player',pid,k,str(p[k]),str(q[k]),0) for k in A if q[k]!=p[k]]
        if nl!=old: log.append((now,'league strength','player',pid,'level',str(old),str(nl),0))
    db.executemany("insert into edit_log (at,origin,entity,entity_id,field,old_value,new_value,undone) values (?,?,?,?,?,?,?,?)",log)
    total+=len(log); print(f"{code} {d:+d}: {len(clubs)} clubs, {n} players ({', '.join(s)[:80]})")
db.commit(); print('edits',total)
