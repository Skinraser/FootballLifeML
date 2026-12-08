import { Component, computed, inject, signal } from '@angular/core';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { day } from '../core/format';
import { ObjectiveView } from '../core/models';
import { PadDialog } from './pad-dialog';
import { POPUP_STYLES } from './squad-dialogs';

export interface ObjectiveData {
  objectives: ObjectiveView[];
  /** Which of them the popup opens on. */
  at: number;
  season: string;
}

/**
 * One of the board's objectives in full, opened with A on its card on the Board screen: the
 * board's own words, the detail, the reason it gave, when it was set and where it stands. LT / RT
 * (or the two buttons) walk the other objectives without closing; B closes.
 */
@Component({
  selector: 'fl-objective-dialog',
  imports: [MatDialogModule],
  template: `
    @let o = current();
    <div class="pop">
      <div>
        <span class="k">Board objective · {{ kindName(o.kind) }} · {{ o.name }}</span>
        <h2>{{ o.text }}</h2>
        @if (o.detail) { <p class="sub">{{ o.detail }}</p> }
      </div>
      @if (o.reason) { <div class="why"><span class="k">Why it was asked</span><p>{{ o.reason }}</p></div> }
      <div class="facts">
        <div><small>Where it stands</small>
          <b [class.good]="o.outcome === 'met'" [class.bad]="o.outcome === 'missed'">{{ o.outcome === 'met' ? 'Met' : o.outcome === 'missed' ? 'Missed' : 'Open' }}</b></div>
        <div><small>You</small><b>{{ o.resultText ?? '—' }}</b></div>
        <div><small>Asked on</small><b>{{ o.setOn ? day(o.setOn) : d.season }}</b></div>
      </div>
      <p class="sub">It was set from where your squad's strength ranked when the season began, and it is kept as it was set.
        Every result moves the board's confidence by how it compares with what a squad like yours should take.</p>
      <div class="buttons">
        @if (d.objectives.length > 1) {
          <button type="button" class="btn" (click)="step(-1)"><kbd>LT</kbd>Previous</button>
          <button type="button" class="btn" (click)="step(1)"><kbd>RT</kbd>Next</button>
        }
        <button type="button" class="btn primary" data-close (click)="ref.close()"><kbd>B</kbd>Close</button>
      </div>
      <span class="count">{{ at() + 1 }} of {{ d.objectives.length }}</span>
    </div>
  `,
  styles: POPUP_STYLES + `
    .why { padding: 14px 16px; border-radius: 12px; background: var(--inset); border: 1px solid var(--line); }
    .why p { margin: 6px 0 0; font-size: 15px; line-height: 1.5; color: var(--text); }
    .count { align-self: flex-end; font-size: 12px; color: var(--faint); margin-top: -8px; }
  `,
})
export class ObjectiveDialog extends PadDialog {
  protected readonly d = inject<ObjectiveData>(MAT_DIALOG_DATA);
  protected readonly ref = inject(MatDialogRef<ObjectiveDialog>);
  protected readonly day = day;
  protected readonly at = signal(this.d.at);
  protected readonly current = computed(() => this.d.objectives[this.at()]);

  protected override padHints() {
    return this.d.objectives.length > 1 ? 'LT / RT Other objectives · B Close' : 'B Close';
  }

  protected override main() {
    this.ref.close();
  }

  protected override padTab = (step: number) => {
    this.step(step);
    return true;
  };

  protected step(n: number) {
    const all = this.d.objectives.length;
    this.at.set((this.at() + n + all) % all);
  }

  protected kindName(kind: string) {
    return kind === 'league' ? 'League' : kind === 'cup' ? 'Cup' : kind === 'finance' ? 'Money' : 'Europe';
  }
}
