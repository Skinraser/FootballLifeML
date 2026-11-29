import { Component, computed, input } from '@angular/core';
import { Crest } from '@ui/shared/crest';
import { ContRankedRow, ContStage, ContStanding } from '../core/models';
import { TeamLink } from './team-link';

/** What a run of places leads to, and the colour it is read in. */
const COLOUR: Record<string, string> = {
  through: '#2dd4bf', playoff: '#60a5fa', drop: '#a78bfa', out: '#64748b',
  promoted: '#4ade80', relegated: '#f87171', stays: '#94a3b8',
  promotion_playoff: '#a3e635', relegation_playoff: '#fb923c',
};
const ICON: Record<string, string> = { through: '●', playoff: '◐', drop: '▼', out: '✕', promoted: '▲', relegated: '▼', stays: '•',
  promotion_playoff: '⇡', relegation_playoff: '⇣' };
interface Zone {
  kind: string; colour: string; icon: string; leads: string; from: number; to: number;
  best: number | null; worst: number | null;
}

interface Line {
  row: ContStanding;
  zone: Zone;
  /** The group's letter, under the position; empty where the stage is one table. */
  grp: string;
  /** A rule where the zone changes, for a table read group by group. */
  edge: boolean;
  form: string[];
  yours: boolean;
}

interface Band { key: string; title: string; of: string; colour: string | null; rows: Line[] }

/**
 * A cup's table, read for what it is actually for: who is going through. Each group is its own
 * table under its own heading, and every row is coloured by where its place leads — through, into
 * a play-off, down into another competition, out — and says so in its chip. (There used to be a
 * "Qualification" view as well, every group's clubs banded together by place; it was taken out.)
 *
 * The columns, the centring, the position pill, the form squares and the chips are the league
 * table's (shared/standings.ts), because a cup table that reads differently from a league table
 * for no reason is just a second thing to learn.
 */
