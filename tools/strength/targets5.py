import json,sqlite3,os,re
R='/Users/pavelsinaev/RiderProjects/FootballLifeModing/data/structures/'
H={}
for f in ['history-sudan-mali.json','history-congo-mtn-gambia.json']: H.update(json.load(open(f)))
conf={'Sudan':('sudan',686,['2024/25','2023/24','2022/23']),'Mali':('mali',690,['2024/25','2023/24','2022/23']),
 'Congo':('congo',697,['2024/25','2023/24','2022/23']),'Mauritania':('mauritania',718,['2024/25','2023/24','2022/23']),'Gambia':('gambia',684,['2024/25','2023/24','2022/23'])}
db=sqlite3.connect(os.path.expanduser('~/Library/Application Support/FL26CareerMode/world.fl26db'))
norm=lambda s: re.sub(r'\s*\(.*?\)','',s).strip().lower()
out={}
for c,(fn,comp,past) in conf.items():
    tw=[(json.load(open(R+fn+'.json'))['before']['tables'][0]['clubs'],4)]+[(H[c][s]['table'],w) for s,w in zip(past,[3,2,1]) if s in H[c] and len(H[c][s].get('table',[]))>=8]
    tables=[t for t,w in tw]; weights=[w for t,w in tw]
    clubs=db.execute("select cl.id,cl.name,avg(p.level),count(p.id),sum(p.generated=0) from club cl left join player p on p.club_id=cl.id where cl.competition_id=? group by cl.id",(comp,)).fetchall()
    M=sum(r[2] for r in clubs)/len(clubs)
    rows=[]
    for cid,name,lvl,n,real in clubs:
        num=den=0; hist=[]
        for t,w in zip(tables,weights):
            tn=[norm(x) for x in t]
            if norm(name) in tn: p=(tn.index(norm(name)))/(max(len(t),12)-1); hist.append(tn.index(norm(name))+1)
            else: p=1.0; hist.append('-')
            num+=w*p; den+=w
        s=num/den
        rows.append([cid,name,round(lvl,1),n,real,round(s,2),hist])
    # rank-based spread: rank by s
    rows.sort(key=lambda r:r[5])
    k=len(rows)
    for i,r in enumerate(rows):
        tgt=M+2.5-5*(r[5]) # absolute score
        r.append(round(tgt,1)); r.append(round(tgt-r[2],1))
    out[c]={'mean':round(M,1),'clubs':rows}
    print(f'== {c} league mean {M:.1f}')
    for r in rows: print(f'  {r[1]:28} now {r[2]:5} ({r[4]} real/{r[3]})  hist {r[6]}  score {r[5]}  target {r[7]}  shift {r[8]:+}')
json.dump(out,open('targets5.json','w'),ensure_ascii=False,indent=1)
