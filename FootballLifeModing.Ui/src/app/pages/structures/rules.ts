import { CountryStructure, GroupEntry, LeagueStructure, Playoff, StructureCatalog } from '../../core/models';

// The editor's side of FootballLifeModing.Career/Structures/StructureRules.cs: a league's
// movement as counts (top N up, next M play off, bottom K down), and the leagues it can send
// clubs to. The API checks the result and keeps the parallel-league groups in step.

/** One deciding tie after the automatic places: how it's played, when it ends, and the club of the league above in it. */
export interface PlayoffTie {
  format: string;
  to: string | null;
  final: string | null;
  /**
   * How many clubs are in it, for a bracket whose format does not fix the number ("Seeded
   * knockout"). Ignored by the formats that already say how wide they are.
   */
  teams?: number;
  /** The group whose table its places are read off, and the league that group belongs to. */
  group?: string | null;
  in?: string | null;
  /** Further runs of places joining the same bracket, kept as the file has them. */
  join?: GroupEntry[];
  /** The places exactly as the file has them, for a tie that reads a group's own table. */
  places?: number[];
  /** A club of the league above in the tie, fighting to stay up. */
  against: { league: string; place: number } | null;
}

export interface LeagueMovement {
  up: number;
  upTo: string | null;
  /** The deciding ties, in the order they take the places after the automatic ones. */
  playoffs: PlayoffTie[];
  /** Ties this league holds to keep its own places: the loser of each goes down. */
  relegationPlayoffs: PlayoffTie[];
  /**
   * Play-offs whose rounds are written out. The counts on this screen cannot describe them — a
   * round may send clubs three ways at once — so they are carried through untouched and edited
   * on their own tab.
   */
  staged: Playoff[];
  down: number;
  downTo: string | null;
  bottom: boolean;
  /**
   * A movement row can read a group's table instead of the league's own — Moldova settles both
   * divisions in a group they share. The screen does not edit that, but it must not lose it.
   */
  upGroup?: { group: string | null; in: string | null; places: number[] } | null;
  downGroup?: { group: string | null; in: string | null; places: number[] } | null;
}

export interface MoveTarget { id: string; label: string; isGroup: boolean; }

/** The league's movement as counts, or null when its rows were written by hand in another shape. */
export function movementOf(l: LeagueStructure, catalog?: StructureCatalog): LeagueMovement | null {
  if (l.promotion.length > 1 || l.relegation.length > 1) return null;
  const up = l.promotion[0];
  const down = l.relegation[0];
  if (up && !up.group && (up.places.length !== 2 || up.places[0] !== 1)) return null;
  const upGroup = up?.group ? { group: up.group, in: up.in ?? null, places: up.places } : null;
  const upCount = up && !up.group ? up.places[1] : 0;
  const playoffs: PlayoffTie[] = [];
  let next = upCount + 1;
  // kept as they are by the movement editor: the play-offs written out round by round, and the
  // ones for a continental place, which move nobody between divisions
  const staged = l.playoffs.filter(p => (p.stages?.length ?? 0) > 0 || p.for === 'continental');
  for (const po of l.playoffs.filter(p => p.for === 'promotion' && (p.stages?.length ?? 0) === 0)) {
    const tie: PlayoffTie = {
      format: po.format, to: po.to, final: po.final ?? null, against: po.against ?? null,
      teams: po.places.length === 2 ? po.places[1] - po.places[0] + 1 : 0,
      group: po.group ?? null, in: po.in ?? null, join: po.join ?? [], places: po.places,
    };
    // a tie reading another group's table starts where that group starts, not after the promoted
    if (po.places.length !== 2 || (po.group == null && po.places[0] !== next)) return null;
    // the places a tie takes have to match its format, when the catalog is at hand to say how wide it is
    if (catalog && !sizedByPlaces(po.format, catalog) && po.places[1] - po.places[0] + 1 !== teamsIn(tie, catalog)) return null;
    playoffs.push(tie);
    next = po.group == null ? po.places[1] + 1 : next;
  }
  if (down && !down.group && (down.places.length !== 2 || down.places[1] !== l.clubs)) return null;
  const downGroup = down?.group ? { group: down.group, in: down.in ?? null, places: down.places } : null;
  const downCount = down && !down.group ? l.clubs - down.places[0] + 1 : 0;
  // the ties that keep a place run up from just above the automatic drops, bottom-most first
  const relegationPlayoffs: PlayoffTie[] = [];
  let lowest = l.clubs - downCount;
  for (const po of l.playoffs.filter(p => p.for === 'relegation' && (p.stages?.length ?? 0) === 0)) {
    const tie: PlayoffTie = {
      format: po.format, to: po.to, final: po.final ?? null, against: po.against ?? null,
      teams: po.places.length === 2 ? po.places[1] - po.places[0] + 1 : 0,
      group: po.group ?? null, in: po.in ?? null, join: po.join ?? [], places: po.places,
    };
    if (po.places.length !== 2 || (po.group == null && po.places[1] !== lowest)) return null;
    if (catalog && !sizedByPlaces(po.format, catalog) && po.places[1] - po.places[0] + 1 !== teamsIn(tie, catalog)) return null;
    relegationPlayoffs.push(tie);
    lowest = po.group == null ? po.places[0] - 1 : lowest;
  }
  return {
    up: upCount, upTo: up?.to ?? playoffs[0]?.to ?? null, playoffs, relegationPlayoffs, staged,
    down: downCount, downTo: down?.to ?? null, bottom: l.bottom, upGroup, downGroup,
  };
}

