import { Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { MatDialog } from '@angular/material/dialog';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter, map } from 'rxjs';
import { Notify } from '@ui/core/notify';
import { Pad } from '@ui/core/pad';
import { Crest } from '@ui/shared/crest';
import { Page } from '@ui/core/page';
import { CAREER_RAIL, CLUB_SECTIONS, RailItem } from './app.routes';
import { CareerApi } from './core/career-api';
import { CareerState } from './core/career-state';
import { day, money } from './core/format';

/** "A Open · LT / RT Tabs" → [{ button: 'A', cls: 'a', text: 'Open' }, …]. */
function parseHints(hints: string) {
  return hints.split('·').map(h => h.trim()).filter(h => h).map(h => {
    const m = /^((?:[A-Z][A-Za-z]{0,4})(?: \/ [A-Z]{1,5})?) (.*)$/.exec(h);
    const button = m ? m[1] : h;
    const cls = { A: 'a', B: 'b', X: 'x', Y: 'y' }[button] ?? 'wide';
    return { button, cls, text: m ? m[2] : '' };
  });
}

/** The rail's glyphs, one 24-box path list each — small enough to keep here rather than ship an icon font. */
const ICONS: Record<string, string[]> = {
  home: ['M3 10.5 12 3l9 7.5', 'M5.5 9.5V20h13V9.5'],
  inbox: ['M3 6.5h18v11H3z', 'M3 7l9 6.5L21 7'],
  squad: ['M9 11a3.2 3.2 0 1 0 0-6.4A3.2 3.2 0 0 0 9 11Z', 'M2.5 20c0-3.3 2.9-5.3 6.5-5.3s6.5 2 6.5 5.3', 'M16.5 5.2a3 3 0 0 1 0 5.9', 'M18 14.9c2 .6 3.5 2.1 3.5 4.4'],
  tactics: ['M8 16 16.5 7.5', 'M10.5 7.5h6v6'],
  development: ['M3.5 17.5 9 12l3.5 3.5L20 8', 'M15 8h5v5'],
  transfers: ['M3 8.5h14', 'M14 5.5l3.5 3-3.5 3', 'M21 15.5H7', 'M10 12.5 6.5 15.5l3.5 3'],
  calendar: ['M4 5.5h16v15H4z', 'M4 10h16', 'M8.5 3v4.5', 'M15.5 3v4.5'],
  fixtures: ['M4.5 5.5h15v13h-15z', 'M8 9.5h8', 'M8 13.5h8'],
  competition: ['M7.5 4h9v5a4.5 4.5 0 0 1-9 0z', 'M7.5 5.5h-3V7a3 3 0 0 0 3 3', 'M16.5 5.5h3V7a3 3 0 0 1-3 3', 'M10 13.5h4l.5 3h-5z', 'M7.5 20h9'],
  world: ['M12 3.2a8.8 8.8 0 1 0 0 17.6 8.8 8.8 0 0 0 0-17.6Z', 'M3.4 12h17.2', 'M12 3.2c2.3 2.4 3.5 5.5 3.5 8.8S14.3 18.4 12 20.8c-2.3-2.4-3.5-5.5-3.5-8.8S9.7 5.6 12 3.2Z'],
  country: ['M6 21V4', 'M6 4.8h11l-2 3.4 2 3.4H6'],
  club: ['M3.5 10.5 12 4l8.5 6.5', 'M6 9.8V20h12V9.8', 'M10 20v-5h4v5'],
  manager: ['M12 11.6a3.6 3.6 0 1 0 0-7.2 3.6 3.6 0 0 0 0 7.2Z', 'M4.5 20.5c0-3.8 3.4-6 7.5-6s7.5 2.2 7.5 6'],
  jobs: ['M3.5 8h17v11.5h-17z', 'M9 8V5.5h6V8', 'M3.5 13h17'],
};

/**
 * Touchline's frame: a rail of every screen down the left, a bar across the top with the day,
 * the next match and the budget, the screen in the middle, and a bar along the bottom with
 * what the pad's buttons do and the one action that moves the career on.
 */
