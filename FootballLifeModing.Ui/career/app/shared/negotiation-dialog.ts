import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { ratingClass } from '@ui/shared/data-list';
import { CareerApi } from '../core/career-api';
import { money, status } from '../core/format';
import { LoanRequest, Negotiation, OfferView, PlayerCard } from '../core/models';

/** Which deal is being talked about. The dialog is one room with four conversations in it. */
export type TalkKind = 'sign' | 'renew' | 'loan-in' | 'loan-out' | 'sell' | 'loan-ask';

export interface TalkData {
  kind: TalkKind;
  card: PlayerCard;
  /** Your club, for the line that says where he would be going. */
  yourClub: string | null;
  /** What you have left to spend, when the page already knows it; the dialog asks if not. */
  budget?: number | null;
  /** The bid being answered, for 'sell': what they have offered and until when. */
  offer?: OfferView;
  /** The club's request being answered, for 'loan-ask'. */
  request?: LoanRequest;
}

/** One thing somebody said: his club, the player himself, or the note a deal being done leaves. */
interface Line {
  who: string;
  text: string;
  tone: 'them' | 'him' | 'good' | 'bad';
}

/**
 * The talks over one player, in one place: who he is, what his club wants, what he wants, what
 * you are offering, and every answer that has come back, kept in front of you instead of flashed
 * at the bottom of the window.
 *
 * A counter-offer is not an error, and this is why the dialog exists: a club asking for more money
 * used to arrive as a red snackbar over the hint bar, the same way a broken request does, and the
 * number it named was written into the fee box behind it without a word. Here the answer is the
 * thread, the new asking price is in it, and the button turns from "Make offer" into "Improve
 * offer" because that is what pressing it would now do.
 *
 * It is an ordinary Material dialog, so the pad works with it: A presses the focused button and B
 * closes it (@ui/core/pad). It closes with true when something was agreed, so the page behind it
 * knows to load itself again.
 */
