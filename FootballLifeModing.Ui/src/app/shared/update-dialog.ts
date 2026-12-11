import { Component, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { UpdateStatus, Updates } from '../core/updates';

/**
 * A new version is downloaded: restart into it now, or later — it is then installed when the app
 * is closed. One question, two buttons; A restarts (it has the focus), B is Later.
 */
@Component({
  selector: 'fl-update-dialog',
  imports: [MatButtonModule, MatDialogModule],
  template: `
    <h2 mat-dialog-title>Update ready</h2>
    <mat-dialog-content>
      <p class="versions"><b>{{ data.version }}</b> <span>replaces {{ data.current }}</span></p>
      @if (changes.length) {
        <ul class="changes">
          @for (c of changes; track $index) { <li>{{ c }}</li> }
        </ul>
      }
      <p class="note">
        @if (applying()) { Installing… the app closes and opens again in a moment. }
        @else { Restarting closes the app and opens it again on the new version. Later installs it when you close the app. }
      </p>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button matButton [mat-dialog-close]="false" [disabled]="applying()">Later</button>
      <button matButton="filled" (click)="restart()" [disabled]="applying()" cdkFocusInitial>Update and restart</button>
    </mat-dialog-actions>
  `,
  styles: `
    .versions { margin: 0 0 10px; b { font-size: 18px; } span { color: var(--muted); margin-left: 6px; } }
    .changes { margin: 0 0 12px; padding-left: 18px; max-height: 40vh; overflow: auto; li { margin: 2px 0; } }
    .note { margin: 0; color: var(--muted); font-size: 13px; }
  `,
})
export class UpdateDialog {
  protected readonly data = inject<UpdateStatus>(MAT_DIALOG_DATA);
  private readonly ref = inject(MatDialogRef<UpdateDialog, boolean>);
  private readonly updates = inject(Updates);
  protected readonly applying = signal(false);

  /** The release notes are the commits since the version before, one "- subject" a line. */
  protected readonly changes = (this.data.notes ?? '').split('\n')
    .map(l => l.replace(/^\s*[-*]\s*/, '').trim())
    .filter(l => l && !l.startsWith('#'));

  protected async restart() {
    this.applying.set(true);
    try {
      await this.updates.apply();
    } catch {
      this.applying.set(false);
      this.ref.close(false);
    }
  }
}
