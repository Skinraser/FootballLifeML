import { Component, computed, inject, input, output } from '@angular/core';
import { Router } from '@angular/router';
import { Crest } from '@ui/shared/crest';
import { PlaceMark, StandingRow } from '../core/models';
import { TeamLink } from './team-link';
import { listKey } from './pad-list';

/** What a place can lead to, in the order a row shows them and a zone takes its colour from. */
const MOVES = ['promotion', 'playoff-up', 'playoff', 'playoff-down', 'relegation', 'group'];
/** Continental competitions take these in turn, in the order the table first meets them. */
export const CONTINENTAL = ['#60a5fa', '#a78bfa', '#2dd4bf', '#f472b6', '#38bdf8', '#c084fc'];
export const MOVE_COLOUR: Record<string, string> = {
  promotion: '#34d399', 'playoff-up': '#a3e635', playoff: '#fbbf24', 'playoff-down': '#fb923c',
  relegation: '#f87171', group: '#94a3b8',
};
const MOVE_ICON: Record<string, string> = {
  promotion: '▲', 'playoff-up': '⇡', playoff: '⇅', 'playoff-down': '⇣', relegation: '▼', group: '◆',
};
const MOVE_CHIP: Record<string, string> = {
  'playoff-up': 'Promotion play-off', playoff: 'Play-off', 'playoff-down': 'Relegation play-off',
};

/** A mark's kind as the table draws it: a play-off split by which way it can move the club. */
function kindOf(m: PlaceMark) {
  return m.kind === 'playoff' && m.way ? `playoff-${m.way}` : m.kind;
}

/** One thing a place leads to, as a row and the key under the table show it. */
interface Zone { key: string; kind: string; colour: string; chip: string; icon: string; label: string; tip: string }

interface Line { row: StandingRow; nth: number; zones: Zone[]; main: Zone | null; edge: boolean; groupHead: string | null }

/**
 * A league table that says what each place is worth. Each zone (the Champions League places,
 * promotion, the play-off, relegation) has its own colour: a stripe down the row's edge, a light
 * wash over it and a line where it begins, and a chip in the last column that names where the
 * place leads ("▲ Liga 1", "⇅ Play-off"). The key underneath names every zone and its places.
 * Your club's row is picked out in the accent colour.
 */
