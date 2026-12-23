import { Component, ElementRef, Injector, afterNextRender, computed, effect, inject, signal } from '@angular/core';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { CareerApi } from '../core/career-api';
import { CareerState } from '../core/career-state';
import { day, money, status } from '../core/format';
import { Router } from '@angular/router';
import { ContractAsk, DealCountView, DealTerms, Negotiation, PlayerCard, SentOffer } from '../core/models';
import { PLAIN, everyJuly, laterPart, payNow } from './deal-terms';
import { ContractRows, extrasOf, placeOf } from './contract-rows';
import { answerDay } from './sent-day';
import { PadDialog } from './pad-dialog';
import { padFocus, stepperColumn } from './pad-list';
import { POPUP_STYLES } from './squad-dialogs';
import { Stepper, moneyLadder, stepFor } from './stepper';

type Step = 'fee' | 'terms' | 'contract' | 'share' | 'option' | 'send' | 'sent' | 'done';

const kindOf = (s: SentOffer): OfferData['kind'] => s.kind === 'loan' || s.kind === 'free' ? s.kind : 'sign';

/** One thing the other side said. */
interface Reply { who: string; text: string; tone: 'them' | 'him' | 'good' | 'bad' }

export interface OfferData {
  card: PlayerCard;
  /** 'free': terms with a man in his last six months, who joins when his contract ends. */
  kind: 'sign' | 'loan' | 'free';
  /** The transfer budget as it stands. */
  budget: number | null;
  /** The offer already out for him or answered, when the caller has it; left out, the popup looks. */
  sent?: SentOffer | null;
}

/**
 * An offer, one number at a time, as a popup over his profile (docs/mockups, Transfers on a pad):
 * the fee, then what comes with it (docs/mockups, 130: parts, add-ons, a share of the next sale; a row
 * each, ▲ ▼ between them, all of them none unless you set them), then his contract (docs/mockups, 134: wage, seasons,
 * the role you promise him and a release clause), then a last look before it goes. Each step is one big
 * figure moved with ◀ ▶ (▲ ▼ for bigger jumps) over a bar that says where it sits against what
 * they want. Sent, it is with them until the day it says, and can be taken back with Y; their answer
 * comes to the inbox, and opened again the popup is at the step it is about. A loan is
 * two: how much of his wages you pay, and what you would pay to buy him when it ends ("No option"
 * below the lowest fee). Out of a window a deal is agreed now and he joins when the next one opens. A and X go a step on, B a step back and out at the first.
 * Closes with whether a deal was done.
 */
