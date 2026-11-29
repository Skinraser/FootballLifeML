import { Component, computed, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { CareerApi } from '../core/career-api';
import { ordinal } from '../core/format';
import { INSTRUCTION_CHOICES, INSTRUCTION_SHORT, InstructionKey, Instructions, Tactics } from '../core/models';

export interface TacticsPlanData {
  /** The side as the page has it; the dialog goes on from there and hands it back changed. */
  tactics: Tactics;
  /** Whose plan: the country you manage, or your club when left out. */
  side?: 'club' | 'nation';
}

/**
 * The plan: the shape you play and the way you play it. It is a room of its own rather than a
 * column beside the pitch, because the pitch and the men you can put on it are what the screen
 * is for — the shape and the instructions are decided now and then, and are in the way the rest
 * of the time.
 *
 * Every change is saved as it is made, so closing is never a confirmation: the dialog closes with
 * the side as it now stands, for the page behind it.
 */
@Component({
  selector: 'fl-tactics-plan',
  imports: [MatButtonModule, MatDialogModule],
  template: `
    <h2 mat-dialog-title>The plan</h2>
    <mat-dialog-content>
      @if (t(); as t) {
        <section>
          <span class="label">Formation</span>
          <div class="forms">
            @for (f of t.formations; track f) {
              <button [class.on]="f === t.formation" [attr.aria-pressed]="f === t.formation" (click)="formation(f)">
                <svg viewBox="0 0 56 70" aria-hidden="true">
                  <rect x="1" y="1" width="54" height="68" rx="4" />
                  <path d="M1 35h54" class="half" />
                  @for (d of shapeDots(f); track $index) { <circle [attr.cx]="d.x" [attr.cy]="d.y" r="2.6" /> }
                </svg>
                <span class="n">{{ f }}</span>
              </button>
            }
          </div>
          <p class="note">{{ note() }}</p>
        </section>

        <section>
          <span class="label">Instructions</span>
          <div class="mentality">
            <span class="muted">Mentality</span>
            <div class="five">
              @for (m of choices.mentality; track $index) {
                <button [class.on]="t.instructions.mentality === $index" (click)="set('mentality', $index)">{{ short.mentality[$index] }}</button>
              }
            </div>
          </div>
          @for (k of meters; track k) {
            <div class="slider">
              <div class="slider-head">
                <span class="muted">{{ titles[k] }}</span>
                <b [style.color]="meterColour(k)">{{ choices[k][t.instructions[k]] }}</b>
              </div>
              <div class="track" (click)="step(k, $event)">
                <i [style.width.%]="meterPct(k)" [style.background]="'linear-gradient(90deg, rgba(255,255,255,.1), ' + meterColour(k) + ')'"></i>
                <span class="knob" [style.left.%]="meterPct(k)"></span>
              </div>
            </div>
          }
          <div class="chips">
            @for (p of choices.passing; track $index) {
              <button class="chip" [class.on]="t.instructions.passing === $index" (click)="set('passing', $index)">{{ p }}</button>
            }
            <button class="chip" [class.on]="t.instructions.counter" (click)="toggleCounter()">Counter-attack</button>
          </div>
        </section>
      }
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button matButton="filled" (click)="close()" cdkFocusInitial>Done</button>
    </mat-dialog-actions>
  `,
  styles: `
    mat-dialog-content { display: flex; flex-direction: column; gap: 22px; }
    section { display: flex; flex-direction: column; gap: 10px; }
    .label { font: 700 11px var(--body-font); letter-spacing: .1em; text-transform: uppercase; color: var(--muted); }
    .muted { color: var(--faint); font-size: 12px; }
    .note { margin: 0; font-size: 12px; color: var(--muted); line-height: 1.5; }

    .forms { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 8px; }
    .forms button { padding: 10px 6px 8px; border-radius: 12px; cursor: pointer; background: rgba(255, 255, 255, .03);
      border: 1px solid var(--line); color: var(--text); display: flex; flex-direction: column; align-items: center; gap: 6px; }
    .forms button:hover { background: rgba(255, 255, 255, .06); }
    .forms button.on { background: rgba(245, 184, 61, .1); border-color: var(--accent-line); }
    .forms svg { width: 48px; height: 60px; }
    .forms svg rect { fill: rgba(61, 217, 193, .06); stroke: rgba(255, 255, 255, .12); }
    .forms svg .half { stroke: rgba(255, 255, 255, .1); }
    .forms svg circle { fill: var(--muted); }
    .forms button.on svg circle { fill: var(--accent); }
    .forms .n { font-size: 14px; }
    .forms button.on .n { color: var(--accent); }

    .mentality .five { display: grid; grid-template-columns: repeat(5, minmax(0, 1fr)); gap: 4px; margin-top: 8px; }
    .mentality button { height: 30px; border: 0; border-radius: 8px; cursor: pointer; font: 600 11px var(--body-font);
      background: var(--fill); color: #9aa4b6; }
    .mentality button.on { background: linear-gradient(180deg, var(--accent-2), var(--accent-lip)); color: var(--accent-ink); }

    .slider-head { display: flex; justify-content: space-between; font-size: 12px; margin-bottom: 7px; }
    .slider-head b { font-weight: 600; }
    .slider .track { position: relative; height: 6px; border-radius: 3px; background: rgba(255, 255, 255, .07); cursor: pointer; }
    .slider .track i { display: block; height: 6px; border-radius: 3px; }
    .slider .knob { position: absolute; top: -4px; width: 14px; height: 14px; margin-left: -7px; border-radius: 50%;
      background: #f5f7fa; box-shadow: 0 0 0 4px rgba(255, 255, 255, .08); }

    .chips { display: flex; gap: 6px; flex-wrap: wrap; }
    .chips .chip { border: 0; cursor: pointer; font-size: 12px; padding: 6px 10px; border-radius: 999px;
      background: rgba(139, 124, 255, .12); color: #b3a8ff; }
    .chips .chip.on { background: linear-gradient(180deg, var(--accent-2), var(--accent-lip)); color: var(--accent-ink); font-weight: 700; }
  `,
})
export class TacticsPlanDialog {
  private readonly api = inject(CareerApi);
  private readonly ref = inject(MatDialogRef<TacticsPlanDialog, Tactics>);
  private readonly data = inject<TacticsPlanData>(MAT_DIALOG_DATA);

  protected readonly t = signal<Tactics>(this.data.tactics);
  protected readonly choices = INSTRUCTION_CHOICES;
  protected readonly short = INSTRUCTION_SHORT;
  protected readonly meters: InstructionKey[] = ['pressing', 'width', 'line', 'tempo'];
  protected readonly titles: Record<InstructionKey, string> = {
    mentality: 'Mentality', pressing: 'Pressing', line: 'Defensive line', tempo: 'Tempo', width: 'Width', passing: 'Build-up',
  };

  /** What the shape you are playing comes to, in the words the pitch itself would use. */
  protected readonly note = computed(() => {
    const t = this.t();
    const back = t.slots.filter(s => ['CB', 'LB', 'RB'].includes(s.position)).length;
    const up = t.slots.filter(s => ['CF', 'SS', 'LWF', 'RWF'].includes(s.position)).length;
    const shape = `${back} at the back, ${up} ahead of the midfield`;
    const miss = t.slots.filter(s => !s.player).length;
    return miss
      ? `${shape}. ${miss} place${miss === 1 ? '' : 's'} still empty — the engine fills them with whoever is left.`
      : `${shape}. Strength ${t.strength}, ${ordinal(t.strengthRank)} of ${t.clubs} in the league.`;
  });

  /** The dots the little formation pictures are drawn from: the shape's own places. */
  protected shapeDots(name: string): { x: number; y: number }[] {
    const t = this.t();
    if (name === t.formation) return t.slots.map(s => ({ x: 4 + (s.x / 100) * 48, y: 66 - (s.y / 100) * 62 }));
    // a shape we are not playing: read its rows from its name, which is what a name is for
    const rows = name.split('-').map(Number).filter(n => n > 0);
    const dots: { x: number; y: number }[] = [{ x: 28, y: 63 }];
    rows.forEach((count, row) => {
      const y = 54 - (row * 44) / Math.max(1, rows.length);
      for (let i = 0; i < count; i++) dots.push({ x: 8 + ((i + 0.5) * 40) / count, y });
    });
    return dots;
  }

  protected meterPct(key: InstructionKey): number {
    const value = this.t().instructions[key] as number;
    const steps = this.choices[key].length - 1;
    return steps > 0 ? Math.round((value / steps) * 100) : 0;
  }

  protected meterColour(key: InstructionKey): string {
    return { pressing: '#FF6B7A', width: '#5AA9FF', line: '#8B7CFF', tempo: '#3DD9C1' }[key as string] ?? 'var(--accent)';
  }

  /** The bar is a row of steps: clicking it picks the step you clicked on. */
  protected async step(key: InstructionKey, event: MouseEvent) {
    const bar = event.currentTarget as HTMLElement;
    const share = (event.clientX - bar.getBoundingClientRect().left) / bar.offsetWidth;
    const steps = this.choices[key].length - 1;
    await this.set(key, Math.max(0, Math.min(steps, Math.round(share * steps))));
  }

  protected async formation(f: string) {
    const players = this.t().slots.map(s => s.player?.id ?? null);
    this.t.set(await this.api.setTactics(f, players, this.data.side));
  }

  protected async set(key: InstructionKey, value: number) {
    await this.instructions({ ...this.t().instructions, [key]: value });
  }

  protected async toggleCounter() {
    const i = this.t().instructions;
    await this.instructions({ ...i, counter: !i.counter });
  }

  private async instructions(i: Instructions) {
    this.t.set(await this.api.setInstructions(i, this.data.side));
  }

  protected close() {
    this.ref.close(this.t());
  }
}
