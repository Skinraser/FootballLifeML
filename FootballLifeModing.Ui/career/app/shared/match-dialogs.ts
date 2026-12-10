import { Component, ElementRef, computed, inject, signal, viewChild } from '@angular/core';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { INSTRUCTION_CHOICES, InstructionKey, Instructions, LivePlayer } from '../core/models';
import { PadDialog } from './pad-dialog';
import { padFocus } from './pad-list';
import { POPUP_STYLES } from './squad-dialogs';
import { TeamTalk } from './team-talk';

// Match day's and the match's small decisions, as popups (docs/mockups, match day on a pad):
// the team talk, a score counted up, who comes on, and the instructions while it is played.

// ------------------------------------------------------------------------------- the team talk

export interface TalkData { fixtureId: number; opponent: string }

/** The word before kick-off: the five talks side by side, ◀ ▶ between them and A to say one. */
@Component({
  selector: 'fl-talk-dialog',
  imports: [MatDialogModule, TeamTalk],
  template: `
    <div class="pop">
      <fl-team-talk [fixtureId]="d.fixtureId" [wide]="true" />
      <div class="buttons">
        <span class="muted">◀ ▶ choose</span>
        @if (talk()?.said()) {
          <button class="btn primary" type="button" (click)="ref.close()"><kbd>B</kbd>Close</button>
        } @else {
          <button class="btn" type="button" (click)="ref.close()"><kbd>B</kbd>Not now</button>
          <button class="btn primary" type="button" (click)="main()"><kbd>A</kbd>Say it</button>
        }
      </div>
    </div>
  `,
  styles: POPUP_STYLES + `.buttons { align-items: center; } .buttons .muted { margin-right: auto; color: var(--faint); font-size: 13px; }`,
})
export class TalkDialog extends PadDialog {
  protected readonly d = inject<TalkData>(MAT_DIALOG_DATA);
  protected readonly ref = inject(MatDialogRef<TalkDialog>);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly talk = viewChild(TeamTalk);

  constructor() {
    super();
    // the talks come in after the popup opens; the first one takes the focus once it is there
    padFocus('.tone:not(:disabled)', { root: this.host.nativeElement, take: true });
  }

  protected padHints() { return '◀ ▶ Choose · A Say it · B Not now'; }
  /** X, or the Say it button: the talk the focus is on (A on a card says that card). */
  protected main() { this.talk()?.sayFocused(); }
}

// ------------------------------------------------------------------------------- the score

export interface ScoreData { home: string; away: string }
export type ScoreResult = { home: number; away: number } | 'simulate' | undefined;

/** A score counted up rather than typed: ◀ ▶ picks the side, ▲ ▼ adds or takes off a goal. */
@Component({
  selector: 'fl-score-dialog',
  imports: [MatDialogModule],
  template: `
    <div class="pop">
      <div>
        <span class="k">Match day</span>
        <h2>Enter the score</h2>
        <p class="sub">What the game finished. A goal at a time: two either way is most of them.</p>
      </div>
      <div class="sc">
        <button class="side" type="button" data-side="home" (keydown)="key($event, true)" (click)="goal(true, 1)">
          <b>{{ d.home }}</b><span class="arr">▲</span><span class="num">{{ home() }}</span><span class="arr">▼</span>
        </button>
        <span class="colon">:</span>
        <button class="side" type="button" data-side="away" (keydown)="key($event, false)" (click)="goal(false, 1)">
          <b>{{ d.away }}</b><span class="arr">▲</span><span class="num">{{ away() }}</span><span class="arr">▼</span>
        </button>
      </div>
      <p class="sub small">With the score alone, the engine fills in who played, scored and was booked to fit it.</p>
      <div class="buttons">
        <span class="muted">◀ ▶ side · ▲ ▼ goals</span>
        <button class="btn" type="button" (click)="ref.close()"><kbd>B</kbd>Cancel</button>
        <button class="btn" type="button" (click)="second?.()"><kbd>Y</kbd>Simulate it instead</button>
        <button class="btn primary" type="button" (click)="main()"><kbd>X</kbd>Save {{ home() }}–{{ away() }}</button>
      </div>
    </div>
  `,
  styles: POPUP_STYLES + `
    .buttons { align-items: center; } .buttons .muted { margin-right: auto; color: var(--faint); font-size: 13px; }
    .small { font-size: 13px; }
    .sc { display: grid; grid-template-columns: 1fr auto 1fr; gap: 20px; align-items: center; }
    .side { display: flex; flex-direction: column; align-items: center; gap: 8px; padding: 20px; border-radius: 16px; cursor: pointer;
      background: var(--inset); border: 1px solid var(--line); color: var(--text); font: inherit; }
    .side:focus { outline: none; border-color: var(--accent); background: rgba(245, 184, 61, .08); }
    .side b { font: 800 22px var(--heading); text-align: center; }
    .side .num { font: 800 100px/1 var(--heading); }
    .side .arr { color: var(--faint); font: 700 18px var(--heading); }
    .side:focus .arr { color: var(--accent); }
    .colon { font: 800 64px var(--heading); color: var(--faint); }
  `,
})
export class ScoreDialog extends PadDialog {
  protected readonly d = inject<ScoreData>(MAT_DIALOG_DATA);
  protected readonly ref = inject(MatDialogRef<ScoreDialog, ScoreResult>);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly home = signal(0);
  protected readonly away = signal(0);

