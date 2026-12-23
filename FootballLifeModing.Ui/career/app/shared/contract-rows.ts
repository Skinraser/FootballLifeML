import { Component, computed, effect, inject, input, model, signal } from '@angular/core';
import { CareerApi } from '../core/career-api';
import { money, status } from '../core/format';
import { ContractAsk, ContractExtras, PlayerCard } from '../core/models';
import { stepperColumn } from './pad-list';
import { Stepper, moneyLadder, stepFor } from './stepper';

/** The places a man can be promised, the least first: the stepper's ▶ is a bigger one. */
const PLACES = ['backup', 'rotation', 'regular', 'key'];
export const placeOf = (role: string | null | undefined) => Math.max(0, PLACES.indexOf(role ?? ''));

const MEANS = [
  'A backup expects to play <b>now and then</b>.',
  'A rotation player expects to play <b>about one match in three</b>.',
  'A first-team player expects to play <b>most matches</b>.',
  'A key player expects to play <b>nearly every match</b>.',
];

/**
 * A contract as four rows, a stepper each (docs/mockups, 134 and 136): the wage, the seasons, the
 * place you promise him and the fee any club can have him for. ▲ ▼ move between them. Beside each is
 * what it does to the wage he asks, which is counted again as you change it (CareerGame.CountContract).
 */
@Component({
  selector: 'fl-contract-rows',
  imports: [Stepper],
  template: `
    <div class="rows" (keydown)="column($event)">
      <div class="term wage"><fl-stepper label="Wage a week" [nullable]="false" [min]="0" [max]="1e7" [step]="wageStep()" [bigStep]="wageStep() * 5"
          [format]="fmt" [(value)]="wage" />
        <span>he asks <b class="gold">{{ money(wants()) }}</b>@if (ask(); as a) { @if (a.ask !== a.plain) {, and {{ money(a.plain) }} without the role and the clause} @else if (onNow()) {, he is on {{ money(onNow()!) }}} }</span></div>
      <div class="term"><fl-stepper [label]="onNow() ? 'Seasons to add' : 'Seasons'" [nullable]="false" [min]="1" [max]="maxYears()" [format]="seasons" [(value)]="years" />
        <span>{{ ends() }}</span></div>
      <div class="term"><fl-stepper label="His role" [nullable]="false" [min]="0" [max]="3" [format]="place" [(value)]="role" />
        <span>@if (ask(); as a) { @if (a.roleBy < 0) { asks <b class="good">{{ money(-a.roleBy) }} less</b>: he sees himself as a {{ status(a.place) }} player here }
          @else if (a.roleBy > 0) { asks <b class="bad">{{ money(a.roleBy) }} more</b>: he sees himself as a {{ status(a.place) }} player here }
          @else { {{ onNow() ? 'what he already is for you' : 'where his level puts him' }} } }</span></div>
      <div class="term clause"><fl-stepper label="Release clause" anyLabel="none" [values]="clauses()" [format]="fmt" [(value)]="clause" />
        <span>@if (asked() !== null && clause() === asked()) { <b class="gold">what he asked for</b> }
          @else if (asked() !== null && (clause() === null || clause()! > asked()!)) { <b class="bad">he wants {{ money(asked()!) }} or less</b> }
          @else if (clause() !== null && ask()) { @if (ask()!.clauseBy < 0) { asks <b class="good">{{ money(-ask()!.clauseBy) }} less</b>: a bigger club could still come for him }
          @else { it changes nothing for him } }</span></div>
    </div>
    <p class="means"><span [innerHTML]="means()"></span>@if (ask()?.promise) { You are promising him more than his level here gives him: if he is well short of it at the half-way point, he will hold it against you.}
      @if (clause() !== null) {&ngsp;<span>Any club that pays <b>{{ money(clause()!) }}</b> can talk to him, and you can't turn it down.</span> }</p>
  `,
  styles: `
    :host { display: flex; flex-direction: column; gap: 12px; }
    .rows { display: flex; flex-direction: column; gap: 9px; }
    .term { display: grid; grid-template-columns: minmax(0, 2fr) minmax(0, 1fr); gap: 16px; align-items: center; color: var(--muted); font-size: 14px; line-height: 1.35; }
    b { font: 700 15px var(--heading); color: var(--text); } b.good { color: var(--good); } b.bad { color: var(--danger); } b.gold { color: var(--accent); }
    .means { margin: 0; color: var(--muted); font-size: 14px; line-height: 1.45; }
  `,
})
export class ContractRows {
  private readonly api = inject(CareerApi);
  readonly card = input.required<PlayerCard>();
  readonly maxYears = input(5);
  /** What he is on now, for a man of yours. */
  readonly onNow = input<number | null>(null);
  /** When a contract of this many seasons would end, said beside them. */
  readonly ends = input('');
  /** The clause he said he would sign with. */
  readonly asked = input<number | null>(null);
  readonly wage = model<number | null>(null);
  readonly years = model<number | null>(1);
  /** The place promised, as an index the stepper can move. */
  readonly role = model<number | null>(null);
  readonly clause = model<number | null>(null);
  /** What he asks with it all, for the popup around the rows. */
  readonly ask = model<ContractAsk | null>(null);
  /** His last word changes what he asks, without anything here having moved: the popup bumps it. */
  readonly turn = input(0);

  protected readonly money = money;
  protected readonly status = status;
  protected readonly fmt = (v: number) => money(v);
  protected readonly seasons = (v: number) => `${v} season${v === 1 ? '' : 's'}`;
  protected readonly place = (v: number) => (v === 2 ? 'first-team player' : `${status(PLACES[v])}${v === 0 ? '' : ' player'}`);
  protected readonly column = stepperColumn;
  protected readonly wants = computed(() => this.ask()?.ask ?? this.card().terms?.wage ?? 0);
  protected readonly wageStep = computed(() => stepFor(this.wants() || 1000));
  protected readonly means = computed(() => MEANS[this.role() ?? 0]);
  /** From about what he is worth to four times it. */
  protected readonly clauses = computed(() => {
    const worth = this.card().valueRead || this.card().value || 100_000;
    const ladder = moneyLadder(worth * 0.7, worth * 4);
    return ladder.length ? ladder : [worth];
  });

  constructor() {
    let wait: ReturnType<typeof setTimeout>;
    const last = signal('');
    effect(() => {
      const id = this.card().id, extras = extrasOf(this.role(), this.clause(), this.card());
      const key = JSON.stringify([extras, this.turn()]);
      clearTimeout(wait);
      if (key === last()) return;
      wait = setTimeout(() => void this.api.countContract(id, extras).then(a => {
        const was = this.ask()?.ask ?? this.card().terms?.wage;
        // a wage still at what he asked follows what he asks; one you have moved stays where you put it
        if (this.wage() === was) this.wage.set(a.ask);
        last.set(key);
        this.ask.set(a);
      }).catch(() => undefined), 120);
    });
  }
}

/** The role and the clause as they are sent. A boy left at the bottom place stays the boy he is. */
export function extrasOf(role: number | null, clause: number | null, card: PlayerCard): ContractExtras {
  const at = role ?? placeOf(card.terms?.status);
  return { role: at === 0 && card.terms?.status === 'youth' ? 'youth' : PLACES[at], clause: clause === null ? null : Math.round(clause) };
}
