import { Component, computed, input, model } from '@angular/core';

/**
 * A number changed with left and right rather than typed, which a pad cannot do: one press a
 * step, and up / down a bigger one where the stepper stands alone (an offer's fee) rather than in a
 * column of them, where up and down move between them. Steps are either even (`step`) or a ladder
 * of round figures (`values`), which is what money wants: €50k steps are nothing at €40m.
 */
@Component({
  selector: 'fl-stepper',
  template: `
    <button type="button" class="stepper" [class.big]="big()" [class.set]="value() !== null" (keydown)="key($event)">
      <span class="lbl">{{ label() }}</span>
      <span class="val">
        <i (click)="move(-1, $event)" aria-hidden="true">◀</i>
        <b>{{ shown() }}</b>
        <i (click)="move(1, $event)" aria-hidden="true">▶</i>
      </span>
    </button>
  `,
  styles: `
    :host { display: block; }
    .stepper { width: 100%; display: flex; align-items: center; justify-content: space-between; gap: 12px; padding: 10px 16px;
      border-radius: 12px; background: var(--inset); border: 1px solid var(--line); color: var(--text); font: inherit; cursor: pointer; text-align: left; }
    .lbl { color: var(--muted); font-size: 14px; }
    .val { display: flex; align-items: center; gap: 14px; }
    .val b { min-width: 70px; text-align: center; font: 700 24px/1 var(--heading); color: var(--faint); }
    .set .val b { color: var(--accent); }
    .val i { font-style: normal; font-size: 15px; color: var(--faint); padding: 4px; }
    .big { flex-direction: column; gap: 14px; padding: 26px 20px; border-color: var(--accent-line); background: transparent; }
    .big .lbl { font: 700 21px var(--heading); color: var(--muted); }
    .big .val { gap: 34px; }
    .big .val b { font: 800 78px/1 var(--heading); min-width: 260px; color: var(--accent); }
    .big .val i { font-size: 30px; width: 58px; height: 58px; border-radius: 50%; display: inline-flex; align-items: center; justify-content: center; background: var(--fill); }
  `,
})
export class Stepper {
  readonly label = input('');
  readonly value = model<number | null>(null);
  readonly min = input(0);
  readonly max = input(100);
  readonly step = input(1);
  readonly bigStep = input(5);
  /** A ladder of figures to step through instead of even steps. */
  readonly values = input<number[] | null>(null);
  /** Whether it can be left unset ("Any"), which is one step below the bottom. */
  readonly nullable = input(true);
  /** Where the first press up from "Any" lands, when the bottom would be a slow place to start. */
  readonly start = input<number | null>(null);
  readonly anyLabel = input('Any');
  readonly format = input<(v: number) => string>(v => String(v));
  /** Up and down take bigger steps: for a stepper on its own. */
  readonly big = input(false);
  /** Whether up and down take the bigger steps; by default a big stepper does. False leaves them to move between controls. */
  readonly jumps = input<boolean | null>(null);

  protected readonly shown = computed(() => {
    const v = this.value();
    return v === null ? this.anyLabel() : this.format()(v);
  });

  protected key(e: KeyboardEvent) {
    const dir = e.key === 'ArrowLeft' ? -1 : e.key === 'ArrowRight' ? 1 : 0;
    const big = (this.jumps() ?? this.big()) && (e.key === 'ArrowUp' || e.key === 'ArrowDown') ? (e.key === 'ArrowUp' ? 1 : -1) : 0;
    if (!dir && !big) return;
    e.preventDefault();
    e.stopPropagation();
    this.shift(dir || big, !!big);
  }

  protected move(dir: number, e: Event) {
    e.stopPropagation();
    this.shift(dir, false);
  }

