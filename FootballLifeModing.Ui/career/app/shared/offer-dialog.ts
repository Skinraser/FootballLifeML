import { Component, ElementRef, computed, inject, signal } from '@angular/core';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { CareerApi } from '../core/career-api';
import { CareerState } from '../core/career-state';
import { money, status } from '../core/format';
import { Negotiation, PlayerCard } from '../core/models';
import { PadDialog } from './pad-dialog';
import { padFocus } from './pad-list';
import { POPUP_STYLES } from './squad-dialogs';
import { Stepper, stepFor } from './stepper';

type Step = 'fee' | 'wage' | 'years' | 'share' | 'send' | 'done';

/** One thing the other side said. */
interface Reply { who: string; text: string; tone: 'them' | 'him' | 'good' | 'bad' }

export interface OfferData {
  card: PlayerCard;
  kind: 'sign' | 'loan';
  /** The transfer budget as it stands. */
  budget: number | null;
}

/**
 * An offer, one number at a time, as a popup over his profile (docs/mockups, Transfers on a pad):
 * the fee, then his wage, then the seasons, then a last look before it goes. Each step is one big
 * figure moved with ◀ ▶ (▲ ▼ for bigger jumps) over a bar that says where it sits against what
 * they want. Their answer comes back in the popup and sends you to the step it is about. A loan is
 * one step: how much of his wages you pay. A and X go a step on, B a step back and out at the first.
 * Closes with whether a deal was done.
 */
