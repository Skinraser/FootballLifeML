import { Component, ElementRef, computed, inject, signal } from '@angular/core';
import { Crest } from '@ui/shared/crest';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { day, money } from '../core/format';
import { BidTalk, OfferView, SquadRow } from '../core/models';
import { CareerState } from '../core/career-state';
import { inParts } from './deal-terms';
import { PadDialog } from './pad-dialog';
import { padFocus } from './pad-list';
import { POPUP_STYLES } from './squad-dialogs';

export interface BidData {
  /** The clubs after him, the best bid first (CareerGame.BidTalk). */
  talk: BidTalk;
  /** The man they want, as your squad has him, when he is still in it. */
  him: SquadRow | null;
  /** What selling him would leave behind (the Bids screen's line). */
  gap: string | null;
}

export type BidChoice = 'accept' | 'more' | 'leak' | 'tell' | 'reject';
/** The answer given, and the bid it was given to. */
export type BidAnswer = { what: BidChoice; offerId: number } | undefined;

/**
 * A bid answered where it is read: the fee, his value and what selling him leaves, and the answers side
 * by side. ◀ ▶ picks one and A gives it; B leaves it for later. The popup is the question, so accepting
 * needs no second one. With one club bidding the bid can be leaked to the papers (docs/mockups, 145);
 * with several, each is a row ▲ ▼ picks, and they can be told about each other (148, 149). The
 * assistant's read of either is there before you press it.
 */
@Component({
  selector: 'fl-bid-dialog',
  imports: [MatDialogModule, Crest],
  template: `
    <div class="pop" (keydown)="rowKey($event)">
      <div>
        <span class="k">{{ many ? (live.length === 1 ? 'One club left for' : words[live.length] + ' clubs want') : bid().club + ' want' }}</span>
        <h2>{{ d.talk.player }}</h2>
        @if (d.him; as h) { <p class="sub">{{ h.position }} · {{ h.age }} · level {{ h.level }}</p> }
      </div>
      @if (many) {
        <div class="bids">
          @for (k of d.talk.clubs; track k.offerId) {
            <div class="bid" [class.sel]="k === bid()" [class.out]="k.out" (click)="pick(k.offerId)">
              <fl-crest kind="clubs" [id]="k.clubId" [name]="k.club" style="--crest-size: 40px" />
              <span><b>{{ k.club }}</b><small>{{ k.out ? '“That is too much for us.”' : 'open until ' + day(k.expires) }}</small></span>
              <span class="fig"><b>{{ money(k.fee) }}</b><small>{{ k.out ? 'their last bid' : under(k) }}</small></span>
              <span><b class="go">{{ k.out ? 'Out' : k.goes ? 'He would go' : 'He won’t go there' }}</b>
                <small>{{ k.out ? 'they won’t bid again' : k.choice ? 'his first choice: ' + k.why : k.why }}</small></span>
            </div>
          }
        </div>
      } @else {
        <div class="fee"><b>{{ money(bid().fee) }}</b><span>their offer{{ parts() ? ' · ' + parts() : '' }} · open until {{ day(bid().expires) }}</span></div>
      }
      <div class="facts">
        <div><small>Valued at</small><b>{{ money(d.talk.value) }}</b></div>
        @if (bid().fee === d.talk.value) {
          <div><small>Against his value</small><b>Exactly it</b></div>
        } @else {
          <div><small>{{ bid().fee > d.talk.value ? 'Over value' : 'Under value' }}</small>
            <b [class.good]="bid().fee > d.talk.value" [class.bad]="bid().fee < d.talk.value">{{ bid().fee > d.talk.value ? '+' : '−' }}{{ money(abs(bid().fee - d.talk.value)) }}</b></div>
        }
        <div><small>Wage off the bill</small><b>{{ d.him?.wage ? money(d.him!.wage) + '/wk' : '—' }}</b></div>
      </div>
      @if (d.gap) { <p class="gap">{{ d.gap }}</p> }
      <div class="three" [style.grid-template-columns]="'repeat(' + choices().length + ', minmax(0, 1fr))'">
        @for (x of choices(); track x.what) {
          <button class="ch" [class.ok]="x.what === 'accept'" [class.no]="x.what === 'reject'" [class.off]="x.off" type="button" [attr.data-ch]="x.what"
                  [attr.aria-disabled]="x.off || null" (keydown)="key($event)" (click)="give(x)">{{ x.text }}<small>{{ x.small }}</small></button>
        }
      </div>
      @if (reads.length) {
        <div class="reads"><span class="k">Your assistant’s read{{ d.talk.leak.length ? ', if you leak it' : '' }}</span>
          @for (r of reads; track $index) { <b>{{ r.who }}</b><span>{{ r.text }}</span> }</div>
      }
      <div class="buttons">
        <span class="muted">{{ live.length > 1 ? '▲ ▼ club · ' : '' }}◀ ▶ choose · A answer</span>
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
    .ch.off { opacity: .5; cursor: default; }
    .reads { display: grid; grid-template-columns: max-content minmax(0, 1fr); gap: 8px 18px; padding: 13px 16px; border-radius: 12px; background: var(--inset);
      border: 1px solid var(--line-strong); font-size: 14px; line-height: 1.4; }
    .reads .k { grid-column: 1 / -1; } .reads b { color: var(--muted); font-weight: 600; }
    .bids { display: flex; flex-direction: column; gap: 8px; }
    .bid { display: grid; grid-template-columns: 40px minmax(0, 1.2fr) minmax(0, 1fr) minmax(0, 1.35fr); gap: 14px; align-items: center; padding: 10px 16px;
      border-radius: 12px; background: var(--fill); border: 1px solid var(--line); cursor: pointer; }
    .bid.sel { border-color: var(--accent-line); background: var(--accent-soft); box-shadow: inset 4px 0 0 var(--accent); }
    .bid.out { opacity: .6; cursor: default; }
    .bid > span { display: flex; flex-direction: column; min-width: 0; }
    .bid b { font: 800 18px/1.2 var(--heading); } .bid .fig b { font-size: 26px; color: var(--accent); } .bid.out .fig b { color: var(--muted); } .bid b.go { font-size: 15px; }
    .bid small { color: var(--faint); font-size: 12.5px; }
    .ch:focus { outline: 3px solid var(--accent); outline-offset: 2px; }
  `,
})
export class BidDialog extends PadDialog {
  protected readonly d = inject<BidData>(MAT_DIALOG_DATA);
  protected readonly ref = inject(MatDialogRef<BidDialog, BidAnswer>);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly today = inject(CareerState).info()?.date;
  protected readonly money = money;
  protected readonly day = day;
  protected readonly abs = Math.abs;
  protected readonly words = ['', 'One', 'Two', 'Three', 'Four'];
  /** Rows once more than one club has been in for him, the ones that stopped included. */
  protected readonly many = this.d.talk.clubs.length > 1;
  protected readonly live = this.d.talk.clubs.filter(k => !k.out);
  protected readonly reads = this.live.length > 1 ? this.d.talk.tell : this.d.talk.leak;
  /** The bid ▲ ▼ is on, which the answers are about. */
  protected readonly bid = signal(this.live[0]);
  /** "€6m now, €6m on 1 July", when it is not all paid today. */
  protected readonly parts = computed(() => inParts(this.bid().fee, this.bid().terms, this.today));