@Component({
  selector: 'fl-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, Crest],
  template: `
    @if (info()?.started) {
      <aside class="rail">
        <a class="club" routerLink="/club">
          <fl-crest kind="clubs" [id]="info()?.clubId" [name]="info()?.club ?? ''" style="--crest-size: 38px" />
          <span>
            <b>{{ info()?.managing === false ? 'Between jobs' : info()?.club }}</b>
            <small>{{ info()?.managing === false ? 'Last at ' + info()?.club : info()?.competition }} · {{ date() }}</small>
          </span>
        </a>

        <nav class="sections">
          @for (s of rail(); track s.path) {
            <a [routerLink]="s.path" routerLinkActive="active" [class.child]="s.child"
               [routerLinkActiveOptions]="{ exact: s.path === '/' }">
              <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round">
                @for (d of icon(s.icon); track $index) { <path [attr.d]="d" /> }
              </svg>
              {{ s.title }}
              @if (s.path === '/inbox' && (info()?.unread ?? 0) > 0) { <span class="badge">{{ info()?.unread }}</span> }
            </a>
          }
        </nav>

        <span class="grow"></span>

        <section class="card">
          <h3>Career</h3>
          <span class="label">Game (save folder)</span>
          <p class="value" [class.off]="!linked()">{{ gameFolder() }}</p>
          <span class="label">Career (slot)</span>
          <p class="value">{{ info()?.club }} · {{ date() }}</p>
          <div class="row">
            <button class="icon" title="Read results back from FL26" [disabled]="state.busy()" (click)="importResults()">
              <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round">
                <path d="M20 11a8 8 0 1 0-2.3 5.7" /><path d="M20 5.5V11h-5.5" />
              </svg>
            </button>
            <a class="link-btn" routerLink="/link">FL26 link</a>
          </div>
        </section>

        <nav class="minor">
          <a routerLink="/saves">Saves</a>
          <a routerLink="/new">New career</a>
        </nav>

        <div class="wordmark"><b>Touchline</b><small>Career mode</small></div>
      </aside>

      <header class="top">
        <div class="facts">
          <div class="fact"><span>Date</span><b>{{ longDate() }}</b></div>
          @if (nextMatch(); as n) {
            <a class="fact next" routerLink="/fixtures"><span>Next match</span><b><i [class.home]="n.home"></i>{{ n.text }}</b></a>
          }
          @if (budget() !== null) {
            <div class="fact"><span>Budget</span><b class="accent">{{ money(budget()) }}</b></div>
          }
        </div>
        <div class="brand"><i class="mark"></i>Touchline</div>
        <div class="tools">
          <a class="bell" routerLink="/inbox" title="Inbox" aria-label="Inbox">
            <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round">
              <path d="M18 9a6 6 0 1 0-12 0c0 5-2 6.5-2 6.5h16S18 14 18 9Z" /><path d="M10.3 19a2 2 0 0 0 3.4 0" />
            </svg>
            @if ((info()?.unread ?? 0) > 0) { <span class="badge">{{ info()?.unread }}</span> }
          </a>
          <span class="pad" [class.connected]="pad.status() !== 'No gamepad'" [title]="pad.status()"><i></i></span>
        </div>
      </header>

      <main class="content stage"><router-outlet /></main>

      <footer class="hints">
        @for (h of hints(); track $index) {
          <span class="hint"><span class="pad-btn" [class]="h.cls">{{ h.button }}</span>{{ h.text }}</span>
        }
        <span class="grow"></span>
        @if (!dialogOpen()) {
          <span class="hint muted keys">Keyboard: arrows, Enter, Esc, Ctrl+Tab</span>
          <button class="go" (click)="state.continue()" [disabled]="state.busy()">
            <span class="pad-btn wide">Start</span>{{ state.busy() ? 'Playing…' : 'Continue' }}
          </button>
        }
      </footer>
    } @else {
      <!-- no career yet: the start screens bring their own chrome, so the frame stands back -->
      <main class="content stage bare"><router-outlet /></main>
    }
  `,
  styleUrl: './app.scss',
})
export class App {
  protected readonly pad = inject(Pad);
  protected readonly state = inject(CareerState);
  private readonly api = inject(CareerApi);
  private readonly notify = inject(Notify);
  private readonly page = inject(Page);
  private readonly router = inject(Router);
  private readonly dialog = inject(MatDialog);