export function setMovement(l: LeagueStructure, m: LeagueMovement, catalog: StructureCatalog) {
  l.promotion = m.upGroup
    ? [{ to: m.upTo ?? '', places: m.upGroup.places, group: m.upGroup.group, in: m.upGroup.in ?? undefined }]
    : m.up > 0 && m.upTo ? [{ to: m.upTo, places: [1, m.up] }] : [];
  const ties = [];
  let next = m.up + 1;
  for (const t of m.playoffs) {
    const teams = teamsIn(t, catalog);
    const to = t.to ?? m.upTo;
    if (!to || teams < 1) continue;
    ties.push({
      for: 'promotion', to, format: t.format,
      places: t.group ? (t.places ?? [1, teams]) : [next, next + teams - 1],
      final: t.final || null, against: t.against,
      group: t.group ?? null, in: t.in ?? null, join: t.join?.length ? t.join : undefined,
    });
    if (!t.group) next += teams;
  }
  l.bottom = m.bottom;
  l.relegation = m.downGroup
    ? [{ to: m.downTo ?? '', places: m.downGroup.places, group: m.downGroup.group, in: m.downGroup.in ?? undefined }]
    : !m.bottom && m.down > 0 && m.downTo ? [{ to: m.downTo, places: [l.clubs - m.down + 1, l.clubs] }] : [];
  // a tie to keep a place takes the places just above the automatic drops, working upwards
  let lowest = l.clubs - (m.bottom ? 0 : m.down);
  for (const t of m.bottom ? [] : m.relegationPlayoffs) {
    const teams = teamsIn(t, catalog);
    const to = t.to ?? m.downTo;
    if (!to || teams < 1 || lowest - teams + 1 < 1) continue;
    ties.push({
      for: 'relegation', to, format: t.format,
      places: t.group ? (t.places ?? [1, teams]) : [lowest - teams + 1, lowest],
      final: t.final || null, against: t.against,
      group: t.group ?? null, in: t.in ?? null, join: t.join?.length ? t.join : undefined,
    });
    if (!t.group) lowest -= teams;
  }
  l.playoffs = [...ties, ...(m.staged ?? [])];
}

/**
 * One tie's clubs from this league: the format's places, less the one the league above fills.
 * A format of 0 clubs ("Seeded knockout") is as wide as the tie itself says.
 */
export function teamsIn(t: PlayoffTie, catalog: StructureCatalog) {
  const fixed = catalog.playoffFormats.find(f => f.key === t.format)?.teams ?? 0;
  // a fixed format counts every club in the bracket, so the one the league above fills is one
  // fewer of ours; a bracket sized by its own places already counts only ours, and the club
  // from above joins on top of them
  if (fixed > 0) return fixed - (t.against ? 1 : 0);
  return Math.max(0, t.teams ?? 0);
}

