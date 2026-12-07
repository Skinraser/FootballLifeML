import { Component, computed, input, signal } from '@angular/core';
import { status } from '../../core/format';
import { Finances, Negotiation, PlayerCard } from '../../core/models';
import { Stepper, TransferStep, TxBar, TX_STYLES, stepFor } from './common';

type Step = 'fee' | 'wage' | 'years' | 'share' | 'send' | 'done';

/** One thing the other side said. */
interface Reply { who: string; text: string; tone: 'them' | 'him' | 'good' | 'bad' }

/**
 * An offer, one number at a time: the fee, then his wage, then the years, then a last look before
 * it goes. Each step is one big figure moved with left and right (up and down for bigger jumps),
 * over a bar that says where it sits against what they want. Their answer comes back on the same
 * screen and sends you to the step it is about: a counter on the fee to the fee, a wage he wants
 * to the wage. A loan is one step: how much of his wages you pay.
 */
@Component({
  selector: 'fl-transfers-offer',
  imports: [Stepper, TxBar],
  template: `
    <div class="tx">
      <fl-tx-bar [crumbs]="[card()?.name ?? 'Player', loan() ? 'Loan from ' + (card()?.club ?? '') : card()?.club ? 'Offer to ' + card()?.club : 'Offer']" />
      @if (card(); as p) {
        <div class="wizard">
          @for (s of steps(); track s; let i = $index) {
            @if (i) { <em></em> }
            <span [class.on]="step() === s" [class.done]="stepsDone().includes(s)"><i>{{ stepsDone().includes(s) ? '✓' : i + 1 }}</i>{{ names[s] }}</span>
          }
        </div>

        <div class="offer">
          <div class="main">
            @if (reply(); as r) {
              <div class="reply" [class]="r.tone"><span class="k">{{ r.who }}</span><p>{{ r.text }}</p></div>
            }
            @switch (step()) {
              @case ('fee') {
                <fl-stepper class="dial" [big]="true" [nullable]="false" [label]="'What will you pay ' + (p.club ?? 'them') + '?'"
                            [min]="0" [max]="1e9" [step]="feeStep()" [bigStep]="feeStep() * 5" [format]="fmt" [(value)]="fee" (keydown.enter)="next()" />
                <div class="scale"><div class="zones fee"></div><u [style.left.%]="mark(fee(), want())"></u></div>
                <div class="legend"><span>they'll laugh</span><span>they'll think about it</span><span>they'll take it</span></div>
              }
              @case ('wage') {
                <fl-stepper class="dial" [big]="true" [nullable]="false" label="What will you pay him a week?"
                            [min]="0" [max]="1e7" [step]="wageStep()" [bigStep]="wageStep() * 5" [format]="fmt" [(value)]="wage" (keydown.enter)="next()" />
                <div class="scale"><div class="zones"></div><u [style.left.%]="mark(wage(), heWants())"></u></div>
                <div class="legend"><span>he'll laugh</span><span>he'll think about it</span><span>he'll sign</span></div>
              }
              @case ('years') {
                <fl-stepper class="dial" [big]="true" [nullable]="false" label="For how many seasons?"
                            [min]="1" [max]="p.terms?.maxYears ?? 5" [step]="1" [bigStep]="1" [format]="seasons" [(value)]="years" (keydown.enter)="next()" />
                <p class="hint">He would sign for up to {{ p.terms?.maxYears ?? 5 }} season{{ (p.terms?.maxYears ?? 5) === 1 ? '' : 's' }}.</p>
              }
              @case ('share') {
                <fl-stepper class="dial" [big]="true" [nullable]="false" [label]="'How much of his ' + money(p.wage) + ' a week will you pay?'"
                            [min]="0" [max]="100" [step]="5" [bigStep]="20" [format]="pct" [(value)]="share" (keydown.enter)="next()" />
                <p class="hint">A loan runs to the end of the season. You pay {{ money(shareMoney()) }} a week, {{ p.club }} the rest.</p>
              }
              @case ('send') {
                <div class="review">
                  <h3>{{ loan() ? 'Ask ' + p.club + ' to loan him' : 'Send the offer' }}</h3>
                  <div class="lines">
                    @if (loan()) {
                      <div><span>You pay of his wages</span><b class="gold">{{ share() }}% · {{ money(shareMoney()) }} /wk</b></div>
                      <div><span>Until</span><b>the end of the season</b></div>
                    } @else {
                      @if (p.clubId) { <div><span>Fee to {{ p.club }}</span><b class="gold">{{ money(fee()) }}</b></div> }
                      <div><span>His wage</span><b>{{ money(wage()) }} /wk</b></div>
                      <div><span>Contract</span><b>{{ years() }} season{{ years() === 1 ? '' : 's' }}</b></div>
                      @if (budget() !== null) { <div><span>Budget after</span><b [class.bad]="budgetAfter() < 0">{{ money(budgetAfter()) }}</b></div> }
                    }
                  </div>
                  <button type="button" class="big-btn primary send" data-send [disabled]="busy()" (click)="send()">
                    {{ busy() ? 'Waiting for an answer…' : loan() ? 'Ask for the loan' : 'Send the offer' }}<small>A</small></button>
                </div>
              }
              @case ('done') {
                <div class="review">
                  <h3>{{ agreed() ? 'Done.' : 'That is the end of it.' }}</h3>
                  <div class="row-btns">
                    <button type="button" class="big-btn primary" data-done (click)="leave()">{{ agreed() ? 'Back to Transfers' : 'Back to him' }}</button>
                    @if (agreed()) { <button type="button" class="big-btn" (click)="toSquad()">See your squad</button> }
                  </div>
                </div>
              }
            }
          </div>

          <aside class="card">
            <h3>So far</h3>
            <div class="lines">
              @if (loan()) {
                <div><span>His wage</span><b>{{ money(p.wage) }} /wk</b></div>
                <div><span>You pay</span><b class="gold">{{ share() }}%</b></div>
              } @else {
                @if (p.clubId) {
                  <div><span>Your fee</span><b class="gold">{{ money(fee()) }}</b></div>
                  <div><span>They want</span><b>{{ money(want()) }}</b></div>
                }
                <div><span>His wage</span><b class="gold">{{ money(wage()) }} /wk</b></div>
                <div><span>He wants</span><b>{{ money(heWants()) }} /wk</b></div>
                <div><span>Seasons</span><b>{{ years() }}</b></div>
                @if (budget() !== null && p.clubId) { <div><span>Your budget</span><b>{{ money(budget()) }}</b></div> }
              }
            </div>
            @if (talk(); as t) {
              <div class="talk" [class.firm]="t.firm">
                <b>{{ t.why ?? t.mood }}</b>
                @if (t.clock) { <span>{{ t.clock }}.</span> }
                @if (t.rival) { <span class="bad">{{ t.rival }} are in for him too.</span> }
                <span class="muted">{{ patience(t) }}</span>
              </div>
            } @else if (p.terms && !loan()) {
              <p class="muted">He would join as a {{ status(p.terms.status) }} player.</p>
            }
          </aside>
        </div>
      }
    </div>
  `,
  styles: [TX_STYLES, `
    .wizard { display: flex; align-items: center; gap: 8px; }
    .wizard span { display: flex; align-items: center; gap: 8px; color: var(--faint); font: 600 14px var(--body-font); }
    .wizard i { width: 26px; height: 26px; border-radius: 50%; display: inline-flex; align-items: center; justify-content: center; font-style: normal;
      background: var(--fill); border: 1px solid var(--line-strong); font-size: 12px; }
    .wizard span.on { color: var(--text); }
    .wizard span.on i { background: var(--accent); color: var(--accent-ink); border-color: var(--accent); }
    .wizard span.done i { background: var(--good-soft); color: var(--good); border-color: transparent; }
    .wizard em { width: 40px; height: 1px; background: var(--line-strong); }
    .offer { flex: 1; min-height: 0; display: grid; grid-template-columns: minmax(0, 1fr) 380px; gap: 18px; }
    .main { min-height: 0; display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 14px; padding: 20px;
      border-radius: 20px; border: 1px solid var(--line); background: linear-gradient(180deg, var(--panel), var(--panel-2)); overflow: auto; }
    .dial { width: 100%; max-width: 640px; }
    .scale { position: relative; width: 70%; height: 10px; }
    .zones { position: absolute; inset: 0; border-radius: 5px; opacity: .85;
      background: linear-gradient(90deg, var(--danger) 0 58%, var(--accent) 58% 77%, var(--good) 77%); }
    .scale u { position: absolute; top: -6px; width: 4px; height: 22px; border-radius: 2px; background: #fff; transform: translateX(-2px); transition: left .15s; }
    .legend { width: 70%; display: flex; justify-content: space-between; color: var(--faint); font-size: 12.5px; }
    .hint { margin: 0; color: var(--muted); }
    .reply { width: 100%; max-width: 640px; padding: 12px 16px; border-radius: 12px; border: 1px solid var(--line-strong); background: var(--inset); }
    .reply p { margin: 3px 0 0; font-size: 15px; }
    .reply.good { border-color: var(--good); background: var(--good-soft); }
    .reply.bad { border-color: var(--danger); background: var(--danger-soft); }
    .reply.him { border-color: var(--info); background: var(--info-soft); }
    .review { width: 100%; max-width: 560px; display: flex; flex-direction: column; gap: 16px; }
    .review h3 { margin: 0; font: 800 32px var(--heading); }
    .send { height: 64px; font-size: 21px; }
    .row-btns { display: flex; gap: 10px; }
    .gold { color: var(--accent); }
    .bad { color: var(--danger); }
    .talk { display: flex; flex-direction: column; gap: 4px; padding: 12px 14px; border-radius: 12px; background: var(--inset); border: 1px solid var(--line-strong); font-size: 13.5px; }
    .talk.firm { border-color: var(--danger); }
  `],
})
export class TransfersOfferPage extends TransferStep {
  readonly id = input<string>();
  readonly kind = input<string | undefined>();
  protected override readonly hints = 'A Next · ◀ ▶ Change · B Back a step';
  protected readonly status = status;
  protected readonly names: Record<Step, string> = { fee: 'Fee', wage: 'His wage', years: 'Seasons', share: 'His wages', send: 'Send', done: 'Answer' };
  protected readonly card = signal<PlayerCard | null>(null);
  protected readonly budget = signal<number | null>(null);
  protected readonly step = signal<Step>('fee');
  protected readonly fee = signal<number | null>(0);
  protected readonly wage = signal<number | null>(0);
  protected readonly years = signal<number | null>(3);
  protected readonly share = signal<number | null>(50);
  protected readonly reply = signal<Reply | null>(null);
  protected readonly talk = signal<Negotiation | null>(null);
  protected readonly busy = signal(false);
  protected readonly agreed = signal(false);
  /** What his club wants and what he wants, which their answers bring down. */
  protected readonly want = signal(0);
  protected readonly heWants = signal(0);
  private opened: number | null = null;

