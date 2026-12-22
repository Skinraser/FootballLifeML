import { Component, inject, input, output, signal } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { CareerApi } from '../../core/career-api';
import { Notify } from '@ui/core/notify';
import { firstValue, openCareerDialog } from '../../shared/dialogs';
import { OfferData, OfferDialog } from '../../shared/offer-dialog';

/** What the strip needs to know of the man the list is on. */
export interface QuickTarget {
  id: number;
  name: string;
  clubId: number | null;
  /** His club would lend him, for this percentage of his wages: the loan is the first thing offered. */
  loanShare?: number | null;
  shortlisted: boolean;
  /** How well your scouts know him, 0–100: past 92 there is nothing left to send a scout for. */
  known: number;
}

/** What a button did, so the list it sits beside can redraw his row. */
export type QuickDone = { kind: 'shortlist'; on: boolean } | { kind: 'signed' } | { kind: 'scout' };

/**
 * The things you would open a man's profile to do, done from the list instead: an offer or a loan
 * in the same popup the profile uses, the shortlist, and a scout sent off to watch him. The pad
 * reaches the buttons by moving right off the list.
 */
@Component({
  selector: 'fl-tx-quick',
  template: `
    @if (target(); as t) {
      <div class="quick">
        @if (t.loanShare != null) { <button type="button" class="big-btn primary" [disabled]="busy()" (click)="offer('loan')">Loan him</button> }
        <button type="button" class="big-btn" [class.primary]="t.loanShare == null" [disabled]="busy()" (click)="offer('sign')">Make an offer</button>
        @if (t.clubId && t.loanShare == null) { <button type="button" class="big-btn" [disabled]="busy()" (click)="offer('loan')">Loan him</button> }
        @if (showShortlist()) {
          <button type="button" class="big-btn" [disabled]="busy()" (click)="shortlist()">{{ t.shortlisted ? '★ On your shortlist' : 'Shortlist' }}</button>
        }
        @if (t.known < 92) { <button type="button" class="big-btn" [disabled]="busy()" (click)="scout()">Send a scout</button> }
      </div>
    }
  `,
  styles: `
    .quick { display: grid; grid-template-columns: 1fr 1fr; gap: 8px; }
    .quick .big-btn { height: 44px; font-size: 14.5px; }
    .quick .big-btn.primary { grid-column: 1 / -1; }
  `,
})
export class TxQuickActions {
  readonly target = input<QuickTarget | null>(null);
  /** The shortlist screen takes a man off with Y, and has no use for the button. */
  readonly showShortlist = input(true);
  readonly done = output<QuickDone>();
  protected readonly busy = signal(false);
  private readonly api = inject(CareerApi);
  private readonly notify = inject(Notify);
  private readonly dialog = inject(MatDialog);

  /** An offer or a loan, in the profile's own popup. */
  async offer(kind: 'sign' | 'loan') {
    const t = this.target();
    if (!t || this.busy()) return;
    await this.run(async () => {
      const [card, home] = await Promise.all([this.api.player(t.id), this.api.home().catch(() => null)]);
      if (card.yours) { this.notify.info(`${card.name} is already yours`); return; }
      if (kind === 'sign' && card.unavailable) { this.notify.info(card.unavailable); return; }
      const ref = openCareerDialog<OfferDialog, OfferData, boolean>(this.dialog, OfferDialog,
        { card, kind, budget: home?.finances?.transferBudget ?? null }, { width: 'min(980px, 94vw)', maxHeight: '92vh', autoFocus: false });
      if (await firstValue(ref.afterClosed())) this.done.emit({ kind: 'signed' });
    });
  }

  async shortlist() {
    const t = this.target();
    if (!t || this.busy()) return;
    await this.run(async () => {
      await this.api.setShortlisted(t.id, !t.shortlisted);
      this.notify.info(t.shortlisted ? `${t.name} is off your shortlist` : `${t.name} is on your shortlist`);
      this.done.emit({ kind: 'shortlist', on: !t.shortlisted });
    });
  }

  /**
   * The best scout at home goes to watch him. Nobody at home, and you are told so; picking which
   * scout, or sweeping a league, is still the Scouting screen's.
   */
  async scout() {
    const t = this.target();
    if (!t || this.busy()) return;
    await this.run(async () => {
      const free = (await this.api.scouting()).scouts.filter(s => !s.doing).sort((a, b) => b.quality - a.quality);
      if (free.length === 0) { this.notify.info('All your scouts are away. Call one back on the Scouting screen.'); return; }
      const r = await this.api.scoutPlayer(free[0].id, t.id);
      this.notify.info(r.message);
      this.done.emit({ kind: 'scout' });
    });
  }

  private async run(what: () => Promise<void>) {
    this.busy.set(true);
    try { await this.notify.guard(what); } finally { this.busy.set(false); }
  }
}
