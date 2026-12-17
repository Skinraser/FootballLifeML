import { Component, ElementRef, inject, signal } from '@angular/core';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { Notify } from '@ui/core/notify';
import { CareerApi } from '../core/career-api';
import { day, money } from '../core/format';
import { FacilitiesView, FacilityView } from '../core/models';
import { listKey, padFocus } from './pad-list';
import { PadDialog } from './pad-dialog';
import { POPUP_STYLES } from './squad-dialogs';
import { Stepper } from './stepper';

/** A facility to set the spend of, or the ground to ask about. */
export interface FacilityData { view: FacilitiesView; kind: string }

/**
 * One of what stands behind the team (docs/facilities.md). For the training ground or medical: what
 * it is against a club your size, what it does, and a stepper for what goes into it each summer. For
 * the ground: the seats, how often they were full, and the three stands the board can be asked for,
 * each with its cost, its dates and what it should bring — A on one asks.
 */
@Component({
  selector: 'fl-facility-dialog',
  imports: [MatDialogModule, Stepper],
  template: `
    <div class="pop">
      @if (facility(); as f) {
        <div>
          <span class="k">What stands behind the team</span>
          <h2>{{ f.name }}</h2>
          <p class="sub">{{ f.what }}.</p>
        </div>
        <div class="facts">
          <div><small>Rating</small><b class="gold">{{ f.rating }}</b></div>
          <div><small>A club your size</small><b>{{ f.standing }}</b></div>
          <div><small>Next summer</small><b>{{ nextRating() ?? '—' }}</b></div>
        </div>
        <fl-stepper label="Put in each summer" [nullable]="false" [(value)]="spend" [values]="ladder()" [format]="moneyOf" />
        <p class="sub">A club your size keeps it at {{ f.standing }} without being asked; that is in the running costs. What you put in
          goes on top and lifts it a few points a season, never more than fifteen above; nothing, with the club in debt, lets it slide.
          Paid each summer, with the academy's.</p>
        <div class="buttons">
          <button class="btn" type="button" (click)="ref.close()"><kbd>B</kbd>Cancel</button>
          <button class="btn primary" type="button" (click)="main()"><kbd>X</kbd>Keep it</button>
        </div>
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
  protected readonly moneyOf = (n: number) => money(n);
  protected readonly v = signal<FacilitiesView>(this.d.view);
  protected readonly facility = signal<FacilityView | null>(this.d.view.facilities.find(f => f.kind === this.d.kind) ?? null);
  protected readonly spend = signal<number | null>(this.facility()?.spend ?? 0);
  /** The stepper stops where the engine has worked out next summer: half an ordinary year at a time, and what is put in now. */
  protected readonly ladder = () => this.facility()?.next.map(n => n.spend) ?? [0];
  protected readonly nextRating = () => this.facility()?.next.find(n => n.spend === this.spend())?.rating ?? null;
  protected readonly said = signal<string | null>(null);
  protected readonly busy = signal(false);
  protected changed = false;

  constructor() {
    super();
    if (!this.facility()) queueMicrotask(() => padFocus('.stand', { root: this.host.nativeElement, take: true }));
  }

  protected key(e: KeyboardEvent) { listKey(e); }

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

  protected padHints() { return this.facility() ? '◀ ▶ Spend · B Cancel · X Keep it' : 'A Ask the board · B Close'; }

  protected main() {
    const f = this.facility();
    if (!f) { this.ref.close(this.changed); return; }
    void this.notify.guard(async () => {
      await this.api.setFacilitySpend(f.kind, this.spend() ?? 0);
      this.ref.close(true);
    });
  }
}
