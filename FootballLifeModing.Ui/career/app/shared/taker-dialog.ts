import { Component, computed, inject, signal } from '@angular/core';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { Notify } from '@ui/core/notify';
import { CareerApi } from '../core/career-api';
import { Tactics, TakerChoice, TakerJob } from '../core/models';
import { PadDialog } from './pad-dialog';

export interface TakerData {
  job: TakerJob;
  side?: 'club' | 'nation';
}

/**
 * Who has a job — the armband, the penalties, the free kicks, the corners — as a popup over the
 * tactics screen (design canvas 63–64). The eleven, best for the job first, with the numbers it is
 * judged by; the first row leaves it to whoever is best on the pitch at the time. ▲ ▼ move, A names
 * the man the focus is on, B closes with nothing changed.
 */
@Component({
  selector: 'fl-taker',
  imports: [MatDialogModule],
  template: `
    @if (c(); as c) {
      <div class="pop">
        <div class="top">
          <div>
            <span class="k">{{ c.job === 'captain' ? 'Captain' : 'Set pieces' }}</span>
            <h2>{{ c.job === 'captain' ? 'Who wears the armband' : c.title }}</h2>
          </div>
          <p class="note">{{ lede() }}</p>
        </div>

        <div class="body">
          <div class="list">
            <div class="row head">
              <span></span><span>Pos</span><span>Player</span>
              @for (col of c.columns; track col) { <span class="r">{{ col }}</span> }
              <span></span>
            </div>
            <button type="button" class="row" data-row="0" (keydown)="key($event, 0)" (focus)="on.set(0)" (click)="name(null)">
              <i class="radio" [class.sel]="c.chosen === null"></i><span></span>
              <span class="nm">Auto · the best on the pitch at the time</span>
              @for (col of c.columns; track col) { <span class="r dim">—</span> }
              <span></span>
            </button>
            @for (m of c.eleven; track m.id; let i = $index) {
              <button type="button" class="row" [attr.data-row]="i + 1" (keydown)="key($event, i + 1)" (focus)="on.set(i + 1)" (click)="name(m.id)">
                <i class="radio" [class.sel]="m.chosen"></i>
                <span class="pos">{{ m.position }}</span>
                <span class="nm">{{ m.name }}</span>
                @for (v of m.values; track $index; let j = $index) {
                  <span class="r n" [class.yes]="isFlag(j) && v === 1">{{ show(j, v) }}</span>
                }
                <span class="tags">
                  @if (m.chosen) { <span class="tag gold">named</span> }
                  @else if (m.auto) { <span class="tag">{{ c.chosen === null ? 'has it' : 'auto would pick' }}</span> }
                </span>
              </button>
            }
          </div>

          <aside class="side">
            @if (c.job === 'captain') {
              <div class="say"><b>What the armband does</b>A captain with the Captaincy skill keeps the side steadier: legs and heads go a little later, and the fouls are a little less rash. Without the skill the armband is only an armband.</div>
              <div class="say"><b>Taking it off a man</b>He takes it badly, the worse the longer he has been at the club; the man you give it to is glad of it.</div>
            } @else if (compare(); as cmp) {
              <div class="say"><b>{{ cmp.title }}</b>
                @for (l of cmp.lines; track l.key) {
                  <span class="cmp"><span>{{ l.key }}</span><b class="n">{{ l.mine }}</b><span class="n dim">{{ l.theirs }}</span></span>
                }
              </div>
            }
            <div class="say"><b>While he is off</b>A man you name takes it while he is on the pitch. Off it, or not picked, it goes to the next best on it.</div>
          </aside>
        </div>

        <div class="buttons">
          <span class="hint">▲ ▼ who · A give it to him · B back, nothing changed</span>
        </div>
      </div>
    }
  `,
  styles: `
    :host { display: block; }
    .pop { padding: 22px 26px 20px; display: flex; flex-direction: column; gap: 10px; }
    .top { display: flex; align-items: flex-end; justify-content: space-between; gap: 20px; margin-bottom: 4px; }
    .k { font: 600 10.5px var(--body-font); letter-spacing: .14em; text-transform: uppercase; color: var(--accent); }
    h2 { margin: 4px 0 0; font: 800 30px/1 var(--heading); }
    .note { margin: 0; max-width: 520px; text-align: right; font-size: 13px; color: var(--muted); line-height: 1.45; }
    .body { display: grid; grid-template-columns: minmax(0, 1fr) 300px; gap: 14px; }
    .list { display: flex; flex-direction: column; gap: 2px; }
    .row { display: grid; grid-template-columns: 18px 40px minmax(0, 1fr) repeat(4, 76px) 112px; gap: 8px; align-items: center;
      height: 36px; padding: 0 10px; border: 1px solid transparent; border-radius: 10px; background: none; color: var(--text);
      font: inherit; font-size: 13px; text-align: left; cursor: pointer; }
    .row.head { height: 28px; cursor: default; font: 600 10.5px var(--body-font); letter-spacing: .12em; text-transform: uppercase; color: var(--faint);
      border-bottom: 1px solid var(--line); border-radius: 0; }
    .row:not(.head) { border-bottom-color: var(--row-line); }
    .row:focus { outline: none; border-color: var(--accent) !important; background: rgba(245, 184, 61, .1); box-shadow: none !important; }
    .r { text-align: right; }
    .n { font: 700 14px var(--heading); }
    .dim { color: var(--faint); }
    .yes { color: var(--good); }
    .pos { font: 700 10.5px var(--body-font); letter-spacing: .06em; color: var(--muted); }
    .nm { font-weight: 600; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .radio { width: 16px; height: 16px; border-radius: 50%; border: 1.5px solid var(--line-strong); }
    .radio.sel { border: 5px solid var(--accent); }
    .tags { text-align: right; }
    .tag { display: inline-block; padding: 1px 9px; border-radius: 999px; border: 1px solid var(--line); background: var(--fill); color: var(--muted); font: 600 11px var(--body-font); }
    .tag.gold { background: linear-gradient(180deg, var(--accent-2), var(--accent-lip)); color: var(--accent-ink); border-color: transparent; }
    .side { display: flex; flex-direction: column; gap: 10px; }
    .say { border-radius: 12px; background: var(--inset); border: 1px solid var(--line); padding: 10px 13px; font-size: 13px; color: var(--muted); line-height: 1.45; }
    .say > b { display: block; font: 600 10.5px var(--body-font); letter-spacing: .16em; text-transform: uppercase; color: #8cc4ff; margin-bottom: 4px; }
    .cmp { display: grid; grid-template-columns: 1fr 44px 44px; gap: 8px; align-items: baseline; }
    .cmp b { text-align: right; } .cmp .dim { text-align: right; }
    .buttons { display: flex; align-items: center; justify-content: space-between; padding-top: 12px; border-top: 1px solid var(--line); }
    .hint { color: var(--faint); font-size: 12.5px; }
  `,
})
export class TakerDialog extends PadDialog {
  private readonly api = inject(CareerApi);
  private readonly notify = inject(Notify);
  private readonly ref = inject(MatDialogRef<TakerDialog, Tactics | undefined>);
  private readonly data = inject<TakerData>(MAT_DIALOG_DATA);

