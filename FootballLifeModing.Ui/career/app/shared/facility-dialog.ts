import { Component, ElementRef, inject, signal } from '@angular/core';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { Notify } from '@ui/core/notify';
import { CareerApi } from '../core/career-api';
import { day, money } from '../core/format';
import { FacilitiesView, FacilityLevelView } from '../core/models';
import { FacilityRing } from './facility-ring';
import { listKey, padFocus } from './pad-list';
import { PadDialog } from './pad-dialog';
import { POPUP_STYLES } from './squad-dialogs';

/** Each facility's colour, on the page, in this popup and on the Development page. */
export const FACILITY_COLOURS: Record<string, string> = { training: '#3DD9C1', medical: '#5AA9FF', youth: '#8B7CFF', ground: '#FFA27A' };

/** A facility to ask the next level of, or the ground to ask about. */
export interface FacilityData { view: FacilitiesView; kind: string }

/**
 * Asking the board (docs/facilities-plan.md, part 2). For a facility: the level now and the next,
 * as rings, what it costs, how long it takes and what it adds to the upkeep, what changes, and A to
 * ask — the board answers on the spot. For the ground: the seats, how often they were full, and the
 * three stands the board can be asked for, each with its cost, its dates and what it should bring.
 */
@Component({
  selector: 'fl-facility-dialog',
  imports: [MatDialogModule, FacilityRing],
  template: `
    <div class="pop">
      @if (facility(); as f) {
        <div>
          <span class="k">Club · Facilities</span>
          <h2>Ask for {{ f.name.toLowerCase() }} level {{ f.next?.level }}</h2>
        </div>
        @if (f.next; as n) {
          <div class="rings">
            <div class="rw"><fl-facility-ring [level]="f.level" [colour]="colour(f.kind)" [average]="f.league" [size]="104">
              <b [style.color]="colour(f.kind)">{{ f.level }}</b></fl-facility-ring><small>now · {{ f.where }}</small></div>
            <span class="arrow">→</span>
            <div class="rw"><fl-facility-ring [level]="n.level" [colour]="colour(f.kind)" [average]="f.league" [size]="104">
              <b [style.color]="colour(f.kind)">{{ n.level }}</b></fl-facility-ring><small>opens {{ day(n.opens) }}</small></div>
          </div>
          <div class="facts">
            <div><small>Cost</small><b class="gold">{{ money(n.cost) }}</b></div>
            <div><small>Takes</small><b>{{ n.months === 12 ? 'a year' : n.months + ' months' }}</b></div>
            <div><small>Upkeep</small><b>+{{ money(n.upkeep) }}</b></div>
          </div>
          <table class="what">
            <tr class="hd"><td>At level</td><td class="num">{{ f.level }}</td><td class="num">{{ n.level }}</td></tr>
            @for (b of f.benefits; track b.name) {
              <tr><td>{{ b.name }}</td><td class="num muted">{{ b.now }}</td><td class="num good">{{ b.next }}</td></tr>
            }
          </table>
          @if (said(); as s) { <p class="board" [class.no]="!yes()">"{{ s }}"</p> }
          @else { <p class="sub">{{ n.read }} Paid month by month from {{ day(n.starts) }}.</p> }
          <div class="buttons">
            <button class="btn" type="button" (click)="ref.close(changed)"><kbd>B</kbd>{{ said() ? 'Close' : 'Cancel' }}</button>
            @if (!said()) {
              <button class="btn primary" type="button" data-ask [disabled]="busy()" (click)="askLevel(f.kind)"><kbd>A</kbd>Ask the board</button>
            }
          </div>
        }
      } @else {
        <div>
          <span class="k">What stands behind the team</span>
          <h2>The ground</h2>
          <p class="sub">The ground grows with the club as it always has. Building adds seats on top — worth money only on the days it fills.</p>
        </div>
        <div class="facts">
          <div><small>Seats</small><b>{{ v().seats.toLocaleString('en-GB') }}</b></div>
          <div><small>Built by the club</small><b>{{ v().built.toLocaleString('en-GB') }}</b></div>
          <div><small>Full, last {{ v().of }} at home</small><b [class.good]="v().soldOut * 2 >= v().of" [class.gold]="v().soldOut * 2 < v().of">{{ v().soldOut }}</b></div>
        </div>
        @if (v().works; as w) {
          <p class="board">Works on {{ w.seats.toLocaleString('en-GB') }} seats: {{ day(w.starts) }} to {{ day(w.opens) }}. {{ money(w.paid) }} of {{ money(w.cost) }} paid.</p>
        } @else {
          <div class="list" data-pad-list>
            @for (s of v().stands; track s.size) {
              <button type="button" class="stand" data-pad-row [disabled]="busy()" (keydown)="key($event)" (click)="ask(s.size)">
                <div><b>{{ s.name }}</b><small>+{{ s.seats.toLocaleString('en-GB') }} seats · works from {{ day(s.starts) }}, open {{ day(s.opens) }}</small></div>
                <div class="v"><b>{{ money(s.cost) }}</b><small>{{ s.season ? 'about ' + money(s.season) + ' a season' : 'nothing, unless it fills' }}</small></div>
              </button>
            }
          </div>
        }
        @if (said(); as s) { <p class="board">{{ s }}</p> }
        <div class="buttons">
          <button class="btn" type="button" (click)="ref.close(changed)"><kbd>B</kbd>Close</button>
        </div>
      }
    </div>
  `,
  styles: POPUP_STYLES + `
    .board { margin: 0; padding: 11px 14px; border-radius: 12px; font-weight: 600; font-size: 14px; background: var(--accent-soft); color: var(--accent); }
    .list { display: flex; flex-direction: column; gap: 8px; }
    .stand { display: flex; justify-content: space-between; align-items: center; gap: 14px; padding: 12px 14px; border-radius: 12px;
      background: var(--inset); border: 1px solid var(--line); color: var(--text); cursor: pointer; text-align: left; }
    .stand:focus { outline: none; border-color: var(--accent); box-shadow: 0 0 0 1px var(--accent) inset; }
    .stand b { display: block; font: 700 17px var(--heading); }
    .stand small { display: block; color: var(--faint); font-size: 12.5px; margin-top: 2px; }
    .stand .v { text-align: right; }
    .board.no { background: var(--danger-soft); color: var(--danger); }
    .rings { display: flex; align-items: center; justify-content: center; gap: 28px; }
    .rw { display: flex; flex-direction: column; align-items: center; gap: 6px; }
    .rw b { font: 700 40px/1 var(--heading); }
    .rw small { font-size: 12px; color: var(--faint); }
    .arrow { font: 700 28px var(--heading); color: var(--faint); }
    .what { width: 100%; border-collapse: collapse; font-size: 13.5px; }
    .what td { padding: 7px 4px; border-top: 1px solid var(--row-line); }
    .what tr.hd td { border-top: 0; font: 600 10px var(--body-font); letter-spacing: .1em; text-transform: uppercase; color: var(--faint); }
    .what .num { text-align: right; white-space: nowrap; }
    .what .muted { color: var(--muted); }
    .what .good { color: var(--good); font-weight: 700; }
  `,
})
export class FacilityDialog extends PadDialog {
  private readonly d = inject<FacilityData>(MAT_DIALOG_DATA);
  protected readonly ref = inject(MatDialogRef<FacilityDialog>);
  private readonly api = inject(CareerApi);
  private readonly notify = inject(Notify);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly money = money;
  protected readonly day = day;
  protected readonly colour = (kind: string) => FACILITY_COLOURS[kind] ?? '#3DD9C1';
  protected readonly v = signal<FacilitiesView>(this.d.view);
  protected readonly facility = signal<FacilityLevelView | null>(this.d.view.facilities.find(f => f.kind === this.d.kind) ?? null);
  protected readonly said = signal<string | null>(null);
  protected readonly yes = signal(false);
  protected readonly busy = signal(false);
  protected changed = false;

