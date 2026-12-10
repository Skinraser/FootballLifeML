import { Component, computed, inject, signal } from '@angular/core';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { CareerApi } from '../core/career-api';
import { Message } from '../core/models';
import { listKey } from './pad-list';
import { PadDialog } from './pad-dialog';

export interface BoardLettersData {
  /** The board's letters, newest first. */
  letters: Message[];
  club: string;
}

/**
 * Y on Board: every letter the board has sent, newest first, the one the focus is on read in full
 * on the chairman's paper beside the list. ▲ ▼ letters; B closes. Reading one marks it read.
 */
@Component({
  selector: 'fl-board-letters',
  imports: [MatDialogModule],
  template: `
    <div class="wrap">
      <div class="list">
        <span class="k">Letters from the board · {{ d.letters.length }}</span>
        <h2>The board's letters</h2>
        <div class="items" data-pad-list>
          @for (m of d.letters; track m.id) {
            <button type="button" class="lt" data-letter data-pad-row [class.on]="m.id === current().id" [class.new]="!m.read && !seen().has(m.id)"
                    (focus)="pick(m)" (click)="pick(m)" (keydown)="listKey($event)">
              <b>{{ m.subject }}</b><small>{{ when(m.date, false) }}</small>
            </button>
          }
        </div>
      </div>
      <article class="paper">
        <span class="of">{{ d.club }} · Board of directors · office of the chairman</span>
        <span class="dt">{{ when(current().date, true) }}</span>
        <h3>{{ current().subject }}</h3>
        <div class="text">@for (p of paragraphs(); track $index) { <p>{{ p }}</p> }</div>
        <span class="sg">The Board</span>
        <div class="btns"><button type="button" class="close" (click)="ref.close()"><kbd>B</kbd>Close</button></div>
      </article>
    </div>
  `,
  styles: `
    :host { display: block; }
    .wrap { display: flex; gap: 20px; padding: 26px 30px; height: min(640px, 80vh); box-sizing: border-box; }
    .list { width: 380px; flex: none; display: flex; flex-direction: column; gap: 8px; min-height: 0; }
    .k { font: 600 11px var(--body-font); letter-spacing: .14em; text-transform: uppercase; color: var(--faint); }
    h2 { margin: 0 0 4px; font: 800 30px/1.1 var(--heading); color: var(--text); }
    .items { display: flex; flex-direction: column; gap: 8px; overflow: auto; min-height: 0; padding: 2px; }
    .lt { display: flex; flex-direction: column; gap: 2px; padding: 10px 12px; border-radius: 12px; border: 1px solid var(--line);
      background: rgba(0, 0, 0, .22); color: var(--text); font: inherit; text-align: left; cursor: pointer; }
    .lt b { font: 700 15px var(--heading); }
    .lt small { color: var(--faint); font-size: 12px; }
    .lt.on { border-color: rgba(245, 184, 61, .45); }
    .lt:focus { outline: none; border-color: var(--accent); background: rgba(245, 184, 61, .1); box-shadow: 0 0 0 1px var(--accent) inset; }
    .lt.new b::after { content: 'NEW'; margin-left: 8px; font: 700 9px var(--body-font); letter-spacing: .08em; background: var(--accent);
      color: var(--accent-ink); padding: 1px 5px; border-radius: 4px; vertical-align: 2px; }
    .paper { flex: 1; min-width: 0; display: flex; flex-direction: column; gap: 12px; padding: 28px 34px; border-radius: 16px;
      background: #f3eee2; color: #1b1f2a; border: 1px solid #d8cfb9; }
    .of { font: 700 10.5px var(--body-font); letter-spacing: .14em; color: #8a7d62; text-transform: uppercase; }
    .dt { font: italic 13px Georgia, serif; color: #6b6355; }
    h3 { margin: 0; font: 600 26px Georgia, serif; }
    .text { overflow: auto; min-height: 0; display: flex; flex-direction: column; gap: 10px; }
    .text p { margin: 0; font: 16px/1.55 Georgia, serif; color: #2b2f3a; }
    .sg { margin-top: auto; font: italic 15px Georgia, serif; color: #6b6355; }
    .btns { display: flex; justify-content: flex-end; }
    .close { display: inline-flex; align-items: center; gap: 8px; padding: 10px 16px; border-radius: 12px; background: #e6dfcf; color: #1b1f2a;
      border: 1px solid #cfc5ad; font: 700 15px var(--heading); cursor: pointer; }
    .close kbd { width: 20px; height: 20px; border-radius: 50%; display: inline-grid; place-items: center; font: 800 10px var(--heading);
      background: #ff5c6c; color: #fff; }
  `,
})
export class BoardLettersDialog extends PadDialog {
  protected readonly d = inject<BoardLettersData>(MAT_DIALOG_DATA);
  protected readonly ref = inject(MatDialogRef<BoardLettersDialog>);
  private readonly api = inject(CareerApi);
  protected readonly listKey = listKey;
  protected readonly current = signal<Message>(this.d.letters[0]);
  protected readonly seen = signal(new Set<number>());
  protected readonly paragraphs = computed(() => (this.current().body ?? '').split(/\n+/).map(p => p.trim()).filter(p => !!p));

  protected override padHints() {
    return '▲ ▼ Letters · B Close';
  }

  protected override main() {
    this.ref.close();
  }

  protected pick(m: Message) {
    this.current.set(m);
    if (!m.read && !this.seen().has(m.id)) {
      this.seen.set(new Set([...this.seen(), m.id]));
      void this.api.read(m.id);
    }
  }

  protected when(iso: string, long: boolean) {
    return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB',
      long ? { weekday: 'long', day: 'numeric', month: 'long', year: 'numeric' } : { weekday: 'short', day: 'numeric', month: 'short' });
  }
}