  protected readonly choices = computed<{ what: BidChoice; text: string; small: string; off?: boolean }[]>(() => {
    const k = this.bid(), t = this.d.talk, on = this.many ? k.club : '';
    const list: { what: BidChoice; text: string; small: string; off?: boolean }[] = [
      { what: 'accept', text: `Accept ${money(k.fee)}`, small: k.goes ? (on || 'he leaves today') : `he won’t join ${k.club}`, off: !k.goes },
      { what: 'more', text: 'Ask for more…', small: k.goes ? (on ? `only ${on}` : 'name your price') : `he won’t join ${k.club}`, off: !k.goes },
    ];
    if (this.live.length > 1) list.push(t.due ? { what: 'tell', text: 'You told them', small: `they answer by ${day(t.due)}`, off: true }
      : { what: 'tell', text: 'Tell them', small: `the best bid is ${money(this.live[0].fee)}` });
    else if (t.leak.length) list.push({ what: 'leak', text: 'Leak it', small: 'tell the papers he is for sale' });
    else if (t.leakDue) list.push({ what: 'leak', text: 'In the papers', small: `you hear by ${day(t.leakDue)}`, off: true });
    list.push({ what: 'reject', text: 'Turn it down', small: on ? `${on}’s bid` : 'he stays' });
    return list;
  });

  constructor() {
    super();
    // as on the Bids screen, the focus starts on taking it
    padFocus('[data-ch="accept"]', { root: this.host.nativeElement, take: true });
  }

  protected under(k: { fee: number; was: number | null; terms: OfferView['terms'] | null }) {
    if (k.was) return `up from ${money(k.was)}`;
    const parts = inParts(k.fee, k.terms, this.today);
    const gap = k.fee - this.d.talk.value;
    return parts || (gap === 0 ? 'exactly his value' : `${money(Math.abs(gap))} ${gap > 0 ? 'over' : 'under'} his value`);
  }

  protected pick(offerId: number) {
    const k = this.live.find(x => x.offerId === offerId);
    if (k) this.bid.set(k);
  }

  protected give(x: { what: BidChoice; off?: boolean }) {
    if (!x.off) this.ref.close({ what: x.what, offerId: this.bid().offerId });
  }

  protected rowKey(e: KeyboardEvent) {
    if (this.live.length < 2 || (e.key !== 'ArrowUp' && e.key !== 'ArrowDown')) return;
    e.preventDefault();
    e.stopPropagation();
    const at = this.live.indexOf(this.bid()) + (e.key === 'ArrowDown' ? 1 : -1);
    this.bid.set(this.live[Math.max(0, Math.min(this.live.length - 1, at))]);
  }

  protected key(e: KeyboardEvent) {
    if (e.key !== 'ArrowLeft' && e.key !== 'ArrowRight') return;
    e.preventDefault();
    const all = [...this.host.nativeElement.querySelectorAll<HTMLElement>('[data-ch]')];
    const at = all.indexOf(e.currentTarget as HTMLElement) + (e.key === 'ArrowRight' ? 1 : -1);
    all[Math.max(0, Math.min(all.length - 1, at))]?.focus();
  }

  protected padHints() { return `${this.live.length > 1 ? '▲ ▼ Club · ' : ''}◀ ▶ Choose · A Answer · B Decide later`; }
  protected main() {}
}