  constructor() {
    super();
    queueMicrotask(() => padFocus(this.facility() ? '[data-ask]' : '.stand', { root: this.host.nativeElement, take: true }));
  }

  protected key(e: KeyboardEvent) { listKey(e); }

  /** A: the board is asked for the next level, and answers on the spot. */
  protected async askLevel(kind: string) {
    if (this.busy()) return;
    this.busy.set(true);
    try {
      await this.notify.guard(async () => {
        const r = await this.api.askForLevel(kind);
        this.said.set(r.said);
        this.yes.set(r.yes);
        this.v.set(r.facilities);
        this.changed = true;
      });
    } finally {
      this.busy.set(false);
    }
  }

  protected async ask(size: string) {
    if (this.busy()) return;
    this.busy.set(true);
    try {
      await this.notify.guard(async () => {
        const r = await this.api.askToExpand(size);
        this.said.set(r.said);
        this.v.set(r.facilities);
        this.changed = true;
      });
    } finally {
      this.busy.set(false);
      // the buttons were shut while the board thought about it, which drops the focus: give it back
      requestAnimationFrame(() => padFocus('.stand', { root: this.host.nativeElement, take: true }));
    }
  }

  protected padHints() {
    return this.facility() ? (this.said() ? 'B Close' : 'A Ask the board · B Cancel') : 'A Ask the board · B Close';
  }

  protected main() {
    const f = this.facility();
    if (f && !this.said()) { void this.askLevel(f.kind); return; }
    this.ref.close(this.changed);
  }
}