/** Whether a format leaves the number of clubs to the tie rather than fixing it. */
export function sizedByPlaces(format: string, catalog: StructureCatalog) {
  return (catalog.playoffFormats.find(f => f.key === format)?.teams ?? 0) === 0;
}

/** This league's clubs in all of its play-offs. */
export function playoffTeams(m: LeagueMovement, catalog: StructureCatalog) {
  return m.playoffs.reduce((n, t) => n + teamsIn(t, catalog), 0);
}

/** Matches a club plays, fewest and most: they differ when the season splits into groups of different sizes. */
export function matchesPerClub(l: LeagueStructure): [number, number] {
  const ph = l.phases;
  const plain = Math.max(0, (l.clubs - 1) * l.rounds);
  if (!ph) return [plain, plain];
  if (ph.kind === 'tournaments') {
    const zones = (ph.zones ?? []).filter(z => z.trim().length > 0).length;
    if (zones >= 2) {
      // as TournamentZones.MatchesPerTournament: the zone's round robin, a match against another
      // zone on each free day where the zones are odd, and the interzonal rounds
      const sizes = Array.from({ length: zones }, (_, i) => Math.floor(l.clubs / zones) + (i < l.clubs % zones ? 1 : 0));
      const odd = sizes.filter(n => n % 2 === 1).length;
      let least = 0, most = 0;
      for (const t of ph.tournaments) {
        const rounds = Math.max(1, t.rounds);
        const each = sizes.map(n => (n % 2 === 1 ? n : n - 1) * rounds - (n % 2 === 1 && odd < 2 ? rounds : 0)
          + Math.max(0, ph.interzonal ?? 0));
        least += Math.min(...each);
        most += Math.max(...each);
      }
      return [least, most];
    }
    const all = ph.tournaments.reduce((n, t) => n + Math.max(0, (l.clubs - 1) * t.rounds), 0);
    return [all, all];
  }
  if (ph.kind === 'stages') {
    // a club plays one group of each stage, so the fewest and most are the smallest and largest of them
    let least = 0, most = 0;
    for (const stage of ph.stages) {
      const each = stage.groups.map(g => {
        const size = g.from.length === 0 ? l.clubs : g.from.reduce((n, f) => n + Math.max(0, f.places[1] - f.places[0] + 1), 0);
        return Math.max(0, (size - 1) * g.rounds);
      });
      if (each.length === 0) continue;
      least += Math.min(...each);
      most += Math.max(...each);
    }
    return [least, most];
  }
  const inGroup = ph.groups.filter(g => g.places.length === 2).map(g => (g.places[1] - g.places[0]) * g.rounds);
  return inGroup.length === 0 ? [plain, plain] : [plain + Math.min(...inGroup), plain + Math.max(...inGroup)];
}

/** Where a league can send clubs: the leagues one level up (or down), and their group if there are several. */
export function targetsOf(s: CountryStructure, l: LeagueStructure, up: boolean): MoveTarget[] {
  const level = l.level + (up ? -1 : 1);
  const leagues = s.leagues.filter(x => x.level === level).sort((a, b) => a.name.localeCompare(b.name));
  const list: MoveTarget[] = leagues.map(x => ({ id: x.id, label: x.name, isGroup: false }));
  const group = s.groups.find(g => g.level === level);
  if (leagues.length > 1 && group) list.push({ id: group.id, label: `Level ${level}: the league each club played in last`, isGroup: true });
  return list;
}

export function newLeagueId(s: CountryStructure, level: number): string {
  const prefix = s.leagues[0]?.id.split('-')[0] || s.name.toLowerCase().replace(/[^a-z]/g, '').slice(0, 3) || `c${s.country}`;
  let id = `${prefix}-${level}`;
  for (let i = 2; s.leagues.some(l => l.id === id) || s.groups.some(g => g.id === id); i++) id = `${prefix}-${level}-${i}`;
  return id;
}

export function ordinal(n: number) {
  const s = n % 100 >= 11 && n % 100 <= 13 ? 'th' : ({ 1: 'st', 2: 'nd', 3: 'rd' } as Record<number, string>)[n % 10] ?? 'th';
  return `${n}${s}`;
}

export function places(from: number, to: number) {
  return from === to ? ordinal(from) : `${ordinal(from)}–${ordinal(to)}`;
}