@Component({
  selector: 'fl-negotiation-dialog',
  imports: [FormsModule, MatButtonModule, MatDialogModule],
  template: `
    <h2 mat-dialog-title>{{ title() }}</h2>

    <mat-dialog-content>
      <div class="who">
        <!-- your own man by his level; anybody else as your scouts read him, and '?' unwatched -->
        <span class="rating big" [class]="p.yours ? rating(p.level) : p.levelRead === '?' ? 'rating big unseen' : rating(p.reckon || p.level)">{{ p.yours ? p.level : p.levelRead === '?' ? '?' : p.reckon || p.level }}</span>
        <div class="name">
          <b>{{ p.name }}</b>
          <span class="muted">{{ p.position }} · {{ p.age }} years · {{ p.nation ?? 'No nationality' }}</span>
          <!-- where he would be going, which only says anything when he would be going somewhere:
               a player of yours signing again is not moving between clubs -->
          @if (kind !== 'renew') {
            <span class="route">{{ from() }} <i>→</i> {{ to() }}</span>
          } @else if (p.contract; as k) {
            <span class="route">{{ p.club }} · under contract to {{ k.ends }}</span>
          }
        </div>
      </div>

      <div class="facts">
        @for (f of facts(); track f.label) {
          <div class="fact" [class.over]="f.over"><span>{{ f.label }}</span><b>{{ f.value }}</b></div>
        }
      </div>

      <!-- how the talks stand. The other side's position is not a fixed number any more: it comes
           down as you push, and it runs out (docs/negotiation.md). None of that is guessable from
           the thread alone, so it is said here. -->
      @if (talk(); as t) {
        <div class="state" [class.firm]="t.firm" [class.last]="t.left <= 1">
          <div class="want">
            <span>{{ person() ? 'He wants' : 'They want' }}</span>
            <b>{{ amount(t.wants) }}</b>
            @if (t.moved) { <i class="moved">down from {{ amount(t.opening) }}</i> }
          </div>
          <p class="mood">{{ t.why ?? t.mood }}</p>
          <!-- the two things that make pushing again a decision rather than a free move: the
               window closing, and somebody else in for him (docs/negotiation.md) -->
          @if (t.clock) { <p class="clock">{{ capital(t.clock) }}.</p> }
          @if (t.rival) { <p class="rival">{{ t.rival }} are in for him too — push again and he may go to them.</p> }
          <p class="left">
            @if (t.firm) { This is not a number {{ person() ? 'he' : 'they' }} will move off.
            } @else if (t.left <= 0) { {{ person() ? 'He is' : 'They are' }} out of patience.
            } @else {
              {{ t.left }} more {{ t.left === 1 ? 'try' : 'tries' }} before
              {{ person() ? 'he walks' : 'they walk' }} away.
            }
          </p>
        </div>
      }

      <ol class="thread">
        @for (l of thread(); track $index) {
          <li class="line" [class]="l.tone"><span class="from">{{ l.who }}</span><p>{{ l.text }}</p></li>
        } @empty {
          <li class="line opening"><p>{{ opening() }}</p></li>
        }
      </ol>

      @if (!done()) {
        <div class="fields">
          @if (kind === 'sign') {
            <label>Fee
              <input type="number" step="100000" min="0" [(ngModel)]="fee" [disabled]="busy()" />
              <small>{{ money(fee) }}</small></label>
          }
          @if (kind === 'sign' || kind === 'renew') {
            <label>Wage / week
              <input type="number" step="1000" min="0" [(ngModel)]="wage" [disabled]="busy()" />
              <small>{{ money(wage) }}</small></label>
            <label class="narrow">{{ kind === 'renew' ? 'Seasons to add' : 'Seasons' }}
              <input type="number" min="1" [max]="p.terms?.maxYears ?? 5" [(ngModel)]="years" [disabled]="busy()" />
              <small>&nbsp;</small></label>
          }
          @if (kind === 'sell') {
            <label>What you want for him
              <input type="number" step="100000" min="0" [(ngModel)]="fee" [disabled]="busy()" />
              <small>{{ money(fee) }}</small></label>
          }
          @if (kind === 'loan-ask') {
            <label class="narrow wide">Ask them to pay
              <input type="number" min="0" max="100" [(ngModel)]="share" [disabled]="busy()" />
              <small>{{ share }}% of {{ money(p.wage) }}</small></label>
          }
          @if (kind === 'loan-in' || kind === 'loan-out') {
            <label class="narrow wide">{{ kind === 'loan-in' ? 'You pay' : 'They pay' }} of his wages
              <input type="number" min="0" max="100" [(ngModel)]="share" [disabled]="busy()" />
              <small>{{ share }}% of {{ money(p.wage) }}</small></label>
          }
        </div>
      }
    </mat-dialog-content>

    <mat-dialog-actions align="end">
      @if (done()) {
        <button matButton="filled" (click)="close()" cdkFocusInitial>Close</button>
      } @else if (kind === 'sell' && bid(); as o) {
        <!-- a bid can be answered three ways, and all three belong here: take it, ask for more,
             or turn it down. The fee on the Accept button is whatever stands now, which is what
             they raise it to when they improve -->
        <button matButton class="danger-button" [disabled]="busy()" (click)="refuse()">Reject the bid</button>
        <span class="gap"></span>
        <button matButton="tonal" [disabled]="busy()" (click)="take()">Accept {{ money(o.fee) }}</button>
        <button matButton="filled" [disabled]="busy()" (click)="send()" cdkFocusInitial>Ask for more</button>
      } @else if (kind === 'loan-ask' && ask(); as q) {
        <!-- a club's request used to be yes or no. Now you can tell them what it would take -->
        <button matButton class="danger-button" [disabled]="busy()" (click)="declineAsk()">Turn them down</button>
        <span class="gap"></span>
        <button matButton="tonal" [disabled]="busy()" (click)="takeAsk()">Accept {{ q.wageShare }}%</button>
        <button matButton="filled" [disabled]="busy()" (click)="send()" cdkFocusInitial>Ask for more</button>
      } @else {
        <button matButton (click)="close()">{{ thread().length ? 'Walk away' : 'Cancel' }}</button>
        <button matButton="filled" [disabled]="busy()" (click)="send()" cdkFocusInitial>{{ action() }}</button>
      }
    </mat-dialog-actions>
  `,
  styles: `
    .who { display: flex; align-items: center; gap: 14px; padding-bottom: 14px; border-bottom: 1px solid var(--line); }
    .who .rating.big { min-width: 50px; height: 50px; font-size: 26px; border-radius: 12px; }
    .name { display: flex; flex-direction: column; gap: 2px; min-width: 0; }
    .name b { font: 700 22px/1 var(--heading); }
    .name .muted, .route { font-size: 12.5px; color: var(--muted); }
    .route i { color: var(--accent); font-style: normal; padding: 0 2px; }

    .facts { display: flex; flex-wrap: wrap; gap: 8px; margin: 14px 0; }
    .fact { flex: 1 1 140px; padding: 8px 10px; border: 1px solid var(--line); border-radius: 8px; background: var(--inset); }
    .fact span { display: block; font-size: 11px; text-transform: uppercase; letter-spacing: .05em; color: var(--faint); }
    .fact b { font-size: 17px; }
    .fact.over b { color: var(--danger); }

    .state { margin: 0 0 12px; padding: 10px 12px; border-radius: 8px; border: 1px solid var(--line-strong); background: var(--inset); }
    .state .want { display: flex; align-items: baseline; gap: 8px; flex-wrap: wrap; }
    .state .want span { font-size: 11px; text-transform: uppercase; letter-spacing: .05em; color: var(--faint); }
    .state .want b { font: 700 20px/1 var(--heading); }
    .state .moved { font-style: normal; font-size: 12px; color: var(--win); }
    .state .mood, .state .left { margin: 4px 0 0; font-size: 12.5px; color: var(--muted); }
    .state .left { color: var(--faint); }
    .state .clock, .state .rival { margin: 4px 0 0; font-size: 12.5px; }
    .state .clock { color: var(--accent); }
    .state .rival { color: var(--danger); font-weight: 600; }
    .state.firm { border-color: var(--danger); }
    .state.last .left { color: var(--danger); }

    .thread { list-style: none; margin: 0; padding: 0; display: flex; flex-direction: column; gap: 8px; }
    .line { padding: 10px 12px; border-radius: 8px; border: 1px solid var(--line); background: var(--inset); }
    .line .from { display: block; font-size: 11px; text-transform: uppercase; letter-spacing: .05em; color: var(--faint); margin-bottom: 2px; }
    .line p { margin: 0; font-size: 14px; }
    .line.him { border-color: var(--info); background: var(--info-soft); }
    .line.good { border-color: var(--win); background: rgba(47, 179, 90, .14); }
    .line.bad { border-color: var(--danger); background: var(--danger-soft); }
    .line.opening { border-style: dashed; color: var(--muted); }

    .fields { display: flex; flex-wrap: wrap; gap: 12px; margin-top: 16px; }
    .fields label { flex: 1 1 150px; display: flex; flex-direction: column; gap: 4px;
      font-size: 11px; text-transform: uppercase; letter-spacing: .05em; color: var(--faint); }
    .fields label.narrow { flex: 0 0 120px; }
    .fields label.wide { flex: 0 0 240px; }
    .gap { flex: 1; }
    .fields input { width: 100%; padding: 9px 10px; border-radius: 8px; border: 1px solid var(--line-strong);
      background: var(--inset); color: var(--text); font: 600 16px/1.2 inherit; }
    .fields input:focus { outline: 2px solid var(--accent); outline-offset: 1px; }
    .fields small { font-size: 12px; text-transform: none; letter-spacing: 0; color: var(--accent); }
  `,
})
export class NegotiationDialog {
  private readonly api = inject(CareerApi);
  private readonly ref = inject(MatDialogRef<NegotiationDialog, boolean>);
  protected readonly data = inject<TalkData>(MAT_DIALOG_DATA);