@Component({
  selector: 'fl-cup-table',
  imports: [Crest, TeamLink],
  template: `
    <div class="head">
      <h3>{{ stage().name }}</h3>
      <span class="sub">{{ sub() }}</span>
      <span class="spacer"></span>
      @if (matchdays(); as md) { <span class="md">Matchday <b>{{ md.done }}</b> of {{ md.all }}</span> }
    </div>

    <div class="wrap">
      <table>
        <thead>
          <tr>
            <th class="pos">#</th>
            <th class="club">Club</th>
            <th>P</th><th>W</th><th>D</th><th>L</th>
            <th class="wide">GF</th><th class="wide">GA</th><th>GD</th>
            <th class="pts">Pts</th>
            <th class="recent">Form</th>
            <th class="ahead">Leads to</th>
          </tr>
        </thead>
        <tbody>
          @for (b of bands(); track b.key) {
            <tr class="band" [class.plain]="!b.colour" [style.--zone]="b.colour">
              <td colspan="12"><span class="in"><i></i>{{ b.title }}@if (b.of) { <span class="of">{{ b.of }}</span> }</span></td>
            </tr>
            @for (l of b.rows; track l.row.clubId) {
              <tr class="zoned" [class.yours]="l.yours" [class.edge]="l.edge" [style.--zone]="l.zone.colour">
                <td class="pos">
                  <span class="num">{{ l.row.position }}</span>
                  @if (l.grp) { <span class="grp">{{ l.grp }}</span> }
                </td>
                <td class="club"><span class="club-in">
                  <fl-crest kind="clubs" [id]="l.row.clubId" [flTeam]="l.row.clubId" [name]="l.row.club" />
                  <span class="name" [title]="l.row.club" [flTeam]="l.row.clubId">{{ l.row.club }}</span>
                  @if (nations()?.get(l.row.clubId); as n) {
                    <fl-crest class="flag" kind="nations" [id]="n.id" [name]="n.name" [attr.title]="n.name" />
                  }
                </span></td>
                <td>{{ l.row.played }}</td>
                <td class="soft">{{ l.row.won }}</td><td class="soft">{{ l.row.drawn }}</td><td class="soft">{{ l.row.lost }}</td>
                <td class="soft wide">{{ l.row.goalsFor }}</td><td class="soft wide">{{ l.row.goalsAgainst }}</td>
                <td [class.plus]="l.row.goalsFor > l.row.goalsAgainst" [class.minus]="l.row.goalsFor < l.row.goalsAgainst">{{ diff(l.row) }}</td>
                <td class="pts">{{ l.row.points }}</td>
                <td class="recent"><span class="dots">
                  @for (r of l.form; track $index) { <i [class]="r" [title]="word(r)">{{ r }}</i> }
                </span></td>
                <td class="ahead">
                  <span class="chip" [title]="l.zone.leads"><b>{{ l.zone.icon }}</b><span class="what">{{ chip(l.zone) }}</span></span>
                </td>
              </tr>
            }
          }
        </tbody>
      </table>
      @if (!stage().table.length) { <p class="empty-state">Its groups have not been drawn yet.</p> }
    </div>

    @if (key().length > 1) {
      <div class="key">
        @for (z of key(); track z.places) {
          <span class="item" [style.--zone]="z.colour"><i></i><b>{{ z.places }}</b>{{ z.leads }}</span>
        }
      </div>
    }

    @for (k of rankings(); track k.place) {
      <section class="ranking">
        <div class="head">
          <h3>{{ k.title }}</h3>
          <span class="sub">{{ k.rows.length }} teams, one from each group</span>
        </div>
        @if (k.note) { <p class="note">{{ k.note }}</p> }
        <table>
          <thead>
            <tr>
              <th class="pos">#</th>
              <th class="club">Club</th>
              <th>Grp</th>
              <th>P</th><th>W</th><th>D</th><th>L</th>
              <th class="wide">GF</th><th class="wide">GA</th><th>GD</th>
              <th class="pts">Pts</th>
              <th class="ahead">Leads to</th>
            </tr>
          </thead>
          <tbody>
            @for (r of k.rows; track r.row.clubId) {
              <tr class="zoned" [class.yours]="r.yours" [class.edge]="r.edge" [style.--zone]="r.zone.colour">
                <td class="pos"><span class="num">{{ r.row.rank }}</span></td>
                <td class="club"><span class="club-in">
                  <fl-crest kind="clubs" [id]="r.row.clubId" [flTeam]="r.row.clubId" [name]="r.row.club" />
                  <span class="name" [title]="r.row.club" [flTeam]="r.row.clubId">{{ r.row.club }}</span>
                  @if (nations()?.get(r.row.clubId); as n) {
                    <fl-crest class="flag" kind="nations" [id]="n.id" [name]="n.name" [attr.title]="n.name" />
                  }
                </span></td>
                <td class="soft">{{ grpLetter(r.row.group) }}</td>
                <td>{{ r.row.played }}</td>
                <td class="soft">{{ r.row.won }}</td><td class="soft">{{ r.row.drawn }}</td><td class="soft">{{ r.row.lost }}</td>
                <td class="soft wide">{{ r.row.goalsFor }}</td><td class="soft wide">{{ r.row.goalsAgainst }}</td>
                <td [class.plus]="r.row.goalsFor > r.row.goalsAgainst" [class.minus]="r.row.goalsFor < r.row.goalsAgainst">{{ diff(r.row) }}</td>
                <td class="pts">{{ r.row.points }}</td>
                <td class="ahead">
                  <span class="chip" [title]="r.zone.leads"><b>{{ r.zone.icon }}</b><span class="what">{{ chip(r.zone) }}</span></span>
                </td>
              </tr>
            }
          </tbody>
        </table>
      </section>
    }
  `,
  styles: `
    :host { display: flex; flex-direction: column; min-height: 0; container-type: inline-size; }
    .head { display: flex; align-items: center; gap: 12px; padding: 0 2px 10px; }
    .head h3 { margin: 0; font: 700 15px var(--heading); text-transform: uppercase; letter-spacing: .03em; }
    .head .sub { color: var(--faint); font-size: 12px; }
    .head .spacer { flex: 1; }
    .md { font: 600 11px var(--body-font); letter-spacing: .07em; text-transform: uppercase; color: var(--faint); }
    .md b { color: var(--accent); }

    /* the league table's own, so a cup reads the way a league does (shared/standings.ts) */
    /* no scroller of its own: the screen around it scrolls, which is what lets the heading row
       stay put over a table of thirty-six while you read the bottom of it */
    .wrap { min-height: 0; }
    table { width: 100%; border-collapse: separate; border-spacing: 0; font-size: 14px; font-variant-numeric: tabular-nums; }
    thead th {
      position: sticky; top: 0; z-index: 1; background: var(--panel);
      font: 600 11px var(--body-font); text-transform: uppercase; letter-spacing: .07em; color: var(--faint);
      padding: 6px 8px 8px; text-align: center; border-bottom: 1px solid var(--line);
    }
    thead th.club, thead th.ahead { text-align: left; }
    td { padding: 0 8px; height: 40px; text-align: center; border-bottom: 1px solid rgba(255, 255, 255, .04); }
    tr.zoned td { background: color-mix(in srgb, var(--zone) 7%, transparent); }
    tr.zoned td.pos { box-shadow: inset 4px 0 0 var(--zone); }
    tr.edge td { border-top: 1px solid color-mix(in srgb, var(--zone, var(--line-strong)) 55%, transparent); }
    tr.yours td { background: var(--accent-soft); }
    tr.yours td.club .name { color: var(--accent); font-weight: 700; }
    td.pos { width: 44px; }
    .num { display: inline-grid; place-items: center; min-width: 26px; height: 24px; border-radius: 7px;
      font: 700 14px var(--heading); color: var(--muted); }
    tr.zoned .num { color: var(--zone); background: color-mix(in srgb, var(--zone) 14%, transparent); }
    td.club { text-align: left; min-width: 160px; max-width: 220px; }
    .club-in { display: flex; align-items: center; gap: 10px; }
    .club-in fl-crest { --crest-size: 22px; flex: none; }
    .club-in fl-crest.flag { --crest-size: 16px; opacity: .9; }
    td.club .name { font-weight: 600; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; max-width: 160px; }
    td.soft { color: var(--muted); }
    td.plus { color: var(--win, #2bb673); } td.minus { color: var(--loss, #ff5c6c); }
    td.pts, th.pts { font: 700 16px var(--heading); width: 48px; }
    th.pts { font: 600 11px var(--body-font); }
    td.recent, th.recent { width: 110px; min-width: 110px; }
    .dots { display: flex; align-items: center; gap: 3px; }
    .dots i { width: 18px; height: 18px; border-radius: 5px; display: grid; place-items: center;
      font: 600 10px var(--body-font); font-style: normal; color: #0b0e13; }
    .dots i.W { background: var(--win, #2bb673); } .dots i.D { background: var(--draw, #5a6478); } .dots i.L { background: var(--loss, #ff5c6c); }
    td.ahead { text-align: left; white-space: nowrap; }
    .chip { display: inline-flex; align-items: center; gap: 5px; margin-right: 6px; padding: 3px 9px 3px 7px; border-radius: 999px;
      font: 600 12px var(--body-font); color: var(--zone); background: color-mix(in srgb, var(--zone) 15%, transparent);
      border: 1px solid color-mix(in srgb, var(--zone) 40%, transparent); }
    .chip b { font-size: 11px; }
    /* a long round's name is cut here rather than allowed to push the table past its panel: the
       band over the row has already said it in full, and the chip keeps it as its title */
    .chip .what { overflow: hidden; text-overflow: ellipsis; max-width: 140px; }

    /* the band that opens a zone, in the slot a league's group heading uses */
    tr.band td { height: 32px; text-align: left; background: var(--panel-2);
      font: 700 12px var(--heading); text-transform: uppercase; letter-spacing: .08em; color: var(--zone); }
    tr.band.plain td { color: var(--muted); }
    tr.band .in { display: flex; align-items: center; gap: 9px; }
    tr.band .of { margin-left: auto; color: var(--faint); font: 600 11px var(--body-font); letter-spacing: .04em; text-transform: none; }
    tr.band i { width: 4px; height: 15px; border-radius: 2px; background: var(--zone, var(--line-strong)); }

    /* the group a club is in, where a league shows only a position */
    td.pos .grp { font: 700 10px var(--body-font); letter-spacing: .05em; color: var(--faint); display: block; margin-top: -2px; }

    .key { display: flex; flex-wrap: wrap; gap: 8px 10px; padding: 12px 2px 2px; }
    .key .item { display: inline-flex; align-items: center; gap: 8px; padding: 5px 12px 5px 8px; border-radius: 10px;
      font-size: 12.5px; color: var(--text); background: color-mix(in srgb, var(--zone) 9%, transparent);
      border: 1px solid color-mix(in srgb, var(--zone) 28%, transparent); }
    .key i { width: 4px; height: 16px; border-radius: 2px; background: var(--zone); }
    .key b { font: 700 13px var(--heading); color: var(--zone); }

    /* the panel it sits in, not the window: the goals for and against go first, then the form,
       so that what a place leads to is never the part cut */
    .ranking { margin-top: 26px; }
    .ranking .note { margin: -4px 2px 10px; color: var(--muted); font-size: 12.5px; line-height: 1.45; }
    @container (max-width: 760px) { th.wide, td.wide { display: none; } }
    @container (max-width: 640px) { th.recent, td.recent { display: none; } }
  `,
})
export class CupTable {
  readonly stage = input.required<ContStage>();
  /** The clubs picked out: yours, or the ones from a country you have chosen to follow. */
  readonly mine = input<readonly number[]>([]);
  /**
   * The country each club plays for, drawn as a flag after its name. Only a confederation's cup
   * passes it: in a country's own cup every club is from that country, and a flag says nothing.
   */
  readonly nations = input<ReadonlyMap<number, { id: number; name: string }> | null>(null);