@Component({
  selector: 'fl-offer-dialog',
  imports: [ContractRows, MatDialogModule, Stepper],
  template: `
    <div class="pop">
      <div class="head">
        <div>
          <span class="k">{{ summer() ? 'Terms for the summer' : loan() ? 'Loan from ' + (p.club ?? '') : p.clubId ? 'Offer to ' + p.club : 'Offer to a free agent' }}</span>
          <h2>{{ p.name }}</h2>
          @if (p.summer && summer()) { <span class="k">Joins you on {{ dayOf(p.summer.joins) }}, no fee</span> }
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
            @if (nextBy(); as n) { <p class="hint">A new offer is answered by {{ answerDay(n) }}.</p> }
          </div>
        }
        @case ('terms') {
          <div class="terms" (keydown)="column($event)">
            <div class="term"><fl-stepper label="Pay it over" anyLabel="all now" [min]="2" [max]="4" [format]="seasonsOf" [(value)]="over" (keydown.enter)="enter($event)" />
              <span>@if (over()) { @if (count(); as c) { counts as <b class="bad">{{ money(-c.count.wait) }} less</b>, {{ c.words['seasons'] }} } }</span></div>
            <div class="term"><fl-stepper label="More for appearances" anyLabel="none" [values]="addOns()" [format]="fmt" [(value)]="apps" (keydown.enter)="enter($event)" />
              <span>@if (apps()) { @if (count(); as c) { counts as <b class="good">{{ money(c.count.apps) }}</b>: {{ c.words['apps'] }} } }</span></div>
            @if (apps()) {
              <div class="term under"><fl-stepper label="once he has played" [nullable]="false" [min]="5" [max]="150" [step]="5" [format]="matches" [(value)]="appsAt" (keydown.enter)="enter($event)" /><span></span></div>
            }
            <div class="term"><fl-stepper label="More for goals" anyLabel="none" [values]="addOns()" [format]="fmt" [(value)]="goals" (keydown.enter)="enter($event)" />
              <span>@if (goals()) { @if (count(); as c) { counts as <b class="good">{{ money(c.count.goals) }}</b>: {{ c.words['goals'] }} } }</span></div>
            @if (goals()) {
              <div class="term under"><fl-stepper label="once he has scored" [nullable]="false" [min]="5" [max]="100" [step]="5" [format]="goalsOf" [(value)]="goalsAt" (keydown.enter)="enter($event)" /><span></span></div>
            }
            <div class="term"><fl-stepper label="More for a trophy" anyLabel="none" [values]="addOns()" [format]="fmt" [(value)]="trophy" (keydown.enter)="enter($event)" />
              <span>@if (trophy()) { @if (count(); as c) { counts as <b class="good">{{ money(c.count.trophy) }}</b>: {{ c.words['trophy'] }} } }</span></div>
            <div class="term"><fl-stepper label="Their share if you sell him on" anyLabel="none" [min]="5" [max]="30" [step]="5" [format]="ofProfit" [(value)]="sellOn" (keydown.enter)="enter($event)" />
              <span>@if (sellOn()) { @if (count(); as c) { counts as <b class="good">{{ money(c.count.sellOn) }}</b>: {{ c.words['sellOn'] }} } }</span></div>
            @if (sellOn()) { <p class="hint">Sell him one day for {{ money((fee() ?? 0) * 2) }}, a profit of {{ money(fee()) }}, and {{ money((fee() ?? 0) * sellOn()! / 100) }} of it goes to {{ p.club }}.</p> }
            <div class="all"><span class="k">{{ p.club }} count it all at</span><b class="gold">{{ money(count()?.count?.total ?? fee()) }}</b></div>
            <div class="scale wide"><div class="zones"></div><u [style.left.%]="mark(count()?.count?.total ?? fee(), want())"></u></div>
            <div class="legend wide"><span>they'll laugh</span><span>they'll think about it</span><span>they'll take it</span></div>
          </div>
        }
        @case ('contract') {
          <fl-contract-rows [card]="p" [maxYears]="p.terms?.maxYears ?? 5" [turn]="turn()" [(wage)]="wage" [(years)]="years" [(role)]="role" [(clause)]="clause"
                            [(ask)]="ask" (keydown.enter)="enter($event)" />
          <div>
            <div class="all"><span class="k">With that he asks</span><b class="gold">{{ money(heWants()) }} /wk</b></div>
            <div class="scale wide"><div class="zones"></div><u [style.left.%]="mark(wage(), heWants())"></u></div>
            <div class="legend wide"><span>he'll laugh</span><span>he'll think about it</span><span>he'll sign</span></div>
          </div>
        }
        @case ('share') {
          <div class="dial">
            <fl-stepper [big]="true" [nullable]="false" [label]="'How much of his ' + money(p.wage) + ' a week will you pay?'"
                        [min]="0" [max]="100" [step]="5" [bigStep]="20" [format]="pct" [(value)]="share" (keydown.enter)="enter($event)" />
            <p class="hint">A loan runs to the end of the season. You pay {{ money(shareMoney()) }} a week, {{ p.club }} the rest.</p>
          </div>
        }
        @case ('option') {
          <div class="dial">
            <fl-stepper [big]="true" [nullable]="true" anyLabel="No option" [label]="'Buy him for, when the loan ends?'"
                        [min]="optionStep()" [max]="1e9" [step]="optionStep()" [bigStep]="optionStep() * 5" [start]="optionWant()"
                        [format]="fmt" [(value)]="option" (keydown.enter)="enter($event)" />
            @if (option() !== null) {
              <div class="scale"><div class="zones"></div><u [style.left.%]="mark(option(), optionWant())"></u></div>
              <div class="legend"><span>they'll laugh</span><span>they'll think about it</span><span>they'll take it</span></div>
            }
            <p class="hint">{{ option() === null ? 'A plain loan: he goes back to ' + p.club + ' when it ends.'
              : 'Yours to take up or let go a month before the loan ends, if he agrees a contract.' }}</p>
          </div>
        }
        @case ('send') {
          <div class="review">
            <h3>{{ loan() ? 'Ask ' + p.club + ' to loan him' : 'Send the offer' }}</h3>
            <button type="button" class="send" data-send [disabled]="busy()" (click)="send()">
              {{ busy() ? 'Waiting for an answer…' : loan() ? 'Ask for the loan' : 'Send the offer' }}</button>
          </div>
        }
        @case ('sent') {
          <div class="review">
            <h3>{{ withHim() ? 'He answers' : 'They answer' }} by {{ answerDay(due()) }}</h3>
            <p class="hint">Keep playing: {{ withHim() ? 'his' : 'their' }} answer comes to your inbox and stops the calendar.</p>
            <button type="button" class="send" data-done [disabled]="busy()" (click)="leave()">Back to Transfers</button>
          </div>
        }
        @case ('done') {
          <div class="review">
            <h3>{{ waits() ? 'Agreed.' : agreed() ? 'Done.' : 'That is the end of it.' }}</h3>
            @if (waits()) { <p class="hint">He moves when {{ summer() ? 'his contract ends' : 'the window opens' }}. Until then the deal is in Transfers, and on his page.</p> }
            @if (shutUntil(); as u) { <p class="hint">{{ withHim() ? 'He' : p.club }} will not {{ withHim() ? 'sit down' : 'discuss him' }} again until {{ answerDay(u) }}.</p> }
            <button type="button" class="send" data-done (click)="ref.close(agreed())">{{ agreed() ? 'Back to Transfers' : 'Back to him' }}</button>
          </div>
        }
      }

      <div class="facts four">
        @if (loan()) {
          <div><small>His wage</small><b>{{ money(p.wage) }}<span class="per">/wk</span></b></div>
          <div><small>You pay</small><b class="gold">{{ share() }}%</b><span class="per">{{ money(shareMoney()) }} a week</span></div>
          <div><small>Option to buy</small><b [class.gold]="option() !== null">{{ option() === null ? 'none' : money(option()!) }}</b>
            @if (option() !== null) { <span class="per">they want {{ money(optionWant()) }}</span> }</div>
          <div><small>{{ windowShut() ? 'He joins' : 'Until' }}</small><b>{{ windowShut() ? 'when the window opens' : 'end of season' }}</b></div>
        } @else {
          @if (summer()) {
            <div><small>Transfer budget</small><b>untouched</b><span class="per">he comes for no fee</span></div>
          } @else if (p.clubId) {
            <div><small>Your fee</small><b class="gold">{{ money(fee()) }}</b><span class="per">they want {{ money(want()) }}</span></div>
            @if (over()) { <div><small>You pay now</small><b>{{ money(now()) }}</b><span class="per">{{ laterWords() }}</span></div> }
            @if (mayPay()) { <div><small>You may pay</small><b>{{ money(mayPay()) }}</b><span class="per">if the add-ons come in</span></div> }
            @if (sellOn() && step() !== 'terms') { <div><small>Their share</small><b>{{ sellOn() }}%</b><span class="per">of the profit if you sell him</span></div> }
          }
          @if (step() === 'contract') {
            @if (ask(); as a) { <div><small>Wage room after</small><b [class.bad]="a.room < (wage() ?? 0)">{{ money(a.room - (wage() ?? 0)) }}<span class="per">/wk</span></b><span class="per">of {{ money(a.roomAll) }}</span></div> }
            @if (clause() !== null) { <div><small>The clause</small><b>{{ money(clause()) }}</b><span class="per">he is worth {{ money(p.valueRead || p.value) }}</span></div> }
            <div><small>His place now</small><b>{{ status(ask()?.place ?? p.terms?.status) }}</b><span class="per">by his level in your squad</span></div>
          } @else if (step() !== 'terms') {
          <div><small>His wage</small><b class="gold">{{ money(wage()) }}<span class="per">/wk</span></b><span class="per">he wants {{ money(heWants()) }}</span></div>
          <div><small>Seasons</small><b>{{ years() }}</b><span class="per">{{ status(extras().role) }}{{ clause() !== null ? ', clause ' + money(clause()) : '' }}</span></div>
          }
          @if (d.budget !== null && p.clubId && !summer() && step() !== 'contract') {
            <div><small>{{ step() === 'sent' ? 'Budget if they say yes' : 'Budget after' }}</small><b [class.bad]="budgetAfter() < 0">{{ money(budgetAfter()) }}</b></div>
          }
        }
        @if (talk(); as t) {
          <div class="mood" [class.firm]="t.firm"><small>The talks</small><b>{{ t.why ?? t.mood }}</b>
            <span class="per">{{ t.rival ? t.rival + ' are in for him too. ' : '' }}{{ step() === 'done' ? '' : patience(t) }}</span></div>
        } @else if (p.terms && !loan() && step() !== 'contract') {
          <div class="mood"><small>He would join as</small><b>a {{ status(extras().role) }} player</b></div>
        }
      </div>

      <div class="buttons">
        <span class="muted">{{ step() === 'terms' || step() === 'contract' ? '▲ ▼ term · ◀ ▶ change' : stepping() ? '◀ ▶ change · ▲ ▼ faster' : '' }}</span>
        <button class="btn" type="button" (click)="backStep()"><kbd>B</kbd>{{ atFirst() ? 'Close' : 'Back a step' }}</button>
        @if (step() === 'sent') {
          <button class="btn" type="button" [disabled]="busy()" (click)="withdraw()"><kbd>Y</kbd>Withdraw the offer</button>
        } @else if (step() !== 'done') {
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
    .terms { display: flex; flex-direction: column; gap: 9px; }
    .term { display: grid; grid-template-columns: minmax(0, 3fr) minmax(0, 1fr); gap: 16px; align-items: center; color: var(--muted); font-size: 14px; line-height: 1.35; }
    .term.under fl-stepper { margin-left: 32px; }
    .term b { font: 700 15px var(--heading); } .term b.good { color: var(--good); } .term b.bad { color: var(--danger); }
    .all { display: flex; align-items: baseline; justify-content: space-between; margin-top: 8px; }
    .all b { font: 800 24px var(--heading); color: var(--accent); }
    .scale.wide, .legend.wide { width: 100%; }
    .review { display: flex; flex-direction: column; align-items: center; gap: 16px; padding: 18px 0; }
    .review h3 { margin: 0; font: 800 32px var(--heading); color: var(--text); }
    .send { height: 64px; min-width: 340px; padding: 0 28px; border-radius: 14px; border: 1px solid var(--accent); background: var(--accent);
      color: var(--accent-ink); font: 800 21px var(--heading); cursor: pointer; }
    .send:disabled { opacity: .6; }
    .facts.four { display: flex; }
    .facts.four div { flex: 1 1 0; min-width: 0; }
    .facts.four .mood { flex-grow: 1.7; }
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
  private readonly router = inject(Router);
  private readonly injector = inject(Injector);
  protected readonly answerDay = answerDay;
  protected readonly p = this.d.card;
  protected readonly money = money;
  protected readonly status = status;
  protected readonly names: Record<Step, string> = { fee: 'Fee', terms: 'Terms', contract: 'His contract', share: 'His wages', option: 'Option', send: 'Send', sent: 'Sent', done: 'Answer' };

  protected readonly step = signal<Step>('fee');
  protected readonly fee = signal<number | null>(this.p.asking ?? this.p.value);
  /** What comes with the fee: null is none of it, and all of the fee now. */
  protected readonly over = signal<number | null>(null);
  protected readonly apps = signal<number | null>(null);
  protected readonly appsAt = signal<number | null>(PLAIN.appsAt);
  protected readonly goals = signal<number | null>(null);
  protected readonly goalsAt = signal<number | null>(PLAIN.goalsAt);
  protected readonly trophy = signal<number | null>(null);
  protected readonly sellOn = signal<number | null>(null);
  protected readonly deal = computed<DealTerms>(() => ({ seasons: this.over() ?? 1, apps: this.apps() ?? 0, appsAt: this.appsAt() ?? PLAIN.appsAt,
    goals: this.goals() ?? 0, goalsAt: this.goalsAt() ?? PLAIN.goalsAt, trophy: this.trophy() ?? 0, sellOn: this.sellOn() ?? 0 }));
  /** What his club counts them at (CareerGame.CountTerms), asked again as you change them. */
  protected readonly count = signal<DealCountView | null>(null);
  protected readonly now = computed(() => payNow(this.fee() ?? 0, this.deal()));
  protected readonly mayPay = computed(() => (this.apps() ?? 0) + (this.goals() ?? 0) + (this.trophy() ?? 0));
  protected readonly laterWords = computed(() => `${money(laterPart(this.fee() ?? 0, this.deal()))} more ${everyJuly(this.deal(), this.state.info()?.date)}`);
  protected readonly wage = signal<number | null>(this.p.terms?.wage ?? this.p.wage);
  protected readonly years = signal<number | null>(Math.min(3, this.p.terms?.maxYears ?? 3));
  /** The place you promise him, and the fee any club can have him for: null is no clause. */
  protected readonly role = signal<number | null>(placeOf(this.p.terms?.status));
  protected readonly clause = signal<number | null>(null);
  protected readonly extras = computed(() => extrasOf(this.role(), this.clause(), this.p));
  /** What he asks with both (CareerGame.CountContract), and how often he has spoken, which makes it be asked again. */
  protected readonly ask = signal<ContractAsk | null>(null);
  protected readonly turn = signal(0);
  protected readonly share = signal<number | null>(50);
  /** What you would pay to buy him when the loan ends; null for a plain loan. */
  protected readonly option = signal<number | null>(null);
  /** What his club opens at for the option, which their answers bring down. */
  protected readonly optionWant = signal(this.p.valueRead || this.p.value);
  protected readonly reply = signal<Reply | null>(null);
  protected readonly talk = signal<Negotiation | null>(null);
  protected readonly busy = signal(false);
  /** The offer they have, and the day they answer it by. */
  private readonly out = signal<SentOffer | null>(null);
  /** They ended the talks: the day they will discuss him again. */
  protected readonly shutUntil = signal<string | null>(null);
  protected readonly due = signal<string | null>(null);
  /** When a new offer would be answered, once they have answered the last. */
  protected readonly nextBy = signal<string | null>(null);
  protected readonly withHim = computed(() => !this.p.clubId || this.summer() || this.out()?.stage === 'man');
  protected readonly agreed = signal(false);
  /** Agreed out of a window: the move waits for the next one. */
  protected readonly waits = signal(false);
  /** What his club wants and what he wants, which their answers bring down. */
  protected readonly want = signal(this.p.asking ?? this.p.value);
  protected readonly heWants = computed(() => this.ask()?.ask ?? this.wageAsked() ?? this.p.terms?.wage ?? this.p.wage);
  private readonly wageAsked = signal<number | null>(null);

  /** He is in the last six months of his contract, and joins when it ends: only his contract to agree. */
  protected readonly summer = computed(() => this.d.kind === 'free');
  protected readonly dayOf = day;
  protected readonly loan = computed(() => this.d.kind === 'loan');
  protected readonly steps = computed<Step[]>(() => {
    if (this.loan()) return ['share', 'option', 'send'];
    return this.p.clubId && !this.summer() ? ['fee', 'terms', 'contract', 'send'] : ['contract', 'send'];
  });
  protected readonly stepsDone = computed(() => {
    const all = this.steps();
    const at = this.step() === 'done' || this.step() === 'sent' ? all.length : all.indexOf(this.step());
    return all.slice(0, at);
  });
  protected readonly atFirst = computed(() => this.step() === 'done' || this.step() === 'sent' || this.steps().indexOf(this.step()) <= 0);
  protected readonly stepping = computed(() => !['send', 'sent', 'done'].includes(this.step()));
  protected readonly nextLabel = computed(() => {
    const all = this.steps();
    const s = this.step();
    if (s === 'send') return this.loan() ? 'Ask for the loan' : 'Send the offer';
    const next = all[all.indexOf(s) + 1];
    return next === 'send' ? 'Next: a last look' : `Next: ${this.names[next].toLowerCase()}`;
  });
  protected readonly feeStep = computed(() => stepFor(this.want() || 100_000));
  protected readonly optionStep = computed(() => stepFor(this.optionWant() || 100_000));
  /** Out of a window a deal is agreed now, and the move waits for the next one. */
  protected readonly windowShut = computed(() => !this.state.info()?.window);
  protected readonly budgetAfter = computed(() => (this.d.budget ?? 0) - this.now());
  protected readonly shareMoney = computed(() => Math.round((this.p.wage ?? 0) * (this.share() ?? 0) / 100));
  protected readonly fmt = (v: number) => money(v);
  protected readonly seasonsOf = (v: number) => `${v} seasons`;
  protected readonly matches = (v: number) => `${v} matches`;
  protected readonly goalsOf = (v: number) => `${v} goals`;
  protected readonly ofProfit = (v: number) => `${v}% of the profit`;
  /** Round figures an add-on steps through, up to half of what they want for him. */
  protected readonly addOns = computed(() => moneyLadder(this.want() / 60, Math.max(this.want() / 2, 1000)));
  protected readonly column = stepperColumn;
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
    if (this.d.sent !== undefined) this.pickUp(this.d.sent);
    else void this.api.sentFor(this.p.id).then(s => this.pickUp(s)).catch(() => undefined);
    // what they count it at follows what you change, once it has settled
    let wait: ReturnType<typeof setTimeout>;
    effect(() => {
      const fee = Math.round(this.fee() ?? 0), deal = this.deal(), years = this.years() ?? 1;
      const on = this.step() === 'terms';
      clearTimeout(wait);
      if (on) wait = setTimeout(() => void this.api.countTerms(this.p.id, fee, deal, years).then(c => {
        if (deal === this.deal()) this.count.set(c);
      }).catch(() => undefined), 120);
    });
    if (this.loan()) void this.api.optionAsk(this.p.id).then(r => this.optionWant.set(r.fee)).catch(() => undefined);
  }

  protected padHints() {
    if (this.step() === 'done') return 'A / B Close';
    if (this.step() === 'terms' || this.step() === 'contract') return 'A / X Next · ◀ ▶ Change · ▲ ▼ Choose a term · B Back a step';
    return this.step() === 'sent' ? 'A Back to Transfers · Y Withdraw the offer · B Close' : 'A / X Next · ◀ ▶ Change · ▲ ▼ Faster · B Back a step';
  }

  /** An offer already out, or answered and waiting on you: the popup opens where that talk stands. */
  private pickUp(s: SentOffer | null) {
    if (!s || this.busy() || kindOf(s) !== this.d.kind) {
      if (s?.status === 'waiting') this.reply.set({ who: s.kind === 'free' ? s.player : s.club ?? s.player, text: `Your ${s.kind === 'loan' ? 'loan request' : 'offer'} is still with ${s.kind === 'free' ? 'him' : 'them'}; the answer comes by ${answerDay(s.due)}.`, tone: 'them' });
      return;
    }
    this.fee.set(s.fee); this.wage.set(s.wage); this.years.set(s.years || 1);
    this.setTerms(s.terms);
    if (s.contract) { if (s.contract.role) this.role.set(placeOf(s.contract.role)); this.clause.set(s.contract.clause); }
    if (this.loan()) { this.share.set(s.wageShare ?? 50); this.option.set(s.optionFee); }
    this.talk.set(s.talk);
    if (s.asking && !this.loan()) this.want.set(s.asking);
    if (s.wageAsked) this.hears(s.wageAsked);
    if (s.status === 'broken') {
      this.talk.set(null);
      this.shutUntil.set(s.next);
      this.reply.set({ who: `${s.stage === 'man' ? s.player : s.club ?? s.player} · ${answerDay(s.due)}`, text: s.message ?? '', tone: 'bad' });
      this.step.set('done');
      this.claim();
      this.focusStep();
      return;
    }
    if (s.status === 'waiting') {
      this.isSent(s, s.stage === 'man' ? (s.clubId && !this.summer() ? `${s.club} have said yes: it is up to him now.` : 'He has your offer.')
        : 'The offer is with them.' + (s.talk?.rival ? ` ${s.talk.rival} are in for him too, and they want to hear both before they answer.` : ''));
      return;
    }
    this.nextBy.set(s.next);
    const his = s.answer === 'terms';
    this.reply.set({ who: `${his ? s.player : s.club ?? s.player} · ${answerDay(s.due)}`, text: s.message ?? '', tone: his ? 'him' : s.answer === 'rejected' ? 'bad' : 'them' });
    if (this.loan()) {
      if (s.answer === 'option' && s.asking) { this.optionWant.set(s.asking); this.option.set(s.asking); this.step.set('option'); }
      else { if (s.asking) this.share.set(s.asking); this.step.set('share'); }
    } else if (his) { if (s.wageAsked) this.wage.set(s.wageAsked); this.step.set('contract'); }
    else if (s.ask) { this.setTerms(s.ask); this.step.set('terms'); }
    else { if (s.asking) this.fee.set(Math.max(s.fee, s.asking)); this.step.set(this.p.clubId ? 'fee' : 'contract'); }
    this.focusStep();
  }

  /** He has named a figure: what he asks from now on is counted from it. */
  private hears(wage: number) {
    this.wageAsked.set(wage);
    this.ask.set(null);
    this.turn.update(n => n + 1);
  }

  private setTerms(t: DealTerms | null | undefined) {
    const d = t ?? PLAIN;
    this.over.set(d.seasons > 1 ? d.seasons : null);
    this.apps.set(d.apps || null); this.appsAt.set(d.appsAt);
    this.goals.set(d.goals || null); this.goalsAt.set(d.goalsAt);
    this.trophy.set(d.trophy || null); this.sellOn.set(d.sellOn || null);
  }

  /** They have it: the day they answer, and Y takes it back. */
  private isSent(s: SentOffer | null, text: string) {
    this.out.set(s);
    this.due.set(s?.due ?? null);
    this.reply.set({ who: s?.stage === 'man' ? this.p.name : this.p.club ?? this.p.name, text, tone: 'them' });
    this.step.set('sent');
    this.second = () => void this.withdraw();
    this.claim();
    this.focusStep();
  }

  protected async withdraw() {
    const s = this.out();
    if (!s || this.busy()) return;
    this.busy.set(true);
    try {
      await this.api.withdrawSent(s.id);
      this.ref.close(false);
    } catch (e) {
      this.reply.set({ who: this.state.info()?.club ?? 'Your club', text: e instanceof Error ? e.message : String(e), tone: 'bad' });
    } finally { this.busy.set(false); }
  }

  /** Back to Transfers: from his page that is a step up, from a list or the inbox it is where you were. */
  protected leave() {
    this.ref.close(false);
    if (this.router.url.startsWith('/transfers/player')) void this.router.navigateByUrl('/transfers');
  }

  /** A and X: on a step, the next one; on the last look, send it; once answered, close. */
  protected main() {
    const s = this.step();
    if (s === 'done') { this.ref.close(this.agreed()); return; }
    if (s === 'sent') { this.leave(); return; }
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
    this.claim();
    this.focusStep();
  }

  protected backStep() {
    if (this.busy()) return;
    if (this.atFirst()) { this.ref.close(this.agreed()); return; }
    const all = this.steps();
    this.step.set(all[all.indexOf(this.step()) - 1]);
    this.claim();
    this.focusStep();
  }

  private focusStep() {
    // once the new step is drawn: before that the old one's control is still there to be found, and goes with it
    afterNextRender(() => padFocus(['.dial .stepper', '.terms .stepper', 'fl-contract-rows .stepper', '[data-send]', '[data-done]'], { root: this.host.nativeElement, take: true }),
      { injector: this.injector });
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
    const r = this.summer() ? await this.api.summerTerms(p.id, Math.round(this.wage() ?? 0), Math.round(this.years() ?? 1), this.extras())
      : await this.api.offer(p.id, Math.round(this.fee() ?? 0), Math.round(this.wage() ?? 0), Math.round(this.years() ?? 1), p.clubId ? this.deal() : undefined, this.extras());
    const them = this.summer() ? p.name : p.club ?? p.name;
    this.talk.set(r.talk);
    switch (r.answer) {
      case 'sent':
        this.isSent(await this.api.sentFor(p.id), r.message);
        break;
      case 'accepted':
      case 'agreed':
        // agreed out of a window: the fee is held from your budget now, and he joins when it opens
        this.reply.set({ who: them, text: r.message, tone: 'good' });
        this.waits.set(r.answer === 'agreed');
        this.finish(true);
        break;
      case 'countered':
      case 'rejected':
        // their price is in the answer: back to the fee, with it in front of you
        this.reply.set({ who: them, text: r.message, tone: r.answer === 'countered' ? 'them' : 'bad' });
        if (r.asking) this.want.set(r.asking);
        // they would take the fee with a share of the next sale: that step, with it filled in
        if (r.ask) { this.setTerms(r.ask); this.step.set('terms'); break; }
        this.fee.set(Math.max(this.fee() ?? 0, r.asking || 0));
        this.step.set(p.clubId ? 'fee' : 'contract');
        break;
      case 'terms':
        this.reply.set({ who: p.name, text: r.message, tone: 'him' });
        if (r.terms) { this.hears(r.terms.wage); this.wage.set(r.terms.wage); }
        this.step.set('contract');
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
    const option = this.option();
    const r = await this.api.borrow(p.id, share, option === null ? undefined : Math.round(option));
    this.talk.set(r.talk);
    if (r.due) { this.isSent(await this.api.sentFor(p.id), r.text); return; }
    this.reply.set({ who: p.club ?? 'His club', text: r.text, tone: r.done ? 'good' : r.talk?.kind === 'loanoption' ? 'them' : 'bad' });
    if (r.done) { this.waits.set(this.windowShut()); this.finish(true); return; }
    if (r.talk && !r.talk.firm && r.talk.left > 0) {
      // the loan is agreed but not the option: back to the option, with their price in front of you
      if (r.talk.kind === 'loanoption') { this.optionWant.set(r.talk.wants); this.option.set(Math.max(option ?? 0, r.talk.wants)); this.step.set('option'); }
      else { this.share.set(r.talk.wants); this.step.set('share'); }
    }
    else this.finish(false);
  }

  private finish(agreed: boolean) {
    this.agreed.set(agreed);
    this.step.set('done');
    this.claim();
    if (agreed) void this.state.changed();
  }
}
