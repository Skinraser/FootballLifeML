import { Component, Directive, HostListener, Injectable, computed, effect, inject, input, model, signal, untracked } from '@angular/core';
import { Location } from '@angular/common';
import { Router } from '@angular/router';
import { CareerApi } from '../../core/career-api';
import { CareerState } from '../../core/career-state';
import { money } from '../../core/format';
import { Finances, SavedSearch, SearchOptions, SearchQuery, SearchResult, SquadNeed } from '../../core/models';
import { CareerPage } from '../../shared/career-page';

// Transfers on a pad (docs/mockups/transfers-gamepad.html): the one screen that held the tabs, the
// money, the squad's gaps, forty filters, a ten-column list and a player card is now a run of
// screens, each asking one thing. A goes a step deeper, B comes back a step, X does the step's main
// thing and Y its second; the budget and the wage room stand in the bar over every one of them.

/** A fresh search: the best fit first, a hundred to a page. */
export const NEW_QUERY: SearchQuery = { sort: 'fit', page: 0, pageSize: 100 };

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

  async loadLists() {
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

/**
 * A number changed with left and right rather than typed, which a pad cannot do: one press a
 * step, and up / down a bigger one where the stepper stands alone (an offer's fee) rather than in a
 * column of them, where up and down move between them. Steps are either even (`step`) or a ladder
 * of round figures (`values`), which is what money wants: €50k steps are nothing at €40m.
 */
@Component({
  selector: 'fl-stepper',
  template: `
    <button type="button" class="stepper" [class.big]="big()" [class.set]="value() !== null" (keydown)="key($event)">
      <span class="lbl">{{ label() }}</span>
      <span class="val">
        <i (click)="move(-1, $event)" aria-hidden="true">◀</i>
        <b>{{ shown() }}</b>
        <i (click)="move(1, $event)" aria-hidden="true">▶</i>
      </span>
    </button>
  `,
  styles: `
    :host { display: block; }
    .stepper { width: 100%; display: flex; align-items: center; justify-content: space-between; gap: 12px; padding: 10px 16px;
      border-radius: 12px; background: var(--inset); border: 1px solid var(--line); color: var(--text); font: inherit; cursor: pointer; text-align: left; }
    .lbl { color: var(--muted); font-size: 14px; }
    .val { display: flex; align-items: center; gap: 14px; }
    .val b { min-width: 70px; text-align: center; font: 700 24px/1 var(--heading); color: var(--faint); }
    .set .val b { color: var(--accent); }
    .val i { font-style: normal; font-size: 15px; color: var(--faint); padding: 4px; }
    .big { flex-direction: column; gap: 14px; padding: 26px 20px; border-color: var(--accent-line); background: transparent; }
    .big .lbl { font: 700 21px var(--heading); color: var(--muted); }
    .big .val { gap: 34px; }
    .big .val b { font: 800 78px/1 var(--heading); min-width: 260px; color: var(--accent); }
    .big .val i { font-size: 30px; width: 58px; height: 58px; border-radius: 50%; display: inline-flex; align-items: center; justify-content: center; background: var(--fill); }
  `,
})
export class Stepper {
  readonly label = input('');
  readonly value = model<number | null>(null);
  readonly min = input(0);
  readonly max = input(100);
  readonly step = input(1);
  readonly bigStep = input(5);
  /** A ladder of figures to step through instead of even steps. */
  readonly values = input<number[] | null>(null);
  /** Whether it can be left unset ("Any"), which is one step below the bottom. */
  readonly nullable = input(true);
  /** Where the first press up from "Any" lands, when the bottom would be a slow place to start. */
  readonly start = input<number | null>(null);
  readonly anyLabel = input('Any');
  readonly format = input<(v: number) => string>(v => String(v));
  /** Up and down take bigger steps: for a stepper on its own. */
  readonly big = input(false);

  protected readonly shown = computed(() => {
    const v = this.value();
    return v === null ? this.anyLabel() : this.format()(v);
  });

  protected key(e: KeyboardEvent) {
    const dir = e.key === 'ArrowLeft' ? -1 : e.key === 'ArrowRight' ? 1 : 0;
    const big = this.big() && (e.key === 'ArrowUp' || e.key === 'ArrowDown') ? (e.key === 'ArrowUp' ? 1 : -1) : 0;
    if (!dir && !big) return;
    e.preventDefault();
    e.stopPropagation();
    this.shift(dir || big, !!big);
  }

  protected move(dir: number, e: Event) {
    e.stopPropagation();
    this.shift(dir, false);
  }

  private shift(dir: number, far: boolean) {
    const v = this.value();
    const ladder = this.values();
    if (ladder?.length) {
      const at = v === null ? -1 : nearest(ladder, v);
      let next = at + dir * (far ? 3 : 1);
      if (v !== null && dir > 0 && ladder[at] < v) next = at + 1 + (far ? 2 : 0);
      if (next < 0) { if (this.nullable()) this.value.set(null); else this.value.set(ladder[0]); return; }
      this.value.set(ladder[Math.min(ladder.length - 1, next)]);
      return;
    }
    const size = far ? this.bigStep() : this.step();
    if (v === null) { if (dir > 0) this.value.set(this.start() ?? this.min()); return; }
    const next = v + dir * size;
    if (next < this.min()) { this.value.set(this.nullable() ? null : this.min()); return; }
    this.value.set(Math.min(this.max(), next));
  }
}

function nearest(ladder: number[], v: number) {
  let best = 0;
  for (let i = 0; i < ladder.length; i++) if (ladder[i] <= v) best = i;
  return best;
}

/** Round figures for money, from a few hundred a week to a hundred million. */
export function moneyLadder(from: number, to: number): number[] {
  const out: number[] = [];
  for (let mag = 100; mag <= 1e9; mag *= 10)
    for (const m of [1, 1.5, 2, 2.5, 3, 4, 5, 6, 7.5]) {
      const v = m * mag;
      if (v >= from && v <= to) out.push(v);
    }
  return out;
}

/** A sensible step for haggling over a figure: about a twentieth of it, rounded. */
export function stepFor(v: number): number {
  const raw = Math.max(1, v / 20);
  const mag = Math.pow(10, Math.floor(Math.log10(raw)));
  const m = raw / mag;
  return (m >= 5 ? 5 : m >= 2 ? 2 : 1) * mag;
}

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
