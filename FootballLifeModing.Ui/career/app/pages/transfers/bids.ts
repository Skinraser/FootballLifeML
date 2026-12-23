import { Component, computed, inject, signal } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { Crest } from '@ui/shared/crest';
import { day, money } from '../../core/format';
import { AgreedDeal, OfferView, SentOffer, SquadRow } from '../../core/models';
import { inParts, payNow } from '../../shared/deal-terms';
import { padFocus } from '../../shared/pad-list';
import { openSentOffer } from '../../shared/sent-offer';
import { answerBid } from '../../shared/transfer-actions';
import { CARD_STYLES, TransferStep, TxBar, TX_STYLES, daysLeft } from './common';

/**
 * Your own offers beside the bids for your players (docs/mockups, 126): the ones answered first, for
 * they wait on you, then the rest by the day the answer comes, each opening the offer popup where its
 * talk stands. The bids for your players (docs/mockups, Transfers on a pad): what is on the table in tiles,
 * then a card a bid, soonest to run out first, with the fee against his value. A on a card answers
 * it in the inbox's popup, so a bid is answered the same way wherever you meet it.
 */
@Component({
  selector: 'fl-transfers-bids',
  imports: [TxBar, Crest],
  template: `
    <div class="tx">
      <fl-tx-bar [crumbs]="['Transfers', 'Bids']" />
      @if (offers().length || sold().length || sent().length) {
        <div class="sum">
          @if (sent().length) {
            <div><span class="k">Your offers out</span><b>{{ sent().length }}</b><small>{{ answered() ? answered() + ' answered' : 'waiting for an answer' }}</small></div>
            @if (nextAnswer(); as n) { <div><span class="k">Next answer</span><b>{{ short(n) }}</b><small>{{ inDays(n) }}</small></div> }
            @if (cost()) { <div><span class="k">If they all say yes</span><b class="gold">{{ money(cost()) }}</b><small>in fees; nothing is held until then</small></div> }
          }
          <div><span class="k">{{ sent().length ? 'Bids for yours' : 'Open bids' }}</span><b>{{ offers().length }}</b>@if (men().length < offers().length) { <small>for {{ men().length }} player{{ men().length === 1 ? '' : 's' }}</small> }</div>
          @if (!sent().length) { <div><span class="k">On the table</span><b class="gold">{{ money(total()) }}</b></div> }
          @if (offers().length) {
            <div><span class="k">Next to run out</span><b>{{ day(offers()[0].expires) }}</b>@if (left(offers()[0]); as n) { <small>{{ n }}</small> }</div>
          }
          @if (sold().length) {
            <div><span class="k">Agreed</span><b class="info">{{ sold().length }}</b><small>leaves {{ day(sold()[0].movesOn) }} · {{ money(soldFees()) }}</small></div>
          }
          @if (offers().length && !sent().length) {
            <div><span class="k">If you took them all</span><b class="good">−{{ money(wages()) }}</b><small>off the wage bill a week</small></div>
          }
        </div>
        <div class="lanes" [class.split]="both()">
        @if (sent().length) {
          <div class="lane">
            <div class="sec"><h3>Your offers</h3><small>answered ones first, then the soonest answer</small></div>
            <div class="scroll"><div class="cards" [class.two]="both()">
              @for (s of sent(); track s.id; let i = $index) {
                <button type="button" class="pc" [attr.data-first]="i === 0 ? '' : null" [attr.data-sent]="s.playerId" (click)="open(s)">
                  <div class="hd">
                    @if (s.clubId) { <fl-crest kind="clubs" [id]="s.clubId" [name]="s.club ?? ''" /> }
                    <div class="who"><b>{{ s.club ?? 'Free agent' }}</b><small>{{ s.status === 'answered' ? 'answered ' + short(s.due) : 'sent ' + short(s.sent) }}</small></div>
                    <span class="pill" [class.hot]="s.status === 'answered'" [class.info]="s.status === 'waiting' && s.stage === 'man'" [class.mute]="s.status === 'waiting' && s.stage === 'club'">
                      {{ s.status === 'answered' ? 'Reply' : (s.stage === 'man' ? 'he answers ' : 'by ') + short(s.due) }}</span>
                  </div>
                  <div class="amt">{{ figure(s) }}<small>{{ against(s) }}</small></div>
                  <div><div class="name">{{ s.player }}</div><div class="sub">{{ s.position }} · {{ s.age }} · level {{ s.level }}</div></div>
                  <div class="ft"><span>{{ standing(s) }}</span><span class="sp"></span><kbd>A</kbd>{{ s.status === 'answered' ? 'Reply' : 'See it' }}</div>
                </button>
              }
            </div></div>
          </div>
        }
        @if (offers().length || sold().length || !sent().length) {
        <div class="lane">
          @if (sent().length) { <div class="sec"><h3>Bids for your players</h3></div> }
        <div class="scroll">
          <div class="cards" [class.two]="both()">
            @for (a of sold(); track a.playerId; let i = $index) {
              <button type="button" class="pc" [attr.data-first]="i === 0 && !sent().length ? '' : null" [attr.data-sold]="a.playerId" (click)="his(a.playerId)">
                <div class="hd">
                  <fl-crest kind="clubs" [id]="a.toClubId" [name]="a.toClub" />
                  <div class="who"><b>{{ a.toClub }}</b><small>agreed {{ day(a.agreedOn) }}</small></div>
                  <span class="pill info">agreed</span>
                </div>
                <div class="amt">{{ a.kind === 'free' ? 'Free' : money(a.fee) }}<small>{{ a.kind === 'free' ? 'when his contract ends' : 'for' }}</small></div>
                <div><div class="name">{{ a.player }}</div><div class="sub">{{ lineOf(a.playerId) }}</div></div>
                <div class="agreedline">Agreed {{ day(a.agreedOn) }} · he leaves for {{ a.toClub }} on {{ day(a.movesOn) }}</div>
                <div class="ft">
                  @if (a.kind === 'transfer' && worthOf(a.playerId); as v) {
                    <span>{{ a.fee >= v ? 'Over' : 'Under' }} his value by <b [class.good]="a.fee >= v" [class.bad]="a.fee < v">{{ money(abs(a.fee - v)) }}</b></span>
                  }
                  <span class="sp"></span><kbd>A</kbd>His page
                </div>
              </button>
            }
            @for (g of men(); track g[0].playerId; let i = $index) {
              @let o = g[0];
              @if (g.length > 1) {
              <button type="button" class="pc many" [attr.data-first]="i === 0 && !sold().length && !sent().length ? '' : null" [attr.data-bid]="o.id" (click)="answer(o)">
                <div class="hd">
                  <div class="who"><b>{{ o.player }}</b><small>{{ line(o) }}</small></div>
                  <span class="pill hot">{{ g.length }} clubs</span>
                </div>
                @for (k of g; track k.id) {
                  <div class="club">
                    <fl-crest kind="clubs" [id]="k.buyerId" [name]="k.buyer" />
                    <div class="who"><b>{{ k.buyer }}</b><small>bid {{ day(k.date) }} · until {{ day(k.expires) }}</small></div>
                    <div class="fig"><b>{{ money(k.fee) }}</b><small>{{ k.was ? 'up from ' + money(k.was) : inParts(k.fee, k.terms, state.info()?.date) }}</small></div>
                  </div>
                }
                @if (o.fans) { <p class="fans"><b>The supporters</b> {{ o.fans }}</p> }
                <div class="ft"><span>His value is <b>{{ money(o.value) }}</b>{{ o.leaked ? ' · in the papers since ' + day(o.leaked) : '' }}</span>
                  <span class="sp"></span><kbd>A</kbd>Answer</div>
              </button>
              } @else {
              <button type="button" class="pc" [attr.data-first]="i === 0 && !sold().length && !sent().length ? '' : null" [attr.data-bid]="o.id" (click)="answer(o)">
                <div class="hd">
                  <fl-crest kind="clubs" [id]="o.buyerId" [name]="o.buyer" />
                  <div class="who"><b>{{ o.buyer }}</b><small>bid {{ day(o.date) }}</small></div>
                  <span class="pill" [class.hot]="soon(o)" [class.mute]="!soon(o)">{{ left(o) ?? 'until ' + day(o.expires) }}</span>
                </div>
                <div class="amt">{{ money(o.fee) }}<small>{{ inParts(o.fee, o.terms, state.info()?.date) || 'for' }}</small></div>
                <div><div class="name">{{ o.player }}</div>
                  <div class="sub">{{ line(o) }}</div></div>
                <div class="vb"><i [style.width.%]="bar(o)" [style.background]="o.fee >= o.value ? 'var(--good)' : 'var(--info)'"></i><u [style.left.%]="mark"></u></div>
                <div class="lg"><span>the offer</span><span>the mark is his value, {{ money(o.value) }}</span></div>
                @if (o.fans) { <p class="fans"><b>The supporters</b> {{ o.fans }}</p> }
                <div class="ft">
                  @if (o.fee === o.value) { <span>Exactly his value</span> }
                  @else { <span>{{ o.fee > o.value ? 'Over' : 'Under' }} his value by <b [class.good]="o.fee > o.value" [class.bad]="o.fee < o.value">{{ money(abs(o.fee - o.value)) }}</b></span> }
                  @if (o.leaked) { <span>In the papers since {{ day(o.leaked) }}</span> }
                  <span class="sp"></span><kbd>A</kbd>Answer
                </div>
              </button>
              }
            }
          </div>
        </div>
        </div>
        }
        </div>
      } @else {
        <p class="empty">No offers of yours out, and no bids for your players right now. Clubs bid during the transfer windows, and far more often for a player
          you have put up for sale.</p>
      }
    </div>
  `,
  styles: [TX_STYLES, CARD_STYLES, `
    .agreedline { display: flex; align-items: center; gap: 8px; padding: 9px 12px; border-radius: 12px; background: var(--info-soft);
      color: #8cc4ff; font-size: 13px; font-weight: 600; }
    .lanes { flex: 1; min-height: 0; display: grid; grid-template-columns: minmax(0, 1fr); gap: 22px; }
    .lanes.split { grid-template-columns: minmax(0, 3fr) minmax(0, 2fr); }
    .lane { display: flex; flex-direction: column; gap: 12px; min-width: 0; min-height: 0; }
    .cards.two { grid-template-columns: repeat(2, minmax(0, 1fr)); }
    .sec { display: flex; align-items: baseline; gap: 10px; }
    .sec h3 { margin: 0; font: 800 22px var(--heading); }
    .sec small { color: var(--faint); }
    .sum b.info { color: var(--info); }
    .cards.two .pc.many { grid-column: 1 / -1; }
    .club { display: flex; align-items: center; gap: 13px; padding: 9px 13px; border-radius: 12px; background: var(--fill); border: 1px solid var(--line); --crest-size: 36px; }
    .club .who b { font-size: 18px; }
    .club .fig { display: flex; flex-direction: column; text-align: right; } .club .fig b { font: 800 22px/1.1 var(--heading); color: var(--accent); }
    .club .fig small { color: var(--faint); font-size: 12.5px; }
    .fans { margin: 0; font-size: 12.5px; line-height: 1.45; color: var(--muted); }
    .fans b { margin-right: 4px; font: 600 10.5px var(--body-font); letter-spacing: .12em; text-transform: uppercase; color: #B3A8FF; }
  `],
})
export class TransfersBidsPage extends TransferStep {
  protected override readonly hints = 'A Reply / answer · Y His profile · B Back';
  protected override readonly hasSecondary = true;
  private readonly dialog = inject(MatDialog);
  protected readonly day = day;
  protected readonly abs = Math.abs;
  protected readonly inParts = inParts;
  /** His value sits two thirds of the way along the bar, so a bid half as much again fills it. */
  protected readonly mark = 100 / 1.5;
  protected readonly offers = signal<OfferView[]>([]);
  /** The bids a man at a time, the soonest to run out first, and the clubs after him by what they offer (docs/mockups, 147). */
  protected readonly men = computed(() => [...new Set(this.offers().map(o => o.playerId))]
    .map(id => this.offers().filter(o => o.playerId === id).sort((a, b) => b.fee - a.fee)));
  /** Your own offers: answered ones first, then by the day the answer comes (CareerGame.SentOffers). */
  protected readonly sent = signal<SentOffer[]>([]);
  /** Offers of yours and something of theirs: two lanes side by side. */
  protected readonly both = computed(() => this.sent().length > 0 && this.offers().length + this.sold().length > 0);
  protected readonly answered = computed(() => this.sent().filter(s => s.status === 'answered').length);
  protected readonly nextAnswer = computed(() => this.sent().find(s => s.status === 'waiting')?.due ?? null);
  protected readonly cost = computed(() => this.sent().reduce((n, s) => n + payNow(s.fee, s.terms), 0));
  protected readonly squad = signal<SquadRow[]>([]);
  /** Your players sold out of a window, waiting for the next one to leave. */
  protected readonly sold = signal<AgreedDeal[]>([]);
  protected readonly soldFees = computed(() => this.sold().reduce((s, a) => s + a.fee, 0));
  protected readonly total = computed(() => this.men().reduce((s, g) => s + g[0].fee, 0));
  protected readonly wages = computed(() => {
    const ids = new Set(this.offers().map(o => o.playerId));
    return this.squad().filter(p => ids.has(p.id)).reduce((s, p) => s + p.wage, 0);
  });