  protected readonly loan = computed(() => this.kind() === 'loan');
  protected readonly steps = computed<Step[]>(() => {
    if (this.loan()) return ['share', 'send'];
    return this.card()?.clubId ? ['fee', 'wage', 'years', 'send'] : ['wage', 'years', 'send'];
  });
  protected readonly stepsDone = computed(() => {
    const all = this.steps();
    const at = this.step() === 'done' ? all.length : all.indexOf(this.step());
    return all.slice(0, at);
  });
  protected readonly feeStep = computed(() => stepFor(this.want() || 100_000));
  protected readonly wageStep = computed(() => stepFor(this.heWants() || 1000));
  protected readonly budgetAfter = computed(() => (this.budget() ?? 0) - (this.fee() ?? 0));
  protected readonly shareMoney = computed(() => Math.round((this.card()?.wage ?? 0) * (this.share() ?? 0) / 100));
  protected readonly fmt = (v: number) => this.money(v);
  protected readonly seasons = (v: number) => `${v}`;
  protected readonly pct = (v: number) => `${v}%`;

  protected async load() {
    const id = Number(this.id());
    if (!id || this.opened === id) return;
    this.opened = id;
    const [card, home] = await Promise.all([this.api.player(id), this.api.home().catch(() => null)]);
    this.card.set(card);
    this.budget.set(home?.finances?.transferBudget ?? null);
    this.want.set(card.asking ?? card.value);
    this.heWants.set(card.terms?.wage ?? card.wage);
    this.fee.set(card.asking ?? card.value);
    this.wage.set(card.terms?.wage ?? card.wage);
    this.years.set(Math.min(3, card.terms?.maxYears ?? 3));
    this.step.set(this.steps()[0]);
    this.focusStep();
  }