  private shift(dir: number, far: boolean) {
    const v = this.value();
    const ladder = this.values();
    if (ladder?.length) {
      const at = v === null ? -1 : nearest(ladder, v);
      let next = at + dir * (far ? 3 : 1);
      if (v !== null && dir > 0 && ladder[at] < v) next = at + 1 + (far ? 2 : 0);
      if (next < 0) { if (this.nullable()) this.value.set(null); else this.value.set(ladder[0]); return; }
      this.value.set(ladder[Math.min(ladder.length - 1, next)]);
      return;
    }
    const size = far ? this.bigStep() : this.step();
    if (v === null) { if (dir > 0) this.value.set(this.start() ?? this.min()); return; }
    const next = v + dir * size;
    if (next < this.min()) { this.value.set(this.nullable() ? null : this.min()); return; }
    this.value.set(Math.min(this.max(), next));
  }
}

function nearest(ladder: number[], v: number) {
  let best = 0;
  for (let i = 0; i < ladder.length; i++) if (ladder[i] <= v) best = i;
  return best;
}

/** Round figures for money, from a few hundred a week to a hundred million. */
export function moneyLadder(from: number, to: number): number[] {
  const out: number[] = [];
  for (let mag = 100; mag <= 1e9; mag *= 10)
    for (const m of [1, 1.5, 2, 2.5, 3, 4, 5, 6, 7.5]) {
      const v = m * mag;
      if (v >= from && v <= to) out.push(v);
    }
  return out;
}

/** A sensible step for haggling over a figure: about a twentieth of it, rounded. */
export function stepFor(v: number): number {
  const raw = Math.max(1, v / 20);
  const mag = Math.pow(10, Math.floor(Math.log10(raw)));
  const m = raw / mag;
  return (m >= 5 ? 5 : m >= 2 ? 2 : 1) * mag;
}


/**
 * One of a few choices, changed in place with ◀ ▶ like a stepper (and A / a click for the next),
 * so a filter of three or four answers is one row rather than a row of buttons to walk along.
 */
@Component({
  selector: 'fl-choice',
  template: `
    <button type="button" class="stepper" [class.set]="value() !== first()" (keydown)="key($event)" (click)="shift(1)">
      <span class="lbl">{{ label() }}</span>
      <span class="val">
        <i (click)="move(-1, $event)" aria-hidden="true">◀</i>
        <b>{{ shown() }}</b>
        <i (click)="move(1, $event)" aria-hidden="true">▶</i>
      </span>
    </button>
  `,
  styles: `
    :host { display: block; }
    .stepper { width: 100%; display: flex; align-items: center; justify-content: space-between; gap: 12px; padding: 10px 16px;
      border-radius: 12px; background: var(--inset); border: 1px solid var(--line); color: var(--text); font: inherit; cursor: pointer; text-align: left; }
    .lbl { color: var(--muted); font-size: 14px; }
    .val { display: flex; align-items: center; gap: 14px; }
    .val b { min-width: 150px; text-align: center; font: 700 19px/1 var(--heading); color: var(--faint); }
    .set .val b { color: var(--accent); }
    .val i { font-style: normal; font-size: 15px; color: var(--faint); padding: 4px; }
  `,
})
export class ChoiceRow<T = unknown> {
  readonly label = input('');
  readonly options = input<{ key: T; label: string }[]>([]);
  readonly value = model<T>();

  protected readonly first = computed(() => this.options()[0]?.key);
  protected readonly shown = computed(() => this.options().find(o => o.key === this.value())?.label ?? this.options()[0]?.label ?? '');

  protected key(e: KeyboardEvent) {
    const dir = e.key === 'ArrowLeft' ? -1 : e.key === 'ArrowRight' ? 1 : 0;
    if (!dir) return;
    e.preventDefault();
    e.stopPropagation();
    this.shift(dir);
  }

  protected move(dir: number, e: Event) {
    e.stopPropagation();
    this.shift(dir);
  }

  protected shift(dir: number) {
    const o = this.options();
    if (!o.length) return;
    const at = Math.max(0, o.findIndex(x => x.key === this.value()));
    this.value.set(o[(at + dir + o.length) % o.length].key);
  }
}
