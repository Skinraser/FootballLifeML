import { Directive, OnDestroy, inject } from '@angular/core';
import { Page, PageActions } from '@ui/core/page';

/**
 * A popup made for the pad: while it is open, X and Y are its own buttons rather than the screen's
 * behind it, and the hint bar says what they do. B closes it (the dialog's own Escape); A presses
 * whatever has the focus. Closing gives the screen its buttons back.
 */
@Directive()
export abstract class PadDialog implements OnDestroy {
  private readonly page = inject(Page);
  private readonly before: PageActions = this.page.actions();
  private mine: PageActions | null = null;

  /** "A Choose · B Cancel · X List him": what the hint bar shows while the popup is open. */
  protected abstract padHints(): string;
  /** X: the popup's main thing. */
  protected abstract main(): void;
  /** Y: its second thing, when it has one. */
  protected second?: () => void;
  /** LT / RT inside the popup; without one they go to the focused control (PageUp / PageDown), never to the screen's tabs behind. */
  protected padTab?: (step: number) => boolean;

  constructor() {
    queueMicrotask(() => this.claim());
  }

  /** Takes the buttons, and again after a change that alters what the hints say. */
  protected claim() {
    this.mine = {
      ...this.before,
      save: () => this.main(),
      secondary: this.second ? () => this.second!() : undefined,
      view: undefined,
      tab: step => this.padTab?.(step) ?? false,
      dialogHints: this.padHints(),
    };
    this.page.set(this.mine);
  }

  ngOnDestroy() {
    if (this.mine && this.page.actions() === this.mine) this.page.set(this.before);
  }
}
