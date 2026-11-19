"""Write out, in every country's file, which club takes each continental place it can be given.

What each name means was spread over three layers: the country's own rule, the confederation's
default for the name, and a reading of the name itself in code. This puts the answer in one
place -- the country's file -- for every place every confederation can hand it, keeping the
meaning each place has today. Run from the repo root; it rewrites data/structures/*.json.
"""
import csv, json, glob, os, sys, collections

ROOT = os.path.abspath(sys.argv[1] if len(sys.argv) > 1 else '.')
S = os.path.join(ROOT, 'data', 'structures')

nations = {int(r['fl26_id']): r for r in csv.DictReader(open(os.path.join(ROOT, 'data', 'nations.csv')))}
bodies = {}
for f in glob.glob(os.path.join(S, 'confederations', '*', 'body.json')):
    b = json.load(open(f))
    comps = []
    for cf in sorted(glob.glob(os.path.join(os.path.dirname(f), '*.json'))):
        if os.path.basename(cf) == 'body.json':
            continue
        comps.append(json.load(open(cf)))
    b['_comps'] = comps
    bodies[b['id']] = b

def ranking_of(body, ranking_id, region):
    """The association ranking a row is read against (CareerGame.Coefficients, AssociationRanking)."""
    rs = body.get('rankings', [])
    for pick in (lambda r: r['id'] == ranking_id and (region is None or r.get('region') == region),
                 lambda r: r.get('of') == 'association' and r.get('region') == region,
                 lambda r: r['id'] == ranking_id and r.get('of') == 'association',
                 lambda r: r.get('of') == 'association'):
        for r in rs:
            if pick(r):
                return r
    return None

def ranked_codes(body, ranking_id, region):
    r = ranking_of(body, ranking_id, region)
    return {x['code'].upper() for x in (r or {}).get('table', [])}

def slots_for(body, code):
    """Every place name the body can give this country, at any rank it may come to hold."""
    out = []
    for c in body['_comps']:
        if c.get('kind') != 'club':
            continue
        entry = c.get('entry') or {}
        for row in entry.get('rows', []):
            members = {m.upper() for m in row.get('members', [])}
            if code not in members:
                if not row.get('ranks'):
                    continue
                region = row.get('region')
                if region:
                    members_of = next((x.get('members', []) for x in body.get('regions', []) if x['id'] == region), [])
                    if code not in {m.upper() for m in members_of}:
                        continue
                if code not in ranked_codes(body, entry.get('ranking'), row.get('region')):
                    continue
            for p in row.get('places', []):
                if p['slot'] != 'all' and p['slot'] not in out:
                    out.append(p['slot'])
    return out

def legacy(slot):
    """The meaning a name had in code, for one a body does not list."""
    if slot == 'CH':
        return {'kind': 'table', 'place': 1}
    if slot == 'CW':
        return {'kind': 'cup'}
    if slot == 'LC':
        return {'kind': 'cup', 'cup': '#2'}
    if slot.startswith('N') and slot[1:].isdigit():
        return {'kind': 'table', 'place': int(slot[1:])}
    if slot.isdigit():
        return {'kind': 'table', 'place': int(slot)}
    return {'kind': 'best'}

def default_for(body, slot):
    for s in body.get('slots', []):
        if s['id'] == slot:
            return json.loads(json.dumps(s.get('source') or {'kind': 'best'})), s.get('if_taken'), s.get('if_ineligible')
    return legacy(slot), None, None

def cups_of(country):
    return [c['id'] for c in country.get('cups', []) if c.get('kind') == 'knockout']

counts = collections.Counter()
for path in sorted(glob.glob(os.path.join(S, '*.json'))):
    d = json.load(open(path))
    nat = nations.get(d.get('country'))
    if not nat:
        counts['no nation row'] += 1
        print('no nation row:', os.path.basename(path))
        continue
    code = nat['code'].upper()
    body = next((b for b in bodies.values() if (b.get('confederation') or '').upper() == nat['confederation'].upper()), None)
    if body is None:
        counts['no confederation file'] += 1
        continue
    wanted = slots_for(body, code)
    # in the body's own order of names, so every file reads the way the confederation lists them
    vocab = [x['id'] for x in body.get('slots', [])]
    wanted.sort(key=lambda x: vocab.index(x) if x in vocab else len(vocab))
    if not wanted:
        counts['no places'] += 1
        print('no places:', os.path.basename(path), code, body['id'])
        continue
    cont = d.setdefault('continental', {}) or {}
    d['continental'] = cont
    own = cont.get(body['id']) or {}
    said = {}
    for rule in own.get('places', []):
        for s in rule.get('slots', []):
            said[s] = rule
    knock = cups_of(d)
    places, seen = [], set()
    for slot in wanted:
        rule = said.get(slot)
        if rule is not None:
            if id(rule) in seen:
                continue
            seen.add(id(rule))
            places.append(rule)
            continue
        src, if_taken, if_inelig = default_for(body, slot)
        # a cup place names the cup it is won in, rather than leaving "the country's first one"
        if src.get('kind') == 'cup' and 'cup' not in src and knock:
            src['cup'] = knock[0]
        if src.get('kind') == 'cup' and src.get('cup') == '#2':
            src = dict(src, cup=knock[1]) if len(knock) > 1 else src
        rule = {'slots': [slot], 'source': src}
        if if_taken:
            rule['if_taken'] = if_taken
        if if_inelig:
            rule['if_ineligible'] = if_inelig
        rule['note'] = ''
        places.append(rule)
        counts['places written'] += 1
    own['places'] = places
    own.setdefault('override', [])
    own.setdefault('seasons_before', 1)
    own.setdefault('feeds', [])
    own.setdefault('verify', [])
    cont[body['id']] = own
    json.dump(d, open(path, 'w'), indent=2, ensure_ascii=False)
    open(path, 'a').write('\n')
    counts['countries'] += 1

print(dict(counts))