  /** How many places a group has; a league phase is one group of all of them. */
  private readonly size = computed(() =>
    this.stage().table.reduce((n, r) => Math.max(n, r.position), 0));

  protected readonly grouped = computed(() => new Set(this.stage().table.map(r => r.group)).size > 1);

  protected readonly sub = computed(() => {
    const groups = new Set(this.stage().table.map(r => r.group)).size;
    const clubs = this.stage().table.length;
    return groups > 1 ? `${groups} groups · ${clubs} clubs` : `${clubs} clubs`;
  });

  /** How far the stage has got, where its matches are numbered. */
  protected readonly matchdays = computed(() => {
    const all = new Set(this.stage().matches.map(m => m.matchday).filter(n => n > 0));
    if (all.size < 2) return null;
    const done = this.stage().matches.filter(m => m.homeGoals !== null).reduce((n, m) => Math.max(n, m.matchday), 0);
    return done > 0 ? { done, all: all.size } : null;
  });

  /**
   * Every rule for where a place leads, as the competition writes them. A place can have more
   * than one: League A's fourth-placed teams split by their ranking across the groups, the best
   * two to a play-off and the worst two down.
   */
  private readonly given = computed<Zone[]>(() =>
    [...(this.stage().zones ?? [])].filter(z => z.from >= 1)
      .sort((a, b) => a.from - b.from || a.to - b.to)
      .map(z => ({
        kind: z.kind, colour: COLOUR[z.kind] ?? COLOUR['out'], icon: ICON[z.kind] ?? ICON['out'],
        leads: z.leads, from: z.from, to: Math.min(Math.max(z.from, z.to), this.size()), best: z.best, worst: z.worst ?? null,
      })));