@Component({
  selector: 'fl-offer-dialog',
  imports: [MatDialogModule, Stepper],
  template: `
    <div class="pop">
      <div class="head">
        <div>
          <span class="k">{{ loan() ? 'Loan from ' + (p.club ?? '') : p.clubId ? 'Offer to ' + p.club : 'Offer to a free agent' }}</span>
          <h2>{{ p.name }}</h2>
        </div>
        <div class="steps">
          @for (s of steps(); track s; let i = $index) {
            <span [class.on]="step() === s" [class.done]="stepsDone().includes(s)"><i>{{ stepsDone().includes(s) ? '✓' : i + 1 }}</i>{{ names[s] }}</span>
          }
        </div>
      </div>

      @if (reply(); as r) {
        <div class="reply" [class]="'reply ' + r.tone"><span class="k">{{ r.who }}</span> {{ r.text }}</div>
      }

      @switch (step()) {
        @case ('fee') {
          <div class="dial">
            <fl-stepper [big]="true" [nullable]="false" [label]="'What will you pay ' + (p.club ?? 'them') + '?'"
                        [min]="0" [max]="1e9" [step]="feeStep()" [bigStep]="feeStep() * 5" [format]="fmt" [(value)]="fee" (keydown.enter)="enter($event)" />
            <div class="scale"><div class="zones"></div><u [style.left.%]="mark(fee(), want())"></u></div>
            <div class="legend"><span>they'll laugh</span><span>they'll think about it</span><span>they'll take it</span></div>
          </div>
        }
        @case ('wage') {
          <div class="dial">
            <fl-stepper [big]="true" [nullable]="false" label="What will you pay him a week?"
                        [min]="0" [max]="1e7" [step]="wageStep()" [bigStep]="wageStep() * 5" [format]="fmt" [(value)]="wage" (keydown.enter)="enter($event)" />
            <div class="scale"><div class="zones"></div><u [style.left.%]="mark(wage(), heWants())"></u></div>
            <div class="legend"><span>he'll laugh</span><span>he'll think about it</span><span>he'll sign</span></div>
          </div>
        }
        @case ('years') {
          <div class="dial">
            <fl-stepper [big]="true" [nullable]="false" label="For how many seasons?"
                        [min]="1" [max]="p.terms?.maxYears ?? 5" [step]="1" [bigStep]="1" [format]="seasons" [(value)]="years" (keydown.enter)="enter($event)" />
            <p class="hint">He would sign for up to {{ p.terms?.maxYears ?? 5 }} season{{ (p.terms?.maxYears ?? 5) === 1 ? '' : 's' }}.</p>
          </div>
        }
        @case ('share') {
          <div class="dial">
            <fl-stepper [big]="true" [nullable]="false" [label]="'How much of his ' + money(p.wage) + ' a week will you pay?'"
                        [min]="0" [max]="100" [step]="5" [bigStep]="20" [format]="pct" [(value)]="share" (keydown.enter)="enter($event)" />
            <p class="hint">A loan runs to the end of the season. You pay {{ money(shareMoney()) }} a week, {{ p.club }} the rest.</p>
          </div>
        }
        @case ('send') {
          <div class="review">
            <h3>{{ loan() ? 'Ask ' + p.club + ' to loan him' : 'Send the offer' }}</h3>
            <button type="button" class="send" data-send [disabled]="busy()" (click)="send()">
              {{ busy() ? 'Waiting for an answer…' : loan() ? 'Ask for the loan' : 'Send the offer' }}</button>
          </div>
        }
        @case ('done') {
          <div class="review">
            <h3>{{ agreed() ? 'Done.' : 'That is the end of it.' }}</h3>
            <button type="button" class="send" data-done (click)="ref.close(agreed())">{{ agreed() ? 'Back to Transfers' : 'Back to him' }}</button>
          </div>
        }
      }

      <div class="facts four">
        @if (loan()) {
          <div><small>His wage</small><b>{{ money(p.wage) }}<span class="per">/wk</span></b></div>
          <div><small>You pay</small><b class="gold">{{ share() }}%</b><span class="per">{{ money(shareMoney()) }} a week</span></div>
          <div><small>Until</small><b>end of season</b></div>
        } @else {
          @if (p.clubId) {
            <div><small>Your fee</small><b class="gold">{{ money(fee()) }}</b><span class="per">they want {{ money(want()) }}</span></div>
          }
          <div><small>His wage</small><b class="gold">{{ money(wage()) }}<span class="per">/wk</span></b><span class="per">he wants {{ money(heWants()) }}</span></div>
          <div><small>Seasons</small><b>{{ years() }}</b></div>
          @if (d.budget !== null && p.clubId) {
            <div><small>Budget after</small><b [class.bad]="budgetAfter() < 0">{{ money(budgetAfter()) }}</b></div>
          }
        }
        @if (talk(); as t) {
          <div class="mood" [class.firm]="t.firm"><small>The talks</small><b>{{ t.why ?? t.mood }}</b>
            <span class="per">{{ t.rival ? t.rival + ' are in for him too. ' : '' }}{{ patience(t) }}</span></div>
        } @else if (p.terms && !loan()) {
          <div class="mood"><small>He would join as</small><b>a {{ status(p.terms.status) }} player</b></div>
        }
      </div>

      <div class="buttons">
        <span class="muted">{{ stepping() ? '◀ ▶ change · ▲ ▼ faster' : '' }}</span>
        <button class="btn" type="button" (click)="backStep()"><kbd>B</kbd>{{ atFirst() ? 'Close' : 'Back a step' }}</button>
        @if (step() !== 'done') {
          <button class="btn primary" type="button" [disabled]="busy()" (click)="main()"><kbd>A</kbd>{{ nextLabel() }}</button>
        }
      </div>
    </div>
  `,
  styles: POPUP_STYLES + `
    .head { display: flex; align-items: flex-start; gap: 16px; }
    .steps { margin-left: auto; display: flex; gap: 6px; flex-wrap: wrap; justify-content: flex-end; }
    .steps span { display: flex; align-items: center; gap: 7px; padding: 6px 12px; border-radius: 999px; font: 600 13px var(--body-font);
      color: var(--faint); border: 1px solid var(--line); }
    .steps i { font-style: normal; width: 20px; height: 20px; border-radius: 50%; display: inline-flex; align-items: center; justify-content: center;
      background: var(--fill); font-size: 11px; }
    .steps span.on { color: var(--text); border-color: var(--accent); }
    .steps span.on i { background: var(--accent); color: var(--accent-ink); }
    .steps span.done { color: var(--good); }
    .steps span.done i { background: var(--good-soft); color: var(--good); }
    .reply { padding: 11px 15px; border-radius: 12px; border: 1px solid var(--line-strong); background: var(--inset); font-size: 15px; line-height: 1.45; }
    .reply .k { margin-right: 6px; }
    .reply.good { border-color: var(--good); background: var(--good-soft); }
    .reply.bad { border-color: var(--danger); background: var(--danger-soft); }
    .reply.him { border-color: var(--info); background: var(--info-soft); }
    .dial { display: flex; flex-direction: column; align-items: center; gap: 12px; }
    .dial fl-stepper { width: 100%; }
    .scale { position: relative; width: 80%; height: 10px; }
    .zones { position: absolute; inset: 0; border-radius: 5px; opacity: .85;
      background: linear-gradient(90deg, var(--danger) 0 58%, var(--accent) 58% 77%, var(--good) 77%); }
    .scale u { position: absolute; top: -6px; width: 4px; height: 22px; border-radius: 2px; background: #fff; transform: translateX(-2px); transition: left .15s; }
    .legend { width: 80%; display: flex; justify-content: space-between; color: var(--faint); font-size: 12.5px; }
    .hint { margin: 0; color: var(--muted); }
    .review { display: flex; flex-direction: column; align-items: center; gap: 16px; padding: 18px 0; }
    .review h3 { margin: 0; font: 800 32px var(--heading); color: var(--text); }
    .send { height: 64px; min-width: 340px; padding: 0 28px; border-radius: 14px; border: 1px solid var(--accent); background: var(--accent);
      color: var(--accent-ink); font: 800 21px var(--heading); cursor: pointer; }
    .send:disabled { opacity: .6; }
    .facts.four { grid-template-columns: repeat(auto-fit, minmax(0, 1fr)); }
    .facts .per { font: 500 12px var(--body-font); color: var(--faint); }
    .facts .mood b { font-size: 15px; line-height: 1.25; }
    .facts .mood.firm { border-color: var(--danger); }
    .buttons { align-items: center; }
    .buttons .muted { margin-right: auto; color: var(--faint); font-size: 13px; }
    .btn:disabled { opacity: .5; }
  `,
})
export class OfferDialog extends PadDialog {
  protected readonly d = inject<OfferData>(MAT_DIALOG_DATA);
  protected readonly ref = inject(MatDialogRef<OfferDialog, boolean>);
  private readonly api = inject(CareerApi);
  private readonly state = inject(CareerState);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly p = this.d.card;
  protected readonly money = money;
  protected readonly status = status;
  protected readonly names: Record<Step, string> = { fee: 'Fee', wage: 'His wage', years: 'Seasons', share: 'His wages', send: 'Send', done: 'Answer' };

