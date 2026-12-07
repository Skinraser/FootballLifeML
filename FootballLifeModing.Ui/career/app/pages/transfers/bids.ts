import { Component, computed, inject, signal } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { money } from '../../core/format';
import { OfferView, SquadRow } from '../../core/models';
import { confirm, firstValue, openCareerDialog } from '../../shared/dialogs';
import { NegotiationDialog, TalkData } from '../../shared/negotiation-dialog';
import { TransferStep, TxBar, TX_STYLES } from './common';

/**
 * The bids for your players, one at a time and the one that runs out first first: the bid fills
 * the screen with its three answers under it, and when you have given one the next bid comes up.
 */
@Component({
  selector: 'fl-transfers-bids',
  imports: [TxBar],
  template: `
    <div class="tx">
      <fl-tx-bar [crumbs]="['Transfers', 'Bids']">
        @if (offers().length > 1) { <span class="of">{{ at() + 1 }} of {{ offers().length }}</span> }
      </fl-tx-bar>
      @if (bid(); as o) {
        <div class="bids">
          <div class="big-bid">
            <span class="who">{{ o.buyer }} offer</span>
            <h2>{{ money(o.fee) }}</h2>
            <span class="for">for {{ o.player }}{{ him() ? ', ' + him()!.position + ', ' + him()!.age + ', level ' + him()!.level : '' }}</span>
            <div class="facts">
              <div><span class="k">Valued at</span><b>{{ money(o.value) }}</b></div>
              <div><span class="k">{{ o.fee >= o.value ? 'Over value' : 'Under value' }}</span>
                <b [class.good]="o.fee >= o.value" [class.bad]="o.fee < o.value">{{ o.fee >= o.value ? '+' : '−' }}{{ money(abs(o.fee - o.value)) }}</b></div>
              <div><span class="k">Open until</span><b class="gold">{{ o.expires }}</b></div>
            </div>
            @if (gap(); as g) { <p class="muted">{{ g }}</p> }
            <div class="choices">
              <button type="button" class="big-btn primary" data-first (click)="accept(o)">Accept {{ money(o.fee) }}</button>
              <button type="button" class="big-btn" (click)="askMore(o)">Ask for more…</button>
              <button type="button" class="big-btn danger" (click)="reject(o)">Turn it down</button>
            </div>
          </div>
          <aside class="queue">
            <span class="k">By when they need an answer</span>
            @for (b of offers(); track b.id; let i = $index) {
              <button type="button" class="qi" [class.on]="i === at()" (click)="at.set(i)">
                <b>{{ b.player }} · {{ money(b.fee) }}</b><span class="muted">{{ b.buyer }} · until {{ b.expires }}</span>
              </button>
            }
          </aside>
        </div>
      } @else {
        <p class="empty">No bids for your players right now. Clubs bid during the transfer windows, and far more often for a player
          you have put up for sale.</p>
      }
    </div>
  `,
  styles: [TX_STYLES, `
    .of { color: var(--faint); font: 600 15px var(--heading); }
    .bids { flex: 1; min-height: 0; display: grid; grid-template-columns: minmax(0, 1fr) 360px; gap: 18px; }
    .big-bid { display: flex; flex-direction: column; gap: 14px; padding: 28px 30px; border-radius: 20px; border: 1px solid var(--accent-line);
      background: linear-gradient(160deg, var(--accent-soft), var(--panel) 60%, var(--panel-2)); min-height: 0; overflow: auto; }
    .who { font: 700 20px var(--heading); color: var(--muted); }
    .big-bid h2 { margin: 0; font: 800 64px/1 var(--heading); color: var(--accent); }
    .for { font: 700 26px var(--heading); }
    .facts { display: grid; grid-template-columns: repeat(3, 1fr); gap: 10px; }
    .facts div { padding: 12px 14px; border-radius: 12px; background: rgba(0, 0, 0, .25); }
    .facts b { display: block; font: 700 22px var(--heading); }
    .good { color: var(--good); } .bad { color: var(--danger); } .gold { color: var(--accent); }
    .muted { margin: 0; font-size: 14px; }
    .choices { margin-top: auto; display: grid; grid-template-columns: repeat(3, 1fr); gap: 12px; }
    .choices .big-btn { height: 64px; font-size: 19px; }
    .queue { display: flex; flex-direction: column; gap: 10px; min-height: 0; overflow: auto; }
    .qi { text-align: left; padding: 14px 16px; border-radius: 14px; border: 1px solid var(--line); color: var(--text); cursor: pointer;
      background: linear-gradient(180deg, var(--panel), var(--panel-2)); display: flex; flex-direction: column; gap: 3px; }
    .qi.on { border-color: var(--accent-line); background: var(--accent-soft); }
    .qi b { font: 700 18px var(--heading); }
  `],
})
export class TransfersBidsPage extends TransferStep {
  protected override readonly hints = 'A Choose · LT / RT Previous / next bid · Y His profile · B Back';
  protected override readonly hasSecondary = true;
  private readonly dialog = inject(MatDialog);
  protected readonly abs = Math.abs;
  protected readonly offers = signal<OfferView[]>([]);
  protected readonly squad = signal<SquadRow[]>([]);
  protected readonly at = signal(0);
  protected readonly bid = computed(() => this.offers()[Math.min(this.at(), this.offers().length - 1)] ?? null);
  protected readonly him = computed(() => this.squad().find(p => p.id === this.bid()?.playerId) ?? null);
  /** What selling him would leave behind: the next man at his position, if he starts. */
  protected readonly gap = computed(() => {
    const h = this.him();
    if (!h) return null;
    const same = this.squad().filter(p => p.id !== h.id && p.position === h.position).sort((a, b) => b.level - a.level);
    if (!h.slot) return `He is not in your XI.`;
    return same.length ? `He starts for you. Selling him leaves ${h.position} to ${same[0].name} (${same[0].level}).`
      : `He starts for you, and nobody else plays ${h.position}.`;
  });

