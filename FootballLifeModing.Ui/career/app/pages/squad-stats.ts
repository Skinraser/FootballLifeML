import { Component, computed, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { SquadDetailRow, SquadRow } from '../core/models';
import { BetweenJobs } from '../shared/between-jobs';
import { CareerPage } from '../shared/career-page';

/** A player's season: what the squad list knows about him, and what his matches recorded. */
interface StatLine {
  id: number;
  name: string;
  position: string;
  age: number;
  level: number;
  apps: number;
  minutes: number;
  rating: number | null;
  goals: number;
  assists: number;
  yellow: number;
  red: number;
  detail: SquadDetailRow | null;
}

/** One column of a table: its heading, how a line is read for it, and how the number is shown. */
interface StatColumn {
  key: string;
  label: string;
  title: string;
  value: (s: StatLine) => number | null;
  digits?: number;
  suffix?: string;
}

/** The minutes a rate needs behind it before it can lead its column: three full matches. */
const RATE_MINUTES = 270;

const per90 = (n: number | undefined, minutes: number) =>
  n === undefined || minutes <= 0 ? null : (n * 90) / minutes;

/** What every position is judged on first: whether he played, and how well. */
const COMMON: StatColumn[] = [
  { key: 'apps', label: 'Apps', title: 'Appearances', value: s => s.apps },
  { key: 'min', label: 'Mins', title: 'Minutes played', value: s => s.minutes },
  { key: 'rating', label: 'Rating', title: 'Average match rating', value: s => s.rating, digits: 2 },
];

/** And what he picked up for it. */
const DISCIPLINE: StatColumn[] = [
  { key: 'yc', label: 'YC', title: 'Yellow cards', value: s => s.yellow },
  { key: 'rc', label: 'RC', title: 'Red cards', value: s => s.red },
];

const GOALS: StatColumn = { key: 'goals', label: 'Goals', title: 'Goals', value: s => s.goals };
const ASSISTS: StatColumn = { key: 'ast', label: 'Ast', title: 'Assists', value: s => s.assists };
const PASSES90: StatColumn = { key: 'pas90', label: 'Pas/90', title: 'Passes per 90 minutes', value: s => s.detail?.passesPer90 ?? null, digits: 1 };
const PASSPC: StatColumn = { key: 'paspc', label: 'Pas %', title: 'Passes that found a team-mate', value: s => s.detail?.passAccuracy ?? null, digits: 0, suffix: '%' };
const KEYPASS: StatColumn = { key: 'key', label: 'Key', title: 'Key passes: a pass that made a shot', value: s => s.detail?.keyPasses ?? null };
const DUELS: StatColumn = { key: 'duel', label: 'Duel %', title: 'Duels won: how often he came out on top when he went in for the ball', value: s => s.detail?.duelsWon ?? null, digits: 0, suffix: '%' };
const DRIBBLES: StatColumn = { key: 'drb', label: 'Drb', title: 'Dribbles tried', value: s => s.detail?.dribbles ?? null };
const DRIBBLEPC: StatColumn = { key: 'drbpc', label: 'Drb %', title: 'Dribbles that beat his man', value: s => s.detail?.dribbleSuccess ?? null, digits: 0, suffix: '%' };
const SHOTS: StatColumn = { key: 'sh', label: 'Shots', title: 'Shots', value: s => s.detail?.shots ?? null };
const SHOTS90: StatColumn = { key: 'sh90', label: 'Sh/90', title: 'Shots per 90 minutes', value: s => s.detail?.shotsPer90 ?? null, digits: 1 };
const GOALS90: StatColumn = { key: 'g90', label: 'G/90', title: 'Goals per 90 minutes', value: s => per90(s.goals, s.minutes), digits: 2 };

/** The four position groups, and the numbers each is read by. */
const GROUPS: { key: string; name: string; colour: string; of: string[]; columns: StatColumn[] }[] = [
  {
    key: 'GK', name: 'Goalkeepers', colour: '#F5B83D', of: ['GK'],
    columns: [...COMMON,
      { key: 'sv', label: 'Saves', title: 'Saves', value: s => s.detail?.saves ?? null },
      { key: 'sv90', label: 'Sv/90', title: 'Saves per 90 minutes', value: s => per90(s.detail?.saves, s.minutes), digits: 1 },
      PASSES90, PASSPC, ...DISCIPLINE],
  },
  {
    key: 'DEF', name: 'Defenders', colour: '#5AA9FF', of: ['CB', 'LB', 'RB'],
    columns: [...COMMON, DUELS, PASSES90, PASSPC, KEYPASS, GOALS, ASSISTS, ...DISCIPLINE],
  },
  {
    key: 'MID', name: 'Midfielders', colour: '#3DD9C1', of: ['DMF', 'CMF', 'LMF', 'RMF', 'AMF'],
    columns: [...COMMON, PASSES90, PASSPC, KEYPASS, DUELS, DRIBBLES, DRIBBLEPC, SHOTS, GOALS, ASSISTS, ...DISCIPLINE],
  },
  {
    key: 'ATT', name: 'Forwards', colour: '#FF8C97', of: ['LWF', 'RWF', 'SS', 'CF'],
    columns: [...COMMON, GOALS, GOALS90, ASSISTS, SHOTS, SHOTS90, KEYPASS, DRIBBLES, DRIBBLEPC, ...DISCIPLINE],
  },
];

/**
 * Your squad's season in numbers, one position at a time (docs/match-detail.md): a goalkeeper
 * is read by his saves, a defender by his duels and his passing, a midfielder by his passing and a
 * forward by his shots — so each group gets the columns that say something about it. Click a
 * heading to sort by it; click it again to turn the order round.
 */
@Component({
  selector: 'fl-squad-stats',
  imports: [BetweenJobs, RouterLink],
  template: `
    <div class="stats-screen">
      @if (state.info()?.managing === false) {
        <fl-between-jobs what="The squad's statistics" />
      } @else {
        <section class="panel head-panel">
          <div class="who">
            <div class="k">Squad · {{ season() }}</div>
            <h1 class="h">Statistics</h1>
            <p class="muted">Every player's season by position. Per-90 numbers are read against the minutes he
              has actually played; a dash is a match stat nobody has recorded for him yet.</p>
          </div>
          <div class="segs" role="group" aria-label="Position">
            @for (g of groups; track g.key; let i = $index) {
              <button class="seg" [class.on]="tab() === i" [attr.aria-pressed]="tab() === i" (click)="selectTab(i)">
                <i [style.background]="g.colour"></i>{{ g.name }}<small>{{ counts()[i] }}</small>
              </button>
            }
          </div>
          <a class="back" routerLink="/squad">Depth chart</a>
        </section>

        <section class="panel table-panel">
          <div class="scroll">
            <table>
              <thead>
                <tr>
                  <th class="name" (click)="sortBy('name')" [class.on]="sort().key === 'name'">Player{{ arrow('name') }}</th>
                  <th class="pos">Pos</th>
                  <th class="num" (click)="sortBy('age')" [class.on]="sort().key === 'age'" title="Age">Age{{ arrow('age') }}</th>
                  <th class="num" (click)="sortBy('ovr')" [class.on]="sort().key === 'ovr'" title="Level">Ovr{{ arrow('ovr') }}</th>
                  @for (c of group().columns; track c.key) {
                    <th class="num" [title]="c.title" (click)="sortBy(c.key)" [class.on]="sort().key === c.key">{{ c.label }}{{ arrow(c.key) }}</th>
                  }
                </tr>
              </thead>
              <tbody>
                @for (s of lines(); track s.id) {
                  <tr [class.idle]="s.minutes === 0">
                    <td class="name"><span class="dot" [style.background]="group().colour"></span>{{ s.name }}</td>
                    <td class="pos">{{ s.position }}</td>
                    <td class="num">{{ s.age }}</td>
                    <td class="num strong">{{ s.level }}</td>
                    @for (c of group().columns; track c.key) {
                      <td class="num" [class.best]="isBest(c, s)">{{ show(c, s) }}</td>
                    }
                  </tr>
                } @empty {
                  <tr><td class="empty-state" [attr.colspan]="group().columns.length + 4">Nobody in the squad plays here.</td></tr>
                }
              </tbody>
              @if (lines().length > 0) {
                <tfoot>
                  <tr>
                    <td class="name">Group total</td><td></td><td></td><td></td>
                    @for (c of group().columns; track c.key) { <td class="num">{{ total(c) }}</td> }
                  </tr>
                </tfoot>
              }
            </table>
          </div>
        </section>
      }
    </div>
  `,
  styles: `
    /* the content area grows to fit what is in it, and a table this wide would push the whole
       shell past the window; sized from outside, the table scrolls inside its panel instead */
    :host { display: block; min-width: 0; height: 100%; contain: inline-size; }
    .stats-screen { display: flex; flex-direction: column; gap: 18px; height: 100%; min-height: 0; min-width: 0; }
    .k { font: 600 11px var(--body-font); letter-spacing: .16em; text-transform: uppercase; color: var(--muted); }
    .h { font: 700 40px/1 var(--heading); margin: 6px 0 0; }
    .muted { color: var(--faint); font-size: 12px; }

    .head-panel { flex: none; flex-direction: row; flex-wrap: wrap; gap: 14px 24px; padding: 16px 18px; align-items: center; min-width: 0; }
    .who { flex: 1 1 320px; min-width: 0; }
    .who .muted { margin: 8px 0 0; max-width: 620px; }
    .segs { display: flex; gap: 4px; padding: 4px; border-radius: 12px; background: rgba(255, 255, 255, .04); flex: none; }
    .seg { display: flex; align-items: center; gap: 8px; font: 600 12px var(--body-font); padding: 8px 14px; border: 0;
      border-radius: 9px; cursor: pointer; background: transparent; color: var(--muted); }
    .seg i { width: 8px; height: 8px; border-radius: 50%; }
    .seg small { font-size: 11px; opacity: .7; }
    .seg.on { background: var(--accent); color: #1A1205; }
    .back { flex: none; font: 600 12px var(--body-font); color: var(--muted); text-decoration: none; padding: 8px 12px;
      border: 1px solid var(--line-strong); border-radius: 9px; }
    .back:hover { color: var(--text); }

    .table-panel { flex: 1; min-height: 0; min-width: 0; padding: 0; overflow: hidden; }
    .scroll { height: 100%; width: 100%; overflow: auto; }
    table { width: 100%; border-collapse: separate; border-spacing: 0; font-size: 13px; font-variant-numeric: tabular-nums; }
    th { position: sticky; top: 0; z-index: 1; background: var(--card-face, #121a2c); text-align: left; padding: 12px 10px;
      font: italic 800 11px 'Barlow', sans-serif; letter-spacing: .1em; text-transform: uppercase; color: var(--accent);
      border-bottom: 2px solid var(--warning); white-space: nowrap; cursor: pointer; user-select: none; }
    th.pos { cursor: default; }
    th.on { color: var(--text); }
    td { padding: 9px 10px; border-bottom: 1px solid var(--row-line, rgba(255, 255, 255, .06)); white-space: nowrap; }
    .num { text-align: right; }
    td.name { font-weight: 600; }
    td.pos { color: var(--faint); font-size: 12px; }
    td.strong { font-weight: 700; }
    td.best { color: var(--good); font-weight: 700; }
    tr.idle td { color: var(--faint); }
    tbody tr:hover td { background: rgba(255, 255, 255, .03); }
    .dot { display: inline-block; width: 7px; height: 7px; border-radius: 50%; margin-right: 9px; vertical-align: middle; }
    tfoot td { position: sticky; bottom: 0; background: var(--card-face, #121a2c); font-weight: 700; color: var(--muted);
      border-top: 1px solid var(--line-strong); border-bottom: 0; }
    .empty-state { text-align: center; padding: 30px; }
  `,
})
export class SquadStatsPage extends CareerPage {
  protected override readonly tabs = GROUPS.map(g => g.name);
  protected override readonly hints = 'LT / RT Positions';
  protected readonly groups = GROUPS;

  private readonly rows = signal<SquadRow[]>([]);
  private readonly detail = signal<SquadDetailRow[]>([]);
  /** The column the table is sorted by, and which way; minutes first, most first. */
  protected readonly sort = signal<{ key: string; desc: boolean }>({ key: 'min', desc: true });

  protected readonly group = computed(() => GROUPS[this.tab()] ?? GROUPS[0]);
  protected readonly season = computed(() => this.state.info()?.season ?? '');

  private readonly all = computed<StatLine[]>(() => {
    const detail = new Map(this.detail().map(d => [d.playerId, d]));
    return this.rows().map(r => ({
      id: r.id, name: r.name, position: r.position, age: r.age, level: r.level, apps: r.apps,
      minutes: r.minutes, rating: r.rating, goals: r.goals, assists: r.assists, yellow: r.yellow, red: r.red,
      detail: detail.get(r.id) ?? null,
    }));
  });

  protected readonly counts = computed(() => GROUPS.map(g => this.all().filter(s => g.of.includes(s.position)).length));

  protected readonly lines = computed(() => {
    const g = this.group();
    const { key, desc } = this.sort();
    const column = g.columns.find(c => c.key === key);
    const read = (s: StatLine): number | string | null =>
      key === 'name' ? s.name : key === 'age' ? s.age : key === 'ovr' ? s.level : column ? column.value(s) : s.minutes;
    return this.all()
      .filter(s => g.of.includes(s.position))
      .sort((a, b) => {
        const x = read(a), y = read(b);
        // a stat nobody has is always last, whichever way the column runs
        if (x === null || y === null) return x === null ? (y === null ? 0 : 1) : -1;
        const order = typeof x === 'string' ? x.localeCompare(String(y)) : x - (y as number);
        return (desc ? -order : order) || b.minutes - a.minutes;
      });
  });

  protected sortBy(key: string) {
    this.sort.update(s => (s.key === key ? { key, desc: !s.desc } : { key, desc: key !== 'name' }));
  }

  protected arrow(key: string): string {
    const s = this.sort();
    return s.key === key ? (s.desc ? ' ▾' : ' ▴') : '';
  }

  protected show(c: StatColumn, s: StatLine): string {
    const v = c.value(s);
    if (v === null || v === undefined) return '–';
    return (c.digits !== undefined ? v.toFixed(c.digits) : String(v)) + (c.suffix ?? '');
  }

  /**
   * The group's leader in a column, marked so he stands out. A rate — a percentage, a per-90, a
   * rating — only counts for a man with three full matches behind it: a substitute who won his
   * one duel in twenty minutes has not out-defended the man who has played every game.
   */
  protected isBest(c: StatColumn, s: StatLine): boolean {
    if (c.key === 'yc' || c.key === 'rc') return false;
    const enough = (x: StatLine) => x.minutes >= (c.digits !== undefined ? RATE_MINUTES : 1);
    if (!enough(s)) return false;
    const v = c.value(s);
    if (v === null || v <= 0) return false;
    return this.lines().filter(enough).every(x => (c.value(x) ?? -Infinity) <= v);
  }

  /** The group's total for a count, or its average for a rate; percentages and ratings are averaged over the men who have them. */
  protected total(c: StatColumn): string {
    const values = this.lines().map(c.value).filter((v): v is number => v !== null);
    if (values.length === 0) return '–';
    const rate = c.digits !== undefined;
    const n = rate ? values.reduce((a, b) => a + b, 0) / values.length : values.reduce((a, b) => a + b, 0);
    return (rate ? n.toFixed(c.digits) : String(n)) + (c.suffix ?? '');
  }

  protected override selectTab(i: number) {
    this.tab.set(i);
  }

  protected async load() {
    const [rows, detail] = await Promise.all([this.api.squad(), this.api.squadDetail().catch(() => [])]);
    this.rows.set(rows);
    this.detail.set(detail);
  }
}
