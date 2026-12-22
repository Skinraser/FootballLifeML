import { Component, ElementRef, computed, inject } from '@angular/core';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { CareerState } from '../core/career-state';
import { day, money } from '../core/format';
import { OwedRow, OwedView } from '../core/models';
import { PadDialog } from './pad-dialog';
import { listKey, padFocus } from './pad-list';
import { POPUP_STYLES } from './squad-dialogs';

const PARTS = ['', 'the last part of the fee', 'one of the last two parts', 'one of three parts to come'];

/**
 * What the club still owes on its transfers, what it may, and what it is owed (docs/mockups, 133;
 * CareerGame.Owed), to read. A opens the player a row is about; closes with his id, or nothing.
 */
@Component({
  selector: 'fl-owed-dialog',
  imports: [MatDialogModule],
  template: `
    <div class="pop">
      <div><span class="k">Finances · as it stands on {{ day(today) }}</span><h2>Owed on transfers</h2></div>
      <div class="facts four">
        <div><small>You owe</small><b [class.bad]="d.owe">{{ money(d.owe) }}</b><span class="per">{{ d.owe ? 'the parts still to pay' : 'every fee is paid' }}</span></div>
        <div><small>You may owe</small><b [class.gold]="d.mayOwe">{{ money(d.mayOwe) }}</b><span class="per">if the add-ons come in</span></div>
        <div><small>Owed to you</small><b [class.good]="d.owed">{{ money(d.owed) }}</b><span class="per">the parts still to come</span></div>
        <div><small>Transfer budget</small><b [class.bad]="d.nextSeason < 0" [class.good]="d.nextSeason > 0">{{ d.nextSeason < 0 ? '−' : d.nextSeason ? '+' : '' }}{{ money(abs(d.nextSeason)) }}</b>
          <span class="per">{{ d.nextDue ? 'on ' + day(d.nextDue) : 'nothing due' }}</span></div>
      </div>
      <div class="scroll">
        <table data-pad-list>
          <thead><tr><th>Player</th><th>Club</th><th>What</th><th>When</th><th class="end">How much</th></tr></thead>
          @for (g of groups(); track g.name) {
            <tbody>
              <tr class="grp"><td colspan="5">{{ g.name }}</td></tr>
              @for (r of g.rows; track r.id) {
                <tr class="row" tabindex="0" data-pad-row (keydown)="listKey($event)" (keydown.enter)="open(r, $event)" (click)="open(r)">
                  <td><b>{{ r.player }}</b></td><td>{{ r.club }}</td><td>{{ what(r) }}</td><td>{{ when(r) }}</td>
                  <td class="end"><b [class]="r.kind === 'instalment' ? (r.in ? 'good' : 'bad') : 'gold'">{{ r.kind === 'sell_on' ? 'over ' : '' }}{{ money(r.amount) }}</b></td>
                </tr>
              }
            </tbody>
          } @empty { <tbody><tr><td colspan="5" class="none">Nothing is owed either way. A fee paid over seasons, an add-on or a share of the next sale shows here.</td></tr></tbody> }
        </table>
      </div>
      <div class="buttons">
        <span class="muted">{{ d.rows.length ? '▲ ▼ choose' : '' }}</span>
        <button class="btn" type="button" data-close (click)="ref.close()"><kbd>B</kbd>Close</button>
        @if (d.rows.length) { <button class="btn primary" type="button" (click)="main()"><kbd>A</kbd>His page</button> }
      </div>
    </div>
  `,
  styles: POPUP_STYLES + `
    .facts.four { grid-template-columns: repeat(4, minmax(0, 1fr)); }
    .per { font: 500 12px var(--body-font); color: var(--faint); }
    .scroll { max-height: 46vh; overflow: auto; }
    table { width: 100%; border-collapse: collapse; font-size: 14.5px; color: var(--muted); }
    th { position: sticky; top: 0; background: var(--panel); text-align: left; font: 600 10.5px var(--body-font); letter-spacing: .14em; text-transform: uppercase; color: var(--faint); padding: 6px 12px; }
    td { padding: 11px 12px; border-bottom: 1px solid var(--line); }
    .end { text-align: right; }
    td b { font: 700 16px var(--heading); color: var(--text); }
    td b.good { color: var(--good); } td b.bad { color: var(--danger); } td b.gold { color: var(--accent); }
    .grp td { padding-top: 16px; font: 700 15px var(--heading); color: var(--text); }
    .row { cursor: pointer; outline: none; }
    .row:focus td { background: var(--accent-soft); }
    .none { color: var(--faint); font-style: italic; }
    .buttons { align-items: center; }
    .buttons .muted { margin-right: auto; color: var(--faint); font-size: 13px; }
  `,
})
export class OwedDialog extends PadDialog {
  protected readonly d = inject<OwedView>(MAT_DIALOG_DATA);
  protected readonly ref = inject(MatDialogRef<OwedDialog, number>);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly today = inject(CareerState).info()?.date ?? '';
  protected readonly money = money;
  protected readonly day = day;
  protected readonly abs = Math.abs;
  protected readonly listKey = listKey;
  protected readonly groups = computed(() => [
    { name: 'You pay', rows: this.d.rows.filter(r => !r.in) },
    { name: 'You are paid', rows: this.d.rows.filter(r => r.in) },
  ].filter(g => g.rows.length));

  constructor() {
    super();
    padFocus(['[data-pad-row]', '[data-close]'], { root: this.host.nativeElement, take: true });
  }

  protected what(r: OwedRow) {
    switch (r.kind) {
      case 'instalment': return PARTS[r.left] ?? 'a part of the fee';
      case 'apps': return `${r.threshold} appearances`;
      case 'goals': return `${r.threshold} goals`;
      case 'trophy': return r.in ? 'they win a trophy' : 'you win a trophy';
      default: return `${r.share}% of the profit`;
    }
  }

  protected when(r: OwedRow) {
    if (r.kind === 'sell_on') return r.in ? 'if they sell him' : 'if you sell him';
    if (r.so !== null && r.threshold) return `${r.so} ${r.kind === 'apps' ? 'played' : 'scored'}, ${Math.max(0, r.threshold - r.so)} to go`;
    return r.kind === 'trophy' ? `by ${day(r.due!)}` : day(r.due!);
  }

  protected open(r: OwedRow, e?: Event) {
    e?.preventDefault();
    this.ref.close(r.playerId);
  }

  protected padHints() { return this.d.rows.length ? 'A His page · ▲ ▼ Choose · B Close' : 'B Close'; }

  protected main() {
    const at = [...this.host.nativeElement.querySelectorAll('[data-pad-row]')].indexOf(document.activeElement!);
    const r = this.groups().flatMap(g => g.rows)[Math.max(0, at)];
    if (r) this.open(r);
  }
}
