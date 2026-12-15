import { Component, ElementRef, computed, inject, signal } from '@angular/core';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { Notify } from '@ui/core/notify';
import { Crest } from '@ui/shared/crest';
import { day, money } from '../core/format';
import { CareerApi } from '../core/career-api';
import { BoardAskView, BoardMeetingView, BoardWatchView, JobTermsView, MeetingAsk } from '../core/models';
import { PadDialog } from './pad-dialog';
import { listKey, padFocus } from './pad-list';
import { POPUP_STYLES } from './squad-dialogs';

// The board as somebody you deal with (docs/board.md; mockups 47–50 on the pad design file): the
// season meeting one ask at a time, asking it for money between meetings, and what a club's board
// will ask and promise before you sign. One decision on screen at a time; your assistant reads each
// choice in words, never with a number in front of it, and nothing about the board's character is
// shown — you learn it from how it answers.

const BOARD_STYLES = `
  .wrap { display: grid; grid-template-columns: 330px minmax(0, 1fr); gap: 20px; padding: 24px 28px; height: min(680px, 84vh); box-sizing: border-box; }
  .side { display: flex; flex-direction: column; gap: 8px; min-height: 0; }
  .side .items { display: flex; flex-direction: column; gap: 8px; overflow: auto; min-height: 0; padding: 2px; }
  .it { display: grid; grid-template-columns: 6px minmax(0, 1fr) auto; gap: 10px; align-items: center; padding: 10px 12px; border-radius: 12px;
    border: 1px solid var(--line); background: rgba(0, 0, 0, .22); color: var(--text); font: inherit; text-align: left; cursor: pointer; }
  .it i { width: 6px; height: 30px; border-radius: 3px; }
  .it b { display: block; font: 700 14.5px var(--heading); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
  .it small { color: var(--faint); font-size: 12px; }
  .it .st { font: 700 12px var(--heading); white-space: nowrap; }
  .it.on { border-color: rgba(245, 184, 61, .45); }
  .it:focus, .opt:focus, .row:focus { outline: none; border-color: var(--accent); background: rgba(245, 184, 61, .1); box-shadow: 0 0 0 1px var(--accent) inset; }
  .main { display: flex; flex-direction: column; gap: 14px; min-height: 0; overflow: auto; padding-right: 4px; }
  .tag { display: flex; align-items: center; gap: 10px; }
  .pill { font: 700 11px var(--body-font); letter-spacing: .06em; padding: 3px 10px; border-radius: 999px; text-transform: uppercase; }
  .pill.must { background: var(--accent); color: var(--accent-ink); }
  .pill.should { background: rgba(90, 169, 255, .16); color: var(--info); }
  .pill.like { background: rgba(255, 255, 255, .08); color: var(--muted); }
  h3 { margin: 0; font: 800 26px/1.1 var(--heading); color: var(--text); }
  .detail { margin: 0; font-size: 14px; line-height: 1.5; color: var(--muted); }
  .paper { padding: 14px 18px; border-radius: 14px; background: #f3eee2; color: #1b1f2a; border: 1px solid #d8cfb9; display: flex; flex-direction: column; gap: 4px; }
  .paper small { font: 700 10px var(--body-font); letter-spacing: .14em; color: #8a7d62; text-transform: uppercase; }
  .paper p { margin: 0; font: 16px/1.5 Georgia, serif; }
  .opts { display: flex; flex-direction: column; gap: 8px; padding: 2px; }
  .opt, .row { display: flex; flex-direction: column; gap: 5px; align-items: flex-start; padding: 12px 14px; border-radius: 12px; cursor: pointer;
    background: var(--fill); border: 1px solid var(--line); color: var(--text); text-align: left; font: inherit; }
  .opt b, .row b { font: 700 15.5px var(--heading); }
  .read { font-size: 12.5px; line-height: 1.45; color: var(--muted); }
  .read i { font-style: normal; font-weight: 600; color: var(--faint); }
  .quiet { margin: 0; color: var(--faint); font-size: 13px; font-style: italic; }
  .btns { display: flex; gap: 10px; justify-content: flex-end; padding-top: 12px; border-top: 1px solid var(--line); margin-top: auto; }
  .btn { height: 46px; padding: 0 18px; border-radius: 12px; border: 1px solid var(--line-strong); background: var(--fill); color: var(--text);
    font: 700 15px var(--heading); cursor: pointer; display: inline-flex; align-items: center; gap: 8px; }
  .btn.primary { background: var(--accent); color: var(--accent-ink); border-color: var(--accent); }
  .btn kbd, .row kbd { font: 800 11px var(--body-font); width: 20px; height: 20px; border-radius: 50%; display: inline-grid; place-items: center; background: rgba(0, 0, 0, .25); }
`;