@Component({
  selector: 'fl-standings',
  imports: [Crest, TeamLink],
  template: `
    <div class="wrap">
      <table>
        <thead>
          <tr>
            <th class="pos">#</th>
            <th class="club">Club</th>
            <th>P</th><th>W</th><th>D</th><th>L</th>
            <th class="wide">GF</th><th class="wide">GA</th><th>GD</th>
            <th class="pts">Pts</th>
            @if (showForm()) { <th class="recent">Form</th> }
            @if (hasZones()) { <th class="ahead">Next season</th> }
          </tr>
        </thead>
        <tbody [attr.data-pad-list]="pad() ? '' : null">
          @for (l of lines(); track l.row.clubId) {
            @if (l.groupHead) {
              <tr class="group-head"><td [attr.colspan]="span()">{{ l.groupHead }}</td></tr>
            }
            <tr [class.yours]="l.row.yours" [class.edge]="l.edge" [class.zoned]="l.main"
                [style.--zone]="l.main?.colour ?? null" (click)="open.emit(l.row.clubId)"
                [attr.tabindex]="pad() ? 0 : null" [attr.data-pad-row]="pad() ? '' : null"
                (keydown)="pad() && listKey($event)" (keydown.enter)="pad() && openClub(l.row.clubId, $event)">
              <td class="pos"><span class="num">{{ l.nth }}</span></td>
              <td class="club"><span class="club-in">
                <fl-crest kind="clubs" [id]="l.row.clubId" [flTeam]="pad() ? null : l.row.clubId" [name]="l.row.club" />
                <span class="name" [title]="l.row.club" [flTeam]="pad() ? null : l.row.clubId">{{ l.row.club }}</span>
              </span></td>
              <td>{{ l.row.played }}</td>
              <td class="soft">{{ l.row.won }}</td><td class="soft">{{ l.row.drawn }}</td><td class="soft">{{ l.row.lost }}</td>
              <td class="soft wide">{{ l.row.goalsFor }}</td><td class="soft wide">{{ l.row.goalsAgainst }}</td>
              <td [class.plus]="l.row.goalsFor > l.row.goalsAgainst" [class.minus]="l.row.goalsFor < l.row.goalsAgainst">{{ diff(l.row) }}</td>
              <td class="pts">{{ l.row.points }}</td>
              @if (showForm()) {
                <td class="recent"><span class="dots">
                  @for (r of formOf(l.row); track $index) { <i [class]="r" [title]="formWord(r)">{{ r }}</i> }
                </span></td>
              }
              @if (hasZones()) {
                <td class="ahead">
                  @for (z of l.zones; track z.key) {
                    <span class="chip" [style.--zone]="z.colour" [title]="z.tip"><b>{{ z.icon }}</b>{{ z.chip }}</span>
                  }
                </td>
              }
            </tr>
          }
        </tbody>
      </table>
      @if (!rows().length) { <p class="empty">{{ emptyText() }}</p> }
    </div>
    @if (key().length) {
      <div class="key">
        @for (z of key(); track z.key) {
          <span class="item" [style.--zone]="z.colour">
            <i></i><b>{{ z.places }}</b>{{ z.label }}
          </span>
        }
      </div>
    }
  `,
  styles: `
    :host { display: flex; flex-direction: column; min-height: 0; flex: 1; }
    .wrap { overflow: auto; min-height: 0; flex: 1; }
    table { width: 100%; border-collapse: separate; border-spacing: 0; font-size: 14px; font-variant-numeric: tabular-nums; }
    thead th {
      position: sticky; top: 0; z-index: 1; background: var(--panel, #141922);
      font: 600 11px var(--body-font); text-transform: uppercase; letter-spacing: .07em; color: var(--faint);
      padding: 6px 8px 8px; text-align: center; border-bottom: 1px solid var(--line);
    }
    thead th.club, thead th.ahead { text-align: left; }
    td { padding: 0 8px; height: 40px; text-align: center; border-bottom: 1px solid rgba(255, 255, 255, .04); }
    tbody tr { cursor: default; transition: background .12s; }
    tbody tr:hover td { background: var(--hover); }
    /* a zone: a stripe down the left edge, a light wash, and a line where it begins */
    tr.zoned td { background: color-mix(in srgb, var(--zone) 7%, transparent); }
    tr.zoned td.pos { box-shadow: inset 4px 0 0 var(--zone); }
    tr.edge td { border-top: 1px solid color-mix(in srgb, var(--zone, var(--line-strong)) 55%, transparent); }
    tr.edge:not(.zoned) td { border-top-color: var(--line-strong); }
    tr.yours td { background: var(--accent-soft); }
    /* a row the pad is on: the whole row ringed in the accent */
    tbody tr:focus { outline: none; }
    tbody tr:focus td { background: rgba(245, 184, 61, .14); box-shadow: inset 0 1px 0 var(--accent), inset 0 -1px 0 var(--accent); }
    tbody tr:focus td:first-child { box-shadow: inset 2px 0 0 var(--accent), inset 0 1px 0 var(--accent), inset 0 -1px 0 var(--accent); }
    tbody tr:focus td:last-child { box-shadow: inset -2px 0 0 var(--accent), inset 0 1px 0 var(--accent), inset 0 -1px 0 var(--accent); }
    tbody tr[tabindex] { cursor: pointer; }
    tr.yours td.club .name { color: var(--accent); font-weight: 700; }
    td.pos { width: 44px; }
    .num { display: inline-grid; place-items: center; min-width: 26px; height: 24px; border-radius: 7px;
      font: 700 14px var(--heading); color: var(--muted); }
    tr.zoned .num { color: var(--zone); background: color-mix(in srgb, var(--zone) 14%, transparent); }
    td.club { text-align: left; min-width: 200px; }
    .club-in { display: flex; align-items: center; gap: 10px; }
    td.club fl-crest { --crest-size: 22px; flex: none; }
    td.club .name { font-weight: 600; white-space: nowrap; }
    td.soft { color: var(--muted); }
    td.plus { color: var(--win); } td.minus { color: var(--loss); }
    td.pts, th.pts { font: 700 16px var(--heading); width: 48px; }
    th.pts { font: 600 11px var(--body-font); }
    td.recent, th.recent { width: 128px; min-width: 128px; }
    .dots { display: flex; align-items: center; gap: 3px; }
    .dots i { width: 18px; height: 18px; border-radius: 5px; display: grid; place-items: center; font: 600 10px var(--body-font);
      font-style: normal; color: #0b0e13; }
    .dots i.W { background: var(--win); } .dots i.D { background: var(--draw); } .dots i.L { background: var(--loss); }
    td.ahead { text-align: left; white-space: nowrap; }
    .chip { display: inline-flex; align-items: center; gap: 5px; margin-right: 6px; padding: 3px 9px 3px 7px; border-radius: 999px;
      font: 600 12px var(--body-font); color: var(--zone); background: color-mix(in srgb, var(--zone) 15%, transparent);
      border: 1px solid color-mix(in srgb, var(--zone) 40%, transparent); }
    .chip b { font-size: 11px; }
    tr.group-head td { height: 30px; text-align: left; font: 700 12px var(--heading); text-transform: uppercase; letter-spacing: .08em;
      color: var(--muted); background: var(--panel-2, rgba(255,255,255,.03)); }
    .empty { padding: 24px; opacity: .7; }
    .key { display: flex; flex-wrap: wrap; gap: 8px 10px; padding: 12px 2px 2px; }
    .key .item { display: inline-flex; align-items: center; gap: 8px; padding: 5px 12px 5px 8px; border-radius: 10px;
      font-size: 12.5px; color: var(--text); background: color-mix(in srgb, var(--zone) 9%, transparent);
      border: 1px solid color-mix(in srgb, var(--zone) 28%, transparent); }
    .key i { width: 4px; height: 16px; border-radius: 2px; background: var(--zone); }
    .key b { font: 700 13px var(--heading); color: var(--zone); }
    @media (max-width: 900px) { th.wide, td.wide, th.recent, td.recent { display: none; } }
  `,
})
export class Standings {
  readonly rows = input.required<StandingRow[]>();
  /** The places of this very table (a group's marks only when that group is shown). */
  readonly marks = input<PlaceMark[]>([]);
  readonly showForm = input(true);
  /** A table over several groups: a heading over each group's first row. */
  readonly grouped = input(false);
  readonly emptyText = input('This league has played nothing yet.');
  readonly open = output<number>();
  /** Rows the pad walks (▲ ▼), A opening the club, rather than names that are links one by one. */
  readonly pad = input(false);
  protected readonly listKey = listKey;
  private readonly router = inject(Router);

