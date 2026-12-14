import { Component, computed, inject, signal } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { Crest } from '@ui/shared/crest';
import { day, money } from '../../core/format';
import { OfferView, SquadRow } from '../../core/models';
import { padFocus } from '../../shared/pad-list';
import { answerBid } from '../../shared/transfer-actions';
import { CARD_STYLES, TransferStep, TxBar, TX_STYLES, daysLeft } from './common';

/**
 * The bids for your players (docs/mockups, Transfers on a pad): what is on the table in four tiles,
 * then a card a bid, soonest to run out first, with the fee against his value. A on a card answers
 * it in the inbox's popup, so a bid is answered the same way wherever you meet it.
 */
@Component({
  selector: 'fl-transfers-bids',
  imports: [TxBar, Crest],
  template: `
    <div class="tx">
      <fl-tx-bar [crumbs]="['Transfers', 'Bids']" />
      @if (offers().length) {
        <div class="sum">
          <div><span class="k">Open bids</span><b>{{ offers().length }}</b></div>
          <div><span class="k">On the table</span><b class="gold">{{ money(total()) }}</b></div>
          <div><span class="k">Next to run out</span><b>{{ day(offers()[0].expires) }}</b>@if (left(offers()[0]); as n) { <small>{{ n }}</small> }</div>
          <div><span class="k">If you took them all</span><b class="good">−{{ money(wages()) }}</b><small>off the wage bill a week</small></div>
        </div>
        <div class="scroll">
          <div class="cards">
            @for (o of offers(); track o.id; let i = $index) {
              <button type="button" class="pc" [attr.data-first]="i === 0 ? '' : null" [attr.data-bid]="o.id" (click)="answer(o)">
                <div class="hd">
                  <fl-crest kind="clubs" [id]="o.buyerId" [name]="o.buyer" />
                  <div class="who"><b>{{ o.buyer }}</b><small>bid {{ day(o.date) }}</small></div>
                  <span class="pill" [class.hot]="soon(o)" [class.mute]="!soon(o)">{{ left(o) ?? 'until ' + day(o.expires) }}</span>
                </div>
                <div class="amt">{{ money(o.fee) }}<small>for</small></div>
                <div><div class="name">{{ o.player }}</div>
                  <div class="sub">{{ line(o) }}</div></div>
                <div class="vb"><i [style.width.%]="bar(o)" [style.background]="o.fee >= o.value ? 'var(--good)' : 'var(--info)'"></i><u [style.left.%]="mark"></u></div>
                <div class="lg"><span>the offer</span><span>the mark is his value, {{ money(o.value) }}</span></div>
                @if (o.fans) { <p class="fans"><b>The supporters</b> {{ o.fans }}</p> }
                <div class="ft">
                  @if (o.fee === o.value) { <span>Exactly his value</span> }
                  @else { <span>{{ o.fee > o.value ? 'Over' : 'Under' }} his value by <b [class.good]="o.fee > o.value" [class.bad]="o.fee < o.value">{{ money(abs(o.fee - o.value)) }}</b></span> }
                  <span class="sp"></span><kbd>A</kbd>Answer
                </div>
              </button>
            }
          </div>
        </div>
      } @else {
        <p class="empty">No bids for your players right now. Clubs bid during the transfer windows, and far more often for a player
          you have put up for sale.</p>
      }
    </div>
  `,
  styles: [TX_STYLES, CARD_STYLES, `
    .fans { margin: 0; font-size: 12.5px; line-height: 1.45; color: var(--muted); }
    .fans b { margin-right: 4px; font: 600 10.5px var(--body-font); letter-spacing: .12em; text-transform: uppercase; color: #B3A8FF; }
  `],
})
export class TransfersBidsPage extends TransferStep {
  protected override readonly hints = 'A Answer · Y His profile · B Back';
  protected override readonly hasSecondary = true;
  private readonly dialog = inject(MatDialog);
  protected readonly day = day;
  protected readonly abs = Math.abs;
  /** His value sits two thirds of the way along the bar, so a bid half as much again fills it. */
  protected readonly mark = 100 / 1.5;
  protected readonly offers = signal<OfferView[]>([]);
  protected readonly squad = signal<SquadRow[]>([]);
  protected readonly total = computed(() => this.offers().reduce((s, o) => s + o.fee, 0));
  protected readonly wages = computed(() => {
    const ids = new Set(this.offers().map(o => o.playerId));
    return this.squad().filter(p => ids.has(p.id)).reduce((s, p) => s + p.wage, 0);
  });

  protected async load() {
    const [offers, squad] = await Promise.all([this.api.offers(), this.api.squad().catch(() => [])]);
    this.offers.set([...offers].sort((a, b) => a.expires.localeCompare(b.expires)));
    this.squad.set(squad);
    this.focus('[data-first]');
  }

  protected line(o: OfferView) {
    const h = this.squad().find(p => p.id === o.playerId);
    return h ? `${h.position} · ${h.age} · level ${h.level} · ${money(h.wage)} a week` : '';
  }

  protected left(o: OfferView): string | null {
    const n = daysLeft(this.state.info()?.date, o.expires);
    return n === null ? null : n <= 0 ? 'last day' : n === 1 ? '1 day left' : `${n} days left`;
  }

  protected soon(o: OfferView) {
    const n = daysLeft(this.state.info()?.date, o.expires);
    return n !== null && n <= 7;
  }

  protected bar(o: OfferView) {
    return o.value ? Math.max(2, Math.min(100, o.fee / (o.value * 1.5) * 100)) : 100;
  }

  protected async answer(o: OfferView) {
    await answerBid({ dialog: this.dialog, api: this.api, notify: this.notify, state: this.state }, o, this.squad());
    await this.load();
    requestAnimationFrame(() => padFocus([`.tx [data-bid="${o.id}"]`, '.tx [data-first]'], { take: true }));
  }

  private current(): OfferView | null {
    const id = Number((document.activeElement as HTMLElement | null)?.getAttribute('data-bid'));
    return this.offers().find(o => o.id === id) ?? this.offers()[0] ?? null;
  }

  protected override secondary() {
    const o = this.current();
    if (o) void this.router.navigate(['/transfers/player', o.playerId]);
  }
}