/** A meeting ask's state, in a word and a colour. */
function askState(a: MeetingAsk): { word: string; colour: string } {
  if (!a.verdict) return { word: 'To talk over', colour: 'var(--faint)' };
  if (a.verdict === 'proposed') return { word: 'Priced', colour: 'var(--accent)' };
  if (a.answer === 'accepted') return { word: 'Agreed', colour: 'var(--good)' };
  if (a.verdict === 'no') return { word: 'Stands', colour: 'var(--danger)' };
  if (a.answer === 'offered') return { word: 'Traded', colour: 'var(--accent)' };
  return { word: a.verdict === 'price' ? 'Eased, at a price' : 'Eased', colour: 'var(--info)' };
}

const weightWord = (w: string) => (w === 'must' ? 'Must' : w === 'like' ? 'Would like' : 'Should');
const stripe = (w: string) => (w === 'must' ? 'var(--accent)' : w === 'like' ? 'rgba(255, 255, 255, .3)' : 'var(--info)');

// ---- the season meeting ----

export interface BoardMeetingData { meeting: BoardMeetingView }

/**
 * X on Board while the board sits: its asks down the side, the one you are on beside them with what
 * you can say to it. ▲ ▼ choices, LT / RT asks, A says it, X ends the meeting, B leaves it sitting.
 */
@Component({
  selector: 'fl-board-meeting',
  imports: [MatDialogModule],
  template: `
    @let m = meeting();
    <div class="wrap">
      <div class="side">
        <span class="k">The season meeting · {{ m.open ? 'sits until ' + day(m.closes) : 'over' }}</span>
        <h2>The board's asks</h2>
        <div class="items">
          @for (a of m.asks; track a.ask.id; let i = $index) {
            @let s = state(a);
            <button type="button" class="it" [class.on]="i === at()" (click)="pick(i)">
              <i [style.background]="stripe(a.ask.weight)"></i>
              <div><b>{{ a.ask.text }}</b><small>{{ a.ask.name }}</small></div>
              <span class="st" [style.color]="s.colour">{{ s.word }}</span>
            </button>
          }
        </div>
      </div>
      <div class="main">
        @if (current(); as a) {
          <div class="tag"><span class="pill" [class]="'pill ' + a.ask.weight">{{ weightWord(a.ask.weight) }}</span><span class="k">{{ a.ask.name }}</span></div>
          <h3>{{ a.ask.text }}</h3>
          <p class="detail">{{ a.ask.detail }}</p>
          @if (a.said) {
            <div class="paper"><small>The board</small><p>“{{ a.said }}”</p></div>
          }
          @if (a.options.length) {
            <div class="opts" data-pad-list>
              @for (o of a.options; track o.id) {
                <button type="button" class="opt" data-pad-row data-opt [disabled]="busy()" (keydown)="key($event)" (click)="say(a, o.id)">
                  <b>{{ o.label }}</b>
                  <span class="read"><i>Your assistant:</i> {{ o.read }}</span>
                </button>
              }
            </div>
          } @else if (!m.open) {
            <p class="quiet">The meeting is over. Whatever was not talked about stands as written.</p>
          } @else {
            <p class="quiet">Said and done. RT for the next ask.</p>
          }
        }
        <div class="btns">
          @if (m.open) { <button type="button" class="btn primary" (click)="main()"><kbd>X</kbd>End the meeting</button> }
          <button type="button" class="btn" (click)="ref.close(true)"><kbd>B</kbd>{{ m.open ? 'Leave it sitting' : 'Close' }}</button>
        </div>
      </div>
    </div>
  `,
  styles: POPUP_STYLES + BOARD_STYLES,
})
export class BoardMeetingDialog extends PadDialog {
  private readonly d = inject<BoardMeetingData>(MAT_DIALOG_DATA);
  protected readonly ref = inject(MatDialogRef<BoardMeetingDialog, boolean>);
  private readonly api = inject(CareerApi);
  private readonly notify = inject(Notify);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly day = day;
  protected readonly stripe = stripe;
  protected readonly weightWord = weightWord;
  protected readonly state = askState;
  protected readonly meeting = signal<BoardMeetingView>(this.d.meeting);
  protected readonly at = signal(Math.max(0, this.d.meeting.asks.findIndex(a => a.options.length > 0)));
  protected readonly current = computed(() => this.meeting().asks[this.at()] ?? null);
  protected readonly busy = signal(false);