  protected readonly p = this.data.card;
  protected readonly kind = this.data.kind;
  protected readonly money = money;
  protected readonly capital = (t: string) => t.charAt(0).toUpperCase() + t.slice(1);
  protected readonly rating = (v: number) => 'rating ' + ratingClass(v);

  protected readonly thread = signal<Line[]>([]);
  protected readonly busy = signal(false);
  /** Set once the deal is struck: the fields go, and the only way on is out. */
  protected readonly done = signal(false);
  /** Whether anything was agreed, which is what the page behind reloads on. */
  private changed = false;

  /** The bid being answered, which a club can raise while the dialog is open. */
  protected readonly bid = signal<OfferView | undefined>(this.data.offer);
  /** The loan request being answered, which a club can improve while the dialog is open. */
  protected readonly ask = signal<LoanRequest | undefined>(this.data.request);
  /**
   * Where the other side stands, as of their last answer. It arrives with every answer they give,
   * so it is only there once you have actually said something to them.
   */
  protected readonly talk = signal<Negotiation | null>(null);
  // selling opens at a bit over what he is worth, which is the ask a club will usually meet;
  // buying opens at what his club wants
  protected fee = this.data.kind === 'sell'
    ? Math.max((this.data.offer?.fee ?? 0) + 1, Math.round((this.data.offer?.value ?? this.p.value) * 1.2))
    : this.p.asking ?? this.p.value;
  protected wage = this.p.terms?.wage ?? this.p.wage;
  // seasons are ADDED to the deal he has when extending, so one is the sensible default there
  protected years = Math.min(this.p.yours ? 1 : 3, this.p.terms?.maxYears ?? 3);
  protected share = this.data.request ? Math.min(100, this.data.request.wageShare + 10) : 50;