  protected async load() {
    const [offers, squad, agreed, sent] = await Promise.all([this.api.offers(), this.api.squad().catch(() => []), this.api.agreedDeals().catch(() => []),
      this.api.sentOffers()]);
    this.sent.set(sent);
    this.offers.set([...offers].sort((a, b) => a.expires.localeCompare(b.expires)));
    this.sold.set(agreed.filter(a => a.kind !== 'loan' && !a.in));
    this.squad.set(squad);
    this.focus('[data-first]');
  }

  protected short(iso: string) {
    return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { weekday: 'short', day: 'numeric', month: 'short' });
  }

  protected inDays(iso: string) {
    const n = daysLeft(this.state.info()?.date, iso);
    return n === null ? '' : n <= 0 ? 'today' : n === 1 ? 'tomorrow' : `in ${n} days`;
  }

  protected figure(s: SentOffer) {
    return s.kind === 'loan' ? `${s.wageShare}%` : s.clubId && s.kind !== 'free' ? money(s.fee) : money(s.wage);
  }

  protected against(s: SentOffer) {
    if (s.kind === 'loan') return s.answer === 'countered' && s.asking ? `they want ${s.asking}%` : 'of his wages, on loan';
    if (!s.clubId) return 'a week';
    if (s.kind === 'free') return 'a week, from the summer';
    if (s.stage === 'man' || s.answer === 'terms') return 'agreed';
    const wants = s.asking ?? s.talk?.wants;
    return wants ? `they want ${money(wants)}` : '';
  }

  /** The one line that says where it stands. */
  protected standing(s: SentOffer) {
    const t = s.talk;
    if (s.status === 'answered') {
      const tries = t ? `${t.left} more ${t.left === 1 ? 'try' : 'tries'}` : '';
      if (s.answer === 'terms') return `He wants ${money(s.wageAsked ?? t?.wants ?? 0)} a week`;
      if (s.answer === 'option') return `The option: they want ${money(s.asking ?? 0)}`;
      return t?.moved && s.kind !== 'loan' ? `Down from ${money(t.opening)} · ${tries}` : tries;
    }
    if (s.stage === 'man') return s.clubId && s.kind !== 'free' ? `${s.club} said yes: it is up to him now` : 'He is thinking it over';
    return t?.rival ? `${t.rival} are in for him too` : 'They are thinking it over';
  }

  protected async open(s: SentOffer) {
    await this.notify.guard(() => openSentOffer(this.dialog, this.api, this.state, s.playerId));
    await this.load();
    requestAnimationFrame(() => padFocus([`.tx [data-sent="${s.playerId}"]`, '.tx [data-first]'], { take: true }));
  }

  protected line(o: OfferView) { return this.lineOf(o.playerId); }

  protected lineOf(id: number) {
    const h = this.squad().find(p => p.id === id);
    return h ? `${h.position} · ${h.age} · level ${h.level} · ${money(h.wage)} a week` : '';
  }

  protected worthOf(id: number) { return this.squad().find(p => p.id === id)?.value ?? null; }

  protected his(id: number) { void this.router.navigate(['/squad/player', id]); }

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
    await answerBid({ dialog: this.dialog, api: this.api, notify: this.notify, state: this.state }, o.playerId, this.squad());
    await this.load();
    requestAnimationFrame(() => padFocus([`.tx [data-bid="${o.id}"]`, '.tx [data-first]'], { take: true }));
  }

  private current(): OfferView | null {
    const sold = Number((document.activeElement as HTMLElement | null)?.getAttribute('data-sold'));
    if (sold) return null;
    const id = Number((document.activeElement as HTMLElement | null)?.getAttribute('data-bid'));
    return this.offers().find(o => o.id === id) ?? this.offers()[0] ?? null;
  }

  protected override secondary() {
    const mine = Number((document.activeElement as HTMLElement | null)?.getAttribute('data-sent'));
    if (mine) { void this.router.navigate(['/transfers/player', mine]); return; }
    const sold = Number((document.activeElement as HTMLElement | null)?.getAttribute('data-sold'));
    if (sold) { this.his(sold); return; }
    const o = this.current();
    if (o) void this.router.navigate(['/transfers/player', o.playerId]);
  }
}