  protected async load() {
    const [offers, squad] = await Promise.all([this.api.offers(), this.api.squad().catch(() => [])]);
    const keep = this.bid()?.id;
    const sorted = [...offers].sort((a, b) => a.expires.localeCompare(b.expires));
    this.offers.set(sorted);
    this.squad.set(squad);
    const i = sorted.findIndex(o => o.id === keep);
    this.at.set(i >= 0 ? i : Math.min(this.at(), Math.max(0, sorted.length - 1)));
    this.focus('[data-first]');
  }

  protected override tabStep(step: number): boolean {
    const n = this.offers().length;
    if (n) this.at.set((this.at() + step + n) % n);
    return true;
  }

  protected override secondary() {
    const o = this.bid();
    if (o) void this.router.navigate(['/transfers/player', o.playerId]);
  }

  protected async accept(o: OfferView) {
    const yes = await confirm(this.dialog, {
      title: `Sell ${o.player} to ${o.buyer}?`,
      text: `${o.buyer} pay ${money(o.fee)} for him, against a value of ${money(o.value)}. He leaves your squad today `
        + 'and the fee goes into your transfer budget.',
      confirm: `Accept ${money(o.fee)}`, cancel: 'Think about it',
    });
    if (!yes) return;
    await this.notify.guard(async () => {
      this.notify.info((await this.api.acceptOffer(o.id)).message);
      await this.state.changed();
    });
  }

  protected async askMore(o: OfferView) {
    await this.notify.guard(async () => {
      const card = await this.api.player(o.playerId);
      const ref = openCareerDialog<NegotiationDialog, TalkData, boolean>(this.dialog, NegotiationDialog, {
        kind: 'sell', card, yourClub: this.state.info()?.club ?? null, offer: o,
      });
      if (await firstValue(ref.afterClosed())) await this.state.changed();
    });
  }

  protected async reject(o: OfferView) {
    const yes = await confirm(this.dialog, {
      title: `Turn down the bid for ${o.player}?`,
      text: `${o.buyer} are offering ${money(o.fee)}. Turning it down ends these talks; they may come back with more, or not at all.`,
      confirm: 'Turn it down', cancel: 'Keep it open', danger: true,
    });
    if (!yes) return;
    await this.notify.guard(async () => {
      await this.api.rejectOffer(o.id);
      this.notify.info(`Bid from ${o.buyer} turned down`);
      await this.load();
    });
  }
}
