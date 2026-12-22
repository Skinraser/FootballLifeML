import { Injectable, computed, inject, signal } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { Router } from '@angular/router';
import { Notify } from '@ui/core/notify';
import { AlertsDialog } from '../shared/alerts-dialog';
import { openSeasonReview } from '../shared/season-review-dialog';
import { FriendliesDialog } from '../shared/friendlies-dialog';
import { CareerApi } from './career-api';
import { CareerInfo, ContinueResult, HomeView, Message } from './models';

/** The team the Team and Season screens show: the club, the country you manage beside it, or the club's B team. */
export type Side = 'club' | 'nation' | 'reserve';
const SIDE_KEY = 'fl-career-side';

function readSide(): Side {
  try {
    const s = localStorage.getItem(SIDE_KEY);
    return s === 'nation' || s === 'reserve' ? s : 'club';
  } catch { return 'club'; }
}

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
  /**
   * Moves on with every day a run goes through, which `version` does not: the calendar reloads
   * your own matches on it, so each result shows as its day is done rather than when the run ends.
   */
  readonly dayDone = signal(0);

  /**
   * Your match is today and still to play. The career lands on Home when a run reaches it, and
   * from then on Continue — the top bar's, Home's, Start — goes to the match rather than past it.
   * Read off Home's answer (noteHome), so a reload on match day still knows.
   */
  readonly matchToday = signal<{ fixture: number; date: string } | null>(null);

  /** Home's answer, read for whether your next match is today. */
  noteHome(h: HomeView) {
    const n = h.next;
    this.matchToday.set(n && n.id > 0 && n.homeGoals === null && n.date === h.career.date ? { fixture: n.id, date: n.date } : null);
  }

  /** Match day: its first step, the match before the team (pages/match-day.ts). */
  goToMatch() {
    const m = this.matchToday();
    if (m) void this.router.navigate(['/matchday'], { queryParams: { fixture: m.fixture } });
    else void this.router.navigateByUrl('/fixtures');
  }

  /**
   * A run begins: what the world has written so far has had its turn on Home, and the news card
   * will hold only what this run writes (CareerGame.MarkFeed).
   */
  private async markNews() {
    await this.api.newsMark().catch(() => false);
  }

  /**
   * Whether a match of yours is still waiting today, asked again rather than trusted: the bar's
   * answer can be a moment old when a result has just gone in.
   */
  private async stillToday(): Promise<boolean> {
    if (!this.matchToday()) return false;
    const h = await this.api.home().catch(() => null);
    if (h) this.noteHome(h);
    return this.matchToday() !== null;
  }

  /**
   * Which of your teams the screens show: the club or the country you manage beside it. The Team
   * and Season tabs follow it, switched in the bar under the top one. Holding only one of the two
   * jobs, the screens show that one whatever was last chosen.
   */
  private readonly chosenSide = signal<Side>(readSide());
  readonly hasNation = computed(() => (this.info()?.nationTeamId ?? null) !== null);
  /** Both jobs at once: only then is there anything to switch between. */
  /** Your club has a B team (docs/b-team-plan.md): the switch can show it too. */
  readonly hasReserve = computed(() => (this.info()?.reserveId ?? null) !== null && this.info()?.managing !== false);
  readonly canSwitch = computed(() => (this.hasNation() && this.info()?.managing !== false) || this.hasReserve());
  readonly side = computed<Side>(() => {
    if (this.info()?.managing === false) return this.hasNation() ? 'nation' : 'club';
    const chosen = this.chosenSide();
    if (chosen === 'nation' && this.hasNation()) return 'nation';
    if (chosen === 'reserve' && this.hasReserve()) return 'reserve';
    return 'club';
  });
  /** The side for the screens a B team has no version of (tactics): the club's or the country's. */
  readonly team = computed<'club' | 'nation'>(() => this.side() === 'nation' ? 'nation' : 'club');
  /** The team on show: the club's id, the country's team's, or the B team's. */
  readonly teamId = computed(() => {
    const i = this.info();
    const side = this.side();
    return side === 'nation' ? i?.nationTeamId ?? null : side === 'reserve' ? i?.reserveId ?? null : i?.clubId ?? null;
  });
  readonly teamName = computed(() => {
    const i = this.info();
    const side = this.side();
    return side === 'nation' ? i?.nationTeam ?? '' : side === 'reserve' ? i?.reserve ?? '' : i?.club ?? '';
  });

  setSide(side: Side) {
    this.chosenSide.set(side);
    try { localStorage.setItem(SIDE_KEY, side); } catch { /* a private window keeps nothing */ }
    // every open screen reads the team on show again
    this.version.update(v => v + 1);
  }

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
  /** What the last stop was for, waiting to be put on the stop card with the warnings. */
  private news: Message[] = [];

  /**
   * Says why the career stopped. A stop for news is the stop card's to show, big and in the middle
   * of the screen; anything else is a line in the toast.
   */
  private tell(r: ContinueResult, line: string) {
    if (r.news?.length) this.news = r.news;
    // the season's end comes with its card, which says more than the line would
    if (!(r.stopped === 'news' || r.stopped === 'season-end') || !r.news?.length) this.notify.info(line);
  }

  /**
   * Puts whatever the career has warned about in front of you. The career raises these wherever
   * it happens — a day the world played through, your own match, a transfer window — so rather
   * than threading them through every answer, the screen asks for them after anything that moves
   * time on, and shows each one once (CareerGame.Alerts).
   */
  private async showAlerts() {
    if (this.showing) return;
    const alerts = await this.api.alerts().catch(() => [] as Message[]);
    const news = this.news;
    this.news = [];
    // the warnings first, because they are what stopped you; then the rest of the day's news. The
    // clubs asking for friendlies have a popup of their own, which follows
    let items = [...alerts, ...news.filter(n => !alerts.some(a => a.id === n.id))].filter(n => n.linkKind !== 'friendlies');
    // the season's end is one popup, the season review (docs/history.md): the board's verdict is
    // its first page and the league's awards its last, so neither card stops you on its own. They
    // stay in the inbox, read
    const end = items.find(n => n.data?.card === 'season' && n.data.season && n.data.clubId);
    if (end) {
      const folded = items.filter(n => n === end || (n.data?.card === 'awards' && !n.data.title));
      items = items.filter(n => !folded.includes(n));
      this.showing = true;
      const d = end.data as { season: number; clubId: number };
      await openSeasonReview(this.dialog, this.api, d.season, d.clubId);
      this.showing = false;
      await this.notify.guard(async () => { for (const n of folded) if (!n.read) await this.api.read(n.id); });
    }
    if (items.length === 0) { void this.notify.guard(async () => {
      if (alerts.length) await this.api.alertsSeen(alerts.map(a => a.id));
      await this.refresh();
    }); void this.offerFriendlies(); return; }
    this.showing = true;
    const ref = this.dialog.open(AlertsDialog, {
      data: items,
      // a card the size of the inbox's reading pane, in the middle of the screen: what stopped
      // the career is the thing to look at, not a line at the bottom of it
      width: 'min(1040px, 94vw)',
      maxWidth: '94vw',
      maxHeight: '88vh',
      autoFocus: 'first-tabbable',
      // the scrim stops at the hint bar, which keeps saying what the buttons do (career.scss)
      backdropClass: 'career-scrim',
      panelClass: ['career-dialog', 'stop-card'],
    });
    ref.afterClosed().subscribe(() => {
      this.showing = false;
      const answered = ref.componentInstance?.answered() ?? false;
      void this.notify.guard(async () => {
        if (alerts.length) await this.api.alertsSeen(alerts.map(a => a.id));
        // seen on the card is read: the inbox should not ask for them again
        for (const n of items) if (!n.read && !alerts.some(a => a.id === n.id)) await this.api.read(n.id);
        await this.refresh();
        if (answered) this.version.update(v => v + 1);
        void this.offerFriendlies();
      });
    });
  }

  /** Left for later in this sitting: Fixtures opens it again, and the career no longer pushes it. */
  private friendliesLater = false;

  /** The pre-season popup, when clubs have asked and the answer is still yours (docs/pre-season.md). */
  private async offerFriendlies() {
    if (this.showing || this.friendliesLater || !this.info()?.friendlies) return;
    await this.openFriendlies();
  }

  /** Opens the pre-season popup; it closes with true once the six are in Fixtures. */
  async openFriendlies() {
    if (this.showing) return;
    const view = await this.api.friendlies().catch(() => null);
    if (!view || view.answered) return;
    this.showing = true;
    const ref = this.dialog.open(FriendliesDialog, {
      data: view,
      width: 'min(1500px, 96vw)',
      maxWidth: '96vw',
      maxHeight: '92vh',
      // the first date has the focus, as the pad expects
      autoFocus: '[data-day="0"]',
      // B is the popup's own: back to the dates, or later
      disableClose: true,
      backdropClass: 'career-scrim',
      panelClass: 'career-dialog',
    });
    ref.afterClosed().subscribe(done => {
      this.showing = false;
      if (!done) this.friendliesLater = true;
      void this.refresh().then(() => this.version.update(v => v + 1));
    });
  }

  async continue() {
    const info = this.info();
    if (!info?.started || this.busy()) return;
    // your match is today: Continue is the way to it, not past it
    if (await this.stillToday()) { this.goToMatch(); return; }
    this.busy.set(true);
    try {
      await this.markNews();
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
        this.dayDone.update(v => v + 1);
        void this.showAlerts();
        r = await this.api.continueStep();
        played += r.simulated;
      }
      this.tell(r, r.stopped === 'day' ? `${r.date}: ${played} matches played` : r.text);
      if (r.stopped === 'match') this.landForMatch(r);
      // a friendly of your country's not on the fixture list is played where its squad is picked
      else if (r.stopped === 'international') this.router.navigateByUrl('/country');
      // the season's end is a report worth reading rather than a line in a toast: the league's
      // own screen has the final table, who went up and down and what the season was worth
      else if (r.stopped === 'season-end') this.router.navigateByUrl('/competition');
    } catch (e) {
      this.notify.error(e);
      // the usual reason: your match is waiting, and Home has the way to it
      if (e instanceof Error && e.message.includes('is today')) this.router.navigateByUrl('/');
    } finally {
      this.busy.set(false);
      await this.changed();
    }
  }

  /**
   * The career stopped because a match of yours is due. It lands on Home, where the news of the
   * run is and the match's own button: the match is one press away, and nothing is missed on the
   * way to it. Without the fixture the server named, Home finds it from its own answer.
   */
  private landForMatch(r: ContinueResult) {
    if (r.fixture) this.matchToday.set({ fixture: r.fixture, date: r.date });
    this.router.navigateByUrl('/');
  }

  /**
   * Runs the career on to a day you pick, simulating your matches on the way. The server is asked
   * for short pieces, about a day each, and the clock is moved on after each one, so the calendar
   * shows the days going by. Only the clock, as Continue does: drawing the open screen again
   * after every day cost the calendar a quarter of a second and a hundred kilobytes a day on top
   * of the football. The screen is drawn once, on the day the run stops.
   * It stops on the day you picked, the world's matches of that day played and a match of yours on
   * it left to you: the match day opens. It stops earlier for anything that stops the career — a
   * contract running out, news worth reading.
   */
  async simulateTo(date: string) {
    const info = this.info();
    if (!info?.started || this.busy() || !date) return;
    this.busy.set(true);
    this.simulatingTo.set(date);
    try {
      await this.markNews();
      for (let step = 0; step < 2000; step++) {
        const r = await this.api.simulateTo(date, 1, true);
        await this.refresh();
        this.dayDone.update(v => v + 1);
        void this.showAlerts();
        // your match on the day itself: the day is reached, and the match is yours to play
        if (r.date >= date && (r.stopped === 'match' || r.stopped === 'international')) {
          this.tell(r, r.text);
          if (r.stopped === 'match') this.landForMatch(r);
          else this.router.navigateByUrl('/country');
          return;
        }
        if (r.date >= date) {
          this.tell(r, `${r.date}: ${r.text}`);
          return;
        }
        // it stopped short of the day asked for, and said why: that is worth reading
        if (r.stopped !== 'day') {
          this.tell(r, r.text);
          if (r.stopped === 'match') this.landForMatch(r);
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
