import { Component, input } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { RouterLink } from '@angular/router';

/**
 * What a club's screen shows while you are between jobs. The club you were last at goes on
 * without you — its players, its money and its staff are somebody else's to look after now — so
 * there is nothing of yours on these screens until a club takes you on.
 */
@Component({
  selector: 'fl-between-jobs',
  imports: [MatButtonModule, RouterLink],
  template: `
    <section class="panel between-jobs">
      <p class="empty-state">{{ what() }} is a club's work, and you are between jobs.</p>
      <div class="actions"><button matButton="filled" routerLink="/jobs">Look for a job</button></div>
    </section>
  `,
  styles: `
    .between-jobs { display: grid; align-content: center; justify-items: center; gap: 14px; padding: 48px 24px; }
    .between-jobs .empty-state { margin: 0; text-align: center; }
  `,
})
export class BetweenJobs {
  /** What the screen would have been: "Picking a side", "Signing players", "A squad". */
  readonly what = input('This');
}
