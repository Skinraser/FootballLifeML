import { Component, effect, inject, input, signal } from '@angular/core';
import { CareerApi } from '../core/career-api';
import { money } from '../core/format';
import { TransferFit } from '../core/models';

/**
 * What one man would be at your club (docs/transfers-search.md): the place he would take and from
 * whom, his abilities as your scouts read them against that man's, and what he would cost — the fee
 * his club would want, the wage he would ask, whether you can pay it — and whether he would come.
 */
@Component({
  selector: 'fl-transfer-fit',
  template: `
    @if (fit(); as f) {
      <section class="fit" aria-label="What he would be to you">
        <div class="say">
          <span class="lbl">Fit</span>
          <p>{{ f.fit }}</p>
        </div>

        @if (f.against) {
          <div class="vs">
            <div class="head"><span class="lbl">Against {{ f.against }}</span><span class="key"><i class="him"></i>him <i class="ours"></i>yours</span></div>
            @for (c of f.compare; track c.label) {
              <div class="line">
                <span class="k">{{ c.label }}</span>
                <span class="bars">
                  <span class="bar"><i class="him" [style.width.%]="pct(c.his)"></i></span>
                  <span class="bar"><i class="ours" [style.width.%]="pct(c.ours)"></i></span>
                </span>
                <span class="n" [class.up]="c.his > c.ours" [class.down]="c.his < c.ours">{{ c.his }} / {{ c.ours }}</span>
              </div>
            }
          </div>
        }

        <div class="cost">
          <span class="lbl">What he would cost</span>
          <div class="row"><span>{{ f.fee ? 'Fee his club would want' : 'Fee' }}</span><b>{{ f.fee ? money(f.fee) : 'None — a free agent' }}</b></div>
          <div class="row"><span>Wage he would ask</span><b>{{ money(f.wage) }} /wk</b></div>
          @if (f.contractEnds) { <div class="row"><span>Contract ends</span><b>{{ f.contractEnds }}</b></div> }
          <div class="meter"><i [class.over]="f.budgetShare > 100" [style.width.%]="min(100, f.budgetShare)"></i></div>
          <small>{{ f.budgetShare }}% of your transfer budget · {{ f.wageNote }}</small>
        </div>

        <div class="join" [attr.data-join]="f.join">
          <b>{{ joinWord(f.join) }}</b>
          @if (f.joinWhy) { <span>— he {{ f.joinWhy }}</span> }
          @if (f.personality) { <span class="mind">Staff say he is {{ f.personality }}.</span> }
        </div>
      </section>
    }
  `,
  styles: `
    .fit { display: flex; flex-direction: column; gap: 12px; margin-bottom: 14px; }
    .lbl { font: 700 10px var(--body-font); letter-spacing: .12em; text-transform: uppercase; color: var(--faint); }
    .say { padding: 10px 12px; border-radius: 10px; background: color-mix(in srgb, var(--good) 9%, transparent);
      border: 1px solid color-mix(in srgb, var(--good) 30%, transparent); }
    .say .lbl { color: var(--good); }
    .say p { margin: 3px 0 0; font-size: 13px; line-height: 1.45; }
    .vs .head { display: flex; justify-content: space-between; align-items: baseline; margin-bottom: 6px; gap: 8px; }
    .key { font-size: 11px; color: var(--faint); display: flex; align-items: center; gap: 5px; }
    .key i { display: inline-block; width: 10px; height: 4px; border-radius: 2px; }
    .him { background: var(--accent); }
    .ours { background: #5c6782; }
    .line { display: grid; grid-template-columns: 76px minmax(0, 1fr) 54px; gap: 8px; align-items: center; font-size: 12px; margin-top: 5px; }
    .line .k { color: var(--muted); }
    .bars { display: flex; flex-direction: column; gap: 3px; }
    .bar { height: 5px; border-radius: 3px; background: rgba(255, 255, 255, .08); overflow: hidden; }
    .bar i { display: block; height: 100%; border-radius: 3px; }
    .n { text-align: right; font-weight: 600; color: var(--muted); }
    .n.up { color: var(--good); }
    .n.down { color: var(--loss); }
    .cost { display: flex; flex-direction: column; gap: 5px; border-top: 1px solid var(--line); padding-top: 10px; }
    .row { display: flex; justify-content: space-between; gap: 10px; font-size: 13px; }
    .row span { color: var(--muted); }
    .meter { height: 5px; border-radius: 3px; background: rgba(255, 255, 255, .08); overflow: hidden; margin-top: 3px; }
    .meter i { display: block; height: 100%; background: var(--accent); }
    .meter i.over { background: var(--loss); }
    small { font-size: 11.5px; color: var(--faint); }
    .join { font-size: 12.5px; color: var(--muted); display: flex; flex-wrap: wrap; gap: 4px; }
    .join b { color: var(--text); }
    .join[data-join='keen'] b { color: var(--good); }
    .join[data-join='unlikely'] b { color: var(--loss); }
    .join .mind { flex-basis: 100%; color: var(--faint); }
  `,
})
export class TransferFitView {
  readonly playerId = input<number | null>(null);
  readonly version = input(0);
  private readonly api = inject(CareerApi);
  protected readonly fit = signal<TransferFit | null>(null);
  protected readonly money = money;
  protected readonly min = Math.min;

  constructor() {
    effect(() => {
      const id = this.playerId();
      this.version();
      if (!id) { this.fit.set(null); return; }
      this.api.transferFit(id).then(f => { if (this.playerId() === id) this.fit.set(f); }).catch(() => this.fit.set(null));
    });
  }

  /** 40–99 on a bar that starts at 40, so the differences show. */
  protected pct(v: number) { return Math.max(2, Math.min(100, ((v - 40) / 59) * 100)); }

  protected joinWord(j: string) {
    return j === 'keen' ? 'Keen to join you' : j === 'open' ? 'Would listen to an offer' : 'Unlikely to join you';
  }
}
