import { CountryStructure, LeagueStructure, Movement, Playoff, PlayoffStage, StageSource } from '../../core/models';
import { ordinal } from './rules';

/**
 * How two leagues of a country are tied together, said in words: who goes up, who comes down,
 * who plays off against whom, which clubs of one league play a group of another. Read straight
 * from the structure, including the rows the plain up/down fields can't hold — a group's own
 * places (Liga 1's Relegation Group sends its 8th down), a play-off against a club of the league
 * above, a group two divisions play together, a play-off written out round by round.
 */
export interface Relation {
  /** up, down, playoff (a place played for) or joins (clubs playing a group of another league). */
  kind: 'up' | 'down' | 'playoff' | 'joins';
  /** The league whose file says it. */
  owner: string;
  /** The two leagues it ties together (the same one when it stays inside a league). */
  /** Every league whose clubs it moves or that it pits against each other. */
  leagues: string[];
  /** The levels it runs between, the higher one (smaller number) first. */
  levels: [number, number];
  text: string;
  /** Clubs it moves each season when it is counted at the boundary: up and down. */
  up: number;
  down: number;
  /**
   * Whether up and down can be counted from the file: not for a group two divisions play together
   * or a play-off written out round by round, where who crosses is only known once it is played.
   */
  counted: boolean;
  /** One of the plain rows the league editor's up/down fields hold (no group, no rounds written out). */
  plain: boolean;
}

const icon = { up: '▲', down: '▼', playoff: '⇅', joins: '⇄' } as const;
export function relationIcon(r: Relation) { return icon[r.kind]; }