  constructor() {
    super();
    padFocus('[data-side="home"]', { root: this.host.nativeElement, take: true });
  }

  protected goal(home: boolean, by: number) {
    const which = home ? this.home : this.away;
    which.set(Math.max(0, Math.min(30, which() + by)));
  }

  protected key(e: KeyboardEvent, home: boolean) {
    if (e.key === 'ArrowUp' || e.key === 'ArrowDown') {
      e.preventDefault();
      this.goal(home, e.key === 'ArrowUp' ? 1 : -1);
    } else if (e.key === 'ArrowLeft' || e.key === 'ArrowRight') {
      e.preventDefault();
      this.host.nativeElement.querySelector<HTMLElement>(`[data-side="${e.key === 'ArrowLeft' ? 'home' : 'away'}"]`)?.focus();
    }
  }

  protected padHints() { return '◀ ▶ Side · ▲ ▼ Goals · X Save the score · Y Simulate instead · B Cancel'; }
  protected main() { this.ref.close({ home: this.home(), away: this.away() }); }
  protected override second? = () => this.ref.close('simulate');
}

// ------------------------------------------------------------------------------- who comes on

export interface SubData { off: LivePlayer; bench: LivePlayer[]; subsLeft: number; minute: number }

/**
 * A change: the man going off is fixed, the bench is sorted by how good each of them would be in
 * his place, and the box at the bottom weighs the two, as Who plays here does on Tactics.
 */
