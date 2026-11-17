import { Component, computed, input, signal } from '@angular/core';
import { Crest } from '@ui/shared/crest';
import { ContStage, ContStanding } from '../core/models';

/** What a run of places leads to, and the colour it is read in. */
const COLOUR: Record<string, string> = {
  through: '#2dd4bf', playoff: '#60a5fa', drop: '#a78bfa', out: '#64748b',
};
const ICON: Record<string, string> = { through: '●', playoff: '◐', drop: '▼', out: '✕' };
/** The order the bands are read in: on, on the hard way, down a competition, out. */
const ORDER = ['through', 'playoff', 'drop', 'out'];

interface Zone { kind: string; colour: string; icon: string; leads: string; from: number; to: number; best: number | null }

interface Line {
  row: ContStanding;
  zone: Zone;
  /** The group's letter, under the position; empty where the stage is one table. */
  grp: string;
  /** A rule where the zone changes, for a table read group by group. */
  edge: boolean;
  form: string[];
  /** How far it is from the nearest line: "6", "clear of 3rd". */
  gap: string;
  gapText: string;
  yours: boolean;
}

interface Band { key: string; title: string; of: string; colour: string | null; rows: Line[] }

/**
 * A cup's table, read for what it is actually for: who is going through. The eight groups of a
 * group stage are one table banded by where each place leads — through, into a play-off, down
 * into another competition, out — rather than eight little tables you have to compare yourself,
 * and every row says what its place is worth and how far it is from losing it. "By group" puts
 * the groups back for anyone who wants to read them one at a time; the bands become group
 * headings and the colours stay on the rows.
 *
 * The columns, the centring, the position pill, the form squares and the chips are the league
 * table's (shared/standings.ts), because a cup table that reads differently from a league table
 * for no reason is just a second thing to learn.
 */
@Component({
  selector: 'fl-cup-table',
  imports: [Crest],
  template: `
    <div class="head">
      <h3>{{ stage().name }}</h3>
      <span class="sub">{{ sub() }}</span>
      <span class="spacer"></span>
      @if (matchdays(); as md) { <span class="md">Matchday <b>{{ md.done }}</b> of {{ md.all }}</span> }
      @if (grouped()) {
        <span class="toggle">
          <button type="button" [class.on]="!byGroup()" (click)="byGroup.set(false)">Qualification</button>
          <button type="button" [class.on]="byGroup()" (click)="byGroup.set(true)">By group</button>
        </span>
      }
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
                  <fl-crest kind="clubs" [id]="l.row.clubId" [name]="l.row.club" />
                  <span class="name" [title]="l.row.club">{{ l.row.club }}</span>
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
                  <span class="chip" [title]="l.zone.leads"><b>{{ l.zone.icon }}</b>{{ chip(l.zone) }}</span>
                  @if (l.gapText) { <span class="line">@if (l.gap) { <b>{{ l.gap }}</b> }{{ l.gapText }}</span> }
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
  `,
  styles: `
    :host { display: flex; flex-direction: column; min-height: 0; container-type: inline-size; }
    .head { display: flex; align-items: center; gap: 12px; padding: 0 2px 10px; }
    .head h3 { margin: 0; font: 700 15px var(--heading); text-transform: uppercase; letter-spacing: .03em; }
    .head .sub { color: var(--faint); font-size: 12px; }
    .head .spacer { flex: 1; }
    .md { font: 600 11px var(--body-font); letter-spacing: .07em; text-transform: uppercase; color: var(--faint); }
    .md b { color: var(--accent); }
    .toggle { display: inline-flex; border: 1px solid var(--line-strong); border-radius: 999px; overflow: hidden; }
    .toggle button { border: 0; background: none; color: var(--faint); font: 600 11px var(--body-font); padding: 5px 13px; cursor: pointer; }
    .toggle button.on { background: var(--accent); color: #1a1205; }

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
    td.club .name { font-weight: 600; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; max-width: 170px; }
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

    /* the band that opens a zone, in the slot a league's group heading uses */
    tr.band td { height: 32px; text-align: left; background: var(--panel-2);
      font: 700 12px var(--heading); text-transform: uppercase; letter-spacing: .08em; color: var(--zone); }
    tr.band.plain td { color: var(--muted); }
    tr.band .in { display: flex; align-items: center; gap: 9px; }
    tr.band .of { margin-left: auto; color: var(--faint); font: 600 11px var(--body-font); letter-spacing: .04em; text-transform: none; }
    tr.band i { width: 4px; height: 15px; border-radius: 2px; background: var(--zone, var(--line-strong)); }

    /* the group a club is in, where a league shows only a position */
    td.pos .grp { font: 700 10px var(--body-font); letter-spacing: .05em; color: var(--faint); display: block; margin-top: -2px; }
    /* how far it is from the line, in the column a league uses for next season */
    td.ahead .line { color: var(--muted); font-size: 12.5px; }
    td.ahead .line b { color: var(--text); font-weight: 700; margin-right: 4px; }

    .key { display: flex; flex-wrap: wrap; gap: 8px 10px; padding: 12px 2px 2px; }
    .key .item { display: inline-flex; align-items: center; gap: 8px; padding: 5px 12px 5px 8px; border-radius: 10px;
      font-size: 12.5px; color: var(--text); background: color-mix(in srgb, var(--zone) 9%, transparent);
      border: 1px solid color-mix(in srgb, var(--zone) 28%, transparent); }
    .key i { width: 4px; height: 16px; border-radius: 2px; background: var(--zone); }
    .key b { font: 700 13px var(--heading); color: var(--zone); }

    /* the panel it sits in, not the window: the goals for and against go first, then the form,
       so that what a place leads to and how far it is from the next line are never the parts cut */
    @container (max-width: 1040px) { th.wide, td.wide { display: none; } }
    @container (max-width: 940px) { th.recent, td.recent { display: none; } }
  `,
})
export class CupTable {
  readonly stage = input.required<ContStage>();
  /** The clubs picked out: yours, or the ones from a country you have chosen to follow. */
  readonly mine = input<readonly number[]>([]);

