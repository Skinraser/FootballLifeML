import { Component, computed, inject, signal } from '@angular/core';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { money } from '../core/format';
import { MoneyRuleView } from '../core/models';
import { PadDialog } from './pad-dialog';
import { POPUP_STYLES } from './squad-dialogs';
import { Stepper } from './stepper';

/** What the popup closes with: the three shares to keep, or nothing. */
export type MoneyRuleResult = { toTransfers: number; toWages: number; salePc: number } | undefined;

/**
 * Where the money goes (docs/economy.md): what share of money taken beyond the season's plan goes
 * to transfers and to wages, and what share of a sale fee reaches the budgets. Three steppers in a
 * column, ▲ ▼ between them; each stops where the board does, and the board's own words say why.
 * Under them, what an example windfall would come to, so the shares read as money.
 */
@Component({
  selector: 'fl-money-rule-dialog',
  imports: [MatDialogModule, Stepper],
  template: `
    <div class="pop" (keydown)="column($event)">
      <div>
        <span class="k">Where the money goes</span>
        <h2>Money beyond the plan</h2>
        <p class="sub">The budgets were set in the summer from last season. Whatever the club takes beyond that plan — a cup run,
          a European night, prize money, a fuller ground — is shared out on the 1st of each month by this rule. The rest stays in the bank,
          where it helps next summer's budgets.</p>
      </div>

      <div class="steps">
        <fl-stepper label="To the transfer budget" [nullable]="false" [(value)]="transfers"
                    [min]="0" [max]="transfersMax()" [step]="10" [format]="pc" />
        <fl-stepper [label]="d.wagesAllowed ? 'To wages, as a year of them' : 'To wages: the board will not'" [nullable]="false" [(value)]="wages"
                    [min]="0" [max]="wagesMax()" [step]="10" [format]="pc" />
        <fl-stepper label="Of a sale fee, to the budgets" [nullable]="false" [(value)]="sale"
                    [min]="0" [max]="d.mostOfSales" [step]="10" [format]="pc" />
      </div>

      <p class="board">{{ d.board }}</p>

      <div class="facts">
        <div><small>Beyond the plan so far</small><b class="gold">{{ money(d.beyondPlan) }}</b></div>
        <div><small>Shared out so far</small><b>{{ money(d.shared) }}</b></div>
        <div><small>Kept in the bank</small><b>{{ kept() }}%</b></div>
      </div>
      <p class="sub">{{ example() }}</p>

      <div class="buttons">
        <button class="btn" type="button" (click)="ref.close()"><kbd>B</kbd>Cancel</button>
        <button class="btn primary" type="button" (click)="main()"><kbd>X</kbd>Keep this rule</button>
      </div>
    </div>
  `,
  styles: POPUP_STYLES + `
    .steps { display: flex; flex-direction: column; gap: 8px; }
    .board { margin: 0; padding: 11px 14px; border-radius: 12px; font-weight: 600; font-size: 14px; background: var(--accent-soft); color: var(--accent); }
  `,
})
export class MoneyRuleDialog extends PadDialog {
  protected readonly d = inject<MoneyRuleView>(MAT_DIALOG_DATA);
  protected readonly ref = inject(MatDialogRef<MoneyRuleDialog, MoneyRuleResult>);
  protected readonly money = money;
  protected readonly pc = (v: number) => `${v}%`;

  protected readonly transfers = signal<number | null>(Math.min(this.d.toTransfers, this.d.mostToBudgets));
  protected readonly wages = signal<number | null>(this.d.wagesAllowed ? Math.min(this.d.toWages, this.d.mostToBudgets - (this.transfers() ?? 0)) : 0);
  protected readonly sale = signal<number | null>(Math.min(this.d.salePc, this.d.mostOfSales));

  /** The two shares of a windfall share the board's one limit. */
  protected readonly transfersMax = computed(() => this.d.mostToBudgets - (this.wages() ?? 0));
  protected readonly wagesMax = computed(() => this.d.wagesAllowed ? this.d.mostToBudgets - (this.transfers() ?? 0) : 0);
  protected readonly kept = computed(() => 100 - (this.transfers() ?? 0) - (this.wages() ?? 0));

  /** The rule as money: on what has come in so far this season, or on a round €1m when nothing has. */
  protected readonly example = computed(() => {
    const base = this.d.beyondPlan > 0 ? this.d.beyondPlan : 1_000_000;
    const t = Math.round(base * (this.transfers() ?? 0) / 100);
    const w = Math.round(base * (this.wages() ?? 0) / 100 / 52);
    const parts = [`${money(t)} to transfers`];
    if (w > 0) parts.push(`${money(w)} a week more for wages`);
    return `${this.d.beyondPlan > 0 ? 'On this season so far' : 'On every €1m beyond the plan'}: ${parts.join(', ')}, `
      + `${money(base - t - w * 52)} kept. A sale of ${money(base)} would add ${money(Math.round(base * (this.sale() ?? 0) / 100))} to the budgets.`;
  });

  protected padHints() {
    return '◀ ▶ Share · ▲ ▼ Next · B Cancel · X Keep this rule';
  }

  protected main() {
    this.ref.close({ toTransfers: this.transfers() ?? 0, toWages: this.wages() ?? 0, salePc: this.sale() ?? 0 });
  }

  /** ▲ ▼ move between the steppers, as in any column of them. */
  protected column(e: KeyboardEvent) {
    if (e.key !== 'ArrowUp' && e.key !== 'ArrowDown') return;
    const all = [...document.querySelectorAll<HTMLElement>('fl-money-rule-dialog .stepper')];
    const at = all.indexOf(document.activeElement as HTMLElement);
    if (at < 0) return;
    e.preventDefault();
    all[Math.max(0, Math.min(all.length - 1, at + (e.key === 'ArrowDown' ? 1 : -1)))].focus();
  }

  constructor() {
    super();
    setTimeout(() => document.querySelector<HTMLElement>('fl-money-rule-dialog .stepper')?.focus(), 60);
  }
}