  constructor() {
    super();
    this.focusOptions();
  }

  protected override padTab = (step: number) => {
    const n = this.meeting().asks.length;
    if (n < 2) return true;
    this.pick((this.at() + step + n) % n);
    return true;
  };

  protected pick(i: number) {
    this.at.set(i);
    this.focusOptions();
  }

  private focusOptions() {
    padFocus(['[data-opt]', '.btn.primary', '.btn'], { root: this.host.nativeElement, take: true });
  }

  protected key(e: KeyboardEvent) { listKey(e); }

  protected async say(a: MeetingAsk, option: string) {
    if (this.busy()) return;
    this.busy.set(true);
    try {
      await this.notify.guard(async () => {
        const next = await this.api.answerMeeting(a.ask.id, option);
        this.meeting.set(next);
        // stay on the ask just answered, read by its new row where it changed, so the board's answer is seen
        const i = next.asks.findIndex(x => x.ask.kind === a.ask.kind && x.ask.name === a.ask.name);
        if (i >= 0) this.at.set(i);
        this.focusOptions();
      });
    } finally {
      this.busy.set(false);
    }
  }

  protected padHints() { return '▲ ▼ Choose · A Say it · LT / RT Asks · X End the meeting · B Leave it sitting'; }

  protected async main() {
    if (!this.meeting().open) return;
    await this.notify.guard(async () => {
      const closed = await this.api.closeMeeting();
      if (closed) this.meeting.set(closed);
    });
    this.focusOptions();
  }
}

// ---- asking the board, between meetings ----

export interface BoardTalkData { asks: BoardAskView; watch: BoardWatchView | null }

/**
 * X on Board when it is not sitting: ask it for money, or to move money between transfers and
 * wages; and its halfway review when it has put one to you. ▲ ▼ asks, ◀ ▶ how much, A asks, B closes.
 */
