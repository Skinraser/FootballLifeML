import { Component, Directive, HostListener, Injectable, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { Location } from '@angular/common';
import { Router } from '@angular/router';
import { CareerApi } from '../../core/career-api';
import { CareerState } from '../../core/career-state';
import { money } from '../../core/format';
import { Finances, SavedSearch, SearchOption, SearchOptions, SearchQuery, SearchResult, SquadNeed } from '../../core/models';
import { CareerPage } from '../../shared/career-page';

// Transfers on a pad (docs/mockups/transfers-gamepad.html): the one screen that held the tabs, the
// money, the squad's gaps, forty filters, a ten-column list and a player card is now a run of
// screens, each asking one thing. A goes a step deeper, B comes back a step, X does the step's main
// thing and Y its second; the budget and the wage room stand in the bar over every one of them.

/** A fresh search: the best fit first, a hundred to a page. */
export const NEW_QUERY: SearchQuery = { sort: 'fit', page: 0, pageSize: 100 };

/** "worth €1m–€5m", as the filters and the results name the value asked for; empty when none is. */
export function worthLabel(q: SearchQuery): string {
  const { minValue: from, maxValue: to } = q;
  return from && to ? `worth ${money(from)}–${money(to)}` : from ? `worth ${money(from)}+` : to ? `worth ≤ ${money(to)}` : '';
}

/** What a hole in the squad searches for: men for that place who would come and you can pay for. */
export function needQuery(n: SquadNeed): SearchQuery {
  return { ...NEW_QUERY, positions: [n.position], willing: true, affordable: true, maxAge: n.kind === 'age' ? 29 : null };
}

/**
 * What the steps share, so that B lands you where you were: the search being refined, the list it
 * found and the row you were on, and the lists the filters choose from.
 */
@Injectable({ providedIn: 'root' })
export class TransferFlow {
  private readonly api = inject(CareerApi);

  readonly query = signal<SearchQuery>(NEW_QUERY);
  /** What the search started from, for the bar: "A back-up keeper", "Free agents", "Your search". */
  readonly title = signal('Your search');
  readonly result = signal<SearchResult | null>(null);
  /** The row the results were on. */
  readonly focused = signal<number | null>(null);
  /** The players a profile steps through with Previous / Next: the list it was opened from. */
  readonly list = signal<number[]>([]);
  readonly options = signal<SearchOptions | null>(null);
  readonly saved = signal<SavedSearch[]>([]);
  readonly needs = signal<SquadNeed[]>([]);

  start(title: string, query: SearchQuery) {
    this.title.set(title);
    this.query.set({ ...NEW_QUERY, ...query, page: 0 });
    this.result.set(null);
    this.focused.set(null);
  }

  set(patch: Partial<SearchQuery>) {
    this.query.set({ ...this.query(), ...patch, page: 0 });
  }

  /** The clubs of the league last picked from, for the club filter and its name. */
  private readonly clubs = signal<{ league: number; list: SearchOption[] } | null>(null);
  readonly clubName = computed(() => this.clubs()?.list.find(c => c.id === this.query().club)?.name ?? null);

  async clubsOf(league: number): Promise<SearchOption[]> {
    const now = this.clubs();
    if (now?.league === league) return now.list;
    const list = await this.api.searchClubs(league);
    this.clubs.set({ league, list });
    return list;
  }

  async loadLists() {
    // a saved search brings a club back by its number: its name is read with its league's
    const { club, league } = this.query();
    if (club != null && league != null) await this.clubsOf(league).catch(() => []);
    const [options, saved, needs] = await Promise.all([
      this.options() ? Promise.resolve(this.options()!) : this.api.searchOptions(),
      this.api.savedSearches(), this.api.squadNeeds().catch(() => []),
    ]);
    this.options.set(options);
    this.saved.set(saved);
    this.needs.set(needs);
  }

  /** How many a query finds, without reading the rows. */
  async count(q: SearchQuery): Promise<number> {
    const r = await this.api.find({ ...q, page: 0, pageSize: 1 });
    return r.total;
  }
}

/**
 * A step of the run: B goes back to wherever you came from (or to the step above, when the screen
 * was opened straight from a message), unless the step has somewhere nearer to go first, like out
 * of a filter group to its row.
 */
@Directive()
export abstract class TransferStep extends CareerPage {
  protected readonly router = inject(Router);
  protected readonly location = inject(Location);
  protected readonly flow = inject(TransferFlow);
  protected readonly money = money;
  /** Where B goes when there is no step to go back to. */
  protected readonly up: string | null = '/transfers';

  @HostListener('document:keydown.escape', ['$event'])
  protected escape(e: Event) {
    if (document.querySelector('.cdk-overlay-pane')) return;
    if (this.backInside()) { e.preventDefault(); return; }
    if (this.up === null) return;
    e.preventDefault();
    this.back();
  }

  /** B somewhere nearer than the step before; true when it was used. */
  protected backInside(): boolean { return false; }

  protected back() {
    if (this.router.lastSuccessfulNavigation()?.previousNavigation) this.location.back();
    else void this.router.navigateByUrl(this.up ?? '/transfers');
  }

  /** Puts the pad on the screen's first thing, once it is drawn. */
  protected focus(selector: string) {
    setTimeout(() => {
      const el = document.querySelector<HTMLElement>(`.tx ${selector}`);
      if (el && !el.closest('.tx')?.contains(document.activeElement)) el.focus();
      else if (el && document.activeElement === document.body) el.focus();
    }, 40);
  }
}

/** The bar over every step: where you are, the window, and the money a signing depends on. */
@Component({
  selector: 'fl-tx-bar',
  template: `
    <header class="tx-bar">
      <nav class="crumbs" aria-label="Where you are">
        @for (c of crumbs(); track $index; let last = $last) {
          @if (last) { <b>{{ c }}</b> } @else { <span>{{ c }}</span><i>›</i> }
        }
      </nav>
      <ng-content />
      <span class="window" [class.shut]="!state.info()?.window">{{ state.info()?.window ?? 'Window closed' }}</span>
      <div class="money">
        <div><small>Budget</small><b class="gold">{{ money(purse()?.transferBudget) }}</b></div>
        <div><small>Wage room</small><b class="blue">{{ room() }}<i>/wk</i></b></div>
      </div>
    </header>
  `,
  styles: `
    .tx-bar { display: flex; align-items: center; gap: 16px; min-height: 52px; padding: 0 4px 10px; border-bottom: 1px solid var(--line); }
    .crumbs { display: flex; align-items: baseline; gap: 9px; min-width: 0; font: 600 15px var(--heading); color: var(--faint); }
    .crumbs b { font: 800 26px/1 var(--heading); color: var(--text); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .crumbs span { white-space: nowrap; }
    .crumbs i { font-style: normal; opacity: .55; }
    .window { margin-left: auto; padding: 5px 12px; border-radius: 999px; background: var(--good-soft); color: var(--good); font: 600 12px var(--body-font); white-space: nowrap; }
    .window.shut { background: var(--warning-soft); color: var(--warning); }
    .money { display: flex; gap: 22px; }
    .money div { display: flex; flex-direction: column; align-items: flex-end; }
    .money small { font: 600 9.5px var(--body-font); letter-spacing: .14em; text-transform: uppercase; color: var(--faint); }
    .money b { font: 700 20px/1.1 var(--heading); white-space: nowrap; }
    .money b i { font: 500 11px var(--body-font); font-style: normal; color: var(--faint); margin-left: 2px; }
    .gold { color: var(--accent); } .blue { color: var(--info); }
  `,
})
export class TxBar {
  protected readonly state = inject(CareerState);
  private readonly api = inject(CareerApi);
  readonly crumbs = input<string[]>([]);
  protected readonly purse = signal<Finances | null>(null);
  protected readonly money = money;
  protected readonly room = computed(() => {
    const p = this.purse();
    return p ? money(Math.max(0, p.wageBudget - p.wageBill)) : '';
  });

  constructor() {
    effect(() => {
      this.state.version();
      untracked(() => void this.api.home().then(h => this.purse.set(h.finances)).catch(() => {}));
    });
  }
}

// the stepper and its money ladder are shared with the squad's screens (shared/stepper.ts)
export { Stepper, moneyLadder, stepFor } from '../../shared/stepper';

/** The look every step shares: the frame, cards, the gold focus, big readable rows. */
export const TX_STYLES = `
  :host { display: block; height: 100%; min-height: 0; }
  .tx { height: 100%; min-height: 0; display: flex; flex-direction: column; gap: 16px; }
  .tx-body { flex: 1; min-height: 0; display: flex; flex-direction: column; gap: 14px; }
  .k { font: 600 10.5px var(--body-font); letter-spacing: .14em; text-transform: uppercase; color: var(--faint); }
  .muted { color: var(--faint); }
  .card { background: linear-gradient(180deg, var(--panel), var(--panel-2)); border: 1px solid var(--line); border-radius: 16px; padding: 18px 20px;
    display: flex; flex-direction: column; gap: 12px; min-height: 0; }
  .card h3 { margin: 0; font: 700 21px var(--heading); }
  .pos { display: inline-flex; justify-content: center; min-width: 40px; padding: 2px 6px; border-radius: 5px; background: var(--panel-3);
    font: 700 11px var(--body-font); letter-spacing: .05em; color: var(--muted); }
  .lines { display: flex; flex-direction: column; gap: 9px; }
  .lines > div { display: flex; justify-content: space-between; align-items: baseline; gap: 12px; padding-bottom: 8px; border-bottom: 1px solid var(--line); }
  .lines > div > span { color: var(--muted); }
  .lines b { font: 700 18px var(--heading); text-align: right; }
  .verdict { padding: 12px 14px; border-radius: 12px; background: var(--good-soft); color: var(--good); font-weight: 600; line-height: 1.4; }
  .empty { margin: auto; max-width: 520px; text-align: center; color: var(--muted); font-size: 15px; line-height: 1.5; }
  .big-btn { height: 58px; padding: 0 22px; border-radius: 14px; border: 1px solid var(--line-strong); background: var(--fill); color: var(--text);
    font: 700 18px var(--heading); cursor: pointer; }
  .big-btn.primary { background: var(--accent); color: var(--accent-ink); border-color: var(--accent); }
  .big-btn.danger { color: var(--danger); }
  .big-btn:disabled { opacity: .45; cursor: default; }
  .big-btn small { font: 500 12px var(--body-font); margin-left: 6px; opacity: .8; }
  .join { padding: 3px 10px; border-radius: 999px; font: 600 12px var(--body-font); white-space: nowrap; }
  .join[data-join='keen'] { background: var(--good-soft); color: var(--good); }
  .join[data-join='open'] { background: var(--accent-soft); color: var(--accent); }
  .join[data-join='unlikely'] { background: var(--danger-soft); color: var(--danger); }
  .badge { padding: 4px 10px; border-radius: 999px; font: 700 12px var(--body-font); white-space: nowrap; }
  .badge.hot { background: var(--accent); color: var(--accent-ink); }
  .badge.info { background: var(--info-soft); color: var(--info); }
  .badge.good { background: var(--good-soft); color: var(--good); }
  button { font-family: inherit; }
`;

/** A player's place in the order the squad screen keeps: keeper first, strikers last. */
export const POSITION_ORDER = ['GK', 'CB', 'LB', 'RB', 'DMF', 'CMF', 'LMF', 'RMF', 'AMF', 'LWF', 'RWF', 'SS', 'CF'];

export function joinWord(j: string | null | undefined) {
  return j === 'keen' ? 'Keen' : j === 'open' ? 'Maybe' : 'Not now';
}

/** Days from the career's today to a date, for "5 days left"; null when either is missing. */
export function daysLeft(today: string | null | undefined, until: string | null | undefined): number | null {
  if (!today || !until) return null;
  const a = Date.parse(today.slice(0, 10)), b = Date.parse(until.slice(0, 10));
  return isNaN(a) || isNaN(b) ? null : Math.round((b - a) / 86_400_000);
}

/**
 * The card screens (Bids, Selling, Loans): a row of summary tiles, then one card per thing, the
 * card the pad is on lit gold. ◀ ▶ ▲ ▼ move between cards, A acts on one.
 */
export const CARD_STYLES = `
  .sum { display: flex; gap: 12px; flex: none; }
  .sum > div { flex: 1; padding: 13px 18px; border-radius: 14px; background: linear-gradient(180deg, var(--panel), var(--panel-2)); border: 1px solid var(--line);
    display: flex; flex-direction: column; gap: 2px; }
  .sum b { font: 800 28px/1.1 var(--heading); }
  .sum small { color: var(--faint); font-size: 12.5px; }
  .sum .k { margin-bottom: 2px; }
  .cards { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 14px; align-items: start; align-content: start; }
  .scroll { flex: 1; min-height: 0; overflow: auto; padding: 3px; margin: -3px; display: flex; flex-direction: column; gap: 12px; }
  .pc { position: relative; border-radius: 18px; padding: 18px 20px; text-align: left; color: var(--text); font: inherit; cursor: pointer;
    background: linear-gradient(165deg, rgba(255, 255, 255, .05), var(--panel-2) 60%); border: 1px solid var(--line);
    display: flex; flex-direction: column; gap: 10px; min-width: 0; }
  .pc:focus, .pc:hover { outline: none; border-color: var(--accent); box-shadow: 0 0 0 2px var(--accent) inset;
    background: linear-gradient(165deg, rgba(245, 184, 61, .16), var(--panel-2) 60%); }
  .pc .hd { display: flex; align-items: center; gap: 12px; min-width: 0; }
  .pc .hd fl-crest { --crest-size: 44px; }
  .pc .who { flex: 1; min-width: 0; display: flex; flex-direction: column; }
  .pc .who b { font: 800 21px/1.1 var(--heading); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
  .pc .who small { color: var(--faint); font-size: 12.5px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
  .pc .rt { width: 44px; height: 44px; flex: none; border-radius: 12px; display: flex; align-items: center; justify-content: center;
    font: 800 19px var(--heading); background: var(--info-soft); color: var(--info); }
  .pc .amt { font: 800 44px/1 var(--heading); color: var(--accent); }
  .pc .amt small { font: 600 13px var(--body-font); color: var(--faint); margin-left: 8px; }
  .pc .name { font: 800 21px var(--heading); }
  .pc .sub { color: var(--faint); font-size: 13px; }
  .pc .vb { height: 8px; border-radius: 4px; background: rgba(255, 255, 255, .08); position: relative; }
  .pc .vb i { position: absolute; inset: 0 auto 0 0; border-radius: 4px; }
  .pc .vb u { position: absolute; top: -4px; width: 3px; height: 16px; border-radius: 2px; background: #fff; transform: translateX(-1px); }
  .pc .vb.zones { background: linear-gradient(90deg, var(--good) 0 45%, var(--accent) 45% 70%, var(--danger) 70%); opacity: .85; }
  .pc .lg { display: flex; justify-content: space-between; gap: 8px; font-size: 12px; color: var(--faint); }
  .pc .ft { display: flex; align-items: center; gap: 8px; padding-top: 10px; border-top: 1px solid var(--line); font-size: 13px; color: var(--muted); }
  .pc .ft .sp { flex: 1; }
  .pc .ft kbd, .add kbd { font: 800 11px var(--body-font); width: 22px; height: 22px; border-radius: 50%; display: inline-grid; place-items: center;
    background: var(--fill); color: var(--muted); }
  .pc:focus .ft kbd { background: var(--accent); color: var(--accent-ink); }
  .pill { white-space: nowrap; padding: 4px 10px; border-radius: 999px; font: 700 12px var(--body-font); }
  .pill.hot { background: var(--accent); color: var(--accent-ink); }
  .pill.good { background: var(--good-soft); color: var(--good); }
  .pill.info { background: var(--info-soft); color: var(--info); }
  .pill.mute { background: var(--fill); color: var(--muted); }
  .pill.purple { background: var(--purple-soft); color: #b3a8ff; }
  .pc.add { border-style: dashed; background: transparent; align-items: center; justify-content: center; text-align: center; color: var(--muted); min-height: 220px; }
  .pc.add .plus { width: 54px; height: 54px; border-radius: 50%; display: flex; align-items: center; justify-content: center;
    font: 800 30px var(--heading); background: var(--accent-soft); color: var(--accent); }
  .pc.add b { font: 800 21px var(--heading); color: var(--text); }
  .ring { width: 44px; height: 44px; flex: none; border-radius: 50%; display: flex; align-items: center; justify-content: center; }
  .ring span { width: 34px; height: 34px; border-radius: 50%; background: var(--panel-2); display: flex; align-items: center; justify-content: center; font: 800 12px var(--heading); }
  .sec { display: flex; align-items: baseline; gap: 10px; }
  .sec h3 { margin: 0; font: 800 22px var(--heading); }
  .sec small { color: var(--faint); }
  .good { color: var(--good); } .bad { color: var(--danger); } .gold { color: var(--accent); }
`;