  /** Where a figure sits on the bar: the gold band starts at 75% of what they want, the green at it. */
  protected mark(v: number | null, want: number) {
    if (!want) return 100;
    return Math.max(0, Math.min(100, (v ?? 0) / want / 1.3 * 100));
  }

  /** How many more goes they will give you, said of a club as "they" and of a man asking for his own wages as "he". */
  protected patience(t: Negotiation) {
    const he = t.kind === 'contract';
    if (t.firm) return he ? 'He will not move off this.' : 'They will not move off this.';
    if (t.left <= 0) return he ? 'He is out of patience.' : 'They are out of patience.';
    return `${t.left} more ${t.left === 1 ? 'try' : 'tries'} before ${he ? 'he walks' : 'they walk'} away.`;
  }

  protected next() {
    const all = this.steps();
    const at = all.indexOf(this.step());
    if (at < 0 || at >= all.length - 1) return;
    this.step.set(all[at + 1]);
    this.focusStep();
  }

  private focusStep() {
    setTimeout(() => {
      const el = document.querySelector<HTMLElement>('.tx .dial button, .tx [data-send], .tx [data-done]');
      el?.focus();
    }, 40);
  }

  /** B goes back a step before it leaves the offer. */
  protected override backInside(): boolean {
    if (this.busy()) return true;
    const all = this.steps();
    const at = all.indexOf(this.step());
    if (at <= 0) return false;
    this.step.set(all[at - 1]);
    this.focusStep();
    return true;
  }