@Component({
  selector: 'fl-board-talk',
  imports: [MatDialogModule],
  template: `
    @let v = asks();
    <div class="pop">
      <div><span class="k">Talk to the board</span><h2>What do you want to ask?</h2>
        <p class="sub">€{{ money(v.transferBudget) }} to spend · €{{ money(v.wageBudget) }} a week for wages, €{{ money(v.wageBill) }} of it paid</p></div>
      @if (review(); as r) {
        <div class="paper"><small>The halfway review · until {{ day(r.decides) }}</small><p>“{{ r.text }}”</p></div>
        <p class="detail">{{ r.detail }}</p>
        <div class="opts" data-pad-list>
          <button type="button" class="opt" data-pad-row data-row (keydown)="key($event)" (click)="answerReview(true)"><b>Take it on</b>
            <span class="read"><i>Your assistant:</i> The board likes a manager who wants more.</span></button>
          <button type="button" class="opt" data-pad-row (keydown)="key($event)" (click)="answerReview(false)"><b>Push back: keep the ask where it was</b>
            <span class="read"><i>Your assistant:</i> Depends on the board. Some let it stand; some push harder.</span></button>
        </div>
      } @else {
        @if (said(); as s) { <div class="paper"><small>The board</small><p>“{{ s }}”</p></div> }
        <div class="opts" data-pad-list>
          @for (o of v.options; track o.kind; let i = $index) {
            <button type="button" class="row" data-pad-row data-row [disabled]="busy()" (keydown)="key($event, i)" (click)="ask(i)">
              <b>{{ o.label }}: €{{ money(o.amounts[size()[i]]) }}{{ o.kind === 'wage' || o.kind === 'totransfers' ? ' a week' : '' }}
                @if (o.amounts.length > 1) { <small class="read">◀ ▶ more or less</small> }</b>
              <span class="read"><i>Your assistant:</i> {{ o.read }}</span>
            </button>
          }
        </div>
        @if (v.asked.length) {
          <span class="k">Asked this season</span>
          @for (a of v.asked.slice(0, 4); track $index) {
            <p class="detail">{{ day(a.date) }} — {{ a.said }}{{ a.status === 'waiting' ? ' (waiting on a sale)' : '' }}</p>
          }
        }
      }
      <div class="btns"><button type="button" class="btn" (click)="ref.close(true)"><kbd>B</kbd>Close</button></div>
    </div>
  `,
  // Not the meeting's exact styles: two components with identical inline styles stall the production
  // build (@angular/build 21.2), which writes its output and then never exits.
  styles: POPUP_STYLES + BOARD_STYLES + `:host { --board-dialog: talk; }`,
})
export class BoardTalkDialog extends PadDialog {
  private readonly d = inject<BoardTalkData>(MAT_DIALOG_DATA);
  protected readonly ref = inject(MatDialogRef<BoardTalkDialog, boolean>);
  private readonly api = inject(CareerApi);
  private readonly notify = inject(Notify);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly day = day;
  protected readonly money = money;
  protected readonly asks = signal<BoardAskView>(this.d.asks);
  protected readonly review = signal(this.d.watch?.review?.status === 'proposed' ? this.d.watch.review : null);
  protected readonly size = signal<number[]>(this.d.asks.options.map(() => 0));
  protected readonly said = signal<string | null>(null);
  protected readonly busy = signal(false);

  constructor() {
    super();
    padFocus('[data-row]', { root: this.host.nativeElement, take: true });
  }

  protected key(e: KeyboardEvent, i?: number) {
    if (i !== undefined && (e.key === 'ArrowLeft' || e.key === 'ArrowRight')) {
      e.preventDefault();
      const n = this.asks().options[i].amounts.length;
      this.size.update(s => s.map((v, j) => (j === i ? Math.max(0, Math.min(n - 1, v + (e.key === 'ArrowRight' ? 1 : -1))) : v)));
      return;
    }
    listKey(e);
  }

  protected async ask(i: number) {
    const o = this.asks().options[i];
    const amount = o.amounts[this.size()[i] ?? 0];
    if (this.busy() || !amount) return;
    this.busy.set(true);
    try {
      await this.notify.guard(async () => {
        const r = await this.api.askTheBoard(o.kind, amount);
        this.said.set(r.said);
        const fresh = await this.api.boardAsks();
        if (fresh) { this.asks.set(fresh); this.size.set(fresh.options.map(() => 0)); }
      });
    } finally {
      this.busy.set(false);
    }
    padFocus('[data-row]', { root: this.host.nativeElement, take: true });
  }

  protected async answerReview(take: boolean) {
    await this.notify.guard(async () => {
      const r = await this.api.answerReview(take);
      this.review.set(null);
      this.said.set(r.message);
    });
    padFocus('[data-row]', { root: this.host.nativeElement, take: true });
  }