  /**
   * A competition of leagues (the Nations League) moves teams between them; a place no rule
   * mentions keeps its league, which is not the same thing as being out of a cup.
   */
  private readonly tiered = computed(() => this.given().some(z => z.kind === 'promoted' || z.kind === 'relegated'));

  /** Every place of a group and what it leads to, for the key under the table. */
  private readonly zones = computed<Zone[]>(() => {
    const size = this.size();
    const out: Zone[] = [];
    let at = 1;
    for (const z of this.given()) {
      if (z.from > at) out.push(this.plain(at, z.from - 1));
      out.push(z);
      at = Math.max(at, z.to + 1);
    }
    if (at <= size) out.push(this.plain(at, size));
    return out;
  });

  private plain(from: number, to: number): Zone {
    return this.tiered()
      ? { kind: 'stays', colour: COLOUR['stays'], icon: ICON['stays'], leads: `Stays in ${this.stage().name}`, from, to, best: null, worst: null }
      : { kind: 'out', colour: COLOUR['out'], icon: ICON['out'], leads: 'Out', from, to, best: null, worst: null };
  }

  /**
   * Where one row's place leads. A rule for only the best or the worst of a place is read off the
   * ranking of that place across the groups — points, goal difference, goals, as the engine ranks
   * them — so each team is told its own outcome; whatever no rule takes is the plain one.
   */
  private zoneFor(row: ContStanding): Zone {
    // the engine's own ranking of this place, where it sent one: counted on the same matches as
    // the draw counts them, which the group tables' points are not when the groups differ in size
    const ranked0 = this.stage().rankings?.find(k => k.place === row.position)?.rows.find(r => r.clubId === row.clubId);
    if (ranked0) return this.zoneOf(ranked0);
    const rules = this.given().filter(z => row.position >= z.from && row.position <= z.to);
    const ranked = rules.filter(z => z.best !== null || z.worst !== null);
    if (ranked.length) {
      const same = this.stage().table.filter(r => r.position === row.position)
        .sort((a, b) => b.points - a.points || (b.goalsFor - b.goalsAgainst) - (a.goalsFor - a.goalsAgainst) || b.goalsFor - a.goalsFor);
      const rank = same.findIndex(r => r.clubId === row.clubId);
      const hit = ranked.find(z => z.best !== null ? rank < z.best : rank >= same.length - z.worst!);
      if (hit) return hit;
    }
    return rules.find(z => z.best === null && z.worst === null) ?? this.plain(row.position, row.position);
  }

  /** The zone a ranked team's place took it to, as the engine named it. */
  private zoneOf(r: ContRankedRow): Zone {
    if (!r.kind || !r.leads) return this.plain(r.rank, r.rank);
    const given = this.given().find(z => z.leads === r.leads && z.kind === r.kind);
    return given ?? { kind: r.kind, colour: COLOUR[r.kind] ?? COLOUR['out'], icon: ICON[r.kind] ?? ICON['out'],
      leads: r.leads, from: r.rank, to: r.rank, best: null, worst: null };
  }

