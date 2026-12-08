import { Injectable, signal } from '@angular/core';

/** What the open page does with the global buttons. Pages set it when they open and clear it when they close. */
export interface PageActions {
  /** X / Start / Ctrl+S */
  save?: () => void;
  /** Y: the page's second action; when it has none, Y goes to the search box. */
  secondary?: () => void;
  /** LT / RT: switch the page's own tabs; false if it has none (then they page through lists). */
  tab?: (step: number) => boolean;
  /** The button hints the page adds to the hint bar. */
  hints?: string;
  /** View (the pad's small left button): the page's third action, when it has one; otherwise View goes to the sections. */
  view?: () => void;
  /** What the hint bar says while a popup of the page's is open, in place of "A Choose · B Close". */
  dialogHints?: string;
}

@Injectable({ providedIn: 'root' })
export class Page {
  readonly actions = signal<PageActions>({});

  set(actions: PageActions) {
    this.actions.set(actions);
  }

  clear(actions: PageActions) {
    if (this.actions() === actions) this.actions.set({});
  }
}
