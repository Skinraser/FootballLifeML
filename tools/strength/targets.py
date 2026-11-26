import json,sqlite3,os,re
R='/Users/pavelsinaev/RiderProjects/FootballLifeModing/data/structures/'
H={}
for f in ['history-benin-gabon.json','history-ssd-namibia.json','history-malawi-sle.json']: H.update(json.load(open(f)))
conf={'Benin':('benin',701,['2024/25','2023/24','2022/23']),'Gabon':('gabon',688,['2024/25','2022/23','2022']),
 'South Sudan':('south-sudan',759,['2024/25','2023/24','2022/23']),'Namibia':('namibia',709,['2024/25','2023/24','2022/23']),
 'Malawi':('malawi',743,['2024','2023','2022']),'Sierra Leone':('sierra-leone',748,['2024/25','2023/24','2022/23'])}
db=sqlite3.connect(os.path.expanduser('~/Library/Application Support/FL26CareerMode/world.fl26db'))
norm=lambda s: re.sub(r'\s*\(.*?\)','',s).strip().lower()
out={}
for c,(fn,comp,past) in conf.items():
    tables=([H[c]['2025']['table']] if c=='Malawi' else [json.load(open(R+fn+'.json'))['before']['tables'][0]['clubs']])+[H[c][s]['table'] for s in past]
    weights=[4,3,2,1]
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
json.dump(out,open('targets.json','w'),ensure_ascii=False,indent=1)
