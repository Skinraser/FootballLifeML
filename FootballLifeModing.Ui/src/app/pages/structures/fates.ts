import { CountryStructure, LeagueStructure } from '../../core/models';
import { ordinal } from './rules';

/**
 * What a place in a table leads to: the next group of the season, up, down, a play-off, or a
 * group of another league. Read from every league's file, not only the table's own, since a rule
 * that sends a club somewhere is often written by the league it goes to.
 */
export interface Fate {
  places: [number, number];
  kind: 'up' | 'down' | 'playoff' | 'joins' | 'next';
  text: string;
  /** The league whose file says it. */
  owner: string;
}

/** One table a league's clubs play: a group of a stage, a split's group, or the league's whole table. */
export interface FateTable {
  /** The league the table belongs to. */
  league: string;
  /** The group it is, or null for the league's whole table. */
  group: string | null;
  name: string;
  /** "Stage 2 · Second phase", "Played in Moldovan Super Liga". */
  where: string;
  size: number;
  /** Every place, in order: a fate where a rule says one, a run of "stays" where none does. */
  rows: (Fate | { places: [number, number]; kind: 'stays'; text: string; owner: null })[];
  /** Whether it is played by another league, so it is edited there. */
  foreign: boolean;
}

interface Table { league: string; group: string | null; name: string; where: string; size: number; final: boolean }

const span = (p: number[]) => (p.length ? Math.max(0, p[p.length - 1] - p[0] + 1) : 0);
const pair = (p: number[]): [number, number] => [p[0] ?? 1, p[p.length - 1] ?? p[0] ?? 1];
const key = (league: string, group: string | null | undefined) => `${league}|${group ?? ''}`;
/** A split league's table before the split, which no rule names: its plain rows read the final standings. */
const REGULAR = '#regular';

/** The tables a league's own season is played in, in the order they are played. */
function tablesOf(l: LeagueStructure): Table[] {
  const ph = l.phases;
  if (ph?.kind === 'stages') {
    return ph.stages.flatMap((st, i) => {
      const last = i === ph.stages.length - 1;
      return st.groups.map(g => {
        const size = g.from.length
          ? g.from.reduce((n, f) => n + span(f.places), 0)
          : Math.round(l.clubs / Math.max(1, st.groups.filter(x => !x.from.length).length));
        return {
          league: l.id, group: g.name || null, name: g.name || st.name || 'Table',
          where: `Stage ${i + 1}${st.name ? ' · ' + st.name : ''}`, size, final: last,
        };
      });
    });
  }
  if (ph?.kind === 'split') {
    return [
      { league: l.id, group: REGULAR, name: 'Regular season', where: 'Before the split', size: l.clubs, final: false },
      ...ph.groups.map(g => ({
        league: l.id, group: g.name, name: g.name, where: 'After the split',
        size: span(g.places) + (g.join ?? []).reduce((n, j) => n + span(j.places), 0), final: true,
      })),
    ];
  }
  return [{ league: l.id, group: null, name: ph?.kind === 'tournaments' ? 'Combined table' : 'Final table', where: '', size: l.clubs, final: true }];
}

