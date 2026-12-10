import { Component, inject } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule } from '@angular/material/dialog';

/** What a confirm asks and what the button that does it says. */
export interface ConfirmData {
  title: string;
  /** The sentence under the title: what will happen, in full, before it happens. */
  text: string;
  /** The button that goes through with it: "Release him", "Reject the bid". */
  confirm: string;
  /** The way out, when "Cancel" is not the plainest word for it. */
  cancel?: string;
  /** Red for anything that loses you a player or a deal. */
  danger?: boolean;
}

/**
 * One question, two buttons. It replaces the press-the-button-twice confirms that used to sit in
 * the player's card, where a second press of a button that had changed under the cursor was the
 * only thing between you and releasing a player.
 */
@Component({
  selector: 'fl-confirm-dialog',
  imports: [MatButtonModule, MatDialogModule],
  template: `
    <h2 mat-dialog-title>{{ data.title }}</h2>
    <mat-dialog-content><p class="body">{{ data.text }}</p></mat-dialog-content>
    <mat-dialog-actions align="end">
      <button matButton [mat-dialog-close]="false">{{ data.cancel ?? 'Cancel' }}</button>
      <button matButton="filled" [class.danger-button]="data.danger" [mat-dialog-close]="true" cdkFocusInitial>
        {{ data.confirm }}</button>
    </mat-dialog-actions>
  `,
  styles: `.body { margin: 0 0 6px; white-space: pre-line; }`,
})
export class ConfirmDialog {
  protected readonly data = inject<ConfirmData>(MAT_DIALOG_DATA);
}
