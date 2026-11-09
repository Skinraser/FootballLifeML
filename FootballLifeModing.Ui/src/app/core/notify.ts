import { Injectable, inject } from '@angular/core';
import { MatSnackBar } from '@angular/material/snack-bar';

/** Short messages at the bottom of the window: what was saved, or what went wrong. */
@Injectable({ providedIn: 'root' })
export class Notify {
  private readonly snack = inject(MatSnackBar);

  info(message: string) {
    this.snack.open(message, undefined, { duration: 3500 });
  }

  error(e: unknown) {
    this.snack.open(e instanceof Error ? e.message : String(e), 'OK', { duration: 8000, panelClass: 'snack-error' });
  }

  /** Runs some work and reports its error, if any; returns whether it worked. */
  async guard(work: () => Promise<unknown>): Promise<boolean> {
    try {
      await work();
      return true;
    } catch (e) {
      this.error(e);
      return false;
    }
  }
}