@Component({
  selector: 'fl-sub-dialog',
  imports: [MatDialogModule],
  template: `
    <div class="pop">
      <div class="head">
        <div><span class="k">{{ d.minute }}' · {{ d.subsLeft }} {{ d.subsLeft === 1 ? 'change' : 'changes' }} left</span><h2>Who comes on?</h2></div>
      </div>
      <div class="off">
        <span class="k">Off</span><b>{{ d.off.name }}</b>
        <span class="muted">{{ d.off.position }}@if (d.off.level) { · level {{ d.off.level }} } · {{ d.off.fitness }}% fit{{ d.off.yellow ? ' · on a yellow card' : '' }}{{ d.off.injured ? ' · hurt' : '' }}</span>
      </div>
      <span class="k">Your bench · by level at {{ d.off.position }}</span>
      <div class="list">
        @for (p of bench(); track p.playerId; let i = $index) {
          <button class="row" type="button" [attr.data-row]="i" (focus)="at.set(i)" (keydown)="key($event, i)" (click)="ref.close(p.playerId)">
            <span class="pos">{{ p.position }}</span><b>{{ p.name }}</b>
            <span class="lv" [class.good]="there(p) >= (d.off.level ?? 0)">{{ there(p) || '–' }}</span>
            <span class="muted">{{ p.fitness }}% fit</span>
          </button>
        } @empty { <p class="sub">Nobody left on the bench.</p> }
      </div>
      @if (bench()[at()]; as p) {
        <div class="cmp">
          <div class="who"><span class="k">Now</span><b>{{ d.off.name }}</b><span class="muted">{{ d.off.level || '–' }} at {{ d.off.position }} · {{ d.off.fitness }}% fit</span></div>
          <i>→</i>
          <div class="who new"><span class="k">After</span><b>{{ p.name }}</b><span class="muted">{{ there(p) || '–' }} at {{ d.off.position }} · {{ p.fitness }}% fit</span></div>
        </div>
      }
      <div class="buttons">
        <span class="muted">▲ ▼ choose · A bring him on</span>
        <button class="btn" type="button" (click)="ref.close()"><kbd>B</kbd>Keep him on</button>
      </div>
    </div>
  `,
  styles: POPUP_STYLES + `
    .buttons { align-items: center; } .buttons > .muted { margin-right: auto; color: var(--faint); font-size: 13px; }
    .muted { color: var(--faint); font-size: 13px; }
    .off { display: flex; align-items: baseline; gap: 14px; padding: 12px 16px; border-radius: 14px; background: var(--danger-soft);
      border: 1px solid rgba(255, 92, 108, .4); }
    .off .k { color: var(--danger); } .off b { font: 800 22px var(--heading); color: var(--text); }
    .list { display: flex; flex-direction: column; gap: 6px; max-height: 360px; overflow: auto; padding: 3px; }
    .row { display: grid; grid-template-columns: 48px minmax(0, 1fr) 60px 90px; gap: 10px; align-items: center; height: 46px; padding: 0 14px;
      border-radius: 11px; background: var(--inset); border: 1px solid var(--line); color: var(--text); font: inherit; text-align: left; cursor: pointer; }
    .row:focus { outline: none; border-color: var(--accent); background: rgba(245, 184, 61, .09); }
    .row .pos { font: 700 11px var(--body-font); color: var(--muted); }
    .row b { font: 700 17px var(--heading); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .row .lv { font: 800 20px var(--heading); text-align: right; color: var(--faint); }
    .row .lv.good { color: var(--good); }
    .cmp { display: grid; grid-template-columns: 1fr auto 1fr; gap: 10px; align-items: center; }
    .cmp .who { padding: 12px 14px; border-radius: 12px; background: var(--inset); display: flex; flex-direction: column; gap: 2px; }
    .cmp .who b { font: 700 19px var(--heading); color: var(--text); }
    .cmp .who.new { border: 1px solid var(--accent-line); }
    .cmp i { font-style: normal; color: var(--faint); font-size: 22px; }
  `,
})
export class SubDialog extends PadDialog {
  protected readonly d = inject<SubData>(MAT_DIALOG_DATA);
  protected readonly ref = inject(MatDialogRef<SubDialog, number | undefined>);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly at = signal(0);

  /** The bench, best in his place first. */
  protected readonly bench = computed(() => [...this.d.bench].sort((a, b) => this.there(b) - this.there(a) || b.fitness - a.fitness));

  constructor() {
    super();
    padFocus('[data-row="0"]', { root: this.host.nativeElement, take: true });
  }

  /** A man's level in the place of the one going off. */
  protected there(p: LivePlayer): number {
    return p.levels?.[this.d.off.position] ?? p.level ?? 0;
  }

  protected key(e: KeyboardEvent, i: number) {
    if (e.key !== 'ArrowUp' && e.key !== 'ArrowDown') return;
    e.preventDefault();
    const to = Math.max(0, Math.min(this.bench().length - 1, i + (e.key === 'ArrowDown' ? 1 : -1)));
    this.host.nativeElement.querySelector<HTMLElement>(`[data-row="${to}"]`)?.focus();
  }

  protected padHints() { return '▲ ▼ Choose · A Bring him on · B Keep him on'; }
  protected main() {
    const p = this.bench()[this.at()];
    if (p) this.ref.close(p.playerId);
  }
}

// ------------------------------------------------------------------------------- instructions

export interface InstructionsData {
  instructions: Instructions;
  /** Called on each change; the match plays it from the next minute. */
  set: (key: InstructionKey, value: number) => void;
}

