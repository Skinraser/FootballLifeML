import { Component, computed, inject, signal } from '@angular/core';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { money } from '../core/format';
import { PlayerCard, SaleQuote, SideMove } from '../core/models';
import { PadDialog } from './pad-dialog';
import { Stepper, stepFor } from './stepper';

// The squad's small decisions, as popups over the player's page (docs/mockups, Team on a pad):
// a price chosen with left and right instead of typed, and a release that starts on "Keep him".

export const POPUP_STYLES = `
  :host { display: block; }
  .pop { padding: 24px 28px 22px; display: flex; flex-direction: column; gap: 18px; }
  .k { font: 600 10.5px var(--body-font); letter-spacing: .14em; text-transform: uppercase; color: var(--faint); }
  h2 { margin: 4px 0 0; font: 800 30px/1.05 var(--heading); color: var(--text); }
  .sub { margin: 6px 0 0; color: var(--muted); font-size: 14px; line-height: 1.45; }
  .facts { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 10px; }
  .facts div { padding: 12px 14px; border-radius: 12px; background: var(--inset); border: 1px solid var(--line); display: flex; flex-direction: column; gap: 4px; }
  .facts small { font: 600 10px var(--body-font); letter-spacing: .12em; text-transform: uppercase; color: var(--faint); }
  .facts b { font: 700 21px var(--heading); color: var(--text); }
  .facts b.good { color: var(--good); } .facts b.bad { color: var(--danger); } .facts b.gold { color: var(--accent); }
  .buttons { display: flex; gap: 10px; justify-content: flex-end; padding-top: 14px; border-top: 1px solid var(--line); }
  .btn { height: 52px; padding: 0 22px; border-radius: 13px; border: 1px solid var(--line-strong); background: var(--fill); color: var(--text);
    font: 700 17px var(--heading); cursor: pointer; display: inline-flex; align-items: center; gap: 10px; }
  .btn.primary { background: var(--accent); color: var(--accent-ink); border-color: var(--accent); }
  .btn.danger { color: var(--danger); border-color: rgba(255, 92, 108, .4); }
  .btn.danger.primary { background: var(--danger); color: #fff; border-color: var(--danger); }
  .btn kbd { font: 800 12px var(--body-font); width: 22px; height: 22px; border-radius: 50%; display: inline-grid; place-items: center;
    background: rgba(0, 0, 0, .25); }
`;

/**
 * The price scale under a big stepper (the sale price popup, and the haggles built like it): a
 * track, figures marked on it (`.mark`, `.mark.up` above the line, `.mark.gold` for the one that
 * matters), the white dot where your figure stands, and a verdict line under it.
 */
export const SCALE_STYLES = `
  .scale { position: relative; height: 84px; margin: 0 10px; }
  .track { position: absolute; left: 0; right: 0; top: 34px; height: 6px; border-radius: 3px; background: rgba(255, 92, 108, .35); }
  .track .ok { display: block; height: 100%; border-radius: 3px; background: linear-gradient(90deg, var(--good), var(--accent)); }
  .mark { position: absolute; top: 48px; transform: translateX(-50%); display: flex; flex-direction: column; align-items: center;
    font-size: 11px; color: var(--faint); white-space: nowrap; }
  .mark::before { content: ''; position: absolute; top: -14px; width: 2px; height: 10px; background: rgba(255, 255, 255, .5); }
  .mark.up { top: 0; flex-direction: column-reverse; }
  .mark.up::before { top: auto; bottom: -12px; }
  .mark b { font: 700 13px var(--heading); color: var(--muted); }
  .mark.gold b { color: var(--accent); }
  .now { position: absolute; top: 28px; width: 18px; height: 18px; margin-left: -9px; border-radius: 50%; background: #f5f7fa;
    box-shadow: 0 0 0 4px rgba(245, 247, 250, .18); transition: left .15s ease; }
  .verdict { margin: 0; padding: 11px 14px; border-radius: 12px; font-weight: 600; font-size: 14px; }
  .verdict.good { background: var(--good-soft); color: var(--good); }
  .verdict.wait { background: var(--accent-soft); color: var(--accent); }
  .verdict.bad { background: var(--danger-soft); color: var(--danger); }
`;

export interface SellData {
  card: PlayerCard;
  quote: SaleQuote;
  /** The transfer budget as it stands, for what it would be once he has gone. */
  budget: number | null;
}

/** What the sale popup closes with: listed at a price, taken off the list, or nothing. */
export type SellResult = { list: number } | { unlist: true } | undefined;

/**
 * Putting a player up for sale. The price starts at what a club would ask for him — the price
 * that sells — and moves in steps a twentieth of that; the scale under it shows where the price
 * sits between his worth and the price nobody comes near (CareerGame.QuoteSale).
 */
