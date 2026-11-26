import { Injectable, computed, inject, signal } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { Router } from '@angular/router';
import { Notify } from '@ui/core/notify';
import { AlertsDialog } from '../shared/alerts-dialog';
import { CareerApi } from './career-api';
import { CareerInfo, ContinueResult } from './models';

/**
 * The career as the shell shows it (club, date, unread messages), and moving time on. Pages
 * reload when `version` changes, so after Continue every open screen shows the new day.
 */
@Injectable({ providedIn: 'root' })
export class CareerState {
  private readonly api = inject(CareerApi);
  private readonly notify = inject(Notify);
  private readonly router = inject(Router);
  private readonly dialog = inject(MatDialog);

  readonly info = signal<CareerInfo | null>(null);
  readonly started = computed(() => this.info()?.started ?? false);
  readonly version = signal(0);
  readonly busy = signal(false);
  /** The day a run to a day is heading for, while it runs; the calendar marks the days still to go. */
  readonly simulatingTo = signal<string | null>(null);

  async refresh() {
    await this.notify.guard(async () => this.info.set(await this.api.info()));
  }

  /** Something changed (a result, a signing): the shell and the open page load again. */
  async changed() {
    await this.refresh();
    this.version.update(v => v + 1);
    void this.showAlerts();
  }

  /** Whether a warning is on the screen, so a run of days doesn't stack one dialog on another. */
  private showing = false;

  /**
   * Puts whatever the career has warned about in front of you. The career raises these wherever
   * it happens — a day the world played through, your own match, a transfer window — so rather
   * than threading them through every answer, the screen asks for them after anything that moves
   * time on, and shows each one once (CareerGame.Alerts).
   */
  private async showAlerts() {
    if (this.showing) return;
    const alerts = await this.api.alerts().catch(() => []);
    if (alerts.length === 0) return;
    this.showing = true;
    const ref = this.dialog.open(AlertsDialog, {
      data: alerts,
      // wider than Material's default: 560px is right at a desk and under a third of the
      // window full-screen, where the type then reads small against everything around it
      width: 'min(680px, 86vw)',
      maxHeight: '72vh',
      autoFocus: 'first-tabbable',
      // the scrim stops at the hint bar, which keeps saying what the buttons do (career.scss)
      backdropClass: 'career-scrim',
      panelClass: 'career-dialog',
    });
    ref.afterClosed().subscribe(() => {
      this.showing = false;
      void this.notify.guard(async () => {
        await this.api.alertsSeen(alerts.map(a => a.id));
        await this.refresh();
      });
    });
  }

  async continue() {
    const info = this.info();
    if (!info?.started || this.busy()) return;
    this.busy.set(true);
    try {
      // a day at a time, the clock moved on after each so the calendar shows the days going by
      // rather than jumping to the next match day when it is all over. Only the clock, though:
      // bumping the version makes the open screen load everything it shows again — the home page
      // alone asks for the inbox, the fixtures, the tactics, the opposition and a dozen crests —
      // and doing that for every day of a run cost more than the football did. The days in
      // between are passed through; the one you stop on is the one worth drawing.
      let r = await this.api.continueStep();
      let played = r.simulated;
      for (let step = 0; r.more && step < 400; step++) {
        await this.refresh();
        void this.showAlerts();
        r = await this.api.continueStep();
        played += r.simulated;
      }
      this.notify.info(r.stopped === 'day' ? `${r.date}: ${played} matches played` : r.text);
      if (r.stopped === 'match') this.openMatchDay(r);
      // the season's end is a report worth reading rather than a line in a toast: the league's
      // own screen has the final table, who went up and down and what the season was worth
      else if (r.stopped === 'season-end') this.router.navigateByUrl('/competition');
    } catch (e) {
      this.notify.error(e);
      // the usual reason: your match is waiting
      if (e instanceof Error && e.message.includes('is today')) this.router.navigateByUrl('/fixtures');
    } finally {
      this.busy.set(false);
      await this.changed();
    }
  }

  /**
   * The career stopped because a match of yours is due: that match has a screen of its own, and
   * it is the one to open. Without the fixture the server named there is nothing to open, so the
   * fixture list stands in — it is where the match day is reached from by hand.
   */
  private openMatchDay(r: ContinueResult) {
    if (r.fixture) this.router.navigate(['/matchday'], { queryParams: { fixture: r.fixture } });
    else this.router.navigateByUrl('/fixtures');
  }

  /**
   * Runs the career on to a day you pick, simulating your matches on the way. The server is asked
   * for short pieces, about a day each, and the clock is moved on after each one, so the calendar
   * shows the days going by. Only the clock, as Continue does: drawing the open screen again
   * after every day cost the calendar a quarter of a second and a hundred kilobytes a day on top
   * of the football. The screen is drawn once, on the day the run stops.
   * It stops at the day, or at anything that stops the career — a contract running out, the end
   * of the season.
   */
  async simulateTo(date: string) {
    const info = this.info();
    if (!info?.started || this.busy() || !date) return;
    this.busy.set(true);
    this.simulatingTo.set(date);
    try {
      for (let step = 0; step < 2000; step++) {
        const r = await this.api.simulateTo(date, 1);
        await this.refresh();
        void this.showAlerts();
        if (r.date >= date) {
          this.notify.info(`${r.date}: ${r.text}`);
          return;
        }
        // it stopped short of the day asked for, and said why: that is worth reading
        if (r.stopped !== 'day') {
          this.notify.info(r.text);
          if (r.stopped === 'match') this.openMatchDay(r);
          return;
        }
      }
      this.notify.info('Still going — run it again to carry on.');
    } catch (e) {
      this.notify.error(e);
    } finally {
      this.busy.set(false);
      this.simulatingTo.set(null);
      await this.changed();
    }
  }

}