  protected readonly byGroup = signal(false);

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
   * Every place of a group, and what it leads to. The competition's own rules say where some of
   * them go; the rest are out, which no rule has to say and the table says for itself.
   */
  private readonly zones = computed<Zone[]>(() => {
    const size = this.size();
    const given = [...(this.stage().zones ?? [])].filter(z => z.from >= 1).sort((a, b) => a.from - b.from || a.to - b.to);
    const out: Zone[] = [];
    let at = 1;
    for (const z of given) {
      // a place can have two routes out — through, or the play-off for the ones who miss it. The
      // first rule written for it is the one the table reads, so a later one over the same places
      // is left alone rather than pushed down onto places it says nothing about.
      if (z.from < at) continue;
      const from = z.from;
      const to = Math.min(Math.max(from, z.to), size);
      if (from > to) continue;
      if (from > at) out.push(this.plain(at, from - 1));
      out.push({
        kind: z.kind, colour: COLOUR[z.kind] ?? COLOUR['out'], icon: ICON[z.kind] ?? ICON['out'],
        leads: z.leads, from, to, best: z.best,
      });
      at = to + 1;
    }
    if (at <= size) out.push(this.plain(at, size));
    return out;
  });

  private plain(from: number, to: number): Zone {
    return { kind: 'out', colour: COLOUR['out'], icon: ICON['out'], leads: 'Out', from, to, best: null };
  }

  private zoneAt(position: number) {
    const zones = this.zones();
    return zones.find(z => position >= z.from && position <= z.to) ?? zones[zones.length - 1] ?? this.plain(1, this.size());
  }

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