@Component({
  selector: 'fl-sell-dialog',
  imports: [MatDialogModule, Stepper],
  template: `
    <div class="pop">
      <div>
        <span class="k">Put up for sale</span>
        <h2>{{ d.card.name }}</h2>
        <p class="sub">{{ d.card.position }} · {{ d.card.age }} yrs · level {{ d.card.level }}.
          {{ d.quote.asking !== null ? 'He is up for sale at ' + money(d.quote.asking) + '.' : 'Clubs that want a player of his kind will come to you.' }}</p>
      </div>

      <fl-stepper label="Your price" [big]="true" [nullable]="false" [(value)]="price"
                  [min]="step()" [max]="top()" [step]="step()" [bigStep]="step() * 10" [format]="fmt" />

      <div class="scale" aria-hidden="true">
        <div class="track"><i class="ok" [style.width.%]="at(d.quote.ceiling)"></i></div>
        <span class="mark up" [style.left.%]="at(d.quote.worth)"><b>{{ money(d.quote.worth) }}</b>his worth</span>
        <span class="mark gold" [style.left.%]="at(d.quote.suggested)"><b>{{ money(d.quote.suggested) }}</b>the price that sells</span>
        <span class="mark" [style.left.%]="at(d.quote.ceiling)"><b>{{ money(d.quote.ceiling) }}</b>nobody comes</span>
        <span class="now" [style.left.%]="at(price() ?? 0)"></span>
      </div>
      <p class="verdict" [class]="verdict().tone">{{ verdict().text }}</p>

      <div class="facts">
        <div><small>Market value</small><b>{{ money(d.card.value) }}</b></div>
        <div><small>Wage off the bill</small><b class="good">{{ money(d.card.wage) }}<span class="per">/wk</span></b></div>
        <div><small>Budget if sold</small><b class="gold">{{ d.budget === null ? '—' : money(d.budget + (price() ?? 0)) }}</b></div>
      </div>

      <div class="buttons">
        <button class="btn" type="button" (click)="ref.close()"><kbd>B</kbd>Cancel</button>
        @if (d.quote.asking !== null) {
          <button class="btn danger" type="button" (click)="second?.()"><kbd>Y</kbd>Take him off the list</button>
        }
        <button class="btn primary" type="button" (click)="main()"><kbd>X</kbd>{{ d.quote.asking !== null ? 'Change the price' : 'List him' }}</button>
      </div>
    </div>
  `,
  styles: POPUP_STYLES + SCALE_STYLES + `
    .per { font: 500 12px var(--body-font); color: var(--faint); margin-left: 2px; }
  `,
})
export class SellDialog extends PadDialog {
  protected readonly d = inject<SellData>(MAT_DIALOG_DATA);
  protected readonly ref = inject(MatDialogRef<SellDialog, SellResult>);
  protected readonly money = money;
  protected readonly fmt = (v: number) => money(v);

  protected readonly price = signal<number | null>(this.d.quote.asking ?? this.d.quote.suggested);
  protected readonly step = computed(() => stepFor(this.d.quote.suggested || this.d.quote.worth || 100_000));
  /** The scale runs a little past the price nobody pays, so that price is not its very end. */
  protected readonly top = computed(() => Math.max(this.d.quote.ceiling * 1.5, this.d.quote.asking ?? 0, this.step() * 4));

  protected readonly verdict = computed(() => {
    const p = this.price() ?? 0, q = this.d.quote;
    if (p > q.ceiling) return { tone: 'bad', text: `Nobody will come near that for a player worth ${money(q.worth)}.` };
    if (p > q.suggested) return { tone: 'wait', text: 'Over the price that sells: you may wait, and fewer clubs will come.' };
    return { tone: 'good', text: 'At or under the price that sells: clubs that want a player of his kind will come quickly.' };
  });

  protected at(v: number): number {
    return Math.max(0, Math.min(100, (v / this.top()) * 100));
  }

  protected padHints() {
    return '◀ ▶ Price · ▲ ▼ Faster · B Cancel · X ' + (this.d.quote.asking !== null ? 'Change the price · Y Take off the list' : 'List him');
  }

  protected main() {
    this.ref.close({ list: this.price() ?? this.d.quote.suggested });
  }

  protected override second? = this.d.quote.asking !== null ? () => this.ref.close({ unlist: true }) : undefined;

  constructor() {
    super();
    setTimeout(() => document.querySelector<HTMLElement>('fl-sell-dialog .stepper')?.focus(), 60);
  }
}

