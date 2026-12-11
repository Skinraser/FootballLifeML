import { DecimalPipe } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { UpdateOffer, Updates } from '../core/updates';

/** Release notes as lines: "- subject" each, headings and blank lines dropped. */
function lines(notes: string | undefined) {
  return (notes ?? '').split('\n').map(l => l.replace(/^\s*[-*]\s*/, '').trim()).filter(l => l && !l.startsWith('#'));
}

/**
 * A new version of the app, a new world, or both, downloaded: restart into them now, or later —
 * they are then installed when the app is closed (the app) or opened next (the world). One
 * question, two buttons; A restarts (it has the focus), B is Later.
 */
@Component({
  selector: 'fl-update-dialog',
  imports: [DecimalPipe, MatButtonModule, MatDialogModule],
  template: `
    <h2 mat-dialog-title>Updates ready</h2>
    <mat-dialog-content>
      @if (data.app; as a) {
        <section>
          <p class="head"><b>App {{ a.version }}</b> <span>replaces {{ a.current }}</span></p>
          @if (appChanges.length) {
            <ul>@for (c of appChanges; track $index) { <li>{{ c }}</li> }</ul>
          }
        </section>
      }
      @if (data.world; as w) {
        <section>
          <p class="head"><b>World {{ w.version }}</b> <span>{{ w.installed ? 'replaces ' + w.installed : 'the published world' }}</span></p>
          @if (worldChanges.length) {
            <ul>@for (c of worldChanges; track $index) { <li>{{ c }}</li> }</ul>
          }
          @if (w.state === 'needs-app') {
            <p class="note">It needs the new app: it is downloaded once the app has restarted on it.</p>
          } @else {
            <p class="note">
              Careers take it at their own moments — a country's leagues when it settles its season, cups when no edition is being
              played — so nothing already under way changes. Your world now is kept as a snapshot.
              @if (w.localEdits) { <b class="warn">The {{ w.localEdits | number }} edits made on this device are replaced.</b> }
            </p>
          }
          @if (w.error) { <p class="warn">{{ w.error }}</p> }
        </section>
      }
      <p class="note">
        @if (applying()) { Installing… the app closes and opens again in a moment. }
        @else { Restarting closes the app and opens it again with the update. Later installs it when you next close or open the app. }
      </p>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button matButton [mat-dialog-close]="false" [disabled]="applying()">Later</button>
      <button matButton="filled" (click)="restart()" [disabled]="applying()" cdkFocusInitial>Update and restart</button>
    </mat-dialog-actions>
  `,
  styles: `
    section { margin: 0 0 14px; }
    .head { margin: 0 0 6px; b { font-size: 17px; } span { color: var(--muted); margin-left: 6px; } }
    ul { margin: 0 0 8px; padding-left: 18px; max-height: 26vh; overflow: auto; li { margin: 2px 0; } }
    .note { margin: 0; color: var(--muted); font-size: 13px; }
    .warn { display: block; margin-top: 6px; color: var(--warn, #f5b74e); font-size: 13px; }
  `,
})
export class UpdateDialog {
  protected readonly data = inject<UpdateOffer>(MAT_DIALOG_DATA);
  private readonly ref = inject(MatDialogRef<UpdateDialog, boolean>);
  private readonly updates = inject(Updates);
  protected readonly applying = signal(false);

  protected readonly appChanges = lines(this.data.app?.notes);
  protected readonly worldChanges = lines(this.data.world?.notes);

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
