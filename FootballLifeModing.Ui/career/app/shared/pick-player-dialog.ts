import { Component, ElementRef, inject } from '@angular/core';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { money } from '../core/format';
import { SquadRow } from '../core/models';
import { PadDialog } from './pad-dialog';
import { listKey, padFocus } from './pad-list';
import { POPUP_STYLES } from './squad-dialogs';

export interface PickPlayerData {
  title: string;
  /** "Put up for sale", "Let someone go on loan": what the pick is for. */
  what: string;
  players: SquadRow[];
  /** A word beside a man, where there is one to say ("listed", "can go"). */
  note?: (p: SquadRow) => string | null;
}

/**
 * One of your players, picked from a list in a popup: ▲ ▼ through the squad, A takes him, B
 * leaves it. Closes with his id.
 */
@Component({
  selector: 'fl-pick-player-dialog',
  imports: [MatDialogModule],
  template: `
    <div class="pop">
      <div><span class="k">{{ d.what }}</span><h2>{{ d.title }}</h2></div>
      <div class="list" data-pad-list>
        @for (p of d.players; track p.id; let i = $index) {
          <button type="button" class="row" data-pad-row [attr.data-first]="i === 0 ? '' : null" (keydown)="listKey($event)" (click)="ref.close(p.id)">
            <span class="pos">{{ p.position }}</span>
            <b>{{ p.name }}</b>
            @if (d.note?.(p); as n) { <span class="note">{{ n }}</span> }
            <span class="n">{{ p.age }}</span>
            <span class="lvl">{{ p.level }}</span>
            <span class="n">{{ money(p.value) }}</span>
            <span class="n">{{ money(p.wage) }}/wk</span>
          </button>
        }
      </div>
      <div class="buttons"><span class="muted">▲ ▼ choose · A take him</span><button class="btn" type="button" (click)="ref.close()"><kbd>B</kbd>Cancel</button></div>
    </div>
  `,
  styles: POPUP_STYLES + `
    .list { display: flex; flex-direction: column; gap: 5px; max-height: 56vh; overflow: auto; padding: 3px; margin: -3px; }
    .row { display: grid; grid-template-columns: 52px minmax(0, 1fr) auto 44px 52px 76px 86px; gap: 12px; align-items: center; padding: 9px 14px;
      border-radius: 11px; background: var(--inset); border: 1px solid var(--line); color: var(--text); font: inherit; text-align: left; cursor: pointer; }
    .row:focus, .row:hover { outline: none; border-color: var(--accent); background: rgba(245, 184, 61, .1); }
    .row b { font: 700 16px var(--heading); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .pos { display: inline-flex; justify-content: center; padding: 2px 6px; border-radius: 5px; background: var(--panel-3); font: 700 11px var(--body-font); color: var(--muted); }
    .note { padding: 2px 8px; border-radius: 999px; background: var(--good-soft); color: var(--good); font: 700 11px var(--body-font); white-space: nowrap; }
    .n { text-align: right; color: var(--muted); font-size: 13.5px; white-space: nowrap; }
    .lvl { text-align: center; padding: 2px 6px; border-radius: 7px; background: var(--info-soft); color: var(--info); font: 700 14px var(--heading); }
    .buttons { align-items: center; }
    .buttons .muted { margin-right: auto; color: var(--faint); font-size: 13px; }
  `,
})
export class PickPlayerDialog extends PadDialog {
  protected readonly d = inject<PickPlayerData>(MAT_DIALOG_DATA);
  protected readonly ref = inject(MatDialogRef<PickPlayerDialog, number>);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly money = money;
  protected readonly listKey = (e: KeyboardEvent) => listKey(e);

  constructor() {
    super();
    padFocus('[data-first]', { root: this.host.nativeElement, take: true });
  }

  protected padHints() { return '▲ ▼ Choose · A Take him · B Cancel'; }
  protected main() {}
}