  protected readonly info = this.state.info;
  protected readonly money = money;
  protected readonly date = computed(() => day(this.info()?.date));
  protected readonly longDate = computed(() => {
    const d = this.info()?.date;
    if (!d) return '—';
    const [y, m, dd] = d.split('-');
    return `${dd}/${m}/${y}`;
  });

  protected readonly icon = (key: string) => ICONS[key] ?? [];

  /** Everything, or everything but a club's own screens while you are between jobs. */
  protected readonly rail = computed<RailItem[]>(() =>
    this.info()?.managing === false ? CAREER_RAIL.filter(s => !CLUB_SECTIONS.has(s.path)) : CAREER_RAIL);

  /** The top bar's two live facts, loaded with the career and again whenever it moves on. */
  private readonly nextUp = signal<{ text: string; home: boolean } | null>(null);
  private readonly purse = signal<number | null>(null);
  private readonly link = signal<string | null>(null);
  protected readonly nextMatch = this.nextUp.asReadonly();
  protected readonly budget = this.purse.asReadonly();
  protected readonly linked = computed(() => this.link() !== null);
  protected readonly gameFolder = computed(() => this.link() ?? 'Not linked');

  private readonly url = toSignal(
    this.router.events.pipe(filter(e => e instanceof NavigationEnd), map(() => this.router.url)),
    { initialValue: this.router.url },
  );
  protected readonly current = computed(() => '/' + (this.url().split(/[/?#]/)[1] ?? ''));

  /** While the career has stopped you, the hint bar says what the dialog's buttons do. */
  private readonly dialogs = signal(0);
  protected readonly dialogOpen = computed(() => this.dialogs() > 0);
  protected readonly hints = computed(() =>
    parseHints(this.dialogOpen() ? 'A Choose · B Close' : this.page.actions().hints ?? ''));

  constructor() {
    this.pad.start();
    this.pad.onStart = () => this.state.continue();
    this.dialog.afterOpened.subscribe(() => this.dialogs.update(n => n + 1));
    this.dialog.afterAllClosed.subscribe(() => this.dialogs.set(0));
    // the bar's facts are as old as the career: they reload with it, like a screen does
    effect(() => {
      this.state.version();
      this.state.info();
      untracked(() => void this.loadBar());
    });
    void this.open();
  }

  /** No career yet: the start screen; a career: never the start screen. */
  private async open() {
    await this.state.refresh();
    const started = this.info()?.started;
    if (!started) this.router.navigateByUrl('/new');
    else if (this.router.url.startsWith('/new')) this.router.navigateByUrl('/');
  }

  /**
   * The next match and the transfer budget come from the home screen's own answer, and the
   * game folder from the link. None of the three is worth a request of its own, and all three
   * are stale as soon as the career moves on, so the bar reloads with it.
   */
  private async loadBar() {
    if (!this.info()?.started) return;
    try {
      const h = await this.api.home();
      const n = h.next;
      this.nextUp.set(n
        ? { text: `${n.homeId === h.career.clubId ? 'Home' : 'Away'} · ${n.homeId === h.career.clubId ? n.away : n.home}`,
            home: n.homeId === h.career.clubId }
        : null);
      this.purse.set(h.finances?.transferBudget ?? null);
    } catch { /* the bar is decoration: a screen of its own will say what went wrong */ }
    try {
      const g = await this.api.gameLink();
      const dir = g.config?.gameDir ?? '';
      this.link.set(g.installed && dir ? dir.split(/[\\/]/).filter(Boolean).pop() ?? dir : null);
    } catch { this.link.set(null); }
  }

  /** The refresh on the rail's card: read back whatever FL26 has written since you last looked. */
  protected async importResults() {
    const done = await this.notify.guard(async () => {
      const outcomes = await this.api.importResults();
      const taken = outcomes.filter(o => o.imported).length;
      this.notify.info(taken ? `${taken} result${taken > 1 ? 's' : ''} read from FL26.` : 'Nothing new from FL26.');
    });
    if (done) await this.state.changed();
  }
}
