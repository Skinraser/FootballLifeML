import { ScrollingModule, CdkVirtualScrollViewport } from '@angular/cdk/scrolling';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { Component, ElementRef, computed, effect, input, output, untracked, viewChild } from '@angular/core';
import { Crest } from './crest';

export interface Column<T> {
  label: string;
  value: (item: T) => string | number | boolean | null;
  /** CSS grid track, e.g. '1fr' or '64px'. */
  width?: string;
  align?: 'end' | 'center';
  /**
   * How the value is drawn: plain text (default), a coloured rating badge, a tick, quiet text, or
   * a state badge — a pill whose colour comes from the value itself, so one column can carry
   * several states.
   */
  kind?: 'text' | 'rating' | 'check' | 'muted' | 'strong' | 'badge';
  /** A crest, flag or league logo drawn before the value (data/badges, by our own id). */
  crest?: (item: T) => { kind: 'nations' | 'competitions' | 'clubs' | 'cups'; id: number | null; name: string };
}

/** The band class of a 40–99 rating: r90, r80, … r40. */
export function ratingClass(v: number) {
  return 'r' + Math.max(40, Math.min(90, Math.floor(v / 10) * 10));
}

/**
 * A long list (up to thousands of rows) that only draws what's on screen. Up / Down, Page Up /
 * Down, Home / End move the selection, and focus moves with it, so the pad and the keyboard
 * walk through it; Enter (A) on a row raises `open`. Given `openOnClick`, a single click opens a
 * row instead of selecting it. Only the selected row is a tab stop.
 * Given `ticked`, rows get a tick box (Space ticks the selected row) for acting on several.
 */
@Component({
  selector: 'app-data-list',
  imports: [ScrollingModule, MatCheckboxModule, Crest],
  template: `
    <div class="head" [style.grid-template-columns]="tracks()">
      @if (ticked(); as t) {
        <mat-checkbox class="tickbox" [checked]="allTicked()" [indeterminate]="someTicked() && !allTicked()"
                      [disabled]="items().length === 0" (change)="tickAll.emit($event.checked)" aria-label="Tick all shown" />
      }
      @for (c of columns(); track $index) { <span [class.end]="c.align === 'end'" [class.center]="c.align === 'center'">{{ c.label }}</span> }
    </div>
    <cdk-virtual-scroll-viewport itemSize="42" class="viewport" data-list (keydown)="key($event)">
      <div *cdkVirtualFor="let item of items(); let i = index; trackBy: trackBy" class="row"
           [class.selected]="idOf()(item) === selectedId()" [class.flagged]="flagged()(item)" [style.grid-template-columns]="tracks()"
           role="option" [attr.data-index]="i" [attr.tabindex]="tabStop(item, i) ? 0 : -1"
           [attr.data-mark]="mark()(item)" (click)="pick(item)" (dblclick)="open.emit(item)">
        @if (ticked(); as t) {
          <mat-checkbox class="tickbox" tabindex="-1" [checked]="t.has(idOf()(item))" (click)="$event.stopPropagation()"
                        (change)="tick.emit(item)" aria-label="Tick" />
        }
        @for (c of columns(); track $index) {
          <span class="cell" [class.end]="c.align === 'end'" [class.center]="c.align === 'center'" [class.muted]="c.kind === 'muted'" [class.strong]="c.kind === 'strong'">
            @if (c.crest; as crest) {
              <fl-crest [kind]="crest(item).kind" [id]="crest(item).id" [name]="crest(item).name" style="--crest-size: 24px; margin-right: 8px" />
            }
            @switch (c.kind) {
              @case ('rating') { <span class="rating" [class]="rating(c.value(item))">{{ c.value(item) }}</span> }
              @case ('check') { @if (c.value(item)) { <span class="tick">✓</span> } }
              @case ('badge') { <span class="badge" [attr.data-state]="slug(c.value(item))">{{ c.value(item) }}</span> }
              @default { {{ show(c.value(item)) }} }
            }
          </span>
        }
      </div>
    </cdk-virtual-scroll-viewport>
    @if (items().length === 0) { <p class="empty">{{ emptyText() }}</p> }
  `,
  styleUrl: './data-list.scss',
})
export class DataList<T> {
  readonly items = input.required<T[]>();
  readonly columns = input.required<Column<T>[]>();
  readonly idOf = input.required<(item: T) => number>();
  readonly selectedId = input<number | null>(null);
  readonly emptyText = input('Nothing here.');
  /** Rows drawn red: something is wrong with them. */
  readonly flagged = input<(item: T) => boolean>(() => false);
  /**
   * A band down a row's left edge, for the places of a table that lead somewhere: "1" to "5",
   * in the order the list's own legend names them, or null for a row that leads nowhere.
   */
  readonly mark = input<(item: T) => string | null>(() => null);
  /** The ticked rows' ids; null for a list without tick boxes. */
  readonly ticked = input<ReadonlySet<number> | null>(null);
  /** A single click opens the row, rather than only selecting it. The keyboard still needs Enter. */
  readonly openOnClick = input(false);
  readonly select = output<T>();
  readonly open = output<T>();
  /** A row's tick box was clicked, or Space pressed on it. */
  readonly tick = output<T>();
  /** The head's tick box: tick (true) or untick every row shown. */
  readonly tickAll = output<boolean>();

