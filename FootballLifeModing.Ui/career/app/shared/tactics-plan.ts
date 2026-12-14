import { Component, computed, inject, signal } from '@angular/core';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { CareerApi } from '../core/career-api';
import { Notify } from '@ui/core/notify';
import { ordinal } from '../core/format';
import { INSTRUCTION_CHOICES, InstructionKey, Instructions, Tactics } from '../core/models';
import { PadDialog } from './pad-dialog';

export interface TacticsPlanData {
  /** The side as the page has it; the dialog goes on from there and hands it back changed. */
  tactics: Tactics;
  /** Whose plan: the country you manage, or your club when left out. */
  side?: 'club' | 'nation';
}

/** A row of the plan: what it is called and the choices ◀ ▶ step through. */
interface Row { key: InstructionKey | 'formation' | 'counter'; title: string; choices: readonly string[]; colour: string }

/**
 * The plan: the shape you play and the way you play it, as a popup over the tactics screen
 * (docs/mockups/team-gamepad.html, screen 7). Every line is one row: ▲ ▼ move between them and
 * ◀ ▶ change the one you are on — no sliders to drag, nothing to type.
 *
 * Every change is saved as it is made, so closing is never a confirmation: the dialog closes with
 * the side as it now stands, for the page behind it.
 */
@Component({
  selector: 'fl-tactics-plan',
  imports: [MatDialogModule],
  template: `
    <div class="pop">
      <div class="top">
        <div>
          <span class="k">The plan</span>
          <h2>{{ t().formation }}</h2>
        </div>
        <p class="note">{{ note() }}</p>
      </div>

      @for (r of rows(); track r.key; let i = $index) {
        <button type="button" class="row" [attr.data-row]="i" (keydown)="key($event, i)" (focus)="on.set(i)" [class.on]="on() === i">
          <span class="title">{{ r.title }}</span>
          @if (r.key === 'formation') {
            <span class="forms">
              @for (f of t().formations; track f) {
                <span class="form" [class.sel]="f === t().formation" [class.cur]="f === data.tactics.formation && f !== t().formation" (click)="pick(r, $index, $event)">
                  <svg viewBox="0 0 56 70" aria-hidden="true">
                    <rect x="1" y="1" width="54" height="68" rx="4" />
                    <path d="M1 35h54" class="half" />
                    @for (d of shapeDots(f); track $index) { <circle [attr.cx]="d.x" [attr.cy]="d.y" r="2.8" /> }
                  </svg>
                  <span class="n">{{ f }}</span>
                  @if (t().drill?.[f]; as d) {
                    <span class="fam" [attr.aria-label]="d + '% drilled'"><i [style.width.%]="d" [style.background]="d >= 75 ? 'var(--good)' : d >= 40 ? 'var(--accent)' : 'var(--pink)'"></i></span>
                    <span class="pc">{{ d }}%</span>
                  }
                </span>
              }
            </span>
          } @else {
            <span class="seg" [style.--c]="r.colour">
              <i class="arrow">◀</i>
              @for (c of r.choices; track $index) {
                <span class="opt" [class.sel]="value(r) === $index" (click)="pick(r, $index, $event)">{{ c }}</span>
              }
              <i class="arrow">▶</i>
            </span>
          }
        </button>
      }

      <div class="buttons">
        <span class="hint">▲ ▼ choose a line · ◀ ▶ change it · saved as you go</span>
        <button class="btn primary" type="button" (click)="main()"><kbd>X</kbd>Done</button>
      </div>
    </div>
  `,
  styles: `
    :host { display: block; }
    .pop { padding: 22px 26px 20px; display: flex; flex-direction: column; gap: 8px; }
    .top { display: flex; align-items: flex-end; justify-content: space-between; gap: 20px; margin-bottom: 8px; }
    .k { font: 600 10.5px var(--body-font); letter-spacing: .14em; text-transform: uppercase; color: var(--faint); }
    h2 { margin: 4px 0 0; font: 800 34px/1 var(--heading); color: var(--accent); }
    .note { margin: 0; max-width: 460px; text-align: right; font-size: 13px; color: var(--muted); line-height: 1.45; }

    .row { display: grid; grid-template-columns: 150px 1fr; align-items: center; gap: 14px; padding: 9px 14px; border-radius: 13px;
      border: 1px solid var(--line); background: var(--inset); color: var(--text); font: inherit; text-align: left; cursor: default; }
    .row.on { border-color: var(--accent-line); background: rgba(245, 184, 61, .06); }
    .row:focus { outline: 2px solid var(--accent) !important; outline-offset: 1px; box-shadow: none !important; }
    .title { font: 700 16px var(--heading); color: var(--muted); }
    .row.on .title { color: var(--text); }

    .forms { display: flex; gap: 8px; overflow-x: auto; padding: 2px; }
    .form { flex: none; display: flex; flex-direction: column; align-items: center; gap: 4px; padding: 6px 8px 5px; border-radius: 10px;
      border: 1px solid transparent; cursor: pointer; }
    .form svg { width: 40px; height: 50px; }
    .form svg rect { fill: rgba(61, 217, 193, .06); stroke: rgba(255, 255, 255, .14); }
    .form svg .half { stroke: rgba(255, 255, 255, .1); }
    .form svg circle { fill: var(--muted); }
    .form .n { font-size: 12px; color: var(--muted); }
    .form.sel { background: rgba(245, 184, 61, .12); border-color: var(--accent-line); }
    .form.sel svg circle { fill: var(--accent); }
    .form.sel .n { color: var(--accent); font-weight: 700; }
    .form.cur { box-shadow: 0 0 0 2px var(--accent-line); }
    .fam { width: 44px; height: 4px; border-radius: 2px; background: rgba(255, 255, 255, .08); overflow: hidden; }
    .fam i { display: block; height: 100%; border-radius: 2px; }
    .pc { font: 700 11px var(--heading); color: var(--faint); }

    .seg { display: flex; align-items: center; gap: 6px; }
    .seg .arrow { font-style: normal; font-size: 13px; color: var(--faint); width: 22px; text-align: center; }
    .row.on .seg .arrow { color: var(--accent); }
    .opt { flex: 1; height: 38px; display: grid; place-items: center; border-radius: 9px; background: var(--fill); color: #9aa4b6;
      font: 600 13.5px var(--body-font); cursor: pointer; white-space: nowrap; padding: 0 8px; }
    .opt.sel { background: var(--c, var(--accent)); color: #0b0f19; font-weight: 700; }

    .buttons { display: flex; align-items: center; gap: 10px; justify-content: space-between; padding-top: 14px; margin-top: 6px; border-top: 1px solid var(--line); }
    .hint { color: var(--faint); font-size: 12.5px; }
    .btn { height: 50px; padding: 0 22px; border-radius: 13px; border: 1px solid var(--accent); background: var(--accent); color: var(--accent-ink);
      font: 700 17px var(--heading); cursor: pointer; display: inline-flex; align-items: center; gap: 10px; }
    .btn kbd { font: 800 12px var(--body-font); width: 22px; height: 22px; border-radius: 50%; display: inline-grid; place-items: center; background: rgba(0, 0, 0, .25); }
  `,
})
export class TacticsPlanDialog extends PadDialog {
  private readonly api = inject(CareerApi);
  private readonly notify = inject(Notify);
  private readonly ref = inject(MatDialogRef<TacticsPlanDialog, Tactics>);
  protected readonly data = inject<TacticsPlanData>(MAT_DIALOG_DATA);