  /**
   * Whether the other side of this talk is a man rather than a club. A player argues his own
   * wages, and "they want this done" said of one person reads like a clerical error.
   */
  protected readonly person = computed(() => this.talk()?.kind === 'contract');

  /** A share is a percentage; everything else is money. The strip shows whichever this talk is in. */
  protected readonly amount = (v: number) =>
    this.kind === 'loan-in' || this.kind === 'loan-out' ? `${v}%`
      : this.kind === 'loan-ask' ? `${100 - v}%`
        : money(v);

  protected readonly title = computed(() => ({
    sign: 'Negotiation', renew: 'New contract', 'loan-in': 'Loan in', 'loan-out': 'Loan out', sell: 'Bid received',
    'loan-ask': 'Loan requested',
  })[this.kind]);

  /** The button says what pressing it would do now, which changes once they have answered. */
  protected readonly action = computed(() => {
    const talked = this.thread().length > 0;
    switch (this.kind) {
      case 'sign': return talked ? 'Improve offer' : 'Make offer';
      case 'loan-ask': return 'Ask for more';
      case 'renew': return talked ? 'Improve offer' : 'Offer contract';
      case 'sell': return 'Ask for more';
      default: return 'Agree the loan';
    }
  });

  /** Who he leaves and who he joins, which a loan turns around. */
  protected readonly from = computed(() =>
    this.kind === 'loan-out' || this.kind === 'sell' || this.kind === 'loan-ask'
      ? (this.data.yourClub ?? 'your club') : (this.p.club ?? 'Free agent'));
  protected readonly to = computed(() =>
    this.kind === 'sell' ? (this.bid()?.buyer ?? 'the bidding club')
      : this.kind === 'loan-ask' ? (this.ask()?.club ?? 'the club asking')
        : this.kind === 'loan-out' ? 'another club' : (this.data.yourClub ?? 'your club'));

