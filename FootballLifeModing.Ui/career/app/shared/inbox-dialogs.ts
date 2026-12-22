import { Component, ElementRef, inject } from '@angular/core';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { day, money } from '../core/format';
import { OfferView, SquadRow } from '../core/models';
import { CareerState } from '../core/career-state';
import { inParts } from './deal-terms';
import { PadDialog } from './pad-dialog';
import { padFocus } from './pad-list';
import { POPUP_STYLES } from './squad-dialogs';

export interface BidData {
  offer: OfferView;
  /** The man they want, as your squad has him, when he is still in it. */
  him: SquadRow | null;
  /** What selling him would leave behind (the Bids screen's line). */
  gap: string | null;
}

export type BidAnswer = 'accept' | 'more' | 'reject' | undefined;

/**
 * A bid answered where it is read: the fee, his value and what selling him leaves, and the Bids
 * screen's three answers side by side. ◀ ▶ picks one and A gives it; B leaves it for later. The
 * popup is the question, so accepting needs no second one.
 */
@Component({
  selector: 'fl-bid-dialog',
  imports: [MatDialogModule],
  template: `
    <div class="pop">
      <div>
        <span class="k">{{ d.offer.buyer }} want</span>
        <h2>{{ d.offer.player }}</h2>
        @if (d.him; as h) { <p class="sub">{{ h.position }} · {{ h.age }} · level {{ h.level }}</p> }
      </div>
      <div class="fee"><b>{{ money(d.offer.fee) }}</b><span>their offer{{ parts ? ' · ' + parts : '' }} · open until {{ day(d.offer.expires) }}</span></div>
      <div class="facts">
        <div><small>Valued at</small><b>{{ money(d.offer.value) }}</b></div>
        @if (d.offer.fee === d.offer.value) {
          <div><small>Against his value</small><b>Exactly it</b></div>
        } @else {
          <div><small>{{ d.offer.fee > d.offer.value ? 'Over value' : 'Under value' }}</small>
            <b [class.good]="d.offer.fee > d.offer.value" [class.bad]="d.offer.fee < d.offer.value">{{ d.offer.fee > d.offer.value ? '+' : '−' }}{{ money(abs(d.offer.fee - d.offer.value)) }}</b></div>
        }
        <div><small>Wage off the bill</small><b>{{ d.him?.wage ? money(d.him!.wage) + '/wk' : '—' }}</b></div>
      </div>
      @if (d.gap) { <p class="gap">{{ d.gap }}</p> }
      <div class="three">
        <button class="ch ok" type="button" data-ch="accept" (keydown)="key($event, 0)" (click)="ref.close('accept')">Accept {{ money(d.offer.fee) }}<small>he leaves today</small></button>
        <button class="ch" type="button" data-ch="more" (keydown)="key($event, 1)" (click)="ref.close('more')">Ask for more…<small>name your price</small></button>
        <button class="ch no" type="button" data-ch="reject" (keydown)="key($event, 2)" (click)="ref.close('reject')">Turn it down<small>he stays</small></button>
      </div>
      <div class="buttons">
        <span class="muted">◀ ▶ choose · A answer</span>
        <button class="btn" type="button" (click)="ref.close()"><kbd>B</kbd>Decide later</button>
      </div>
    </div>
  `,
  styles: POPUP_STYLES + `
    .buttons { align-items: center; } .buttons .muted { margin-right: auto; color: var(--faint); font-size: 13px; }
    .fee { display: flex; align-items: baseline; gap: 14px; }
    .fee b { font: 800 72px/1 var(--heading); color: var(--info, #5AA9FF); }
    .fee span { color: var(--faint); font-size: 13px; }
    .gap { margin: 0; padding: 11px 14px; border-radius: 12px; background: var(--good-soft); color: var(--good); font-weight: 600; font-size: 14px; }
    .three { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 12px; }
    .ch { height: 72px; border-radius: 14px; display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 2px; cursor: pointer;
      background: var(--fill); border: 1px solid var(--line-strong); color: var(--text); font: 800 19px var(--heading); }
    .ch small { font: 500 12px var(--body-font); color: var(--faint); }
    .ch.ok { background: var(--good-soft); border-color: rgba(61, 217, 193, .5); color: var(--good); }
    .ch.no { color: var(--danger); }
    .ch:focus { outline: 3px solid var(--accent); outline-offset: 2px; }
  `,
})
export class BidDialog extends PadDialog {
  protected readonly d = inject<BidData>(MAT_DIALOG_DATA);
  /** "€6m now, €6m on 1 July", when it is not all paid today. */
  protected readonly parts = inParts(this.d.offer.fee, this.d.offer.terms, inject(CareerState).info()?.date);
  protected readonly ref = inject(MatDialogRef<BidDialog, BidAnswer>);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly money = money;
  protected readonly day = day;
  protected readonly abs = Math.abs;
  private static readonly ORDER = ['accept', 'more', 'reject'];

  constructor() {
    super();
    // as on the Bids screen, the focus starts on taking it
    padFocus('[data-ch="accept"]', { root: this.host.nativeElement, take: true });
  }

  protected key(e: KeyboardEvent, i: number) {
    if (e.key !== 'ArrowLeft' && e.key !== 'ArrowRight') return;
    e.preventDefault();
    const to = BidDialog.ORDER[Math.max(0, Math.min(2, i + (e.key === 'ArrowRight' ? 1 : -1)))];
    this.host.nativeElement.querySelector<HTMLElement>(`[data-ch="${to}"]`)?.focus();
  }

  protected padHints() { return '◀ ▶ Choose · A Answer · B Decide later'; }
  protected main() {}
}
