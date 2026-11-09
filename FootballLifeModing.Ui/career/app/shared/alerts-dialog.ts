import { Component, inject } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { Router } from '@angular/router';
import { day } from '../core/format';
import { followLabel, followMessage } from '../core/message-link';
import { Message } from '../core/models';

/**
 * The warnings the career stopped for, put in front of you instead of left in the inbox to be
 * found a month later: a contract about to run out, a bid to answer, a player hurt while the
 * world played on, the board losing patience, a club offering you a job. Closing it counts as
 * having seen them; one that points somewhere can be acted on from here.
 *
 * It is an ordinary Material dialog, so the pad already works with it: A presses the focused
 * button and B closes it (@ui/core/pad, back).
 */
@Component({
  selector: 'fl-alerts-dialog',
  imports: [MatButtonModule, MatDialogModule],
  template: `
    <h2 mat-dialog-title>{{ alerts.length === 1 ? alerts[0].subject : alerts.length + ' things want you' }}</h2>
    <mat-dialog-content>
      @for (a of alerts; track a.id) {
        <article class="alert">
          @if (alerts.length > 1) { <h3>{{ a.subject }}</h3> }
          <p class="when">{{ day(a.date) }}</p>
          <p class="body">{{ a.body }}</p>
          @if (label(a); as go) { <button matButton="tonal" (click)="follow(a)">{{ go }}</button> }
        </article>
      }
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button matButton="filled" mat-dialog-close cdkFocusInitial>Got it</button>
    </mat-dialog-actions>
  `,
  styles: `
    .alert + .alert { margin-top: 18px; padding-top: 18px; border-top: 1px solid var(--line); }
    .alert h3 { margin: 0; font-size: 15px; font-weight: 600; }
    .when { margin: 2px 0 8px; font-size: 12px; color: var(--faint); }
    .body { margin: 0 0 10px; white-space: pre-line; }
  `,
})
export class AlertsDialog {
  private readonly router = inject(Router);
  private readonly ref = inject(MatDialogRef<AlertsDialog>);
  protected readonly alerts = inject<Message[]>(MAT_DIALOG_DATA);
  protected readonly day = day;
  protected readonly label = followLabel;

  protected follow(m: Message) {
    this.ref.close();
    followMessage(this.router, m);
  }
}
