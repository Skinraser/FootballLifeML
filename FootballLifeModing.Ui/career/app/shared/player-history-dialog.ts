import { Component, ElementRef, inject } from '@angular/core';
import { MAT_DIALOG_DATA, MatDialog, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { Crest } from '@ui/shared/crest';
import { money, shortDay } from '../core/format';
import { PlayerCard, PlayerMove } from '../core/models';
import { firstValue, openCareerDialog } from './dialogs';
import { PadDialog } from './pad-dialog';
import { padFocus } from './pad-list';
import { POPUP_STYLES } from './squad-dialogs';

export interface PlayerHistoryData { card: PlayerCard; moves: PlayerMove[] }

/** Opens a man's History popup on both profiles, with his moves read first. */
export async function openPlayerHistory(dialog: MatDialog, card: PlayerCard, moves: PlayerMove[]) {
  const ref = openCareerDialog<PlayerHistoryDialog, PlayerHistoryData, number | undefined>(dialog, PlayerHistoryDialog, { card, moves },
    { width: 'min(1060px, 94vw)', autoFocus: false });
  return firstValue(ref.afterClosed());
}

/**
 * A man's History (docs/world-market-plan.md, item 8; docs/player-past-plan.md §5): every move the
 * career made of him, newest first — transfers with the fee, free moves, releases, and loans with
 * their end and how they ended. His clubs from before the career join this list when the player's
 * past is read in; Seasons and Injuries are pages of their own then. A opens a club.
 */
@Component({
  selector: 'fl-player-history',
  imports: [MatDialogModule, Crest],
  template: `
    <div class="pop">
      <div class="ohead"><div><span class="k">History</span><h2>{{ p.name }}</h2>
        <p class="sub">{{ p.position }} · {{ p.age }} · {{ p.nation ?? 'No nationality' }} · {{ p.club ?? 'Free agent' }}</p></div></div>
      @if (rows.length) {
        <div class="wrap">
          <table class="mv">
            <thead><tr><th>When</th><th>From</th><th></th><th>To</th><th>How</th><th class="r">Fee</th></tr></thead>
            <tbody>
              @for (m of rows; track $index; let i = $index) {
                <tr tabindex="0" [attr.data-row]="i" (click)="open(m)" (keydown.enter)="open(m)" (keydown)="move($event, i)">
                  <td class="when">{{ day(m.date) }}</td>
                  <td>@if (m.from) { <span class="cl2"><fl-crest kind="clubs" [id]="m.fromId" [name]="m.from" /><span>{{ m.from }}</span></span> } @else { <span class="muted">free agency</span> }</td>
                  <td class="muted">→</td>
                  <td>@if (m.to) { <span class="cl2"><fl-crest kind="clubs" [id]="m.toId" [name]="m.to" /><span>{{ m.to }}</span></span> } @else { <span class="muted">released</span> }</td>
                  <td><span class="kind {{ m.kind }}">{{ kindWord(m) }}</span>@if (loanLine(m); as l) { <span class="outc">{{ l }}</span> }</td>
                  <td class="r fee2" [class.gold]="m.fee > 0">{{ m.fee > 0 ? money(m.fee) : m.kind === 'loan' ? '' : '—' }}</td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      } @else {
        <p class="sub">He has not moved since the career began.</p>
      }
      <div class="buttons"><span class="muted">▲ ▼ move · A opens the club</span><button class="btn" type="button" (click)="ref.close()"><kbd>B</kbd>Close</button></div>
    </div>
  `,
  styles: POPUP_STYLES + `
    .ohead { display: flex; align-items: flex-start; gap: 16px; }
    .wrap { max-height: 56vh; overflow: auto; }
    table.mv { width: 100%; border-collapse: collapse; }
    table.mv th { text-align: left; font: 600 10.5px var(--body-font); letter-spacing: .1em; text-transform: uppercase; color: var(--faint);
      padding: 8px 10px; border-bottom: 1px solid var(--line); }
    table.mv td { padding: 8px 10px; border-bottom: 1px solid var(--row-line); font-size: 13.5px; vertical-align: middle; }
    table.mv th.r, table.mv td.r { text-align: right; }
    table.mv td.when { color: var(--faint); white-space: nowrap; width: 120px; }
    table.mv tr { cursor: pointer; outline: none; }
    table.mv tr:focus td { background: var(--accent-soft); }
    table.mv tr:focus td:first-child { box-shadow: inset 3px 0 0 var(--accent); }
    .cl2 { display: flex; align-items: center; gap: 8px; font-weight: 600; --crest-size: 22px; }
    .kind { font: 700 10px var(--body-font); letter-spacing: .06em; text-transform: uppercase; padding: 3px 8px; border-radius: 999px; white-space: nowrap;
      background: var(--fill); color: var(--muted); }
    .kind.loan { background: var(--purple-soft); color: var(--purple); }
    .kind.free { background: var(--good-soft); color: var(--good); }
    .kind.released { background: var(--danger-soft); color: var(--pink); }
    td.fee2 { font: 700 15px var(--heading); white-space: nowrap; }
    td.fee2.gold { color: var(--accent); }
    .outc { display: block; color: var(--faint); font-size: 11.5px; margin-top: 2px; }
    .muted { color: var(--faint); }
    .buttons { align-items: center; }
    .buttons .muted { margin-right: auto; font-size: 13px; }
  `,
})
export class PlayerHistoryDialog extends PadDialog {
  protected readonly d = inject<PlayerHistoryData>(MAT_DIALOG_DATA);
  protected readonly ref = inject(MatDialogRef<PlayerHistoryDialog, number | undefined>);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly p = this.d.card;
  /** Newest first: what happened last is what you came to see. */
  protected readonly rows = [...this.d.moves].reverse();
  protected readonly money = money;
  /** "19 Jan 2031": a man's moves run over years. */
  protected readonly day = (iso: string) => `${shortDay(iso)} ${iso.slice(0, 4)}`;

  constructor() {
    super();
    padFocus(['[data-row="0"]', '.btn'], { root: this.host.nativeElement, take: true });
  }

  protected kindWord(m: PlayerMove) {
    return m.kind === 'transfer' ? 'Transfer' : m.kind === 'free' ? 'Free' : m.kind === 'released' ? 'Released' : 'Loan';
  }

  /** A loan's end and how it ended: back, called back, bought on the option or the obligation. */
  protected loanLine(m: PlayerMove) {
    if (m.kind !== 'loan') return null;
    const to = m.until ? `to ${shortDay(m.until)}` : '';
    const how = m.outcome === 'returned' ? 'went back' : m.outcome === 'recalled' ? 'called back'
      : m.outcome === 'option' ? 'option taken' : m.outcome === 'obligation' ? 'bought, as agreed' : m.outcome ? m.outcome : 'running';
    return [to, how].filter(Boolean).join(' · ');
  }

  protected move(e: KeyboardEvent, i: number) {
    const to = e.key === 'ArrowDown' ? i + 1 : e.key === 'ArrowUp' ? i - 1 : null;
    if (to === null) return;
    e.preventDefault();
    this.host.nativeElement.querySelector<HTMLElement>(`[data-row="${Math.max(0, Math.min(this.rows.length - 1, to))}"]`)?.focus();
  }

  /** A on a move: the club he went to (or came from, for a release). */
  protected open(m: PlayerMove) {
    const id = m.toId ?? m.fromId;
    if (id) this.ref.close(id);
  }

  protected padHints() { return '▲ ▼ Move · A Open the club · B Close'; }
  protected main() {}
}