  /** The rankings across the groups, each row coloured by where its rank took it. */
  protected readonly rankings = computed(() => {
    const mine = new Set(this.mine());
    return (this.stage().rankings ?? []).map(k => {
      const rows = k.rows.map(row => ({ row, zone: this.zoneOf(row), yours: mine.has(row.clubId), edge: false }));
      rows.forEach((l, i) => { l.edge = i > 0 && rows[i - 1].zone.leads !== l.zone.leads; });
      return { ...k, rows };
    });
  });

  protected grpLetter(group: number) { return letter(group); }

  /** Each club's last five in this stage, oldest first, as the league table writes them. */
  private readonly form = computed(() => {
    const by = new Map<number, string[]>();
    const played = this.stage().matches.filter(m => m.homeGoals !== null)
      .sort((a, b) => a.date.localeCompare(b.date) || a.matchday - b.matchday || a.tie - b.tie);
    for (const m of played) {
      const home = m.homeGoals! > m.awayGoals! ? 'W' : m.homeGoals! === m.awayGoals! ? 'D' : 'L';
      by.set(m.homeId, [...(by.get(m.homeId) ?? []), home]);
      by.set(m.awayId, [...(by.get(m.awayId) ?? []), home === 'W' ? 'L' : home === 'L' ? 'W' : 'D']);
    }
    return new Map([...by].map(([club, runs]) => [club, runs.slice(-5)]));
  });

  /** The table group by group, each under its own heading, its rows coloured by where their place leads. */
  protected readonly bands = computed<Band[]>(() => {
    const mine = new Set(this.mine());
    const line = (row: ContStanding): Line => {
      const zone = this.zoneFor(row);
      return {
        row, zone,
        grp: this.grouped() ? letter(row.group) : '',
        edge: false,
        form: this.form().get(row.clubId) ?? [],
        yours: mine.has(row.clubId),
      };
    };
    const groups = [...new Set(this.stage().table.map(r => r.group))].sort((a, b) => a - b);
    return groups.map(group => {
      const rows = this.stage().table.filter(r => r.group === group).sort((a, b) => a.position - b.position).map(line);
      rows.forEach((l, i) => { l.edge = i > 0 && rows[i - 1].zone.kind !== l.zone.kind; });
      return {
        key: `g${group}`,
        title: this.grouped() ? `Group ${letter(group)}` : this.stage().name,
        of: '', colour: null, rows,
      };
    });
  });

  /** The key under the table: each zone, its places and where they lead. */
  protected readonly key = computed(() => this.zones().map(z => ({
    colour: z.colour, leads: z.leads,
    places: (z.best !== null ? `best ${z.best} ` : z.worst !== null ? `worst ${z.worst} ` : '')
      + (z.from === z.to ? nth(z.from) : `${z.from}–${z.to}`),
  })));

  /**
   * What the chip says. The band over the row has already named the zone in full, so the chip is
   * a label rather than a second copy of it: a play-off is a play-off, a drop is named by the
   * competition it drops into, and going through is named by the round it reaches.
   */
  protected chip(z: Zone) {
    if (z.kind === 'playoff') return 'Play-off';
    if (z.kind === 'promotion_playoff') return 'Promotion play-off';
    if (z.kind === 'relegation_playoff') return 'Relegation play-off';
    if (z.kind === 'out') return 'Out';
    if (z.kind === 'promoted') return 'Promoted';
    if (z.kind === 'relegated') return 'Relegated';
    if (z.kind === 'stays') return 'Stays';
    const at = z.leads.indexOf(' · ');
    return at > 0 ? z.leads.slice(0, at) : z.leads;
  }

  protected diff(r: { goalsFor: number; goalsAgainst: number }) {
    const d = r.goalsFor - r.goalsAgainst;
    return d > 0 ? `+${d}` : `${d}`;
  }

  protected word(r: string) {
    return r === 'W' ? 'Win' : r === 'D' ? 'Draw' : 'Defeat';
  }
}

function letter(group: number) {
  return group > 0 ? String.fromCharCode(64 + group) : '';
}

/** 1 → "1st", 22 → "22nd". */
function nth(n: number) {
  const two = n % 100, one = n % 10;
  const end = two >= 11 && two <= 13 ? 'th' : one === 1 ? 'st' : one === 2 ? 'nd' : one === 3 ? 'rd' : 'th';
  return `${n}${end}`;
}
