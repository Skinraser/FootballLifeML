import { MatDialog, MatDialogConfig } from '@angular/material/dialog';
import { ComponentType } from '@angular/cdk/portal';
import { ConfirmData, ConfirmDialog } from './confirm-dialog';

/**
 * How every career dialog is opened: the same scrim, which stops at the hint bar so the pad's
 * line stays readable, and the same panel class the stylesheet dresses (career.scss).
 */
export function openCareerDialog<T, D, R>(dialog: MatDialog, what: ComponentType<T>, data: D, config: MatDialogConfig = {}) {
  return dialog.open<T, D, R>(what, {
    data,
    width: 'min(640px, 88vw)',
    maxHeight: '82vh',
    autoFocus: 'first-tabbable',
    backdropClass: 'career-scrim',
    panelClass: 'career-dialog',
    ...config,
  });
}

/** Asks, and resolves to whether the answer was yes. */
export async function confirm(dialog: MatDialog, data: ConfirmData): Promise<boolean> {
  const ref = openCareerDialog<ConfirmDialog, ConfirmData, boolean>(dialog, ConfirmDialog, data, { width: 'min(460px, 88vw)' });
  return (await firstValue(ref.afterClosed())) === true;
}

/** The one value a dialog closes with, as a promise. */
export function firstValue<T>(o: { subscribe(fn: (v: T) => void): unknown }): Promise<T> {
  return new Promise<T>(resolve => o.subscribe(v => resolve(v)));
}