export interface ReleaseData {
  card: PlayerCard;
  /** His line, and how many of it the squad keeps once he has gone: "Centre-backs left", 3. */
  line: string;
  left: number;
}

/**
 * Releasing a player: what the rules say happens, in full, before it happens (CareerGame.Release).
 * The focus starts on "Keep him", so an A pressed by habit keeps him.
 */
@Component({
  selector: 'fl-release-dialog',
  imports: [MatDialogModule],
  template: `
    <div class="pop">
      <div>
        <span class="k">Release</span>
        <h2>Release {{ d.card.name }}?</h2>
        <p class="sub">He leaves the club today and becomes a free agent. His wages of {{ money(d.card.wage) }} a week come off the bill,
          and you get no fee for him.</p>
      </div>
      <div class="facts">
        <div><small>Wage off the bill</small><b class="good">{{ money(d.card.wage) }}/wk</b></div>
        <div><small>Fee you give up</small><b class="bad">{{ money(d.card.value) }}</b></div>
        <div><small>{{ d.line }} left</small><b [class.bad]="d.left < 3">{{ d.left }}</b></div>
      </div>
      <div class="buttons">
        <button class="btn keep" type="button" (click)="ref.close(false)"><kbd>B</kbd>Keep him</button>
        <button class="btn danger primary" type="button" (click)="main()"><kbd>X</kbd>Release him</button>
      </div>
    </div>
  `,
  styles: POPUP_STYLES,
})
export class ReleaseDialog extends PadDialog {
  protected readonly d = inject<ReleaseData>(MAT_DIALOG_DATA);
  protected readonly ref = inject(MatDialogRef<ReleaseDialog, boolean>);
  protected readonly money = money;

  protected padHints() { return 'A Choose · B Keep him · X Release him'; }
  protected main() { this.ref.close(true); }

  constructor() {
    super();
    setTimeout(() => document.querySelector<HTMLElement>('fl-release-dialog .keep')?.focus(), 60);
  }
}


/**
 * Moving a man between the first team and the B team (docs/b-team-plan.md, mockup 120): no fee and
 * the same contract; a young man goes today, an older one only in a window. The B team's coach
 * says what he will do with him. Starts on "Not now", as a release does.
 */
@Component({
  selector: 'fl-side-move-dialog',
  imports: [MatDialogModule],
  template: `
    <div class="pop">
      <div>
        <span class="k">{{ d.down ? 'To the B team' : 'Call up' }}</span>
        <h2>{{ d.down ? 'Send ' + d.player + ' to ' + d.to + '?' : 'Bring ' + d.player + ' up to ' + d.to + '?' }}</h2>
        <p class="sub">{{ d.contract }}</p>
      </div>
      <div class="facts">
        <div><small>{{ d.position }} · age</small><b>{{ d.age }}</b></div>
        <div><small>When</small><b [class.bad]="!d.now">{{ d.when }}</b></div>
        <div><small>Over-age at the B team</small><b [class.bad]="d.overAge >= d.overAgeLimit">{{ d.overAge }} <span class="of">/ {{ d.overAgeLimit }} a match</span></b></div>
      </div>
      <div class="says">
        <span class="k">{{ d.coach }}</span>
        <p>{{ d.says }}</p>
      </div>
      @if (d.blocked) { <p class="blocked">{{ d.blocked }}</p> }
      <div class="buttons">
        <button class="btn keep" type="button" (click)="ref.close(false)"><kbd>B</kbd>Not now</button>
        @if (!d.blocked) {
          <button class="btn primary" type="button" (click)="main()"><kbd>X</kbd>{{ d.down ? 'Send him down' : 'Call him up' }}</button>
        }
      </div>
    </div>
  `,
  styles: POPUP_STYLES + `
    .of { font: 500 12px var(--body-font); color: var(--faint); }
    .says { padding: 14px 16px; border-radius: 12px; background: var(--inset); border: 1px solid var(--line); }
    .says p { margin: 6px 0 0; color: var(--text-2); font-size: 14px; line-height: 1.45; font-style: italic; }
    .blocked { margin: 0; color: var(--warning); font-size: 14px; }
  `,
})
export class SideMoveDialog extends PadDialog {
  protected readonly d = inject<SideMove>(MAT_DIALOG_DATA);
  protected readonly ref = inject(MatDialogRef<SideMoveDialog, boolean>);

  protected padHints() { return this.d.blocked ? 'B Close' : 'A Choose · B Not now · X ' + (this.d.down ? 'Send him down' : 'Call him up'); }
  protected main() { if (!this.d.blocked) this.ref.close(true); }

  constructor() {
    super();
    setTimeout(() => document.querySelector<HTMLElement>('fl-side-move-dialog .keep')?.focus(), 60);
  }
}