  protected readonly opening = computed(() => {
    switch (this.kind) {
      case 'sign': return this.p.clubId
        ? `Nothing said yet. Name a fee and the terms you would give him, and ${this.p.club} will answer.`
        : 'He is a free agent: there is no fee to agree, only his wages.';
      case 'renew': return 'Nothing said yet. Name his wages and how long you want to keep him.';
      case 'sell': return `Take what ${this.bid()?.buyer ?? 'they'} have offered, ask them for more, or turn it down. `
        + 'Ask too much and they will walk away, and the bid goes with them.';
      case 'loan-in': return 'A loan runs to the end of the season. Say how much of his wages you would pay.';
      case 'loan-ask': return `${this.ask()?.club ?? 'They'} will pay ${this.ask()?.wageShare ?? 0}% of his wages. `
        + 'Take it, or tell them what it would take — they will go as far as their wage budget lets them, and no further.';
      default: return 'A loan runs to the end of the season. Say how much of his wages the other club would pay.';
    }
  });

  /** The handful of numbers the talks turn on, said once, at the top, instead of in a footnote. */
  protected readonly facts = computed(() => {
    const p = this.p, t = p.terms;
    const over = this.data.budget != null && this.fee > this.data.budget;
    switch (this.kind) {
      case 'sign': return [
        ...(p.clubId ? [{ label: 'They want', value: money(p.asking ?? p.value), over: false }]
                     : [{ label: 'Fee', value: 'Free agent', over: false }]),
        { label: 'He wants', value: `${money(t?.wage ?? p.wage)} / wk`, over: false },
        ...(this.data.budget != null ? [{ label: 'Your budget', value: money(this.data.budget), over }] : []),
        ...(t ? [{ label: 'He would join as', value: `a ${status(t.status)} player`, over: false }] : []),
      ];
      case 'sell': {
        const o = this.bid();
        const worth = o?.value ?? p.value;
        return [
          { label: 'They offer', value: money(o?.fee), over: false },
          { label: 'He is worth', value: money(worth), over: false },
          { label: (o?.fee ?? 0) >= worth ? 'Over value by' : 'Under value by',
            value: money(Math.abs((o?.fee ?? 0) - worth)), over: (o?.fee ?? 0) < worth },
          { label: 'Open until', value: o?.expires ?? '', over: false },
        ];
      }
      case 'renew': return [
        { label: 'He asks', value: `${money(t?.wage ?? p.wage)} / wk`, over: false },
        { label: 'On now', value: `${money(p.wage)} / wk`, over: false },
        { label: 'Contract', value: p.contract ? `until ${p.contract.ends}` : 'none', over: false },
        ...(t ? [{ label: 'Will add', value: `${t.maxYears} season${t.maxYears === 1 ? '' : 's'}`, over: false }] : []),
      ];
      case 'loan-ask': {
        const q = this.ask();
        return [
          { label: 'They offer to pay', value: `${q?.wageShare ?? 0}% of his wages`, over: false },
          { label: 'Which leaves you', value: `${money(Math.round(p.wage * (100 - (q?.wageShare ?? 0)) / 100))} / wk`, over: false },
          { label: 'They are', value: q?.where?.trim() || 'in your own league', over: false },
          { label: 'Answer by', value: q?.expires ?? '', over: false },
        ];
      }
      default: return [
        { label: 'His wages', value: `${money(p.wage)} / wk`, over: false },
        { label: 'His club', value: p.club ?? 'Free agent', over: false },
        { label: 'Until', value: 'the end of the season', over: false },
      ];
    }
  });