export function relationsOf(s: CountryStructure): Relation[] {
  const byId = new Map(s.leagues.map(l => [l.id, l]));
  const name = (id: string | null | undefined) =>
    (id && byId.get(id)?.name) || (id && s.groups.find(g => g.id === id)?.leagues.map(x => byId.get(x)?.name ?? x).join(' / ')) || id || '?';
  const levelOf = (id: string | null | undefined, fallback: number) =>
    (id && byId.get(id)?.level) || (id && s.groups.find(g => g.id === id)?.level) || fallback;
  const out: Relation[] = [];

  /** "8th", "1st and 2nd", "3rd to 6th". */
  const run = (p: number[]) => {
    if (!p.length) return '';
    const [a, b] = [p[0], p[p.length - 1]];
    return a === b ? ordinal(a) : b === a + 1 ? `${ordinal(a)} and ${ordinal(b)}` : `${ordinal(a)} to ${ordinal(b)}`;
  };
  const span = (p: number[]) => (p.length ? p[p.length - 1] - p[0] + 1 : 0);
  /** "of its Relegation Group", "of Moldovan Super Liga's Relegation group", or nothing for the league's own table. */
  const table = (l: LeagueStructure, group?: string | null, inLeague?: string | null) =>
    group ? ` of ${inLeague && inLeague !== l.id ? name(inLeague) + "'s" : 'its'} ${group}` : '';
  const levels = (a: number, b: number): [number, number] => [Math.min(a, b), Math.max(a, b)];

  for (const l of s.leagues) {
    const move = (m: Movement, kind: 'up' | 'down') => {
      const to = levelOf(m.to, l.level + (kind === 'up' ? -1 : 1));
      const n = span(m.places);
      out.push({
        kind, owner: l.id, leagues: [l.id, m.to], levels: levels(l.level, to),
        text: `${l.name}: ${run(m.places)}${table(l, m.group, m.in)} ${n === 1 ? 'goes' : 'go'} ${kind} to ${name(m.to)}`,
        up: kind === 'up' ? n : 0, down: kind === 'down' ? n : 0, counted: true, plain: !m.group && !m.in,
      });
    };
    for (const m of l.promotion) move(m, 'up');
    for (const m of l.relegation) move(m, 'down');

    for (const p of l.playoffs) {
      // a continental place is the country's business with its confederation, not a relation between its leagues
      if (p.for === 'continental') continue;
      if (p.stages?.length) { out.push(stagedPlayoff(l, p)); continue; }
      const to = p.to ? levelOf(p.to, l.level - 1) : l.level;
      const against = p.against;
      const joins = (p.join ?? []).map(j => `${j.league && j.league !== l.id ? name(j.league) + "'s " : ''}${j.group ? j.group + ' ' : ''}${run(j.places)}`);
      const who = `${run(p.places)}${table(l, p.group, p.in)}` + (joins.length ? ` with ${joins.join(', ')}` : '');
      const what = p.for === 'relegation' ? 'play off to keep their place' : `play off for a place in ${name(p.to)}`;
      out.push({
        kind: 'playoff', owner: l.id, leagues: [l.id, against?.league ?? p.to ?? l.id], levels: levels(l.level, against ? levelOf(against.league, to) : to),
        text: `${l.name}: ${who} ${what}` + (against ? ` against ${name(against.league)}'s ${against.group ? against.group + ' ' : ''}${ordinal(against.place)}, who goes down if it loses` : ''),
        // a place played for: one club comes up, and against a club of the league above, one goes down
        up: p.to && to < l.level ? 1 : 0, down: against ? 1 : 0, counted: true, plain: !p.group && !p.in && !p.join?.length,
      });
    }

    // clubs of another league playing one of this league's groups
    for (const g of l.phases?.groups ?? [])
      for (const j of g.join ?? [])
        out.push({
          kind: 'joins', owner: l.id, leagues: [j.league, l.id], levels: levels(levelOf(j.league, l.level), l.level),
          text: `${name(j.league)}'s ${run(j.places)} play ${l.name}'s ${g.name}`, up: 0, down: 0, counted: false, plain: false,
        });
    for (const st of l.phases?.stages ?? [])
      for (const g of st.groups)
        for (const f of g.from.filter(f => f.league && f.league !== l.id))
          out.push({
            kind: 'joins', owner: l.id, leagues: [f.league!, l.id], levels: levels(levelOf(f.league, l.level), l.level),
            text: `${name(f.league)}'s ${f.group ? f.group + ' ' : ''}${run(f.places)} play ${l.name}'s ${g.name}`, up: 0, down: 0, counted: false, plain: false,
          });
  }
  return out;

  /** A play-off written out round by round: who enters it from where, and where its winner and losers go. */
  function stagedPlayoff(l: LeagueStructure, p: Playoff): Relation {
    const stages = p.stages!;
    const entrants = stages.flatMap(st => st.from.filter(f => !f.stage).map(f => source(l, f)));
    const last = stages[stages.length - 1];
    const winner = destination(last, 'winners');
    const losers = [...new Set(stages.map(st => st.losersTo).filter((x): x is string => !!x && byId.has(x)))].map(id => name(id));
    const involved = [...new Set([l.id, ...stages.flatMap(st => st.from.map(f => f.league ?? l.id)), ...(winner ? [winner] : []),
      ...stages.map(st => st.losersTo).filter((x): x is string => !!x && byId.has(x))])];
    const touched = involved.map(id => levelOf(id, l.level));
    return {
      kind: 'playoff', owner: l.id, leagues: involved, levels: [Math.min(...touched), Math.max(...touched)],
      text: `${l.name} play-off, ${stages.length} round${stages.length === 1 ? '' : 's'}: ${entrants.join(', ')}. `
        + `The winner plays in ${winner ? name(winner) : '?'}` + (losers.length ? `, the others in ${losers.join(' / ')}` : ''),
      up: 1, down: 0, counted: false, plain: false,
    };
  }

  function destination(st: PlayoffStage, side: 'winners' | 'losers'): string | null {
    const to = side === 'winners' ? st.winnersTo : st.losersTo;
    return to && byId.has(to) ? to : null;
  }

  /** "Moldovan Liga 1's Relegation Group 2nd to 5th". */
  function source(l: LeagueStructure, f: StageSource) {
    const league = f.league && f.league !== l.id ? name(f.league) + "'s " : `${l.name}'s `;
    return `${league}${f.group ? f.group + ' ' : ''}${run(f.places)}`;
  }
}

/** What a league's season is, in a few words: "Group A · Group B, then Relegation Group". */
export function shapeOf(l: LeagueStructure): string[] {
  const times = ['', 'once', 'twice', 'three times', 'four times'];
  const ph = l.phases;
  if (!ph) return [`One table, each pair meets ${times[l.rounds] ?? l.rounds + ' times'}`];
  if (ph.kind === 'tournaments') return [ph.tournaments.map(t => t.name).join(' and ') + ', each a table of its own'];
  if (ph.kind === 'split') return ['One table', 'then ' + ph.groups.map(g => g.name).join(' · ')];
  return ph.stages.map((st, i) => (i ? 'then ' : '') + (st.groups.length > 1 || st.groups[0]?.name
    ? st.groups.map(g => g.name || st.name).join(' · ')
    : st.name || 'One table'));
}