/** Every rule of every league, as fates on the tables they read. */
function allFates(s: CountryStructure): Map<string, Fate[]> {
  const byId = new Map(s.leagues.map(l => [l.id, l]));
  const name = (id: string | null | undefined) =>
    (id && byId.get(id)?.name) || (id && s.groups.find(g => g.id === id)?.leagues.map(x => byId.get(x)?.name ?? x).join(' / ')) || id || '?';
  const out = new Map<string, Fate[]>();
  const put = (league: string, group: string | null | undefined, f: Fate) => {
    const k = key(league, group);
    out.set(k, [...(out.get(k) ?? []), f]);
  };
  // a split league's final standings run through its groups, top group first (Austria's 12th is
  // the Relegation group's 6th), so a rule on the final table is shown on the group it falls in
  const add = (league: string, group: string | null | undefined, f: Fate) => {
    const split = byId.get(league)?.phases;
    if (group || split?.kind !== 'split' || f.kind === 'next' || f.kind === 'joins') return put(league, group, f);
    for (const g of split.groups) {
      const [a, b] = [g.places[0], g.places[g.places.length - 1]];
      const from = Math.max(a, f.places[0]), to = Math.min(b, f.places[1]);
      if (from <= to) put(league, g.name, { ...f, places: [from - a + 1, to - a + 1] });
    }
  };

  for (const l of s.leagues) {
    for (const m of l.promotion)
      add(m.in ?? l.id, m.group, { places: pair(m.places), kind: 'up', text: `Up to ${name(m.to)}`, owner: l.id });
    for (const m of l.relegation)
      add(m.in ?? l.id, m.group, { places: pair(m.places), kind: 'down', text: `Down to ${name(m.to)}`, owner: l.id });

    for (const p of l.playoffs) {
      if (p.stages?.length) {
        for (const st of p.stages)
          for (const f of st.from.filter(f => !f.stage && f.places.length))
            add(f.league ?? l.id, f.group, {
              places: pair(f.places), kind: 'playoff', owner: l.id,
              text: `${l.name} play-off · enters ${st.name}`,
            });
        continue;
      }
      const what = p.for === 'relegation' ? 'Play-off to keep its place'
        : p.for === 'continental' ? 'Play-off for a continental place' : `Play-off for a place in ${name(p.to)}`;
      const against = p.against
        ? ` against ${name(p.against.league)}'s ${p.against.group ? p.against.group + ' ' : ''}${ordinal(p.against.place)}` : '';
      if (p.places.length) add(p.in ?? l.id, p.group, { places: pair(p.places), kind: 'playoff', text: what + against, owner: l.id });
      for (const j of p.join ?? [])
        add(j.league ?? l.id, j.group, { places: pair(j.places), kind: 'playoff', text: `${l.name}'s play-off for a place in ${name(p.to)}`, owner: l.id });
      if (p.against)
        add(p.against.league, p.against.group, {
          places: [p.against.place, p.against.place], kind: 'playoff', owner: l.id,
          text: `Plays ${l.name}'s ${p.places.length ? ordinal(p.places[0]) : 'challenger'} to keep its place; loser plays ${name(l.id)}`,
        });
    }

    const ph = l.phases;
    if (ph?.kind === 'split')
      for (const g of ph.groups) {
        put(l.id, REGULAR, { places: pair(g.places), kind: 'next', text: `Into ${g.name}`, owner: l.id });
        for (const j of g.join ?? [])
          add(j.league, null, { places: pair(j.places), kind: 'joins', text: `Plays ${l.name}'s ${g.name}`, owner: l.id });
      }
    if (ph?.kind === 'stages')
      ph.stages.forEach((st, i) => {
        if (i === 0) return;
        const before = ph.stages[i - 1];
        for (const g of st.groups)
          for (const f of g.from) {
            const theirs = f.league && f.league !== l.id;
            // the stage before as a whole, when it was one unnamed table
            const group = f.group ?? (!theirs && before.groups.length === 1 ? before.groups[0].name || null : null);
            add(theirs ? f.league! : l.id, group, {
              places: pair(f.places), kind: theirs ? 'joins' : 'next', owner: l.id,
              text: theirs ? `Plays ${l.name}'s ${g.name || st.name}` : `Into ${g.name || st.name}`,
            });
          }
      });
  }
  return out;
}

/**
 * The tables a league's clubs play and what each place of them leads to: its own tables in the
 * order they are played, then a table of another league its clubs play in or that it writes a rule
 * for (Liga 1's group winners in the Super Liga's Relegation group, and the one of them that wins
 * it going up).
 */
export function fatesOf(s: CountryStructure, leagueId: string): FateTable[] {
  const l = s.leagues.find(x => x.id === leagueId);
  if (!l) return [];
  const fates = allFates(s);
  const own = tablesOf(l);

  // tables of other leagues this league's clubs reach
  const foreign: Table[] = [];
  for (const k of s.leagues.filter(x => x.id !== l.id))
    for (const t of tablesOf(k)) {
      const here = fates.get(key(k.id, t.group)) ?? [];
      if (takesFrom(k, t.group, l.id) || here.some(f => f.owner === l.id))
        foreign.push({ ...t, where: `Played in ${k.name}` });
    }

  return [...own, ...foreign].map(t => {
    const list = [...(fates.get(key(t.league, t.group)) ?? [])].sort((a, b) => a.places[0] - b.places[0] || a.places[1] - b.places[1]);
    const rows: FateTable['rows'] = [];
    let next = 1;
    for (const f of list) {
      if (f.places[0] > next) rows.push({ places: [next, f.places[0] - 1], kind: 'stays', text: t.final ? 'Stays' : '—', owner: null });
      rows.push(f);
      next = Math.max(next, f.places[1] + 1);
    }
    if (next <= t.size) rows.push({ places: [next, t.size], kind: 'stays', text: t.final ? 'Stays' : '—', owner: null });
    return { league: t.league, group: t.group, name: t.name, where: t.where, size: t.size, rows, foreign: t.league !== l.id };
  });
}

/** Whether a group of league k takes clubs of another league. */
function takesFrom(k: LeagueStructure, group: string | null, other: string) {
  const ph = k.phases;
  if (ph?.kind === 'stages')
    return ph.stages.some(st => st.groups.some(g => (g.name || null) === group && g.from.some(f => f.league === other)));
  if (ph?.kind === 'split') return ph.groups.some(g => g.name === group && (g.join ?? []).some(j => j.league === other));
  return false;
}

/** "1", "2–5". */
export function placeRun(p: [number, number]) {
  return p[0] === p[1] ? `${p[0]}` : `${p[0]}–${p[1]}`;
}