  protected readonly c = signal<TakerChoice | null>(null);
  /** The row the focus is on: 0 is Auto, then the eleven. */
  protected readonly on = signal(0);

  protected readonly lede = computed(() => {
    const c = this.c();
    if (!c) return '';
    const named = c.eleven.find(e => e.chosen);
    const auto = c.eleven.find(e => e.auto);
    const now = named ? `${named.name}, named by you` : auto ? `${auto.name}, the best on the pitch` : 'nobody';
    return c.job === 'captain'
      ? `Wearing it now: ${now}. When he comes off, ${c.next ?? 'the next best'} takes it.`
      : `Taking them now: ${now}.${named && auto && auto.id !== named.id ? ` Auto would give them to ${auto.name}.` : ''}`;
  });

  /** The man the focus is on against the one the job falls to without you. */
  protected readonly compare = computed(() => {
    const c = this.c();
    const i = this.on();
    if (!c || i === 0) return null;
    const mine = c.eleven[i - 1];
    const auto = c.eleven.find(e => e.auto);
    if (!mine || !auto || auto.id === mine.id) return { title: `${mine?.name ?? ''} is the best for it`, lines: [] };
    return {
      title: `${surname(mine.name)} against ${surname(auto.name)}`,
      lines: c.columns.map((key, j) => ({ key, mine: this.show(j, mine.values[j]), theirs: this.show(j, auto.values[j]) })),
    };
  });

  constructor() {
    super();
    void this.notify.guard(async () => {
      const c = await this.api.takerChoice(this.data.job, this.data.side);
      this.c.set(c);
      // the focus starts on the man who has it now
      const at = c.chosen === null ? 0 : c.eleven.findIndex(e => e.chosen) + 1;
      setTimeout(() => this.focus(Math.max(0, at)), 40);
    });
  }

  protected padHints() { return '▲ ▼ Who · A Give it to him · B Back'; }

  protected main() {
    this.ref.close();
  }

  /** The captain's first column is the skill, a yes or no; the rest are numbers. */
  protected isFlag(j: number) { return this.c()?.job === 'captain' && j === 0; }

  protected show(j: number, v: number): string {
    if (this.isFlag(j)) return v === 1 ? '✓' : '—';
    return String(v);
  }

  protected key(e: KeyboardEvent, i: number) {
    if (e.key !== 'ArrowUp' && e.key !== 'ArrowDown') return;
    e.preventDefault();
    const n = (this.c()?.eleven.length ?? 0) + 1;
    this.focus((i + (e.key === 'ArrowDown' ? 1 : -1) + n) % n);
  }

  private focus(i: number) {
    document.querySelector<HTMLElement>(`fl-taker .row[data-row="${i}"]`)?.focus();
  }

  protected name(playerId: number | null) {
    void this.notify.guard(async () => {
      const t = await this.api.setTaker(this.data.job, playerId, this.data.side);
      this.ref.close(t);
    });
  }
}

function surname(name: string): string {
  return name.split(' ').pop() ?? name;
}