  protected openClub(id: number, e: Event) {
    if (id <= 0) return;
    e.preventDefault();
    void this.router.navigate(['/team'], { queryParams: { id } });
  }

  /**
   * The marks that belong to the rows on show. A place is read off the table that settles it, so
   * a season that splits marks Europe on its championship group and not on the regular phase that
   * only decided who went into which group. While the league is still one table, the rows carry
   * no group and only the league's own marks — which group each place carries into — are shown.
   */
  private readonly shown = computed(() => {
    const groups = new Set(this.rows().map(r => key(r.group)));
    return this.marks().filter(m => groups.has(key(m.group)));
  });

  /** Every zone of the table, coloured: moves by kind, continental competitions in the order met. */
  private readonly zones = computed(() => {
    const byKey = new Map<string, Zone>();
    let continental = 0;
    const ordered = [...this.shown()].sort((a, b) => this.rank(a) - this.rank(b) || a.position - b.position);
    for (const m of ordered) {
      const key = m.label;
      if (byKey.has(key)) continue;
      const kind = kindOf(m);
      const move = MOVES.includes(kind);
      byKey.set(key, {
        key, kind,
        colour: move ? MOVE_COLOUR[kind] : CONTINENTAL[continental++ % CONTINENTAL.length],
        icon: MOVE_ICON[kind] ?? '★',
        chip: MOVE_CHIP[kind] ?? (kind === 'group' ? m.short : move ? m.competition : m.short),
        label: m.label,
        tip: m.stage ? `${m.label} · ${m.stage}` : m.label,
      });
    }
    return byKey;
  });

