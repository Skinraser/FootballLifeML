import { Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { MatDialog } from '@angular/material/dialog';
import { ActivatedRoute, NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter, map } from 'rxjs';
import { Notify } from '@ui/core/notify';
import { Pad } from '@ui/core/pad';
import { Crest } from '@ui/shared/crest';
import { Page } from '@ui/core/page';
import { Updates } from '@ui/core/updates';
import { CAREER_NAV, CLUB_SECTIONS, NATION_TEAM_PAGES, NavSection, RESERVE_SEASON_PAGES, RESERVE_TEAM_PAGES, RailItem, SHARED_TEAM_PAGES } from './app.routes';
import { CareerApi } from './core/career-api';
import { CareerState, Side } from './core/career-state';
import { MyCompetition, WorldCompetition } from './core/models';
import { day, money, ordinal } from './core/format';

/** "A Open · LT / RT Tabs" → [{ button: 'A', cls: 'a', text: 'Open' }, …]. */
function parseHints(hints: string) {
  return hints.split('·').map(h => h.trim()).filter(h => h).map(h => {
    const m = /^((?:[A-Z][A-Za-z]{0,4})(?: \/ [A-Z]{1,5})?) (.*)$/.exec(h);
    const button = m ? m[1] : h;
    const cls = { A: 'a', B: 'b', X: 'x', Y: 'y' }[button] ?? 'wide';
    return { button, cls, text: m ? m[2] : '' };
  });
}


/**
 * The career's frame, as the design canvas draws it: a studio bar across the top with the club,
 * where it stands, the seven sections and the one button that moves the career on; a row under it
 * with the pages of the section you are in; the screen in the middle; and a wire along the
 * bottom with what the pad's buttons do and what the world has been doing.
 */
@Component({
  selector: 'fl-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, Crest],
  template: `
    @if (info()?.started) {
      <header class="top">
        @if (state.side() === 'nation') {
          <!-- the country on show: the bar names the team the screens below are about -->
          <a class="club" routerLink="/squad">
            <fl-crest kind="clubs" [id]="info()?.nationTeamId" [name]="info()?.nationTeam ?? ''" style="--crest-size: 46px" />
            <span>
              <b>{{ info()?.nationTeam }}</b>
              <small>National team · Season {{ info()?.season }}</small>
            </span>
          </a>
        } @else {
          <a class="club" routerLink="/club">
            <fl-crest kind="clubs" [id]="info()?.clubId" [name]="info()?.club ?? ''" style="--crest-size: 46px" />
            <span>
              <b>{{ info()?.managing === false ? 'Between jobs' : info()?.club }}</b>
              <small>{{ info()?.arrives ? 'Taking over at ' + info()?.club + ' on ' + info()?.arrives : info()?.managing === false ? 'Last at ' + info()?.club : info()?.competition }} · Season {{ info()?.season }}</small>
            </span>
          </a>
        }

        @if (standing(); as st) {
          <span class="standing">
            <b class="n">{{ st.place }}</b>
            <i></i>
            <span>{{ st.points }} pts</span>
            @if (budget() !== null) { <span class="money">{{ money(budget()) }}</span> }
          </span>
        }

        <nav class="sections" aria-label="Sections">
          @for (s of sections(); track s.id) {
            <a [routerLink]="s.pages[0].path" [class.on]="s.id === section()?.id"
               [attr.aria-current]="s.id === section()?.id ? 'true' : null">
              <i [style.background]="s.id === section()?.id ? s.colour : 'rgba(255,255,255,.18)'"></i>{{ s.title }}
            </a>
          }
        </nav>

        <div class="tools">
          <a class="bell" routerLink="/inbox" title="Inbox" [attr.aria-label]="'Inbox, ' + (info()?.unread ?? 0) + ' unread'">
            <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round">
              <path d="M4 13h4l2 3h4l2-3h4" /><path d="M5 5h14l1 8v6H4v-6z" />
            </svg>
            @if ((info()?.unread ?? 0) > 0) { <span class="badge">{{ info()?.unread }}</span> }
          </a>
          <div class="when">
            <b class="n">{{ longDate() }}</b>
            <small>{{ info()?.window ?? 'Window closed' }}</small>
          </div>
          <span class="pad" [class.connected]="pad.status() !== 'No gamepad'" [title]="pad.status()"><i></i></span>
          <button class="advance" (click)="state.continue()" [disabled]="state.busy()">
            <span>
              <!-- your match is today: the button goes to it rather than past it (CareerState.matchToday) -->
              <b>{{ state.busy() ? 'Playing…' : state.matchToday() ? 'Go to the match' : 'Continue' }}</b>
              <small>{{ nextMatch() ? nextMatch()!.text + (state.matchToday() ? ' · today' : '') : 'to the next thing that wants you' }}</small>
            </span>
            <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.4" stroke-linecap="round" stroke-linejoin="round">
              <path d="m6 6 6 6-6 6M13 6l6 6-6 6" />
            </svg>
          </button>
        </div>
      </header>

      <nav class="pages" [attr.aria-label]="(section()?.title ?? '') + ' pages'">
        @if (showSwitch()) {
          <!-- the club or the country: the Team and Season tabs show whichever is picked -->
          <span class="side-switch" role="radiogroup" aria-label="Team on show">
            <button role="radio" [class.on]="state.side() === 'club'" [attr.aria-checked]="state.side() === 'club'" (click)="switchTo('club')">
              <fl-crest kind="clubs" [id]="info()?.clubId" [name]="info()?.club ?? ''" style="--crest-size: 18px" />{{ info()?.club }}
            </button>
            @if (state.hasReserve()) {
              <!-- the club's B team (docs/b-team-plan.md): its squad and its matches -->
              <button role="radio" [class.on]="state.side() === 'reserve'" [attr.aria-checked]="state.side() === 'reserve'" (click)="switchTo('reserve')">
                <fl-crest kind="clubs" [id]="info()?.reserveId" [name]="info()?.reserve ?? ''" style="--crest-size: 18px" />{{ info()?.reserve }}
              </button>
            }
            @if (state.hasNation()) {
              <button role="radio" [class.on]="state.side() === 'nation'" [attr.aria-checked]="state.side() === 'nation'" (click)="switchTo('nation')">
                <fl-crest kind="clubs" [id]="info()?.nationTeamId" [name]="info()?.nationTeam ?? ''" style="--crest-size: 18px" />{{ info()?.nationTeam }}
              </button>
            }
          </span>
        }
        @for (p of pages(); track p.path) {
          <a [routerLink]="p.path" routerLinkActive="on" [routerLinkActiveOptions]="{ exact: exact(p) }"
             [style.--tone]="section()?.colour">
            {{ p.title }}
            @if (p.path === '/inbox' && (info()?.unread ?? 0) > 0) { <span class="count">{{ info()?.unread }}</span> }
          </a>
        }
        @if (onCompetition() && yourComps().length) {
          <!-- every competition of the team on show, its continental ones among them -->
          <span class="your-comps" aria-label="Your competitions">
            @for (c of yourComps(); track c.id) {
              <a [routerLink]="c.path" [queryParams]="c.query" [class.on]="c.on" [title]="c.name">
                <fl-crest [kind]="c.badgeKind" [id]="c.badgeId" [name]="c.name" style="--crest-size: 18px" />{{ c.name }}
              </a>
            }
          </span>
        }
        <span class="grow"></span>
        @if (nextMatch(); as n) {
          <a class="next" routerLink="/fixtures">
            <span class="k">Next</span>
            <b>{{ n.text }}</b>
          </a>
        }
      </nav>

      <main class="content stage"><router-outlet /></main>

      <footer class="hints">
        <!-- the screen's own hints: in a narrow window the last ones drop off, the rest stay whole -->
        <span class="screen-hints">
          @for (h of hints(); track $index) {
            <span class="hint"><span class="pad-btn" [class]="h.cls">{{ h.button }}</span>{{ h.text }}</span>
          }
        </span>
        @if (!dialogOpen()) {
          @if (pad.canGoBack()) { <span class="hint"><span class="pad-btn wide">LS</span>Back</span> }
          <span class="hint muted keys">Keyboard: arrows, Enter, Esc, Ctrl+Tab, Alt+← back</span>
          <a class="save-link" routerLink="/link">
            <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round">
              <circle cx="12" cy="12" r="9" /><path d="M12 3a9 9 0 0 1 9 9" stroke="var(--good)" />
            </svg>
            <span><b>{{ linked() ? 'In sync with FL26' : 'FL26 not linked' }}</b><small>{{ gameFolder() }}</small></span>
          </a>
          <!-- Continue is the top bar's button; this only says what the pad's Start does -->
          <span class="hint"><span class="pad-btn wide">Start</span>Continue</span>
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
  private readonly route = inject(ActivatedRoute);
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

  /**
   * The seven sections, with a club's own screens dropped while you are between jobs: a section
   * left with nothing in it goes with them.
   */
  protected readonly sections = computed<NavSection[]>(() => {
    const nation = this.state.side() === 'nation';
    const reserve = this.state.side() === 'reserve';
    const between = this.info()?.managing === false;
    return CAREER_NAV
      .map(s => between ? { ...s, pages: s.pages.filter(p => !CLUB_SECTIONS.has(p.path)) } : s)
      // the association is a country's board, and only there while you manage one
      .map(s => this.info()?.nationTeamId ? s : { ...s, pages: s.pages.filter(p => p.path !== '/association') })
      // the country on show: the Team tab is the national team's, whatever the club's is
      .map(s => s.id === 'team' && nation ? { ...s, pages: NATION_TEAM_PAGES } : s)
      // the B team on show: its squad and its matches; its coach picks its side
      .map(s => !reserve ? s
        : s.id === 'team' ? { ...s, pages: RESERVE_TEAM_PAGES }
        : s.id === 'season' ? { ...s, pages: s.pages.filter(p => RESERVE_SEASON_PAGES.has(p.path)) } : s)
      .filter(s => s.pages.length > 0);
  });

  /** The switch shows where it changes something: the Team and Season tabs, holding both jobs. */
  protected readonly showSwitch = computed(() =>
    this.state.canSwitch() && (this.section()?.id === 'team' || this.section()?.id === 'season'));

  /**
   * Shows the other team. A screen only the club has (tactics, the academy) has no country's
   * version, so it gives way to the national team screen, and that one to the club's squad.
   */
  protected switchTo(side: Side) {
    if (side === this.state.side()) return;
    this.state.setSide(side);
    const url = this.current();
    // the squad and the tactics are both teams' screens: the switch leaves you where you are
    // the B team has its squad and its fixtures, and nothing else of the two tabs
    if (side === 'reserve') {
      if (this.section()?.id === 'season' && !RESERVE_SEASON_PAGES.has(url)) void this.router.navigateByUrl('/fixtures');
      else if (this.section()?.id === 'team' && url !== '/squad') void this.router.navigateByUrl('/squad');
      return;
    }
    if (side === 'nation' && CLUB_SECTIONS.has(url) && !SHARED_TEAM_PAGES.has(url)) void this.router.navigateByUrl('/squad');
    else if (side === 'club' && url === '/country') void this.router.navigateByUrl('/squad');
    else if (url === '/competition') void this.router.navigateByUrl('/competition');
  }

  // ---- the competitions of the team on show, for the Competition screen ----

  protected readonly onCompetition = computed(() => this.current() === '/competition');
  private readonly comps = signal<{ mine: MyCompetition[]; world: WorldCompetition[]; side: Side } | null>(null);

  /**
   * Each competition of the team on show, with where it opens: a league or a domestic cup on the
   * country screen, a continental one on the confederation's — both inside the Season section.
   */
  protected readonly yourComps = computed(() => {
    const loaded = this.comps();
    if (!loaded || loaded.side !== this.state.side()) return [];
    const full = this.url();
    const query = new URLSearchParams(full.split('?')[1] ?? '');
    const asked = query.get('competition') ?? '';
    const onBody = full.startsWith('/competition/continental');
    return loaded.mine.map((c, i) => {
      let path = '/competition';
      let params: Record<string, string> = {};
      if (c.kind === 'continental') {
        path = '/competition/continental';
        params = { id: c.id.split('/')[0], competition: c.id };
      } else {
        const found = c.kind === 'league'
          ? loaded.world.find(w => w.kind === 'league' && w.competitionId === c.badgeId)
          : loaded.world.find(w => w.id === c.id);
        if (found) params = { scope: found.scopeId, competition: found.id };
      }
      const on = c.kind === 'continental'
        ? onBody && asked === c.id
        : !onBody && (asked ? asked === params['competition'] : i === 0);
      return { id: c.id, name: c.name, badgeKind: c.badgeKind, badgeId: c.badgeId, path, query: params, on };
    });
  });

  /** The section the screen you are on belongs to, and its pages, for the row under the bar. */
  protected readonly section = computed<NavSection | null>(() => {
    const url = this.current();
    return this.sections().find(s => s.pages.some(p => p.path === url))
      ?? this.sections().find(s => s.pages.some(p => url.startsWith(p.path) && p.path !== '/'))
      ?? this.sections()[0] ?? null;
  });

  protected readonly pages = computed<RailItem[]>(() => this.section()?.pages ?? []);

  /** Where you stand in your league, as the bar says it: "7th · 16 pts". */
  protected readonly standing = computed(() => {
    const place = this.info()?.position;
    if (!place || this.info()?.managing === false || this.state.side() === 'nation') return null;
    return { place: ordinal(place), points: this.points() ?? 0 };
  });

  /** The top bar's two live facts, loaded with the career and again whenever it moves on. */
  private readonly nextUp = signal<{ text: string; home: boolean } | null>(null);
  private readonly purse = signal<number | null>(null);
  private readonly pts = signal<number | null>(null);
  protected readonly points = this.pts.asReadonly();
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

  /**
   * Whether a page's pill lights only on its own URL. A page that another page sits under —
   * Board, with Finances and Supporters beneath it — would otherwise stay lit on both of them.
   */
  protected exact(page: RailItem): boolean {
    return page.path === '/' || this.pages().some(o => o.path.startsWith(page.path + '/'));
  }

  /** While the career has stopped you, the hint bar says what the dialog's buttons do. */
  private readonly dialogs = signal(0);
  protected readonly dialogOpen = computed(() => this.dialogs() > 0);
  protected readonly hints = computed(() =>
    parseHints(this.dialogOpen() ? this.page.actions().dialogHints ?? 'A Choose · B Close' : this.page.actions().hints ?? ''));

  constructor() {
    this.pad.start();
    this.pad.onStart = () => this.state.continue();
    // a new version of the app, downloaded in the background: offered between days, never during one
    inject(Updates).watch(() => this.state.busy(), { backdropClass: 'career-scrim', panelClass: 'career-dialog' });
    this.dialog.afterOpened.subscribe(() => this.dialogs.update(n => n + 1));
    this.dialog.afterAllClosed.subscribe(() => this.dialogs.set(0));
    // the bar's facts are as old as the career: they reload with it, like a screen does
    // — not with every tick of the clock: a run of days moves the clock after each one, and the bar
    // asking for the home screen and the game link each time cost more than the day did
    effect(() => {
      this.state.version();
      this.state.started();
      this.state.side();
      untracked(() => void this.loadBar());
    });
    // the competitions are read when the Competition screen is opened, and again as the career
    // moves on or the other team is put on show
    effect(() => {
      this.state.version();
      const side = this.state.side();
      if (!this.onCompetition()) return;
      untracked(() => void this.loadComps(side));
    });
    // the country's Competition screen has no country page of its own to open on: it opens on
    // the first competition the country is in
    effect(() => {
      const first = this.yourComps()[0];
      if (!first || this.state.side() !== 'nation' || this.url() !== '/competition') return;
      untracked(() => void this.router.navigate([first.path], { queryParams: first.query, replaceUrl: true }));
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
  private async loadComps(side: Side) {
    try {
      const team = side === 'nation' ? this.info()?.nationTeamId ?? undefined : undefined;
      const [mine, world] = await Promise.all([this.api.myCompetitions(undefined, team), this.api.world()]);
      if (side === this.state.side()) this.comps.set({ mine, world: world.competitions, side });
    } catch { this.comps.set(null); }
  }

  private async loadBar() {
    if (!this.info()?.started) return;
    if (this.state.side() === 'nation') {
      // the country's next match, from its own list: the home screen's is the club's
      try {
        const team = this.info()?.nationTeamId;
        const next = (await this.api.fixtures({ side: 'nation' })).find(f => f.homeGoals === null);
        this.nextUp.set(next ? { text: `${next.homeId === team ? 'Home' : 'Away'} · ${next.homeId === team ? next.away : next.home}`,
                                 home: next.homeId === team } : null);
        this.purse.set(null);
        this.pts.set(null);
      } catch { /* decoration, as below */ }
      return;
    }
    try {
      const h = await this.api.home();
      this.state.noteHome(h);
      const n = h.next;
      this.nextUp.set(n
        ? { text: `${n.homeId === h.career.clubId ? 'Home' : 'Away'} · ${n.homeId === h.career.clubId ? n.away : n.home}`,
            home: n.homeId === h.career.clubId }
        : null);
      this.purse.set(h.finances?.transferBudget ?? null);
      this.pts.set(h.table?.find(r => r.yours)?.points ?? null);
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