  protected padHints() { return '▲ ▼ Choose · ◀ ▶ How much · A Ask · B Close'; }
  protected main() { (this.host.nativeElement.querySelector<HTMLElement>('[data-row]:focus') ?? null)?.click(); }
}

// ---- taking a job ----

export interface JobTermsData { terms: JobTermsView }
export type JobTermsAnswer = 'sign' | undefined;

/**
 * After "Take the job", before you sign: what the board will ask of you in your first season, what
 * it insists on, and the promises you may ask it for. ▲ ▼ promises, A asks, X signs, B goes back.
 */
@Component({
  selector: 'fl-job-terms',
  imports: [MatDialogModule, Crest],
  template: `
    @let t = terms();
    <div class="wrap">
      <div class="side">
        <span class="k">{{ t.club }} · before you sign</span>
        <h2>What the board will ask</h2>
        <div class="items">
          @for (a of t.asks; track $index) {
            <div class="it"><i [style.background]="stripe(a.weight)"></i>
              <div><b>{{ a.text }}</b><small>{{ a.name }}</small></div>
              <span class="st">{{ weightWord(a.weight) }}</span></div>
          }
        </div>
        @if (t.insists.length) {
          <span class="k">And it insists</span>
          @for (s of t.insists; track $index) { <p class="detail">· {{ s }}</p> }
        }
      </div>
      <div class="main">
        <div class="tag"><fl-crest kind="clubs" [id]="t.clubId" [name]="t.club" /><span class="k">Promises you can ask for</span></div>
        <p class="detail"><b>Your assistant:</b> {{ t.read }}</p>
        <div class="opts" data-pad-list>
          @for (p of t.promises; track p.kind) {
            <button type="button" class="opt" data-pad-row data-opt [disabled]="busy() || p.status !== null" (keydown)="key($event)" (click)="ask(p.kind)">
              <b>{{ p.text }}</b>
              @if (p.status) {
                <span class="read" [style.color]="p.status === 'pending' ? 'var(--good)' : 'var(--danger)'">{{ p.status === 'pending' ? 'Agreed' : 'Refused' }}: {{ p.said }}</span>
              } @else {
                <span class="read">Not asked yet.</span>
              }
            </button>
          }
        </div>
        <p class="quiet">A promise the board breaks lets you walk out without it costing your name. Your contract's wage, length and clauses are agreed separately.</p>
        <div class="btns">
          <button type="button" class="btn primary" (click)="main()"><kbd>X</kbd>Sign</button>
          <button type="button" class="btn" (click)="ref.close()"><kbd>B</kbd>Back</button>
        </div>
      </div>
    </div>
  `,
  styles: POPUP_STYLES + BOARD_STYLES + `.tag fl-crest { --crest-size: 40px; }`,
})
export class JobTermsDialog extends PadDialog {
  private readonly d = inject<JobTermsData>(MAT_DIALOG_DATA);
  protected readonly ref = inject(MatDialogRef<JobTermsDialog, JobTermsAnswer>);
  private readonly api = inject(CareerApi);
  private readonly notify = inject(Notify);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly stripe = stripe;
  protected readonly weightWord = weightWord;
  protected readonly terms = signal<JobTermsView>(this.d.terms);
  protected readonly busy = signal(false);

  constructor() {
    super();
    padFocus(['[data-opt]:not([disabled])', '.btn.primary'], { root: this.host.nativeElement, take: true });
  }

  protected key(e: KeyboardEvent) { listKey(e); }

  protected async ask(kind: string) {
    if (this.busy()) return;
    this.busy.set(true);
    try {
      await this.notify.guard(async () => this.terms.set(await this.api.askJobPromise(this.terms().offerId, kind)));
    } finally {
      this.busy.set(false);
    }
    padFocus(['[data-opt]:not([disabled])', '.btn.primary'], { root: this.host.nativeElement, take: true });
  }

  protected padHints() { return '▲ ▼ Choose · A Ask for it · X Sign · B Back'; }
  protected main() { this.ref.close('sign'); }
}