  protected async send() {
    this.busy.set(true);
    try {
      switch (this.kind) {
        case 'sign': await this.offer(); break;
        case 'renew': await this.renew(); break;
        case 'sell': await this.askForMore(); break;
        case 'loan-ask': await this.pushLoanAsk(); break;
        default: await this.loan(); break;
      }
    } catch (e) {
      // a refusal belongs in the thread like any other answer, not in a snackbar behind the dialog.
      // It is your own side that turns these down — the budget, the window, the squad — so it is
      // said in your club's name, not the selling club's.
      this.say({ who: this.data.yourClub ?? 'Your club', text: e instanceof Error ? e.message : String(e), tone: 'bad' });
    } finally {
      this.busy.set(false);
    }
  }

  private async offer() {
    const fee = Math.round(this.fee);
    const r = await this.api.offer(this.p.id, fee, Math.round(this.wage), Math.round(this.years));
    const them = this.p.club ?? 'His agent';
    this.talk.set(r.talk);
    switch (r.answer) {
      case 'accepted':
        this.say({ who: them, text: r.message, tone: 'good' });
        this.settled();
        break;
      case 'countered':
        this.say({ who: them, text: r.message, tone: 'them' });
        this.fee = r.asking;
        break;
      case 'rejected':
        // nowhere near, but still a conversation: their price is in the answer, so put it in the
        // box rather than leaving you to type the same too-low number again
        this.say({ who: them, text: r.message, tone: 'bad' });
        this.fee = r.asking;
        break;
      case 'terms':
        this.say({ who: this.p.name, text: r.message, tone: 'him' });
        if (r.terms) this.wage = r.terms.wage;
        break;
      case 'declined':
        // the fee was agreed, but the man himself will not come: a step down, or a club at home he
        // would rather stay at. Nothing more to talk about
        this.say({ who: this.p.name, text: r.message, tone: 'bad' });
        this.done.set(true);
        break;
      case 'gone':
        // somebody else has signed him while you were arguing about the fee. There is nothing
        // left to talk about, and the page behind has to reload: he has moved clubs
        this.say({ who: them, text: r.message, tone: 'bad' });
        this.changed = true;
        this.done.set(true);
        break;
      default:
        // they have walked away, and nothing more can be said today
        this.say({ who: them, text: r.message, tone: 'bad' });
        this.done.set(true);
    }
  }

  /** Asks the bidding club for more than it offered, and says what it did about it. */
  private async askForMore() {
    const o = this.bid();
    if (!o) return;
    const r = await this.api.counterOffer(o.id, Math.round(this.fee));
    switch (r.answer) {
      case 'paid':
        this.say({ who: o.buyer, text: r.message, tone: 'good' });
        this.settled();
        break;
      case 'improved':
        this.say({ who: o.buyer, text: r.message, tone: 'them' });
        this.bid.set({ ...o, fee: r.fee });
        // ask again from above what is now on the table, not from where you started
        this.fee = Math.max(Math.round(this.fee), r.fee + 1);
        this.changed = true;
        break;
      default:
        this.say({ who: o.buyer, text: r.message, tone: 'bad' });
        this.settled();
    }
  }

  /** Takes the bid as it stands. */
  protected async take() {
    const o = this.bid();
    if (!o) return;
    this.busy.set(true);
    try {
      const r = await this.api.acceptOffer(o.id);
      this.say({ who: o.buyer, text: r.message, tone: 'good' });
      this.settled();
    } catch (e) {
      this.say({ who: this.data.yourClub ?? 'Your club', text: e instanceof Error ? e.message : String(e), tone: 'bad' });
    } finally {
      this.busy.set(false);
    }
  }

  /** Turns the bid down, which ends the talks. */
  protected async refuse() {
    const o = this.bid();
    if (!o) return;
    this.busy.set(true);
    try {
      await this.api.rejectOffer(o.id);
      this.say({ who: this.data.yourClub ?? 'Your club', text: `The bid from ${o.buyer} has been turned down.`, tone: 'bad' });
      this.settled();
    } catch (e) {
      this.say({ who: this.data.yourClub ?? 'Your club', text: e instanceof Error ? e.message : String(e), tone: 'bad' });
    } finally {
      this.busy.set(false);
    }
  }

