import { Component, inject } from '@angular/core';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { Crest } from '@ui/shared/crest';
import { PadDialog } from './pad-dialog';
import { POPUP_STYLES } from './squad-dialogs';

/** One of your matches a run to a day goes through, or the one it stops on. */
export interface RunToMatch {
  when: string;
  opponent: string;
  opponentId: number;
  /** "away · league", "home · Georgian Cup". */
  sub: string;
  stop: boolean;
}

export interface RunToData {
  /** "Saturday 26 October". */
  label: string;
  days: number;
  matches: RunToMatch[];
}

/**
 * Before the calendar runs on to a day (docs/mockups, board 32): how far, each of your matches on
 * the way that is played for you, and the one it stops on, left for you to play. A starts it, B
 * keeps today.
 */
@Component({
  selector: 'fl-run-to-dialog',
  imports: [MatDialogModule, Crest],
  template: `
    <div class="pop">
      <div>
        <span class="k">Calendar</span>
        <h2>Simulate until {{ d.label }}?</h2>
        <p class="sub">{{ d.days }} day{{ d.days === 1 ? '' : 's' }}. {{ said() }}</p>
      </div>
      @if (d.matches.length) {
        <div class="list">
          @for (m of d.matches; track $index) {
            <div class="it" [class.on]="m.stop">
              <span class="when">{{ m.when }}</span>
              <fl-crest kind="clubs" [id]="m.opponentId" [name]="m.opponent" style="--crest-size: 32px" />
              <span class="t"><b>{{ m.opponent }}</b><small>{{ m.sub }}</small></span>
              <em [class.stop]="m.stop">{{ m.stop ? 'stops here, yours to play' : 'played for you' }}</em>
            </div>
          }
        </div>
      }
      <div class="info">It stops early for anything that needs you: a bid, a player who wants a word, an injury to someone in your XI.</div>
      <div class="buttons">
        <button class="btn" type="button" (click)="ref.close(false)"><kbd>B</kbd>Not now</button>
        <button class="btn primary go" type="button" (click)="main()"><kbd>A</kbd>Simulate</button>
      </div>
    </div>
  `,
  styles: POPUP_STYLES + `
    .list { display: flex; flex-direction: column; gap: 6px; }
    .it { display: flex; align-items: center; gap: 12px; padding: 10px 13px; border-radius: 12px; background: rgba(0, 0, 0, .22); border: 1px solid var(--line); }
    .it.on { border-color: rgba(245, 184, 61, .45); }
    .it .when { width: 58px; font: 700 14px var(--heading); color: var(--muted); }
    .it .t { flex: 1; min-width: 0; display: flex; flex-direction: column; }
    .it .t b { font: 700 16px var(--heading); color: var(--text); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .it .t small { font-size: 12px; color: var(--faint); }
    .it em { font: 700 13px var(--heading); font-style: normal; color: var(--faint); white-space: nowrap; }
    .it em.stop { color: var(--accent); }
    .info { padding: 12px 14px; border-radius: 12px; background: var(--info-soft); color: var(--info); font-size: 13px; line-height: 1.45; }
  `,
})
export class RunToDialog extends PadDialog {
  protected readonly d = inject<RunToData>(MAT_DIALOG_DATA);
  protected readonly ref = inject(MatDialogRef<RunToDialog, boolean>);

  protected padHints() { return 'A Simulate · B Not now'; }
  protected main() { this.ref.close(true); }

  protected said() {
    const on = this.d.matches.filter(m => !m.stop).length;
    const stop = this.d.matches.find(m => m.stop);
    const a = on === 0 ? 'None of your matches is on the way.'
      : `Your ${on === 1 ? 'match' : on + ' matches'} before it ${on === 1 ? 'is' : 'are'} played for you, with the XI and the plan you have set.`;
    return stop ? `${a} It stops on the day, with ${stop.opponent} left for you.` : `${a} It stops on the day.`;
  }

  constructor() {
    super();
    setTimeout(() => document.querySelector<HTMLElement>('fl-run-to-dialog .go')?.focus(), 60);
  }
}