  protected readonly t = signal<Tactics>(this.data.tactics);
  protected readonly on = signal(0);

  protected readonly rows = computed<Row[]>(() => [
    { key: 'formation', title: 'Formation', choices: this.t().formations, colour: 'var(--accent)' },
    { key: 'mentality', title: 'Mentality', choices: INSTRUCTION_CHOICES.mentality, colour: 'var(--accent)' },
    { key: 'pressing', title: 'Pressing', choices: INSTRUCTION_CHOICES.pressing, colour: '#FF6B7A' },
    { key: 'line', title: 'Defensive line', choices: INSTRUCTION_CHOICES.line, colour: '#8B7CFF' },
    { key: 'tempo', title: 'Tempo', choices: INSTRUCTION_CHOICES.tempo, colour: '#3DD9C1' },
    { key: 'width', title: 'Width', choices: INSTRUCTION_CHOICES.width, colour: '#5AA9FF' },
    { key: 'passing', title: 'Build-up', choices: INSTRUCTION_CHOICES.passing, colour: '#b3a8ff' },
    { key: 'counter', title: 'Counter-attack', choices: ['Off', 'On'], colour: 'var(--good)' },
  ]);

  /** What the shape you are playing comes to, in the words the pitch itself would use. */
  protected readonly note = computed(() => {
    const t = this.t();
    const back = t.slots.filter(s => ['CB', 'LB', 'RB'].includes(s.position)).length;
    const up = t.slots.filter(s => ['CF', 'SS', 'LWF', 'RWF'].includes(s.position)).length;
    const shape = `${back} at the back, ${up} ahead of the midfield`;
    const miss = t.slots.filter(s => !s.player).length;
    // how well they know it: a shape not learned costs the defenders and midfielders a little (MatchEngine.Unlearned)
    const d = t.drill?.[t.formation];
    const drilled = d == null ? '' : d >= 95 ? ' They know it by heart.'
      : ` ${d}% drilled: about ${((100 - d) * 0.04).toFixed(1)} off each defender and midfielder until it is learned, by playing it and training in it.`;
    return miss
      ? `${shape}. ${miss} place${miss === 1 ? '' : 's'} still empty — the engine fills them with whoever is left.`
      : this.data.side === 'nation'
        ? `${shape}. Strength ${t.strength}; ${ordinal(t.strengthRank)} in the world.`
        : `${shape}. Strength ${t.strength}, ${ordinal(t.strengthRank)} of ${t.clubs} in the league.${drilled}`;
  });