  private readonly viewport = viewChild.required(CdkVirtualScrollViewport);
  private readonly host = viewChild.required(CdkVirtualScrollViewport, { read: ElementRef });

  protected readonly tracks = computed(() => (this.ticked() ? '28px ' : '') + this.columns().map(c => c.width ?? 'minmax(96px, 1fr)').join(' '));
  protected readonly allTicked = computed(() => {
    const t = this.ticked();
    return !!t && this.items().length > 0 && this.items().every(i => t.has(this.idOf()(i)));
  });
  protected readonly someTicked = computed(() => {
    const t = this.ticked();
    return !!t && this.items().some(i => t.has(this.idOf()(i)));
  });
  protected readonly trackBy = (_: number, item: T) => this.idOf()(item);

  constructor() {
    // a new list (search, filter) starts at the top, or at the selected row if it's still there
    effect(() => {
      const items = this.items();
      const at = untracked(() => items.findIndex(i => this.idOf()(i) === this.selectedId()));
      queueMicrotask(() => this.viewport().scrollToIndex(Math.max(0, at - 2)));
    });
  }

  protected rating(v: string | number | boolean | null) {
    return 'rating ' + ratingClass(Number(v));
  }

  /** "Playing today" → "playing-today": the value's own class, so a badge colours itself. */
  protected slug(v: string | number | boolean | null) {
    return v === null || v === '' ? null : String(v).toLowerCase().replace(/[^a-z0-9]+/g, '-');
  }

  protected show(v: string | number | boolean | null) {
    return v === true ? '✓' : v === false || v === null ? '' : v;
  }

  protected tabStop(item: T, i: number) {
    const selected = this.selectedId();
    return selected === null ? i === 0 : this.idOf()(item) === selected;
  }

  protected pick(item: T) {
    // where a click opens the row, it does not also select it: a list that loads something for
    // the selected row would otherwise fetch it just as the page it opens is leaving
    if (this.openOnClick()) this.open.emit(item);
    else this.select.emit(item);
  }

  protected key(e: KeyboardEvent) {
    const items = this.items();
    if (items.length === 0) return;
    const at = Math.max(0, items.findIndex(i => this.idOf()(i) === this.selectedId()));
    const page = Math.max(1, Math.floor(this.viewport().getViewportSize() / 42) - 1);
    let next: number;
    switch (e.key) {
      case 'ArrowDown': next = at + 1; break;
      case 'ArrowUp': next = at - 1; break;
      case 'PageDown': next = at + page; break;
      case 'PageUp': next = at - page; break;
      case 'Home': next = 0; break;
      case 'End': next = items.length - 1; break;
      case 'Enter':
        this.open.emit(items[at]);
        e.preventDefault();
        return;
      case ' ':
        if (!this.ticked()) return;
        this.tick.emit(items[at]);
        e.preventDefault();
        return;
      default: return;
    }
    // at the ends, let the arrow leave the list (the pad moves focus on)
    if (next < 0 || next >= items.length) {
      if (e.key === 'ArrowDown' || e.key === 'ArrowUp') return;
      next = Math.min(items.length - 1, Math.max(0, next));
    }
    e.preventDefault();
    this.select.emit(items[next]);
    this.viewport().scrollToIndex(Math.max(0, next - 2));
    setTimeout(() => (this.host().nativeElement as HTMLElement).querySelector<HTMLElement>(`[data-index="${next}"]`)?.focus(), 30);
  }
}