  protected override primary() {
    if (this.step() === 'send') void this.send();
    else this.next();
  }

  protected async send() {
    const p = this.card();
    if (!p || this.busy()) return;
    this.busy.set(true);
    try {
      if (this.loan()) await this.askLoan(p);
      else await this.offer(p);
    } catch (e) {
      this.reply.set({ who: this.state.info()?.club ?? 'Your club', text: e instanceof Error ? e.message : String(e), tone: 'bad' });
    } finally {
      this.busy.set(false);
      this.focusStep();
    }
  }

  private async offer(p: PlayerCard) {
    const r = await this.api.offer(p.id, Math.round(this.fee() ?? 0), Math.round(this.wage() ?? 0), Math.round(this.years() ?? 1));
    const them = p.club ?? 'His agent';
    this.talk.set(r.talk);
    switch (r.answer) {
      case 'accepted':
        this.reply.set({ who: them, text: r.message, tone: 'good' });
        this.finish(true);
        break;
      case 'countered':
      case 'rejected':
        // their price is in the answer: back to the fee, with it in front of you
        this.reply.set({ who: them, text: r.message, tone: r.answer === 'countered' ? 'them' : 'bad' });
        if (r.asking) this.want.set(r.asking);
        this.fee.set(Math.max(this.fee() ?? 0, r.asking || 0));
        this.step.set(p.clubId ? 'fee' : 'wage');
        break;
      case 'terms':
        this.reply.set({ who: p.name, text: r.message, tone: 'him' });
        if (r.terms) { this.heWants.set(r.terms.wage); this.wage.set(r.terms.wage); }
        this.step.set('wage');
        break;
      default:
        // declined, gone, broken: nothing more to say today
        this.reply.set({ who: r.answer === 'declined' ? p.name : them, text: r.message, tone: 'bad' });
        this.finish(false);
    }
  }

  private async askLoan(p: PlayerCard) {
    const share = Math.max(0, Math.min(100, Math.round(this.share() ?? 0)));
    const r = await this.api.borrow(p.id, share);
    this.talk.set(r.talk);
    this.reply.set({ who: p.club ?? 'His club', text: r.text, tone: r.done ? 'good' : 'bad' });
    if (r.done) { this.finish(true); return; }
    if (r.talk && !r.talk.firm && r.talk.left > 0) { this.share.set(r.talk.wants); this.step.set('share'); }
    else this.finish(false);
  }

  private finish(agreed: boolean) {
    this.agreed.set(agreed);
    this.step.set('done');
    if (agreed) void this.state.changed();
  }

  protected leave() {
    if (this.agreed()) void this.router.navigateByUrl('/transfers');
    else this.back();
  }

  protected toSquad() { void this.router.navigateByUrl('/squad'); }
}