  /** Continental places first, then promotion, the play-off, relegation and the groups of a split. */
  private rank(m: PlaceMark) {
    const at = MOVES.indexOf(kindOf(m));
    return at < 0 ? -1 : at;
  }

  protected readonly hasZones = computed(() => this.shown().length > 0);
  protected readonly span = computed(() => 10 + (this.showForm() ? 1 : 0) + (this.hasZones() ? 1 : 0));

  protected readonly lines = computed<Line[]>(() => {
    // a place belongs to one table: its group's, or the league's own. 4th of a relegation group
    // is not 4th of the league, so the two are kept apart by the group as well as the position
    const at = new Map<string, Zone[]>();
    for (const m of this.shown()) {
      const z = this.zones().get(m.label);
      if (!z) continue;
      const where = `${key(m.group)}#${m.position}`;
      const list = at.get(where) ?? [];
      if (!list.includes(z)) list.push(z);
      at.set(where, list);
    }
    let last: string | null = null;
    let lastGroup: string | null | undefined = undefined;
    const seen = new Map<string, number>();
    return this.rows().map((row, i) => {
      // a group's table is numbered from its own first row, so the first club of a relegation
      // group is its 1st even where the league's own table has it 7th, and that is the number
      // its marks are written against
      const nth = (seen.get(key(row.group)) ?? 0) + 1;
      seen.set(key(row.group), nth);
      const zones = (at.get(`${key(row.group)}#${row.group ? nth : row.position}`) ?? []).sort((a, b) => this.rankZone(a) - this.rankZone(b));
      const main = zones[0] ?? null;
      const groupHead = this.grouped() && row.group !== lastGroup && row.group ? row.group : null;
      lastGroup = row.group;
      // a line where a zone begins or ends, so the table reads in its bands
      const edge = i > 0 && (main?.key ?? null) !== last && !groupHead;
      last = main?.key ?? null;
      return { row, nth: row.group ? nth : row.position, zones, main, edge, groupHead };
    });
  });

  private rankZone(z: Zone) {
    const at = MOVES.indexOf(z.kind);
    return at < 0 ? -1 : at;
  }

  /** The key under the table: each zone with its places run together ("1–4", "7, 9"). */
  protected readonly key = computed(() => {
    const places = new Map<string, number[]>();
    for (const m of this.shown()) places.set(m.label, [...(places.get(m.label) ?? []), m.position]);
    return [...this.zones().values()].map(z => ({ ...z, places: runs([...new Set(places.get(z.key) ?? [])].sort((a, b) => a - b)) }));
  });

  protected diff(r: StandingRow) {
    const d = r.goalsFor - r.goalsAgainst;
    return d > 0 ? `+${d}` : `${d}`;
  }

  protected formOf(r: StandingRow) {
    return (r.form ?? '').split('').filter(c => c === 'W' || c === 'D' || c === 'L');
  }

  protected formWord(r: string) {
    return r === 'W' ? 'Win' : r === 'D' ? 'Draw' : 'Defeat';
  }
}

/** 1, 2, 3, 4, 7 → "1–4, 7". */
/**
 * A table's own name for itself: a group's, or the empty name a league before its split has. Two
 * groups named alike but for their case are still two tables — Moldova's Super Liga has a
 * "Relegation group" and its Liga 1 a "Relegation Group" — so only the spaces around a name go.
 */
function key(group: string | null | undefined) {
  return (group ?? '').trim();
}

function runs(places: number[]) {
  const out: string[] = [];
  let from = places[0], to = places[0];
  for (const p of places.slice(1)) {
    if (p === to + 1) { to = p; continue; }
    out.push(from === to ? `${from}` : `${from}–${to}`);
    from = to = p;
  }
  if (places.length) out.push(from === to ? `${from}` : `${from}–${to}`);
  return out.join(', ');
}