  constructor() {
    super();
    setTimeout(() => document.querySelector<HTMLElement>('fl-tactics-plan .row')?.focus(), 60);
  }

  protected padHints() { return '▲ ▼ Line · ◀ ▶ Change · B Close · X Done'; }

  protected main() {
    this.ref.close(this.t());
  }

  protected value(r: Row): number {
    const t = this.t();
    if (r.key === 'formation') return t.formations.indexOf(t.formation);
    if (r.key === 'counter') return t.instructions.counter ? 1 : 0;
    return t.instructions[r.key];
  }

  protected key(e: KeyboardEvent, i: number) {
    const rows = this.rows();
    if (e.key === 'ArrowUp' || e.key === 'ArrowDown') {
      e.preventDefault();
      const to = (i + (e.key === 'ArrowDown' ? 1 : -1) + rows.length) % rows.length;
      document.querySelector<HTMLElement>(`fl-tactics-plan .row[data-row="${to}"]`)?.focus();
      return;
    }
    if (e.key !== 'ArrowLeft' && e.key !== 'ArrowRight') return;
    e.preventDefault();
    const r = rows[i];
    const step = e.key === 'ArrowRight' ? 1 : -1;
    const n = r.choices.length;
    // a formation goes round; an instruction stops at its ends, as a slider would
    const next = r.key === 'formation' ? (this.value(r) + step + n) % n : Math.max(0, Math.min(n - 1, this.value(r) + step));
    if (next !== this.value(r)) this.choose(r, next);
  }

  protected pick(r: Row, i: number, e: Event) {
    e.stopPropagation();
    this.choose(r, i);
  }

  /** The shape a press shows at once; the saves go one after another, so quick presses land in order. */
  private queue: Promise<unknown> = Promise.resolve();

  private choose(r: Row, i: number) {
    const t = this.t();
    if (r.key === 'formation') {
      const f = t.formations[i];
      const players = t.slots.map(s => s.player?.id ?? null);
      this.t.set({ ...t, formation: f });
      setTimeout(() => document.querySelector('fl-tactics-plan .form.sel')?.scrollIntoView({ block: 'nearest', inline: 'nearest' }));
      this.save(() => this.api.setTactics(f, players, this.data.side));
      return;
    }
    const ins: Instructions = r.key === 'counter' ? { ...t.instructions, counter: i === 1 } : { ...t.instructions, [r.key]: i };
    this.t.set({ ...t, instructions: ins });
    this.save(() => this.api.setInstructions(ins, this.data.side));
  }

  private save(call: () => Promise<Tactics>) {
    this.queue = this.queue.then(() => this.notify.guard(async () => {
      const back = await call();
      // keep what is on screen if another press has already moved it on
      const now = this.t();
      this.t.set({ ...back, formation: now.formation, instructions: now.instructions });
    }));
  }

  /** The dots the little formation pictures are drawn from: the shape's own places. */
  protected shapeDots(name: string): { x: number; y: number }[] {
    const t = this.t();
    if (name === this.data.tactics.formation && name === t.formation) return t.slots.map(s => ({ x: 4 + (s.x / 100) * 48, y: 66 - (s.y / 100) * 62 }));
    // a shape not saved yet: read its rows from its name, which is what a name is for
    const rows = name.split('-').map(Number).filter(n => n > 0);
    const dots: { x: number; y: number }[] = [{ x: 28, y: 63 }];
    rows.forEach((count, row) => {
      const y = 54 - (row * 44) / Math.max(1, rows.length);
      for (let i = 0; i < count; i++) dots.push({ x: 8 + ((i + 0.5) * 40) / count, y });
    });
    return dots;
  }
}