const ROWS: { key: InstructionKey; title: string }[] = [
  { key: 'mentality', title: 'Mentality' }, { key: 'pressing', title: 'Pressing' }, { key: 'line', title: 'Defensive line' },
  { key: 'tempo', title: 'Tempo' }, { key: 'width', title: 'Width' }, { key: 'passing', title: 'Passing' },
];

/** The instructions while the match is played: one row each, ▲ ▼ between them and ◀ ▶ to change one. */
@Component({
  selector: 'fl-instructions-dialog',
  imports: [MatDialogModule],
  template: `
    <div class="pop">
      <div><span class="k">The match</span><h2>Instructions</h2><p class="sub">A change plays from the next minute.</p></div>
      <div class="rows">
        @for (r of rows; track r.key; let i = $index) {
          <button class="row" type="button" [attr.data-row]="i" (keydown)="key($event, i, r.key)" (click)="change(r.key, 1)">
            <b>{{ r.title }}</b>
            <span class="val"><i>◀</i>{{ choices[r.key][now()[r.key]] }}<i>▶</i></span>
            <span class="dots">@for (c of choices[r.key]; track $index) { <u [class.on]="$index === now()[r.key]"></u> }</span>
          </button>
        }
      </div>
      <div class="buttons">
        <span class="muted">▲ ▼ choose · ◀ ▶ change</span>
        <button class="btn primary" type="button" (click)="ref.close()"><kbd>B</kbd>Done</button>
      </div>
    </div>
  `,
  styles: POPUP_STYLES + `
    .buttons { align-items: center; } .buttons .muted { margin-right: auto; color: var(--faint); font-size: 13px; }
    .rows { display: flex; flex-direction: column; gap: 7px; }
    .row { display: grid; grid-template-columns: 170px 1fr 90px; align-items: center; gap: 14px; height: 54px; padding: 0 18px; border-radius: 12px;
      background: var(--inset); border: 1px solid var(--line); color: var(--text); font: inherit; text-align: left; cursor: pointer; }
    .row:focus { outline: none; border-color: var(--accent); background: rgba(245, 184, 61, .08); }
    .row b { font: 700 17px var(--heading); }
    .val { display: flex; align-items: center; justify-content: center; gap: 16px; font: 700 20px var(--heading); color: var(--accent); }
    .val i { font-style: normal; color: var(--faint); font-size: 14px; }
    .dots { display: flex; gap: 5px; justify-content: flex-end; }
    .dots u { width: 9px; height: 9px; border-radius: 50%; background: rgba(255, 255, 255, .12); }
    .dots u.on { background: var(--accent); }
  `,
})
export class InstructionsDialog extends PadDialog {
  protected readonly d = inject<InstructionsData>(MAT_DIALOG_DATA);
  protected readonly ref = inject(MatDialogRef<InstructionsDialog>);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly rows = ROWS;
  protected readonly choices = INSTRUCTION_CHOICES;
  protected readonly now = signal<Instructions>({ ...this.d.instructions });

  constructor() {
    super();
    padFocus('[data-row="0"]', { root: this.host.nativeElement, take: true });
  }

  protected change(key: InstructionKey, by: number) {
    const n = this.choices[key].length;
    const v = Math.max(0, Math.min(n - 1, this.now()[key] + by));
    if (v === this.now()[key]) return;
    this.now.update(x => ({ ...x, [key]: v }));
    this.d.set(key, v);
  }

  protected key(e: KeyboardEvent, i: number, k: InstructionKey) {
    if (e.key === 'ArrowLeft' || e.key === 'ArrowRight') {
      e.preventDefault();
      this.change(k, e.key === 'ArrowRight' ? 1 : -1);
    } else if (e.key === 'ArrowUp' || e.key === 'ArrowDown') {
      e.preventDefault();
      const to = Math.max(0, Math.min(this.rows.length - 1, i + (e.key === 'ArrowDown' ? 1 : -1)));
      this.host.nativeElement.querySelector<HTMLElement>(`[data-row="${to}"]`)?.focus();
    }
  }

  protected padHints() { return '▲ ▼ Choose · ◀ ▶ Change · B Done'; }
  protected main() { this.ref.close(); }
}
