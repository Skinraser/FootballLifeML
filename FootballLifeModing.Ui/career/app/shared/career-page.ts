import { Directive, OnDestroy, effect, inject, signal, untracked } from '@angular/core';
import { Notify } from '@ui/core/notify';
import { Page, PageActions } from '@ui/core/page';
import { CareerApi } from '../core/career-api';
import { CareerState } from '../core/career-state';

/**
 * What every career screen does: loads when it opens and again whenever the career moves on
 * (Continue, a result, a signing), and tells the shell its hints and tabs (LT / RT).
 */
@Directive()
export abstract class CareerPage implements OnDestroy {
  protected readonly api = inject(CareerApi);
  protected readonly state = inject(CareerState);
  protected readonly notify = inject(Notify);
  private readonly page = inject(Page);

  /** The screen's own tabs, switched with LT / RT; none by default. */
  protected readonly tabs: string[] = [];
  protected readonly tab = signal(0);
  protected readonly hints: string = '';

  private actions: PageActions = {};

  constructor() {
    effect(() => {
      this.state.version();
      if (!this.state.started()) return;
      untracked(() => void this.notify.guard(() => this.load()));
    });
    queueMicrotask(() => {
      this.actions = {
        hints: this.hints + (this.tabs.length && !this.hints.includes('LT / RT') ? ' · LT / RT Tabs' : ''),
        tab: step => this.tabStep(step),
        save: () => this.primary(),
        secondary: this.hasSecondary ? () => this.secondary() : undefined,
        view: this.hasThird ? () => this.third() : undefined,
      };
      this.page.set(this.actions);
    });
  }

  ngOnDestroy() {
    this.page.clear(this.actions);
  }

  /**
   * The hint bar again, for a screen whose buttons change with what it shows: Home on match day,
   * match day's two steps. The screen's own actions stay as they were.
   */
  protected setHints(hints: string) {
    queueMicrotask(() => {
      this.actions = { ...this.actions, hints };
      this.page.set(this.actions);
    });
  }

  protected abstract load(): Promise<void>;

  /** X: the screen's main action, if it has one. */
  protected primary() {}

  /** Y: the screen's second action; screens that have one say so (otherwise Y searches). */
  protected readonly hasSecondary: boolean = false;
  protected secondary() {}

  /** View: a third action, for the screens that have one (otherwise View goes to the sections). */
  protected readonly hasThird: boolean = false;
  protected third() {}

  /** LT / RT: the next or previous tab; false when the screen has none (they then page through lists). */
  protected tabStep(step: number): boolean {
    if (this.tabs.length === 0) return false;
    this.selectTab((this.tab() + step + this.tabs.length) % this.tabs.length);
    return true;
  }

  protected selectTab(i: number) {
    this.tab.set(i);
  }
}
