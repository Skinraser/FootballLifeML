import { Component, ElementRef, computed, effect, inject, signal } from '@angular/core';
import { NgTemplateOutlet } from '@angular/common';
import { MAT_DIALOG_DATA, MatDialog, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { CareerApi } from '../core/career-api';
import { CareerState } from '../core/career-state';
import { day, money, status } from '../core/format';
import { monthYear } from '../pages/squad-common';
import { ContractAsk, DealTerms, LoanRequest, Negotiation, OfferView, PlayerCard, SaleQuote, SentOffer } from '../core/models';
import { firstValue, openCareerDialog } from './dialogs';
import { PadDialog } from './pad-dialog';
import { PLAIN, inParts } from './deal-terms';
import { ContractRows, extrasOf, placeOf } from './contract-rows';
import { answerDay } from './sent-day';
import { padFocus, stepperColumn } from './pad-list';
import { POPUP_STYLES, SCALE_STYLES } from './squad-dialogs';
import { Stepper, stepFor } from './stepper';

// The talks over a man of yours (a bid, a new contract, a loan out, a club's loan request), built
// like the sale price popup (squad-dialogs, SellDialog):
// one big figure moved with ◀ ▶ over a scale that marks what matters, a verdict under it, the
// facts, and the other side's answer in the popup rather than in a thread.

/** One thing the other side said. */
interface Reply { who: string; text: string; tone: 'them' | 'him' | 'good' | 'bad' }

const REPLY_STYLES = `
  .reply { padding: 11px 15px; border-radius: 12px; border: 1px solid var(--line-strong); background: var(--inset); font-size: 15px; line-height: 1.45; }
  .reply .k { margin-right: 6px; }
  .reply.good { border-color: var(--good); background: var(--good-soft); }
  .reply.bad { border-color: var(--danger); background: var(--danger-soft); }
  .reply.him { border-color: var(--info); background: var(--info-soft); }
  .per { font: 500 12px var(--body-font); color: var(--faint); margin-left: 2px; }
  .facts .mood b { font-size: 15px; line-height: 1.25; }
  .facts .mood.firm { border-color: var(--danger); }
  .buttons { align-items: center; }
  .buttons .muted { margin-right: auto; color: var(--faint); font-size: 13px; }
  .btn:disabled { opacity: .5; }
`;

/** How many more goes they will give you, said of a club as "they" and of a man asking for his own wages as "he". */
function patience(t: Negotiation): string {
  const he = t.kind === 'contract';
  if (t.firm) return he ? 'He will not move off this.' : 'They will not move off this.';
  if (t.left <= 0) return he ? 'He is out of patience.' : 'They are out of patience.';
  return `${t.left} more ${t.left === 1 ? 'try' : 'tries'} before ${he ? 'he walks' : 'they walk'} away.`;
}

export interface HaggleData {
  offer: OfferView;
  card: PlayerCard;
  /** What the market makes of him (CareerGame.QuoteSale), for the marks on the scale; null when it could not be had. */
  quote: SaleQuote | null;
  yourClub: string | null;
}

/**
 * Asking a bidding club for more: your price on the big stepper, starting a step over the price that
 * sells, never under their bid, with a share of the next sale and the seasons they pay over under it
 * (docs/mockups, 132), which ▲ ▼ move between; the scale marks their bid, the price that sells and the price nobody
 * pays. X asks, Y takes the bid as it stands. Their answer comes back in the popup: paid, improved
 * (the bid and the floor move up), or walked away. Closes with whether anything changed.
 */
@Component({
  selector: 'fl-haggle-dialog',
  imports: [MatDialogModule, Stepper],
  template: `
    <div class="pop" (keydown)="column($event)">
      <div>
        <span class="k">Ask {{ bid().buyer }} for more</span>
        <h2>{{ p.name }}</h2>
        <p class="sub">{{ p.position }} · {{ p.age }} yrs · level {{ p.level }}.
          They offer {{ money(bid().fee) }}{{ bidParts() ? ', ' + bidParts() : '' }}, open until {{ day(bid().expires) }}. Ask too much and they walk away, and the bid goes with them.</p>
      </div>

      @if (reply(); as r) {
        <div [class]="'reply ' + r.tone"><span class="k">{{ r.who }}</span> {{ r.text }}</div>
      }

      @if (!done()) {
        <fl-stepper label="Your price" [nullable]="false" [(value)]="price"
                    [min]="floor()" [max]="top()" [step]="step()" [format]="fmt" (keydown.enter)="enter($event)" />

        @if (d.quote; as q) {
          <div class="scale" aria-hidden="true">
            <div class="track"><i class="ok" [style.width.%]="at(q.ceiling)"></i></div>
            <span class="mark up" [style.left.%]="at(bid().fee)"><b>{{ money(bid().fee) }}</b>their bid</span>
            <span class="mark gold" [style.left.%]="at(q.suggested)"><b>{{ money(q.suggested) }}</b>the price that sells</span>
            <span class="mark" [style.left.%]="at(q.ceiling)"><b>{{ money(q.ceiling) }}</b>nobody pays</span>
            <span class="now" [style.left.%]="at(price() ?? 0)"></span>
          </div>
        }
        <div class="term"><fl-stepper label="Your share if they sell him on" anyLabel="none" [min]="5" [max]="30" [step]="5" [format]="ofProfit"
            [(value)]="share" (keydown.enter)="enter($event)" />
          <span>@if (share()) { @if (shareWorth()) { they count it as <b class="bad">{{ money(shareWorth()) }}</b> of the price } @else { they do not expect to make a profit on him } }</span></div>
        <div class="term"><fl-stepper label="They pay it over" anyLabel="all now" [min]="2" [max]="4" [format]="seasonsOf" [(value)]="over" (keydown.enter)="enter($event)" />
          <span>@if (askParts(); as a) { {{ a }} }</span></div>
        <p class="verdict" [class]="verdict().tone">{{ verdict().text }}</p>
      }

      <div class="facts">
        <div><small>Their bid</small><b class="gold">{{ money(bid().fee) }}</b>@if (bidParts(); as b) { <span class="per">{{ b }}</span> }</div>
        <div><small>He is worth</small><b>{{ money(bid().value) }}</b>
          <span class="per">{{ bid().fee >= bid().value ? 'bid over by ' : 'bid under by ' }}{{ money(abs(bid().fee - bid().value)) }}</span></div>
        @if (share() && !done()) {
          <div><small>If they sell him for {{ money((price() ?? 0) * 2) }}</small><b class="good">{{ money((price() ?? 0) * share()! / 100) }}</b>
            <span class="per">{{ share() }}% of their {{ money(price() ?? 0) }} profit</span></div>
        } @else {
          <div><small>Wage off the bill</small><b class="good">{{ money(p.wage) }}<span class="per">/wk</span></b></div>
        }
      </div>

      <div class="buttons">
        <span class="muted">{{ done() ? '' : '▲ ▼ choose · ◀ ▶ change' }}</span>
        @if (done()) {
          <button class="btn primary" type="button" data-close (click)="close()"><kbd>B</kbd>Close</button>
        } @else {
          <button class="btn" type="button" [disabled]="busy()" (click)="close()"><kbd>B</kbd>{{ changed ? 'Leave it there' : 'Back' }}</button>
          <button class="btn" type="button" [disabled]="busy()" (click)="take()"><kbd>Y</kbd>Accept {{ money(bid().fee) }}</button>
          <button class="btn primary" type="button" [disabled]="busy()" (click)="main()"><kbd>X</kbd>{{ busy() ? 'Waiting…' : 'Ask for ' + money(price() ?? 0) }}</button>
        }
      </div>
    </div>
  `,
  styles: POPUP_STYLES + SCALE_STYLES + REPLY_STYLES + `
    .term { display: grid; grid-template-columns: minmax(0, 2.6fr) minmax(0, 1fr); gap: 16px; align-items: center; color: var(--muted); font-size: 14px; }
    .term + .term { margin-top: -8px; }
    .term b.bad { color: var(--danger); font: 700 15px var(--heading); }
  `,
})
export class HaggleDialog extends PadDialog {
  protected readonly d = inject<HaggleData>(MAT_DIALOG_DATA);
  protected readonly ref = inject(MatDialogRef<HaggleDialog, boolean>);
  private readonly api = inject(CareerApi);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly p = this.d.card;
  protected readonly money = money;
  protected readonly day = day;
  protected readonly abs = Math.abs;
  protected readonly fmt = (v: number) => money(v);

  /** The bid being answered, which they raise when they improve it. */
  protected readonly bid = signal<OfferView>(this.d.offer);
  protected readonly step = computed(() => stepFor(this.d.quote?.suggested || this.bid().value || this.bid().fee || 100_000));
  /** Asking for more is asking over what they have offered, unless it is the terms that are better. */
  protected readonly floor = computed(() => this.bid().fee + (this.share() !== (this.bid().terms?.sellOn || null) || this.over() !== overOf(this.bid()) ? 0 : this.step()));
  protected readonly top = computed(() => Math.max((this.d.quote?.ceiling ?? this.bid().value * 2) * 1.5, this.bid().fee * 2, this.step() * 4));
  protected readonly price = signal<number | null>(null);
  private readonly today = inject(CareerState).info()?.date;
  /** Your share of what they make on him, in percent, and what they count it at (CareerGame.CountBidShare). */
  protected readonly share = signal<number | null>(this.d.offer.terms?.sellOn || null);
  protected readonly shareWorth = signal(0);
  /** The seasons they pay over; null is all of it now. */
  protected readonly over = signal<number | null>(overOf(this.d.offer));
  protected readonly bidParts = computed(() => inParts(this.bid().fee, this.bid().terms, this.today));
  protected readonly askParts = computed(() => inParts(this.price() ?? 0, this.terms(), this.today));
  protected readonly terms = computed<DealTerms>(() => ({ ...PLAIN, seasons: this.over() ?? 1, sellOn: this.share() ?? 0 }));
  protected readonly column = stepperColumn;
  protected readonly ofProfit = (v: number) => `${v}% of the profit`;
  protected readonly seasonsOf = (v: number) => `${v} seasons`;
  protected readonly reply = signal<Reply | null>(null);
  protected readonly busy = signal(false);
  protected readonly done = signal(false);
  protected changed = false;

  protected readonly verdict = computed(() => {
    // what they would be paying with your share counted in, which is how they weigh it
    const v = (this.price() ?? 0) + this.shareWorth(), q = this.d.quote;
    const counted = this.shareWorth() ? ', your share counted in' : '';
    if (!q) return { tone: 'wait', text: `A push over their ${money(this.bid().fee)}: they may meet you, or walk away.` };
    if (v > q.ceiling) return { tone: 'bad', text: `Nobody pays that for a player worth ${money(q.worth)}: they will walk away, and the bid goes with them.` };
    if (v > q.suggested) return { tone: 'wait', text: `Over the price that sells${counted}: they may meet you, or walk away with the bid.` };
    return { tone: 'good', text: `At or under the price that sells${counted}: a club that wants him will likely find that.` };
  });

  constructor() {
    super();
    this.ref.disableClose = true;
    this.ref.keydownEvents().subscribe(e => { if (e.key === 'Escape') { e.preventDefault(); this.close(); } });
    this.ref.backdropClick().subscribe(() => this.close());
    this.price.set(this.opening());
    this.focus();
    // what they count the share at follows the price and the share, once the figure has settled
    let wait: ReturnType<typeof setTimeout>;
    effect(() => {
      const fee = Math.round(this.price() ?? 0), share = this.share() ?? 0, id = this.bid().id;
      clearTimeout(wait);
      if (!share || this.done()) { this.shareWorth.set(0); return; }
      wait = setTimeout(() => void this.api.bidShare(id, fee, share).then(w => {
        if (share === this.share()) this.shareWorth.set(w);
      }).catch(() => undefined), 150);
    });
  }

  private opening(): number {
    const q = this.d.quote;
    const want = q ? q.suggested : Math.round(this.d.offer.value * 1.2);
    return Math.max(this.d.offer.fee + this.step(), want);
  }

  protected at(v: number): number {
    return Math.max(0, Math.min(100, (v / this.top()) * 100));
  }

  protected padHints() {
    return this.done() ? 'B Close' : '▲ ▼ Choose · ◀ ▶ Change · X Ask for more · Y Accept the bid · B Back';
  }

  protected main() {
    if (this.done()) { this.close(); return; }
    void this.ask();
  }

  protected override second? = () => { if (!this.done()) void this.take(); };

  protected enter(e: Event) {
    e.preventDefault();
    this.main();
  }

  private focus() {
    padFocus(['fl-haggle-dialog .stepper', '[data-close]'], { root: this.host.nativeElement, take: true });
  }

  private async ask() {
    if (this.busy()) return;
    const o = this.bid();
    await this.run(async () => {
      const r = await this.api.counterOffer(o.id, Math.round(this.price() ?? this.floor()), this.terms());
      this.changed = true;
      if (r.answer === 'improved') {
        this.reply.set({ who: o.buyer, text: r.message, tone: 'them' });
        this.bid.set({ ...o, fee: r.fee, terms: this.terms() });
        // ask again from above what is now on the table
        this.price.set(Math.max(this.price() ?? 0, r.fee + this.step()));
        return;
      }
      this.reply.set({ who: o.buyer, text: r.message, tone: r.answer === 'paid' ? 'good' : 'bad' });
      this.finish();
    });
  }

  protected async take() {
    if (this.busy()) return;
    const o = this.bid();
    await this.run(async () => {
      const r = await this.api.acceptOffer(o.id);
      this.changed = true;
      this.reply.set({ who: o.buyer, text: r.message, tone: 'good' });
      this.finish();
    });
  }

  private async run(go: () => Promise<void>) {
    this.busy.set(true);
    try { await go(); }
    catch (e) { this.reply.set({ who: this.d.yourClub ?? 'Your club', text: e instanceof Error ? e.message : String(e), tone: 'bad' }); }
    finally { this.busy.set(false); this.focus(); }
  }

  private finish() {
    this.done.set(true);
    this.claim();
  }

  protected close() {
    if (!this.busy()) this.ref.close(this.changed);
  }
}

/** Opens the haggle over a bid for one of yours; true when the career moved on. */
/** The seasons a bid is paid over, as the popup's row has it: null when it is all paid now. */
function overOf(o: OfferView): number | null {
  return (o.terms?.seasons ?? 1) > 1 ? o.terms!.seasons : null;
}

export async function haggleBid(dialog: MatDialog, api: CareerApi, state: CareerState, o: OfferView): Promise<boolean> {
  const [card, quote] = await Promise.all([api.player(o.playerId), api.saleQuote(o.playerId).catch(() => null)]);
  const ref = openCareerDialog<HaggleDialog, HaggleData, boolean>(dialog, HaggleDialog,
    { offer: o, card, quote, yourClub: state.info()?.club ?? null }, { width: 'min(760px, 92vw)', maxHeight: '92vh', autoFocus: false });
  return !!(await firstValue(ref.afterClosed()));
}

export interface RenewData {
  card: PlayerCard;
  yourClub: string | null;
}

/**
 * A new contract for a man of yours: four rows (docs/mockups, 136), the wage starting at what
 * he asks, the seasons to add, the place you promise him and a release clause, ▲ ▼ between them. X offers it. His answer comes back in the popup; when he names a new figure the wage
 * moves to it, and a man who will only sign with a clause names the one, filled in for you. Closes with whether he signed.
 */
@Component({
  selector: 'fl-renew-dialog',
  imports: [ContractRows, MatDialogModule, NgTemplateOutlet],
  template: `
    <div class="pop">
      <div>
        <span class="k">New contract</span>
        <h2>{{ p.name }}</h2>
        <p class="sub">{{ p.position }} · {{ p.age }} yrs · level {{ p.level }}.
          {{ p.contract ? 'On ' + money(p.contract.wage) + ' a week until ' + day(p.contract.ends) + '.' : 'Out of contract.' }}
          He will add up to {{ maxYears }} season{{ maxYears === 1 ? '' : 's' }}.</p>
      </div>

      @if (reply(); as r) {
        <div [class]="'reply ' + r.tone"><span class="k">{{ r.who }}</span> {{ r.text }}</div>
      }

      @if (waiting(); as w) {
        <ng-container [ngTemplateOutlet]="scale" />
        <div class="facts">
          <div><small>You offered</small><b class="gold">{{ money(w.wage) }}<span class="per">/wk</span></b><span class="per">he asks {{ money(wants()) }}</span></div>
          <div><small>Seasons to add</small><b>{{ w.years }}</b><span class="per">{{ status(extras().role) }}{{ clause() !== null ? ', clause ' + money(clause()) : '' }}</span></div>
          <div><small>He answers</small><b>{{ answerDay(w.due) }}</b></div>
        </div>
      } @else if (!done()) {
        <fl-contract-rows [card]="p" [maxYears]="maxYears" [onNow]="onNow" [ends]="until()" [asked]="clauseAsked()" [turn]="turn()"
                          [(wage)]="wage" [(years)]="years" [(role)]="role" [(clause)]="clause" [(ask)]="ask" (keydown.enter)="enter($event)" />
        <p class="verdict" [class]="verdict().tone">{{ verdict().text }}</p>
      }

      <!-- what he asks and what he is on are on the scale; the talks get the one box -->
      @if (!done() && !waiting()) {
        <div class="facts">
          <div><small>He is worth</small><b>{{ money(p.valueRead || p.value) }}</b></div>
          @if (ask(); as a) { <div><small>Wage room after</small><b [class.bad]="a.room < (wage() ?? 0)">{{ money(a.room - (wage() ?? 0)) }}<span class="per">/wk</span></b><span class="per">of {{ money(a.roomAll) }}</span></div> }
          @if (talk(); as t) { <div class="mood" [class.firm]="t.firm"><small>The talks{{ t.moved ? ' · he has come down from ' + money(t.opening) : '' }}</small><b>{{ t.why ?? t.mood }}</b>
            <span class="per">{{ t.clock ? capital(t.clock) + '. ' : '' }}{{ patience(t) }}</span></div> }
          @else { <div><small>On now</small><b>{{ money(onNow) }}<span class="per">/wk</span></b></div> }
        </div>
      }

      <div class="buttons">
        <span class="muted">{{ done() || waiting() ? '' : '◀ ▶ change · ▲ ▼ term' }}</span>
        @if (done()) {
          <button class="btn primary" type="button" data-close (click)="close()"><kbd>B</kbd>Close</button>
        } @else if (waiting()) {
          <button class="btn" type="button" [disabled]="busy()" (click)="withdraw()"><kbd>Y</kbd>Withdraw the offer</button>
          <button class="btn primary" type="button" data-close (click)="close()"><kbd>B</kbd>Close</button>
        } @else {
          <button class="btn" type="button" [disabled]="busy()" (click)="close()"><kbd>B</kbd>{{ reply() ? 'Walk away' : 'Not now' }}</button>
          <button class="btn primary" type="button" [disabled]="busy()" (click)="main()"><kbd>X</kbd>{{ busy() ? 'Waiting…' : reply() ? 'Improve the offer' : 'Offer the contract' }}</button>
        }
      </div>
    </div>

    <ng-template #scale>
        <div class="scale" aria-hidden="true">
          <div class="track"><i class="ok" [style.width.%]="100 - at(wants())"></i></div>
          <span class="mark up" [style.left.%]="at(onNow)"><b>{{ money(onNow) }}</b>on now</span>
          <span class="mark gold" [style.left.%]="at(wants())"><b>{{ money(wants()) }}</b>he asks</span>
          <span class="now" [style.left.%]="at(wage() ?? 0)"></span>
        </div>
    </ng-template>
  `,
  styles: POPUP_STYLES + SCALE_STYLES + REPLY_STYLES + `
    .track { background: var(--fill); }
    .track .ok { margin-left: auto; background: linear-gradient(90deg, var(--accent), var(--good)); }
  `,
})
export class RenewDialog extends PadDialog {
  protected readonly d = inject<RenewData>(MAT_DIALOG_DATA);
  protected readonly ref = inject(MatDialogRef<RenewDialog, boolean>);
  private readonly api = inject(CareerApi);
  private readonly state = inject(CareerState);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly p = this.d.card;
  protected readonly money = money;
  protected readonly day = day;
  protected readonly patience = patience;
  protected readonly capital = (t: string) => t.charAt(0).toUpperCase() + t.slice(1);
  protected readonly status = status;

  protected readonly onNow = this.p.contract?.wage ?? this.p.wage;
  protected readonly maxYears = Math.max(1, this.p.terms?.maxYears ?? 5);
  /** What he asks, which his answers bring down. */
  protected readonly wants = computed(() => this.ask()?.ask ?? this.wageAsked() ?? this.p.terms?.wage ?? this.p.wage);
  private readonly wageAsked = signal<number | null>(null);
  protected readonly wage = signal<number | null>(this.p.terms?.wage ?? this.p.wage);
  // seasons are ADDED to the deal he has, so one is the sensible start
  protected readonly years = signal<number | null>(1);
  /** The place you promise him, and the fee any club can have him for: both start as they are. */
  protected readonly role = signal<number | null>(placeOf(this.p.terms?.status));
  protected readonly clause = signal<number | null>(this.p.contract?.releaseClause ?? null);
  protected readonly extras = computed(() => extrasOf(this.role(), this.clause(), this.p));
  /** What he asks with both (CareerGame.CountContract), and how often he has spoken. */
  protected readonly ask = signal<ContractAsk | null>(null);
  protected readonly turn = signal(0);
  /** The clause he said he would sign with. */
  protected readonly clauseAsked = signal<number | null>(null);
  /** When the contract would end with the seasons added. */
  protected readonly until = computed(() => {
    const k = this.p.contract, now = new Date(this.state.info()?.date ?? Date.now());
    if (!k) return '';
    const ends = new Date(k.ends);
    return ends < now ? '' : 'to ' + monthYear(`${ends.getFullYear() + (this.years() ?? 1)}${k.ends.slice(4)}`);
  });
  protected readonly talk = signal<Negotiation | null>(null);
  protected readonly reply = signal<Reply | null>(null);
  protected readonly busy = signal(false);
  protected readonly done = signal(false);
  /** The offer he is sleeping on. */
  protected readonly waiting = signal<SentOffer | null>(null);
  protected readonly answerDay = answerDay;
  private signed = false;

  protected readonly step = computed(() => stepFor(this.wants() || 1000));
  protected readonly top = computed(() => Math.max(this.wants() * 1.6, this.onNow * 1.3, this.step() * 4));

  protected readonly verdict = computed(() => {
    const w = this.wage() ?? 0, ask = this.wants(), his = this.clauseAsked();
    if (his !== null && (this.clause() === null || this.clause()! > his)) return { tone: 'bad', text: `He will not sign without a release clause of ${money(his)} or less.` };
    if (w >= ask) return { tone: 'good', text: 'What he asks, or more: the money will not be what stops him.' };
    if (w >= ask * 0.85) return { tone: 'wait', text: 'Under what he asks: he may come down a little, or hold out.' };
    return { tone: 'bad', text: 'Well under what he asks: he will take it as a sign of what you think of him.' };
  });

  constructor() {
    super();
    this.ref.disableClose = true;
    this.ref.keydownEvents().subscribe(e => { if (e.key === 'Escape') { e.preventDefault(); this.close(); } });
    this.ref.backdropClick().subscribe(() => this.close());
    this.focus();
    void this.api.sentFor(this.p.id).then(s => this.pickUp(s)).catch(() => undefined);
  }

  /** An offer he has, or has answered: the popup opens where that talk stands. */
  private pickUp(s: SentOffer | null) {
    if (s?.kind !== 'renew' || this.busy()) return;
    this.talk.set(s.talk);
    if (s.contract) { if (s.contract.role) this.role.set(placeOf(s.contract.role)); this.clause.set(s.contract.clause); }
    if (s.wageAsked) this.hears(s.wageAsked);
    this.years.set(s.years);
    if (s.status === 'broken') {
      this.wage.set(s.wage);
      this.reply.set({ who: `${this.p.name} · ${answerDay(s.due)}`, text: s.message ?? '', tone: 'bad' });
      this.done.set(true);
      this.claim();
      this.focus();
      return;
    }
    if (s.status === 'waiting') { this.sleeps(s); return; }
    this.wage.set(Math.max(s.wage, s.wageAsked ?? 0));
    if (s.clauseAsked) this.wantsClause(s.clauseAsked);
    this.reply.set({ who: `${this.p.name} · ${answerDay(s.due)}`, text: s.message ?? '', tone: 'him' });
  }

  /** He has named a figure: what he asks from now on is counted from it. */
  private hears(wage: number) {
    this.wageAsked.set(wage);
    this.ask.set(null);
    this.turn.update(n => n + 1);
  }

  /** He will sign, with this clause: filled in, and yours to take out again. */
  private wantsClause(fee: number) {
    this.clauseAsked.set(fee);
    this.clause.set(fee);
  }

  private sleeps(s: SentOffer) {
    this.wage.set(s.wage);
    this.waiting.set(s);
    this.reply.set({ who: this.p.name, text: `He has your offer and wants the night to think it over. He answers by ${answerDay(s.due)}.`, tone: 'him' });
    this.second = () => void this.withdraw();
    this.claim();
    this.focus();
  }

  protected async withdraw() {
    const s = this.waiting();
    if (!s || this.busy()) return;
    this.busy.set(true);
    try {
      await this.api.withdrawSent(s.id);
      this.ref.close(false);
    } catch (e) {
      this.reply.set({ who: this.d.yourClub ?? 'Your club', text: e instanceof Error ? e.message : String(e), tone: 'bad' });
    } finally { this.busy.set(false); }
  }

  protected at(v: number): number {
    return Math.max(0, Math.min(100, (v / this.top()) * 100));
  }

  protected padHints() {
    return this.waiting() ? 'Y Withdraw the offer · B Close' : this.done() ? 'B Close' : '◀ ▶ Change · ▲ ▼ Choose a term · X Offer · B Not now';
  }

  protected main() {
    if (this.done() || this.waiting()) { this.close(); return; }
    void this.offer();
  }

  protected enter(e: Event) {
    e.preventDefault();
    this.main();
  }

  private focus() {
    padFocus([this.clauseAsked() !== null ? 'fl-renew-dialog .clause .stepper' : 'fl-renew-dialog .wage .stepper', '[data-close]'], { root: this.host.nativeElement, take: true });
  }

  private async offer() {
    if (this.busy()) return;
    this.busy.set(true);
    try {
      const r = await this.api.talkContract(this.p.id, Math.round(this.wage() ?? 0), Math.round(this.years() ?? 1), this.extras());
      if (r.answer === 'sent') {
        const s = await this.api.sentFor(this.p.id);
        if (s) this.sleeps(s);
        return;
      }
      this.talk.set(r.talk);
      if (r.answer === 'accepted') {
        this.reply.set({ who: this.p.name, text: r.message, tone: 'good' });
        this.signed = true;
        this.finish();
        return;
      }
      // he names a figure, and it comes down a little each time you go back to him, until he has
      // had enough (docs/negotiation.md); 'declined': he will not sign whatever the money (Sim/Renewal.cs)
      const over = r.answer === 'broken' || r.answer === 'declined';
      this.reply.set({ who: this.p.name, text: r.message, tone: over ? 'bad' : 'him' });
      if (r.clause) this.wantsClause(r.clause);
      const ask = r.talk?.wants ?? r.terms?.wage;
      if (ask) { this.hears(ask); this.wage.set(Math.max(this.wage() ?? 0, ask)); }
      if (over) this.finish();
    } catch (e) {
      this.reply.set({ who: this.d.yourClub ?? 'Your club', text: e instanceof Error ? e.message : String(e), tone: 'bad' });
    } finally {
      this.busy.set(false);
      this.focus();
    }
  }

  private finish() {
    this.done.set(true);
    this.claim();
  }

  protected close() {
    if (!this.busy()) this.ref.close(this.signed);
  }
}

/** Opens the new-contract popup for a man of yours; true when he signed. */
export async function renewContract(dialog: MatDialog, card: PlayerCard, yourClub: string | null): Promise<boolean> {
  const ref = openCareerDialog<RenewDialog, RenewData, boolean>(dialog, RenewDialog,
    { card, yourClub }, { width: 'min(900px, 92vw)', maxHeight: '92vh', autoFocus: false });
  return !!(await firstValue(ref.afterClosed()));
}

/** The share scale's track: green where most clubs can pay, gold where fewer can, red where few will. */
const SHARE_STYLES = `
  .track { background: linear-gradient(90deg, var(--good) 0 50%, var(--accent) 50% 80%, var(--danger) 80%); opacity: .75; }
`;

export interface LoanOutData {
  card: PlayerCard;
  yourClub: string | null;
}

/**
 * Loaning one of yours out: how much of his wages the club that takes him pays, on the big stepper
 * in fives. Nobody haggles: a club that wants a player of his kind and can pay that share takes him
 * (CareerGame.SendOut), so the verdict says how far the share narrows who can. X sends him; if
 * nobody will, the answer says so and you can try a lower share. Closes with whether he went (or a
 * loan was agreed for the next window).
 */
@Component({
  selector: 'fl-loan-out-dialog',
  imports: [MatDialogModule, Stepper],
  template: `
    <div class="pop">
      <div>
        <span class="k">Loan him out</span>
        <h2>{{ p.name }}</h2>
        <p class="sub">{{ p.position }} · {{ p.age }} yrs · level {{ p.level }} · {{ money(p.wage) }} a week.
          A loan runs to the end of the season; the club that takes him pays the share you set.</p>
      </div>

      @if (reply(); as r) {
        <div [class]="'reply ' + r.tone"><span class="k">{{ r.who }}</span> {{ r.text }}</div>
      }

      @if (!done()) {
        <fl-stepper label="They pay of his wages" [big]="true" [nullable]="false" [(value)]="share"
                    [min]="0" [max]="100" [step]="5" [bigStep]="20" [format]="pct" (keydown.enter)="enter($event)" />
        <div class="scale" aria-hidden="true">
          <div class="track"></div>
          <span class="mark up" [style.left.%]="0"><b>0%</b>you pay it all</span>
          <span class="mark up" [style.left.%]="100"><b>100%</b>they pay it all</span>
          <span class="now" [style.left.%]="share() ?? 0"></span>
        </div>
        <p class="verdict" [class]="verdict().tone">{{ verdict().text }}</p>
      }

      <div class="facts">
        <div><small>His wage</small><b>{{ money(p.wage) }}<span class="per">/wk</span></b></div>
        <div><small>They pay</small><b class="gold">{{ money(theirs()) }}<span class="per">/wk</span></b></div>
        <div><small>Still on your bill</small><b [class.good]="onBill() === 0">{{ money(onBill()) }}<span class="per">/wk</span></b></div>
      </div>

      <div class="buttons">
        <span class="muted">{{ done() ? '' : '◀ ▶ share · ▲ ▼ faster' }}</span>
        @if (done()) {
          <button class="btn primary" type="button" data-close (click)="close()"><kbd>B</kbd>Close</button>
        } @else {
          <button class="btn" type="button" [disabled]="busy()" (click)="close()"><kbd>B</kbd>Not now</button>
          <button class="btn primary" type="button" [disabled]="busy()" (click)="main()"><kbd>X</kbd>{{ busy() ? 'Finding a club…' : 'Send him on loan' }}</button>
        }
      </div>
    </div>
  `,
  styles: POPUP_STYLES + SCALE_STYLES + REPLY_STYLES + SHARE_STYLES,
})
export class LoanOutDialog extends PadDialog {
  protected readonly d = inject<LoanOutData>(MAT_DIALOG_DATA);
  protected readonly ref = inject(MatDialogRef<LoanOutDialog, boolean>);
  private readonly api = inject(CareerApi);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly p = this.d.card;
  protected readonly money = money;
  protected readonly pct = (v: number) => `${v}%`;

  protected readonly share = signal<number | null>(50);
  protected readonly reply = signal<Reply | null>(null);
  protected readonly busy = signal(false);
  protected readonly done = signal(false);
  private went = false;

  protected readonly theirs = computed(() => Math.round(this.p.wage * (this.share() ?? 0) / 100));
  protected readonly onBill = computed(() => this.p.wage - this.theirs());
  protected readonly verdict = computed(() => {
    const v = this.share() ?? 0;
    if (v <= 50) return { tone: 'good', text: 'Most clubs that want a player of his kind can pay that.' };
    if (v <= 80) return { tone: 'wait', text: 'Fewer clubs can pay that much of his wages.' };
    return { tone: 'bad', text: 'Only a club with room in its wage bill will take that on.' };
  });

  constructor() {
    super();
    this.ref.disableClose = true;
    this.ref.keydownEvents().subscribe(e => { if (e.key === 'Escape') { e.preventDefault(); this.close(); } });
    this.ref.backdropClick().subscribe(() => this.close());
    this.focus();
  }

  protected padHints() { return this.done() ? 'B Close' : '◀ ▶ Share · ▲ ▼ Faster · X Send him · B Not now'; }

  protected main() {
    if (this.done()) { this.close(); return; }
    void this.send();
  }

  protected enter(e: Event) { e.preventDefault(); this.main(); }

  private focus() {
    padFocus(['fl-loan-out-dialog .stepper', '[data-close]'], { root: this.host.nativeElement, take: true });
  }

  private async send() {
    if (this.busy()) return;
    this.busy.set(true);
    try {
      const r = await this.api.sendOnLoan(this.p.id, Math.round(this.share() ?? 0));
      this.reply.set({ who: r.done ? 'Done' : this.d.yourClub ?? 'Your club', text: r.text, tone: r.done ? 'good' : 'bad' });
      if (r.done) { this.went = true; this.done.set(true); this.claim(); }
    } catch (e) {
      this.reply.set({ who: this.d.yourClub ?? 'Your club', text: e instanceof Error ? e.message : String(e), tone: 'bad' });
    } finally {
      this.busy.set(false);
      this.focus();
    }
  }

  protected close() { if (!this.busy()) this.ref.close(this.went); }
}

/** Opens the loan-out popup for a man of yours; true when he went or a loan was agreed. */
export async function loanOut(dialog: MatDialog, card: PlayerCard, yourClub: string | null): Promise<boolean> {
  const ref = openCareerDialog<LoanOutDialog, LoanOutData, boolean>(dialog, LoanOutDialog,
    { card, yourClub }, { width: 'min(760px, 92vw)', maxHeight: '92vh', autoFocus: false });
  return !!(await firstValue(ref.afterClosed()));
}

export interface LoanAskData {
  request: LoanRequest;
  yourClub: string | null;
}

/**
 * Asking a club that wants one of yours on loan to pay more of his wages: your share on the big
 * stepper, never at or under what they offered; the scale marks their offer and, once they have
 * answered, how far they will go. X asks, Y accepts the share that stands and sends him. When they
 * agree to your share, the request is changed and Y sends him on it (CareerGame.CounterLoanRequest).
 * Closes with whether anything changed.
 */
@Component({
  selector: 'fl-loan-ask-dialog',
  imports: [MatDialogModule, Stepper],
  template: `
    <div class="pop">
      <div>
        <span class="k">Ask {{ q().club }} for more</span>
        <h2>{{ q().player }}</h2>
        <p class="sub">{{ q().position }} · {{ q().age }} yrs · level {{ q().level }} · {{ money(q().wage) }} a week.
          {{ q().club }}{{ q().where?.trim() ? ' (' + q().where.trim() + ')' : '' }} will pay {{ q().wageShare }}% of his wages, answer by {{ day(q().expires) }}.
          They go as far as their wage budget lets them; push too often and they look elsewhere.</p>
      </div>

      @if (reply(); as r) {
        <div [class]="'reply ' + r.tone"><span class="k">{{ r.who }}</span> {{ r.text }}</div>
      }

      @if (!done() && !agreed() && canAsk()) {
        <fl-stepper label="Ask them to pay" [big]="true" [nullable]="false" [(value)]="share"
                    [min]="floor()" [max]="100" [step]="5" [bigStep]="20" [format]="pct" (keydown.enter)="enter($event)" />
        <div class="scale" aria-hidden="true">
          <div class="track"></div>
          <span class="mark up" [style.left.%]="first"><b>{{ first }}%</b>they offered</span>
          @if (q().wageShare > first) {
            <span class="mark gold" [style.left.%]="q().wageShare"><b>{{ q().wageShare }}%</b>they will go to</span>
          }
          <span class="now" [style.left.%]="share() ?? 0"></span>
        </div>
      }

      <div class="facts">
        <div><small>They pay now</small><b class="gold">{{ q().wageShare }}%</b><span class="per">{{ money(pays(q().wageShare)) }} a week</span></div>
        <div><small>Still on your bill</small><b>{{ money(q().wage - pays(q().wageShare)) }}<span class="per">/wk</span></b></div>
        @if (talk(); as t) {
          <div class="mood" [class.firm]="t.firm"><small>The talks</small><b>{{ t.why ?? t.mood }}</b><span class="per">{{ patience(t) }}</span></div>
        } @else {
          <div><small>You ask</small><b>{{ share() }}%</b><span class="per">{{ money(pays(share() ?? 0)) }} a week</span></div>
        }
      </div>

      <div class="buttons">
        <span class="muted">{{ done() || agreed() || !canAsk() ? '' : '◀ ▶ share · ▲ ▼ faster' }}</span>
        @if (done()) {
          <button class="btn primary" type="button" data-close (click)="close()"><kbd>B</kbd>Close</button>
        } @else if (agreed()) {
          <button class="btn" type="button" [disabled]="busy()" (click)="close()"><kbd>B</kbd>Decide later</button>
          <button class="btn primary" type="button" data-accept [disabled]="busy()" (click)="take()"><kbd>Y</kbd>Accept {{ q().wageShare }}% and send him</button>
        } @else {
          <button class="btn" type="button" [disabled]="busy()" (click)="close()"><kbd>B</kbd>Back</button>
          <button class="btn" type="button" data-accept [class.primary]="!canAsk()" [disabled]="busy()" (click)="take()"><kbd>Y</kbd>Accept {{ q().wageShare }}%</button>
          @if (canAsk()) {
            <button class="btn primary" type="button" [disabled]="busy()" (click)="main()"><kbd>X</kbd>{{ busy() ? 'Waiting…' : 'Ask for ' + share() + '%' }}</button>
          }
        }
      </div>
    </div>
  `,
  // Not LoanOutDialog's exact styles: two components with identical inline styles stall the production
  // build (@angular/build 21.2), which writes its output and then never exits.
  styles: POPUP_STYLES + SCALE_STYLES + REPLY_STYLES + SHARE_STYLES + `:host { --loan-dialog: ask; }`,
})
export class LoanAskDialog extends PadDialog {
  protected readonly d = inject<LoanAskData>(MAT_DIALOG_DATA);
  protected readonly ref = inject(MatDialogRef<LoanAskDialog, boolean>);
  private readonly api = inject(CareerApi);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly money = money;
  protected readonly day = day;
  protected readonly patience = patience;
  protected readonly pct = (v: number) => `${v}%`;

  /** The request as it stands, which they improve while you talk. */
  protected readonly q = signal<LoanRequest>(this.d.request);
  /** What they offered when the request came. */
  protected readonly first = this.d.request.wageShare;
  protected readonly floor = computed(() => Math.min(100, this.q().wageShare + 5));
  protected readonly share = signal<number | null>(Math.min(100, this.d.request.wageShare + 10));
  protected readonly talk = signal<Negotiation | null>(null);
  protected readonly reply = signal<Reply | null>(null);
  protected readonly busy = signal(false);
  /** They agreed to your share; it waits for your Accept to send him. */
  protected readonly agreed = signal(false);
  protected readonly done = signal(false);
  private changed = false;

  protected readonly pays = (share: number) => Math.round(this.q().wage * share / 100);
  /** Whether asking again can get anything: not when they already pay it all, are firm, or out of patience. */
  protected readonly canAsk = computed(() => {
    const t = this.talk();
    return this.q().wageShare < 100 && !t?.firm && (t?.left ?? 1) > 0;
  });

  constructor() {
    super();
    this.ref.disableClose = true;
    this.ref.keydownEvents().subscribe(e => { if (e.key === 'Escape') { e.preventDefault(); this.close(); } });
    this.ref.backdropClick().subscribe(() => this.close());
    this.focus();
  }

  protected padHints() {
    return this.done() ? 'B Close' : this.agreed() ? 'Y Accept and send him · B Decide later'
      : !this.canAsk() ? 'Y Accept · B Back' : '◀ ▶ Share · ▲ ▼ Faster · X Ask for more · Y Accept · B Back';
  }

  protected main() {
    if (this.done()) { this.close(); return; }
    if (this.agreed() || !this.canAsk()) { void this.take(); return; }
    void this.ask();
  }

  protected override second? = () => { if (!this.done()) void this.take(); };

  protected enter(e: Event) { e.preventDefault(); this.main(); }

  private focus() {
    padFocus(['fl-loan-ask-dialog .stepper', '[data-accept]', '[data-close]'], { root: this.host.nativeElement, take: true });
  }

  private async ask() {
    const q = this.q();
    const share = Math.max(0, Math.min(100, Math.round(this.share() ?? this.floor())));
    await this.run(async () => {
      const r = await this.api.counterLoanRequest(q.id, share);
      this.changed = true;
      this.talk.set(r.talk);
      if (r.done) {
        // agreed: the request now stands at your share, and Accept sends him
        this.q.set({ ...q, wageShare: share });
        this.reply.set({ who: q.club, text: r.text, tone: 'good' });
        this.agreed.set(true);
        this.claim();
        return;
      }
      if (!r.talk) {
        // they have looked elsewhere, and the request has gone with them
        this.reply.set({ who: q.club, text: r.text, tone: 'bad' });
        this.finish();
        return;
      }
      const theirs = 100 - r.talk.wants;
      this.reply.set({ who: q.club, text: r.text, tone: theirs > q.wageShare ? 'them' : 'bad' });
      this.q.set({ ...q, wageShare: Math.max(q.wageShare, theirs) });
      this.share.set(Math.min(100, Math.max(share, this.floor())));
      this.claim();
    });
  }

  protected async take() {
    const q = this.q();
    await this.run(async () => {
      const r = await this.api.acceptLoanRequest(q.id);
      this.reply.set({ who: q.club, text: r.text, tone: r.done ? 'good' : 'bad' });
      if (r.done) { this.changed = true; this.finish(); }
    });
  }

  private async run(go: () => Promise<void>) {
    if (this.busy()) return;
    this.busy.set(true);
    try { await go(); }
    catch (e) { this.reply.set({ who: this.d.yourClub ?? 'Your club', text: e instanceof Error ? e.message : String(e), tone: 'bad' }); }
    finally { this.busy.set(false); this.focus(); }
  }

  private finish() {
    this.done.set(true);
    this.claim();
  }

  protected close() { if (!this.busy()) this.ref.close(this.changed); }
}

/** Opens the haggle over a club's loan request for one of yours; true when anything changed. */
export async function haggleLoanRequest(dialog: MatDialog, request: LoanRequest, yourClub: string | null): Promise<boolean> {
  const ref = openCareerDialog<LoanAskDialog, LoanAskData, boolean>(dialog, LoanAskDialog,
    { request, yourClub }, { width: 'min(760px, 92vw)', maxHeight: '92vh', autoFocus: false });
  return !!(await firstValue(ref.afterClosed()));
}
