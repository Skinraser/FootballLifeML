import { Component, computed, inject, signal } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { day } from '../../core/format';
import { Listed, OfferView, SquadRow } from '../../core/models';
import { firstValue, openCareerDialog } from '../../shared/dialogs';
import { padFocus } from '../../shared/pad-list';
import { PickPlayerData, PickPlayerDialog } from '../../shared/pick-player-dialog';
import { priceHim } from '../../shared/transfer-actions';
import { CARD_STYLES, POSITION_ORDER, TransferStep, TxBar, TX_STYLES } from './common';

/**
 * Your players up for sale (docs/mockups, Transfers on a pad): four tiles, then a card a listed man
 * with his price against the price that sells and the best bid in for him. A changes the price in
 * the same popup as his Squad page; the last card (X) picks someone from the squad to put up.
 */
@Component({
  selector: 'fl-transfers-selling',
  imports: [TxBar],
  template: `
    <div class="tx">
      <fl-tx-bar [crumbs]="['Transfers', 'Selling']" />
      <div class="sum">
        <div><span class="k">Up for sale</span><b>{{ listed().length }}</b></div>
        <div><span class="k">Asking in all</span><b class="gold">{{ money(asking()) }}</b></div>
        <div><span class="k">Wages they take with them</span><b>{{ money(wages()) }}</b><small>a week</small></div>
        <div><span class="k">Bids in</span><b class="good">{{ bidsIn() }}</b></div>
      </div>
      <div class="scroll">
        <div class="cards four">
          @for (l of listed(); track l.playerId; let i = $index) {
            <button type="button" class="pc" [attr.data-first]="i === 0 ? '' : null" [attr.data-player]="l.playerId" (click)="price(l.playerId)">
              <div class="hd">
                <span class="rt">{{ l.level }}</span>
                <div class="who"><b>{{ l.name }}</b><small>{{ l.position }} · {{ l.age }} · {{ money(l.wage) }} a week</small></div>
                @if (bid(l); as b) { <span class="pill good">a bid is in</span> }
                @else if (l.interest) { <span class="pill info">asked about</span> }
                @else { <span class="pill mute">quiet</span> }
              </div>
              <div class="amt">{{ money(l.asking) }}<small>asking</small></div>
              <div class="vb zones"><u [style.left.%]="mark(l)"></u></div>
              <div class="lg"><span>sells quickly</span><span>sells at {{ money(l.suggested) }}</span><span>few will pay</span></div>
              <div class="ft">
                @if (bid(l); as b) { <span>{{ b.buyer }} offer <b>{{ money(b.fee) }}</b></span> }
                @else { <span>Listed {{ day(l.listed) }}</span> }
                <span class="sp"></span><kbd>A</kbd>Price
              </div>
            </button>
          }
          <button type="button" class="pc add" [attr.data-first]="listed().length ? null : ''" data-add (click)="add()">
            <span class="plus">+</span><b>Put someone up for sale</b><small>Pick from your squad, then name a price</small><kbd>X</kbd>
          </button>
        </div>
        <p class="muted note">A listed player is asked about far more often than one who is not, and the clubs that want a player of his kind come to you.</p>
      </div>
    </div>
  `,
  styles: [TX_STYLES, CARD_STYLES, `
    .cards.four { grid-template-columns: repeat(4, minmax(0, 1fr)); align-items: stretch; }
    .pc.add { min-height: 0; }
    .note { margin: 0; font-size: 13px; }
  `],
})
export class TransfersSellingPage extends TransferStep {
  protected override readonly hints = 'A Change the price · X Put someone up · Y His profile · View Take him off · B Back';
  protected override readonly hasSecondary = true;
  protected override readonly hasThird = true;
  private readonly dialog = inject(MatDialog);
  protected readonly day = day;
  protected readonly squad = signal<SquadRow[]>([]);
  protected readonly listed = signal<Listed[]>([]);
  protected readonly offers = signal<OfferView[]>([]);
  protected readonly asking = computed(() => this.listed().reduce((s, l) => s + l.asking, 0));
  protected readonly wages = computed(() => this.listed().reduce((s, l) => s + l.wage, 0));
  protected readonly bidsIn = computed(() => this.listed().filter(l => this.bid(l)).length);
  private first = true;

  protected async load() {
    const [squad, selling, offers] = await Promise.all([this.api.squad().catch(() => []), this.api.selling(), this.api.offers().catch(() => [])]);
    this.squad.set(squad);
    this.listed.set(selling.listed);
    this.offers.set(offers);
    if (this.first) { this.first = false; padFocus('.tx [data-first]'); }
  }

  /** The best bid in for him, if any. */
  protected bid(l: Listed): OfferView | null {
    return this.offers().filter(o => o.playerId === l.playerId).sort((a, b) => b.fee - a.fee)[0] ?? null;
  }

  /** Where his price sits: the price that sells at 45% of the bar, the red from 70% (half as much again). */
  protected mark(l: Listed) {
    const ref = l.suggested || l.value;
    return ref ? Math.max(1, Math.min(99, l.asking / ref * 45)) : 50;
  }

  protected async price(id: number) {
    const ctx = { dialog: this.dialog, api: this.api, notify: this.notify, state: this.state };
    if (await priceHim(ctx, id)) await this.load();
    requestAnimationFrame(() => padFocus([`.tx [data-player="${id}"]`, '.tx [data-first]'], { take: true }));
  }

  protected async add() {
    const order = (pos: string) => { const i = POSITION_ORDER.indexOf(pos); return i < 0 ? 99 : i; };
    const listed = new Set(this.listed().map(l => l.playerId));
    const players = this.squad().filter(p => !listed.has(p.id) && !p.loan)
      .sort((a, b) => order(a.position) - order(b.position) || b.level - a.level);
    const ref = openCareerDialog<PickPlayerDialog, PickPlayerData, number>(this.dialog, PickPlayerDialog,
      { what: 'Put up for sale', title: 'Who do you want to sell?', players }, { width: 'min(820px, 92vw)', autoFocus: false });
    const id = await firstValue(ref.afterClosed());
    if (id) await this.price(id);
    else padFocus('.tx [data-add]', { take: true });
  }

  private current(): number | null {
    const id = Number((document.activeElement as HTMLElement | null)?.getAttribute('data-player'));
    return id || null;
  }

  protected override primary() { void this.add(); }

  protected override secondary() {
    const id = this.current();
    if (id) void this.router.navigate(['/transfers/player', id]);
  }

  /** View: off the list, for the card the pad is on. */
  protected override third() {
    const id = this.current();
    if (!id) return;
    void this.notify.guard(async () => {
      this.notify.info((await this.api.unlist(id)).message);
      await this.load();
      padFocus('.tx [data-first]', { take: true });
    });
  }
}