  protected readonly step = signal<Step>('fee');
  protected readonly fee = signal<number | null>(this.p.asking ?? this.p.value);
  protected readonly wage = signal<number | null>(this.p.terms?.wage ?? this.p.wage);
  protected readonly years = signal<number | null>(Math.min(3, this.p.terms?.maxYears ?? 3));
  protected readonly share = signal<number | null>(50);
  protected readonly reply = signal<Reply | null>(null);
  protected readonly talk = signal<Negotiation | null>(null);
  protected readonly busy = signal(false);
  protected readonly agreed = signal(false);
  /** What his club wants and what he wants, which their answers bring down. */
  protected readonly want = signal(this.p.asking ?? this.p.value);
  protected readonly heWants = signal(this.p.terms?.wage ?? this.p.wage);

  protected readonly loan = computed(() => this.d.kind === 'loan');
  protected readonly steps = computed<Step[]>(() => {
    if (this.loan()) return ['share', 'send'];
    return this.p.clubId ? ['fee', 'wage', 'years', 'send'] : ['wage', 'years', 'send'];
  });
  protected readonly stepsDone = computed(() => {
    const all = this.steps();
    const at = this.step() === 'done' ? all.length : all.indexOf(this.step());
    return all.slice(0, at);
  });
  protected readonly atFirst = computed(() => this.step() === 'done' || this.steps().indexOf(this.step()) <= 0);
  protected readonly stepping = computed(() => !['send', 'done'].includes(this.step()));
  protected readonly nextLabel = computed(() => {
    const all = this.steps();
    const s = this.step();
    if (s === 'send') return this.loan() ? 'Ask for the loan' : 'Send the offer';
    const next = all[all.indexOf(s) + 1];
    return next === 'send' ? 'Next: a last look' : `Next: ${this.names[next].toLowerCase()}`;
  });
  protected readonly feeStep = computed(() => stepFor(this.want() || 100_000));
  protected readonly wageStep = computed(() => stepFor(this.heWants() || 1000));
  protected readonly budgetAfter = computed(() => (this.d.budget ?? 0) - (this.fee() ?? 0));
  protected readonly shareMoney = computed(() => Math.round((this.p.wage ?? 0) * (this.share() ?? 0) / 100));
  protected readonly fmt = (v: number) => money(v);
  protected readonly seasons = (v: number) => `${v}`;
  protected readonly pct = (v: number) => `${v}%`;

  constructor() {
    super();
    this.step.set(this.steps()[0]);
    // B is a step back here, and out only from the first step
    this.ref.disableClose = true;
    this.ref.keydownEvents().subscribe(e => {
      if (e.key !== 'Escape') return;
      e.preventDefault();
      this.backStep();
    });
    this.ref.backdropClick().subscribe(() => { if (!this.busy()) this.ref.close(this.agreed()); });
    this.focusStep();
  }

  protected padHints() { return 'A / X Next · ◀ ▶ Change · ▲ ▼ Faster · B Back a step'; }

  /** A and X: on a step, the next one; on the last look, send it; once answered, close. */
  protected main() {
    const s = this.step();
    if (s === 'done') { this.ref.close(this.agreed()); return; }
    if (s === 'send') { void this.send(); return; }
    this.next();
  }

  protected enter(e: Event) {
    e.preventDefault();
    this.next();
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

  private next() {
    const all = this.steps();
    const at = all.indexOf(this.step());
    if (at < 0 || at >= all.length - 1) return;
    this.step.set(all[at + 1]);
    this.focusStep();
  }

  protected backStep() {
    if (this.busy()) return;
    if (this.atFirst()) { this.ref.close(this.agreed()); return; }
    const all = this.steps();
    this.step.set(all[all.indexOf(this.step()) - 1]);
    this.focusStep();
  }

  private focusStep() {
    padFocus(['.dial .stepper', '[data-send]', '[data-done]'], { root: this.host.nativeElement, take: true });
  }

  protected async send() {
    if (this.busy()) return;
    this.busy.set(true);
    try {
      if (this.loan()) await this.askLoan();
      else await this.offer();
    } catch (e) {
      this.reply.set({ who: this.state.info()?.club ?? 'Your club', text: e instanceof Error ? e.message : String(e), tone: 'bad' });
    } finally {
      this.busy.set(false);
      this.focusStep();
    }
  }

  private async offer() {
    const p = this.p;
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

  private async askLoan() {
    const p = this.p;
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
}
