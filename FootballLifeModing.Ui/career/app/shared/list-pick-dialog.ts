import { Component, ElementRef, computed, inject, signal } from '@angular/core';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { PadDialog } from './pad-dialog';
import { padFocus } from './pad-list';
import { POPUP_STYLES } from './squad-dialogs';

export interface ListPickData<T> {
  title: string;
  /** What the list is picked from: "in UEFA". */
  sub?: string;
  options: { key: T; label: string }[];
  /** Several may be ticked (countries); else one is picked and the popup closes. */
  multi: boolean;
  picked: T[];
  /** The single list's "Any", picked as null. */
  anyLabel?: string;
}

/**
 * A long list to pick from (countries, leagues, skills), in a popup of two columns instead of a
 * scroll of buttons beside other filters. The D-pad moves, A ticks (or picks and closes a list of
 * one answer), X is done, Y clears; LT / RT jump a letter. Closes with what is picked, or nothing
 * when left with B.
 */
@Component({
  selector: 'fl-list-pick-dialog',
  imports: [MatDialogModule],
  template: `
    <div class="pop">
      <div class="head"><h2>{{ d.title }}</h2><span class="sub">{{ d.sub ?? '' }}{{ d.multi && picked().length ? ' · ' + picked().length + ' picked' : '' }}</span></div>
      @if (letters().length > 6) {
        <div class="letters">
          @for (l of letters(); track l) { <span [class.on]="l === letter()">{{ l }}</span> }
        </div>
      }
      <div class="grid">
        @if (!d.multi) {
          <button type="button" class="opt" data-opt="-1" [class.on]="!picked().length" (keydown)="nav($event, -1)" (focus)="at(-1)" (click)="choose(null)">
            <i>{{ !picked().length ? '✓' : '' }}</i>{{ d.anyLabel ?? 'Any' }}</button>
        }
        @for (o of d.options; track $index; let i = $index) {
          <button type="button" class="opt" [attr.data-opt]="i" [class.on]="isOn(o.key)" (keydown)="nav($event, i)" (focus)="at(i)" (click)="choose(o.key)">
            <i>{{ isOn(o.key) ? '✓' : '' }}</i>{{ o.label }}</button>
        }
      </div>
      <div class="buttons">
        <span class="muted">{{ d.multi ? 'A tick · LT / RT a letter at a time' : 'A pick · LT / RT a letter at a time' }}</span>
        @if (d.multi) {
          <button class="btn" type="button" (click)="clear()"><kbd>Y</kbd>Clear</button>
          <button class="btn primary" type="button" (click)="main()"><kbd>X</kbd>Done</button>
        } @else {
          <button class="btn" type="button" (click)="ref.close()"><kbd>B</kbd>Cancel</button>
        }
      </div>
    </div>
  `,
  styles: POPUP_STYLES + `
    .head { display: flex; align-items: baseline; gap: 14px; }
    .letters { display: flex; flex-wrap: wrap; gap: 5px; }
    .letters span { min-width: 26px; padding: 2px 6px; border-radius: 6px; text-align: center; background: var(--panel-3); color: var(--muted); font: 700 12px var(--body-font); }
    .letters span.on { background: var(--accent); color: var(--accent-ink); }
    .grid { display: grid; grid-template-columns: 1fr 1fr; gap: 6px; max-height: 54vh; overflow: auto; padding: 3px; margin: -3px; }
    .opt { display: flex; align-items: center; gap: 12px; padding: 9px 12px; border-radius: 10px; background: var(--inset); border: 1px solid var(--line);
      color: var(--muted); font: 600 15px var(--body-font); text-align: left; cursor: pointer; }
    .opt i { width: 22px; height: 22px; flex: none; border-radius: 50%; display: inline-grid; place-items: center; font-style: normal; font-size: 12px;
      background: var(--fill); color: transparent; }
    .opt.on { color: var(--text); }
    .opt.on i { background: var(--good-soft); color: var(--good); }
    .opt:focus, .opt:hover { outline: none; border-color: var(--accent); background: rgba(245, 184, 61, .1); }
    .buttons { align-items: center; }
    .buttons .muted { margin-right: auto; color: var(--faint); font-size: 13px; }
  `,
})
export class ListPickDialog<T> extends PadDialog {
  protected readonly d = inject<ListPickData<T>>(MAT_DIALOG_DATA);
  protected readonly ref = inject(MatDialogRef<ListPickDialog<T>, T[] | undefined>);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly picked = signal<T[]>([...this.d.picked]);
  private readonly focused = signal(0);
  protected readonly letters = computed(() => [...new Set(this.d.options.map(o => initial(o.label)))]);
  protected readonly letter = computed(() => initial(this.d.options[Math.max(0, this.focused())]?.label ?? ''));

  constructor() {
    super();
    const first = this.d.options.findIndex(o => this.d.picked.includes(o.key));
    padFocus(`[data-opt="${first >= 0 ? first : this.d.multi ? 0 : -1}"]`, { root: this.host.nativeElement, take: true });
  }

  protected override second? = this.d.multi ? () => this.clear() : undefined;
  protected override padTab? = (step: number) => { this.jump(step); return true; };

  protected padHints() { return this.d.multi ? 'A Tick · X Done · Y Clear · LT / RT Letter · B Cancel' : 'A Pick · LT / RT Letter · B Cancel'; }
  protected main() { this.ref.close(this.picked()); }

  protected isOn(k: T) { return this.picked().includes(k); }
  protected at(i: number) { this.focused.set(i); }
  protected clear() { this.picked.set([]); }

  protected choose(k: T | null) {
    if (!this.d.multi) { this.ref.close(k === null ? [] : [k]); return; }
    if (k === null) return;
    this.picked.update(p => p.includes(k) ? p.filter(x => x !== k) : [...p, k]);
  }

  /** The keyboard's arrows through the two columns (the pad moves by where things are). */
  protected nav(e: KeyboardEvent, i: number) {
    const step = e.key === 'ArrowLeft' ? -1 : e.key === 'ArrowRight' ? 1 : e.key === 'ArrowUp' ? -2 : e.key === 'ArrowDown' ? 2 : 0;
    if (e.key === 'PageUp' || e.key === 'PageDown') { e.preventDefault(); this.jump(e.key === 'PageDown' ? 1 : -1); return; }
    if (!step) return;
    e.preventDefault();
    this.go(i + step);
  }

  /** LT / RT: the first entry of the letter before or after. */
  private jump(step: number) {
    const ls = this.letters();
    const here = ls.indexOf(this.letter());
    const to = ls[Math.max(0, Math.min(ls.length - 1, here + step))];
    this.go(this.d.options.findIndex(o => initial(o.label) === to));
  }

  private go(i: number) {
    const min = this.d.multi ? 0 : -1;
    const n = Math.max(min, Math.min(this.d.options.length - 1, i));
    const el = this.host.nativeElement.querySelector<HTMLElement>(`[data-opt="${n}"]`);
    el?.focus();
    el?.scrollIntoView({ block: 'nearest' });
  }
}

function initial(s: string) {
  return (s.normalize('NFD').replace(/[̀-ͯ]/g, '')[0] ?? '').toUpperCase();
}