  private async renew() {
    const r = await this.api.talkContract(this.p.id, Math.round(this.wage), Math.round(this.years));
    this.talk.set(r.talk);
    if (r.answer === 'accepted') {
      this.say({ who: this.p.name, text: r.message, tone: 'good' });
      this.settled();
      return;
    }
    // what he asked for is not the last word any more: he names a figure, and it comes down a
    // little each time you go back to him — until he has had enough (docs/negotiation.md)
    // 'declined': he will not sign, or wants to wait, whatever the money (Sim/Renewal.cs)
    const over = r.answer === 'broken' || r.answer === 'declined';
    this.say({ who: this.p.name, text: r.message, tone: over ? 'bad' : 'him' });
    if (r.terms) this.wage = r.terms.wage;
    if (over) this.done.set(true);
  }

  private async loan() {
    const share = Math.max(0, Math.min(100, Math.round(this.share)));
    const r = this.kind === 'loan-out' ? await this.api.sendOnLoan(this.p.id, share) : await this.api.borrow(this.p.id, share);
    this.talk.set(r.talk);
    this.say({ who: this.p.club ?? 'His club', text: r.text, tone: r.done ? 'good' : 'bad' });
    if (r.done) this.settled();
    // they have named a share of their own: put it in the box, as a counter-offer should
    else if (r.talk && !r.talk.firm) this.share = r.talk.wants;
  }

  /** Asks a club that wants one of yours on loan to cover more of his wages than it offered. */
  private async pushLoanAsk() {
    const q = this.ask();
    if (!q) return;
    const share = Math.max(0, Math.min(100, Math.round(this.share)));
    const r = await this.api.counterLoanRequest(q.id, share);
    this.talk.set(r.talk);
    this.say({ who: q.club, text: r.text, tone: r.done ? 'good' : 'bad' });
    this.changed = true;
    if (r.text.includes('looked elsewhere')) {
      // they are gone, and so is the request
      this.done.set(true);
      return;
    }
    // what they have improved to, which is now what accepting would take
    const theirs = r.talk ? 100 - r.talk.wants : q.wageShare;
    this.ask.set({ ...q, wageShare: r.done ? share : theirs });
    this.share = Math.min(100, Math.max(share, (r.done ? share : theirs) + 5));
    if (r.done) this.share = share;
  }

  /** Takes the request on the terms that stand. */
  protected async takeAsk() {
    const q = this.ask();
    if (!q) return;
    this.busy.set(true);
    try {
      const r = await this.api.acceptLoanRequest(q.id);
      this.say({ who: q.club, text: r.text, tone: r.done ? 'good' : 'bad' });
      if (r.done) this.settled();
    } catch (e) {
      this.say({ who: this.data.yourClub ?? 'Your club', text: e instanceof Error ? e.message : String(e), tone: 'bad' });
    } finally {
      this.busy.set(false);
    }
  }

  /** Turns the request down. He stays where he is. */
  protected async declineAsk() {
    const q = this.ask();
    if (!q) return;
    this.busy.set(true);
    try {
      const r = await this.api.declineLoanRequest(q.id);
      this.say({ who: this.data.yourClub ?? 'Your club', text: r.text, tone: 'bad' });
      this.settled();
    } catch (e) {
      this.say({ who: this.data.yourClub ?? 'Your club', text: e instanceof Error ? e.message : String(e), tone: 'bad' });
    } finally {
      this.busy.set(false);
    }
  }

  private say(line: Line) {
    this.thread.update(t => [...t, line]);
  }

  private settled() {
    this.changed = true;
    this.done.set(true);
  }

  protected close() {
    this.ref.close(this.changed);
  }
}
