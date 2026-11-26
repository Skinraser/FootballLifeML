import json,sqlite3,os,datetime
T=json.load(open('targets5.json'))
KEEP={'Al-Hilal Omdurman','Stade Malien de Bamako','Djoliba Athlétic Club',"AS Otôho d'Oyo",'FC Nouadhibou'}
A=["offensive_awareness","ball_control","dribbling","tight_possession","low_pass","lofted_pass","finishing","heading","place_kicking","curl","speed","acceleration","kicking_power","jump","physical_contact","balance","stamina","defensive_awareness","ball_winning","aggression","gk_awareness","gk_catching","gk_clearing","gk_reflexes","gk_reach"]
OUT,GK=A[:20],A[20:]
def level(p,pos):
    if pos==0: return max(40,round(sum(p[c] for c in GK)/5)-8)
    return round(sum(sorted((p[c] for c in OUT),reverse=True)[:10])/10)
db=sqlite3.connect(os.path.expanduser('~/Library/Application Support/FL26CareerMode/world.fl26db'))
now=datetime.datetime.now().strftime('%Y-%m-%d %H:%M:%S')
log=[];summary=[]
for c,v in T.items():
    for cid,name,lvl,n,real,s,hist,tgt,shift in v['clubs']:
        d=round(shift)
        if d<0 and name in KEEP: print('kept',name,lvl); continue
        if d==0: continue
        for row in db.execute(f"select id,registered_position,level,{','.join(A)} from player where club_id=?",(cid,)).fetchall():
            pid,pos,old=row[:3]; p=dict(zip(A,row[3:])); q={k:min(99,max(40,x+d)) for k,x in p.items()}
            nl=level(q,pos)
            db.execute(f"update player set {','.join(k+'=?' for k in A)}, level=? where id=?",[q[k] for k in A]+[nl,pid])
            for k in A:
                if q[k]!=p[k]: log.append((now,'club strength','player',pid,k,str(p[k]),str(q[k]),0))
            if nl!=old: log.append((now,'club strength','player',pid,'level',str(old),str(nl),0))
        nm=db.execute("select avg(level) from player where club_id=?",(cid,)).fetchone()[0]
        summary.append(f"{c:12} {name:28} {lvl:5} -> {nm:5.1f} (target {tgt})")
db.executemany("insert into edit_log (at,origin,entity,entity_id,field,old_value,new_value,undone) values (?,?,?,?,?,?,?,?)",log)
db.commit(); print(len(log),'edits'); print('\n'.join(summary))
