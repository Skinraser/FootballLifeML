import { Component, computed, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { Router } from '@angular/router';
import { CareerApi } from '../core/career-api';
import { day } from '../core/format';
import { followLabel, followMessage } from '../core/message-link';
import { Message } from '../core/models';
import { MessageCardView } from './message-card';

/** What a kind of message is filed under, as the card's heading says it. */
const KINDS: Record<string, string> = {
  offer: 'Transfer offer', transfer: 'Transfers', contract: 'Contracts', medical: 'Medical', injury: 'Medical', match: 'Match',
  board: 'The board', job: 'Jobs', 'dressing-room': 'Dressing room', award: 'Awards', news: 'News', finance: 'Finances',
  sponsor: 'Sponsors', squad: 'Squad', development: 'Development', scouting: 'Scouting', staff: 'Staff', 'call-up': 'Internationals',
};

/**
 * What the career stopped for, in the middle of the screen: one big card at a time — the bid with
 * its two clubs and the money, the injury with the days out, the season's end with its table —
 * drawn by the same cards as the inbox (fl-message-card). What can be answered is answered on the
 * card; what has a screen of its own has a button to it. Warnings come first, then the rest of
 * the day's news in the order it happened.
 *
 * It is an ordinary Material dialog, so the pad already works with it: A presses the focused
 * button and B closes it (@ui/core/pad, back).
 */
@Component({
  selector: 'fl-alerts-dialog',
  imports: [MatButtonModule, MatDialogModule, MessageCardView],
  template: `
    @let m = current();
    <header class="head">
      <div class="grow">
        <small class="caps">{{ kind(m) }}@if (m.importance === 'alert') { <span class="needs">· Needs you</span> }</small>
        <h2 class="h">{{ m.subject }}</h2>
        <small>{{ day(m.date) }}</small>
      </div>
      @if (items.length > 1) {
        <div class="pager">
          <span class="h">{{ index() + 1 }} <em>of {{ items.length }}</em></span>
          <div class="dots">@for (x of items; track x.id; let i = $index) {
            <button type="button" [class.on]="i === index()" [class.alert]="x.importance === 'alert'" (click)="index.set(i)" [attr.aria-label]="x.subject"></button> }</div>
        </div>
      }
    </header>
    <mat-dialog-content class="body">
      @defer { <fl-message-card [message]="m" [messages]="history()" (answered)="answered.set(true)" /> }
    </mat-dialog-content>
    <mat-dialog-actions class="foot">
      @if (index() > 0) { <button matButton="outlined" (click)="index.set(index() - 1)">Previous</button> }
      <span class="grow"></span>
      @if (label(m); as go) { <button matButton="outlined" (click)="follow(m)">{{ go }}</button> }
      @if (index() < items.length - 1) {
        <button matButton="filled" cdkFocusInitial (click)="index.set(index() + 1)">Next</button>
      } @else {
        <button matButton="filled" cdkFocusInitial mat-dialog-close>{{ items.length > 1 ? 'Done' : 'Got it' }}</button>
      }
    </mat-dialog-actions>
  `,
  styles: `
    :host { display: flex; flex-direction: column; max-height: 88vh; }
    .h { font-family: var(--heading); font-weight: 700; }
    .grow { flex: 1; min-width: 0; }
    .head { display: flex; align-items: flex-start; gap: 20px; padding: 26px 30px 16px; border-bottom: 1px solid var(--line); }
    .head h2 { margin: 4px 0 2px; font-size: 32px; line-height: 1.08; }
    .head small { display: block; font-size: 12px; color: var(--faint); }
    .caps { font-weight: 700; letter-spacing: .12em; text-transform: uppercase; }
    .needs { color: var(--pink); margin-left: 4px; }
    .pager { display: flex; flex-direction: column; align-items: flex-end; gap: 8px; flex: none; }
    .pager span { font-size: 22px; } .pager em { font-style: normal; font-size: 14px; color: var(--faint); }
    .dots { display: flex; gap: 6px; flex-wrap: wrap; justify-content: flex-end; max-width: 220px; }
    .dots button { width: 10px; height: 10px; padding: 0; border: 0; border-radius: 50%; background: var(--line-strong); cursor: pointer; }
    .dots button.alert { background: rgba(255, 92, 108, .45); }
    .dots button.on { background: var(--accent); transform: scale(1.25); }
    .body.mat-mdc-dialog-content { max-height: none; flex: 1; padding: 20px 30px; }
    .foot { display: flex; gap: 10px; padding: 14px 30px 22px; border-top: 1px solid var(--line); }
  `,
})
export class AlertsDialog {
  private readonly router = inject(Router);
  private readonly api = inject(CareerApi);
  private readonly ref = inject(MatDialogRef<AlertsDialog>);
  protected readonly items = inject<Message[]>(MAT_DIALOG_DATA);
  protected readonly day = day;
  protected readonly label = followLabel;

  protected readonly index = signal(0);
  protected readonly current = computed(() => this.items[this.index()]);
  /** Something was answered on a card: the screen behind loads again when the dialog closes. */
  readonly answered = signal(false);
  /** The inbox, for the cards that draw a history (the balance month by month, confidence match by match). */
  protected readonly history = signal<Message[]>([]);

  constructor() {
    void this.api.inbox().then(all => this.history.set(all)).catch(() => undefined);
  }

  protected kind(m: Message) { return KINDS[m.kind] ?? (m.kind ? m.kind[0].toUpperCase() + m.kind.slice(1) : 'News'); }

  protected follow(m: Message) {
    this.ref.close();
    followMessage(this.router, m);
  }
}