  /** The table read in bands: by what each place leads to, or group by group. */
  protected readonly bands = computed<Band[]>(() => {
    const mine = new Set(this.mine());
    const at = new Map(this.stage().table.map(r => [`${r.group}#${r.position}`, r]));
    const line = (row: ContStanding): Line => {
      const zone = this.zoneAt(row.position);
      // the nearer of the two lines his place sits between: whether he is holding a place or
      // chasing one is the whole of what a cup table has to say about him
      const above = zone.from - 1, below = zone.to + 1;
      const up = above >= 1 && (row.position - zone.from <= zone.to - row.position || below > this.size());
      const other = up ? at.get(`${row.group}#${above}`) : below <= this.size() ? at.get(`${row.group}#${below}`) : undefined;
      const by = other ? Math.abs(other.points - row.points) : 0;
      return {
        row, zone,
        grp: this.grouped() ? letter(row.group) : '',
        edge: false,
        form: this.form().get(row.clubId) ?? [],
        gap: other && by > 0 ? `${by}` : '',
        gapText: !other ? '' : by === 0 ? `level with ${nth(up ? above : below)}` : up ? `behind ${nth(above)}` : `clear of ${nth(below)}`,
        yours: mine.has(row.clubId),
      };
    };

    // a stage with no rules to read it by has nothing to band it into, so it stays a plain list
    if (this.byGroup() || this.zones().length < 2) {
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
    }

    const held = new Map<string, Line[]>();
    for (const row of this.stage().table) {
      const l = line(row);
      const key = `${l.zone.from}-${l.zone.to}-${l.zone.kind}`;
      held.set(key, [...(held.get(key) ?? []), l]);
    }
    const groups = new Set(this.stage().table.map(r => r.group)).size;
    return this.zones()
      .map(z => ({ z, rows: held.get(`${z.from}-${z.to}-${z.kind}`) ?? [] }))
      .filter(b => b.rows.length > 0)
      .sort((a, b) => (ORDER.indexOf(a.z.kind) + 1 || 9) - (ORDER.indexOf(b.z.kind) + 1 || 9) || a.z.from - b.z.from)
      .map(({ z, rows }) => ({
        key: `${z.from}-${z.to}-${z.kind}`,
        title: title(z),
        of: places(z, groups),
        colour: z.colour,
        rows: rows.sort((a, b) =>
          a.row.position - b.row.position || b.row.points - a.row.points ||
          (b.row.goalsFor - b.row.goalsAgainst) - (a.row.goalsFor - a.row.goalsAgainst) || b.row.goalsFor - a.row.goalsFor),
      }));
  });

  /** The key under the table: each zone, its places and where they lead. */
  protected readonly key = computed(() => this.zones().map(z => ({
    colour: z.colour, leads: z.leads,
    places: z.from === z.to ? nth(z.from) : `${z.from}–${z.to}`,
  })));

  /**
   * What the chip says: the competition a place leads to, not the round of it. The band over the
   * row has already said the round, and a chip that reads "Sudamericana · Knockout round
   * play-offs" on every row of a zone is a column of text where a label would do.
   */
  protected chip(z: Zone) {
    const at = z.leads.indexOf(' · ');
    return at > 0 ? z.leads.slice(0, at) : z.leads;
  }

  protected diff(r: ContStanding) {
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

/** What a band says it is: "Through to the last sixteen", "Dropping into the Europa League". */
function title(z: Zone) {
  switch (z.kind) {
    case 'through': return `Through to ${z.leads}`;
    case 'playoff': return `Into ${z.leads}`;
    case 'drop': return `Dropping into ${z.leads}`;
    default: return 'Going out';
  }
}

/** How many places a band is worth, and which they are: "16 places · 1st and 2nd of each group". */
function places(z: Zone, groups: number) {
  const run = z.from === z.to ? nth(z.from)
    : z.to === z.from + 1 ? `${nth(z.from)} and ${nth(z.to)}`
      : `${nth(z.from)}–${nth(z.to)}`;
  const best = z.best ? ` · best ${z.best}` : '';
  if (groups < 2) return `${run}${best}`;
  return `${z.best ?? (z.to - z.from + 1) * groups} places · ${run} of each group${best}`;
}
