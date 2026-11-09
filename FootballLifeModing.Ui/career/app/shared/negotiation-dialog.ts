import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { ratingClass } from '@ui/shared/data-list';
import { CareerApi } from '../core/career-api';
import { money, status } from '../core/format';
import { OfferView, PlayerCard } from '../core/models';

/** Which deal is being talked about. The dialog is one room with four conversations in it. */
export type TalkKind = 'sign' | 'renew' | 'loan-in' | 'loan-out' | 'sell';

export interface TalkData {
  kind: TalkKind;
  card: PlayerCard;
  /** Your club, for the line that says where he would be going. */
  yourClub: string | null;
  /** What you have left to spend, when the page already knows it; the dialog asks if not. */
  budget?: number | null;
  /** The bid being answered, for 'sell': what they have offered and until when. */
  offer?: OfferView;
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
        <span class="rating big" [class]="rating(p.level)">{{ p.level }}</span>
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
    .name b { font: italic 900 22px/1 var(--heading); text-transform: uppercase; }
    .name .muted, .route { font-size: 12.5px; color: var(--muted); }
    .route i { color: var(--accent); font-style: normal; padding: 0 2px; }

    .facts { display: flex; flex-wrap: wrap; gap: 8px; margin: 14px 0; }
    .fact { flex: 1 1 140px; padding: 8px 10px; border: 1px solid var(--line); border-radius: 8px; background: var(--inset); }
    .fact span { display: block; font-size: 11px; text-transform: uppercase; letter-spacing: .05em; color: var(--faint); }
    .fact b { font-size: 17px; }
    .fact.over b { color: var(--danger); }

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
  protected readonly rating = (v: number) => 'rating ' + ratingClass(v);

  protected readonly thread = signal<Line[]>([]);
  protected readonly busy = signal(false);
  /** Set once the deal is struck: the fields go, and the only way on is out. */
  protected readonly done = signal(false);
  /** Whether anything was agreed, which is what the page behind reloads on. */
  private changed = false;

  /** The bid being answered, which a club can raise while the dialog is open. */
  protected readonly bid = signal<OfferView | undefined>(this.data.offer);
  // selling opens at a bit over what he is worth, which is the ask a club will usually meet;
  // buying opens at what his club wants
  protected fee = this.data.kind === 'sell'
    ? Math.max((this.data.offer?.fee ?? 0) + 1, Math.round((this.data.offer?.value ?? this.p.value) * 1.2))
    : this.p.asking ?? this.p.value;
  protected wage = this.p.terms?.wage ?? this.p.wage;
  // seasons are ADDED to the deal he has when extending, so one is the sensible default there
  protected years = Math.min(this.p.yours ? 1 : 3, this.p.terms?.maxYears ?? 3);
  protected share = 50;

  protected readonly title = computed(() => ({
    sign: 'Negotiation', renew: 'New contract', 'loan-in': 'Loan in', 'loan-out': 'Loan out', sell: 'Bid received',
  })[this.kind]);

  /** The button says what pressing it would do now, which changes once they have answered. */
  protected readonly action = computed(() => {
    const talked = this.thread().length > 0;
    switch (this.kind) {
      case 'sign': return talked ? 'Improve offer' : 'Make offer';
      case 'renew': return talked ? 'Improve offer' : 'Offer contract';
      case 'sell': return 'Ask for more';
      default: return 'Agree the loan';
    }
  });

  /** Who he leaves and who he joins, which a loan turns around. */
  protected readonly from = computed(() =>
    this.kind === 'loan-out' || this.kind === 'sell' ? (this.data.yourClub ?? 'your club') : (this.p.club ?? 'Free agent'));
  protected readonly to = computed(() =>
    this.kind === 'sell' ? (this.bid()?.buyer ?? 'the bidding club')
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
    switch (r.answer) {
      case 'accepted':
        this.say({ who: them, text: r.message, tone: 'good' });
        this.settled();
        break;
      case 'countered':
        this.say({ who: them, text: r.message, tone: 'them' });
        this.fee = r.asking;
        break;
      case 'terms':
        this.say({ who: this.p.name, text: r.message, tone: 'him' });
        if (r.terms) this.wage = r.terms.wage;
        break;
      default:
        this.say({ who: them, text: r.message, tone: 'bad' });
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
    await this.api.renew(this.p.id, Math.round(this.wage), Math.round(this.years));
    this.say({ who: this.p.name, text: `${this.p.name} has signed a new contract.`, tone: 'good' });
    this.settled();
  }

  private async loan() {
    const share = Math.max(0, Math.min(100, Math.round(this.share)));
    const r = this.kind === 'loan-out' ? await this.api.sendOnLoan(this.p.id, share) : await this.api.borrow(this.p.id, share);
    this.say({ who: this.p.club ?? 'His club', text: r.text, tone: r.done ? 'good' : 'bad' });
    if (r.done) this.settled();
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
