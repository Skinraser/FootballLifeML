import { Component, computed, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { Router, RouterLink } from '@angular/router';
import { Crest } from '@ui/shared/crest';
import { day, money, ordinal, outcome, score } from '../core/format';
import { HomeView } from '../core/models';
import { CareerPage } from '../shared/career-page';

/**
 * Home: where the career stands this morning. A greeting that says who and where you are, a
 * strip of the six things that are about to matter, then the next match and the table.
 */
@Component({
  selector: 'fl-home',
  imports: [MatButtonModule, RouterLink, Crest],
  template: `
    @if (home(); as h) {
      <div class="home">
        <!-- the greeting -->
        <section class="hero">
          <div class="who">
            <h1>{{ greeting() }}, {{ manager() }}</h1>
            <p class="where">
              <fl-crest kind="clubs" [id]="h.career.clubId" [name]="h.career.club ?? ''" style="--crest-size: 20px" />
              <b>{{ h.career.club }}</b> · {{ h.career.competition }} · Season {{ h.career.season }}
              @if (h.next; as n) {
                <span class="next-up">
                  Next: <b>{{ n.homeId === h.career.clubId ? n.away : n.home }}</b>
                  ({{ n.homeId === h.career.clubId ? 'home' : 'away' }}) · {{ day(n.date) }}
                </span>
              }
            </p>
            <div class="pills">
              <span class="pill"><i>Position</i><b>{{ ordinal(h.career.position) }}</b></span>
              @if (mine(); as row) {
                <span class="pill"><i>Points</i><b>{{ row.points }}</b><small>/ {{ row.played }} games</small></span>
                <span class="pill"><i>Goal diff.</i><b>{{ row.goalDifference > 0 ? '+' : '' }}{{ row.goalDifference }}</b></span>
              }
              <span class="pill form-pill"><i>Form</i>
                <span class="form">
                  @for (f of h.recent; track f.id) { <span class="res" [class]="outcome(f, h.career.clubId)">{{ outcome(f, h.career.clubId) }}</span> }
                  @empty { <b class="none">—</b> }
                </span>
              </span>
            </div>
          </div>
          <!-- the pitch markings behind the greeting, drawn rather than fetched -->
          <svg class="pitch-art" viewBox="0 0 320 150" aria-hidden="true">
            <rect x="1" y="1" width="318" height="148" rx="2" /><path d="M160 1v148" />
            <circle cx="160" cy="75" r="30" /><rect x="1" y="35" width="52" height="80" /><rect x="267" y="35" width="52" height="80" />
          </svg>
        </section>

        <!-- the six things about to matter -->
        <div class="tile-strip">
          <div style="--rule: var(--loss)"><span>Today</span><b>{{ shortDay(h.career.date) }}</b><small>{{ h.career.season }}</small></div>
          <div style="--rule: var(--info)"><span>Next match</span>
            <b>{{ h.next ? whenNext(h) : 'None' }}</b>
            <small>{{ h.next ? (h.next.homeId === h.career.clubId ? 'Home · ' + h.next.away : 'Away · ' + h.next.home) : 'Nothing left this season' }}</small>
          </div>
          <div style="--rule: var(--accent)"><span>Transfer window</span><b>{{ h.career.window ?? 'Closed' }}</b><small>Deals go through the app</small></div>
          @if (h.finances; as purse) {
            <div style="--rule: var(--good)"><span>Transfer budget</span><b>{{ money(purse.transferBudget) }}</b><small>{{ money(purse.wageBill) }} / wk in wages</small></div>
          }
          @if (h.board; as board) {
            <div style="--rule: var(--purple)"><span>Board</span><b>{{ board.mood }}</b><small>Confidence {{ board.confidence }}%</small></div>
          }
          <div style="--rule: var(--warning)"><span>Notifications</span><b>{{ h.career.unread }}</b><small>unread</small></div>
        </div>

        <div class="two">
          <!-- the next match -->
          <section class="panel next-match">
            <div class="panel-head"><h2 class="title">Next match</h2><span class="spacer"></span>
              @if (h.next; as n) { <span class="chip">{{ n.competition ?? h.career.competition }}@if (n.round) { <span> · Round {{ n.round }}</span> }</span> }
            </div>
            @if (h.next; as n) {
              <div class="versus">
                <div class="side">
                  <fl-crest kind="clubs" [id]="n.homeId" [name]="n.home" style="--crest-size: 62px" />
                  <b>{{ n.home }}</b>
                  <small>{{ n.homeId === h.career.clubId ? 'You' : 'Opponent' }}</small>
                </div>
                <div class="mid">
                  <span class="vs">V</span>
                  <b>{{ day(n.date) }}</b>
                  <small>{{ n.homeId === h.career.clubId ? 'Home' : 'Away' }}</small>
                </div>
                <div class="side">
                  <fl-crest kind="clubs" [id]="n.awayId" [name]="n.away" style="--crest-size: 62px" />
                  <b>{{ n.away }}</b>
                  <small>{{ n.awayId === h.career.clubId ? 'You' : 'Opponent' }}</small>
                </div>
              </div>
              @if (n.date <= (h.career.date ?? '')) {
                <p class="note">Match day: play it in FL26 and enter the score, or simulate it.</p>
                <div class="actions">
                  <button matButton="filled" routerLink="/fixtures">Go to the match</button>
                  <button matButton="outlined" routerLink="/tactics">Set line-up</button>
                  <button matButton="outlined" [disabled]="state.busy()" (click)="simulateMatch(n.id)">Simulate</button>
                </div>
              } @else {
                <div class="actions">
                  <button matButton="filled" (click)="state.continue()">Continue to match day</button>
                  <button matButton="outlined" routerLink="/tactics">Set line-up</button>
                </div>
              }
            } @else if (!h.career.managing) {
              <p class="empty-state">You are between jobs. Nothing is yours to play until a club takes you on.</p>
              <div class="actions"><button matButton="filled" routerLink="/jobs">Look for a job</button></div>
            } @else if (h.career.seasonOver) {
              <p class="empty-state">The season is over. You finished {{ ordinal(h.career.position) }}.</p>
              <div class="actions"><button matButton="filled" (click)="state.continue()">Continue</button></div>
            } @else {
              <p class="empty-state">No more matches this season. Continue to the end of the season.</p>
            }

            @if (h.last; as l) {
              <h3 class="section">Last result</h3>
              <a class="last" routerLink="/match" [queryParams]="{ id: l.fixture.id }">
                <span class="club"><fl-crest kind="clubs" [id]="l.fixture.homeId" [name]="l.fixture.home" style="--crest-size: 24px" />{{ l.fixture.home }}</span>
                <b class="sc" [class]="outcome(l.fixture, h.career.clubId)">{{ score(l.fixture) }}</b>
                <span class="club right">{{ l.fixture.away }}<fl-crest kind="clubs" [id]="l.fixture.awayId" [name]="l.fixture.away" style="--crest-size: 24px" /></span>
              </a>
              @for (g of l.goals; track $index) {
                <div class="goal" [class.right]="g.clubId === l.fixture.awayId">{{ g.minute }}' {{ g.scorer ?? 'Own goal' }}@if (g.assist) { <span class="muted"> ({{ g.assist }})</span> }</div>
              }
            }
          </section>

          <!-- the table -->
          <section class="panel table-panel">
            <div class="panel-head">
              <fl-crest kind="competitions" [id]="h.career.competitionId" [name]="h.career.competition ?? ''" style="--crest-size: 20px" />
              <h2 class="title">{{ h.career.competition }}</h2><span class="spacer"></span>
              <a class="more" routerLink="/competition">Full table ›</a>
            </div>
            <table class="plain">
              <thead><tr><th>#</th><th>Club</th><th class="num">P</th><th class="num">GD</th><th class="num">Pts</th></tr></thead>
              <tbody>
                @for (r of h.table; track r.clubId) {
                  <tr [class.yours]="r.yours">
                    <td class="pos">{{ r.position }}</td>
                    <td class="club-cell"><fl-crest kind="clubs" [id]="r.clubId" [name]="r.club" style="--crest-size: 20px" />{{ r.club }}</td>
                    <td class="num">{{ r.played }}</td>
                    <td class="num">{{ r.goalDifference > 0 ? '+' : '' }}{{ r.goalDifference }}</td>
                    <td class="num pts">{{ r.points }}</td>
                  </tr>
                }
              </tbody>
            </table>
            <h3 class="section">Latest messages</h3>
            @for (m of h.messages.slice(0, 4); track m.id) {
              <button class="message" [class.unread]="!m.read" (click)="openInbox()">
                <i></i><b>{{ m.subject }}</b><small>{{ shortDay(m.date) }}</small>
              </button>
            } @empty { <p class="empty-state">Nothing new.</p> }
          </section>
        </div>
      </div>
    }
  `,
  styles: `
    .home { display: flex; flex-direction: column; gap: 14px; min-height: 100%; }

    /* the greeting */
    .hero { position: relative; overflow: hidden; padding: 20px 22px 18px; border: 1px solid var(--line); border-radius: var(--radius);
      background: linear-gradient(100deg, var(--panel-2), var(--panel) 62%); }
    .hero .who { position: relative; z-index: 1; }
    .hero h1 { font: italic 700 44px/1 var(--heading); text-transform: uppercase; letter-spacing: .005em; }
    .where { display: flex; align-items: center; flex-wrap: wrap; gap: 7px; margin: 10px 0 0; color: var(--muted); font-size: 13.5px; }
    .where b { color: var(--text); }
    .next-up { padding-left: 10px; margin-left: 3px; border-left: 1px solid var(--line-strong); }
    .pills { display: flex; flex-wrap: wrap; gap: 8px; margin-top: 14px; }
    .pill { display: flex; align-items: baseline; gap: 8px; padding: 7px 14px; border: 1px solid var(--line); border-radius: 6px;
      background: rgba(0, 0, 0, .2); }
    .pill i { font: 600 9.5px 'Barlow', sans-serif; font-style: normal; text-transform: uppercase; letter-spacing: .11em; color: var(--faint); }
    .pill b { font: italic 700 18px var(--heading); }
    .pill small { color: var(--muted); font-size: 11.5px; }
    .pill .none { color: var(--faint); }
    .form-pill { align-items: center; }
    .pitch-art { position: absolute; right: 18px; top: 50%; translate: 0 -50%; width: 330px; height: 155px; opacity: .5;
      fill: none; stroke: var(--info); stroke-width: 1.4; stroke-opacity: .35; }

    /* the two panels */
    .two { display: grid; grid-template-columns: minmax(0, 1.08fr) minmax(0, 1fr); gap: 14px; align-items: start; }

    .versus { display: grid; grid-template-columns: 1fr auto 1fr; align-items: center; gap: 10px; padding: 18px 6px 20px;
      border-radius: 8px; background: linear-gradient(100deg, rgba(74, 140, 255, .12), transparent 45%, rgba(240, 80, 110, .1)); }
    .versus .side { display: flex; flex-direction: column; align-items: center; gap: 8px; text-align: center; min-width: 0; }
    .versus .side b { font: italic 700 19px/1.05 var(--heading); text-transform: uppercase; letter-spacing: .02em; }
    .versus .side small, .versus .mid small { font: 600 9.5px 'Barlow', sans-serif; text-transform: uppercase; letter-spacing: .11em; color: var(--faint); }
    .versus .mid { display: flex; flex-direction: column; align-items: center; gap: 4px; padding: 0 14px; }
    .versus .vs { font: italic 700 40px/1 var(--heading); color: var(--accent); }
    .versus .mid b { font-size: 13px; white-space: nowrap; }

    .last { display: grid; grid-template-columns: 1fr auto 1fr; align-items: center; gap: 12px; padding: 10px 12px; border-radius: 8px;
      background: var(--panel-2); color: inherit; text-decoration: none; }
    .last:hover { background: var(--hover); }
    .last .club { display: flex; align-items: center; gap: 8px; font-size: 13.5px; min-width: 0; }
    .last .club.right { justify-content: flex-end; }
    .last .sc { font: italic 700 24px var(--heading); }
    .last .sc.W { color: var(--win); } .last .sc.L { color: var(--loss); }
    .goal { font-size: 12.5px; color: var(--muted); padding: 2px 12px; }
    .goal.right { text-align: right; }

    .table-panel .pos { color: var(--muted); font-variant-numeric: tabular-nums; width: 26px; }
    .table-panel .pts { font-weight: 700; }
    .club-cell { display: flex; align-items: center; gap: 8px; }
    .more { color: var(--accent); text-decoration: none; font-size: 12px; font-weight: 600; text-transform: uppercase; letter-spacing: .06em; }
    .more:hover { text-decoration: underline; }

    .message { display: flex; align-items: center; gap: 9px; width: 100%; padding: 8px 2px; border: 0; border-bottom: 1px solid var(--line);
      background: none; color: var(--muted); text-align: left; cursor: pointer; font: inherit; font-size: 13px; }
    .message i { width: 6px; height: 6px; border-radius: 50%; background: transparent; flex: none; }
    .message.unread { color: var(--text); }
    .message.unread i { background: var(--loss); }
    .message b { font-weight: 600; flex: 1; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .message small { white-space: nowrap; color: var(--faint); font-size: 11.5px; }

    @media (max-width: 1250px) {
      .two { grid-template-columns: minmax(0, 1fr); }
      .pitch-art { display: none; }
    }
  `,
})
export class HomePage extends CareerPage {
  private readonly router = inject(Router);
  protected override readonly hints = 'A Open · Start Continue';
  protected readonly home = signal<HomeView | null>(null);
  protected readonly day = day;
  protected readonly money = money;
  protected readonly ordinal = ordinal;
  protected readonly score = score;
  protected readonly outcome = outcome;

  /** The manager's surname, which is what you would be called at the club. */
  protected readonly manager = computed(() => {
    const name = this.home()?.career.manager ?? '';
    return (name.split(' ').pop() || name || 'Boss').toUpperCase();
  });

  /** Morning, afternoon or evening — by the clock in the room, not the one in the save. */
  protected readonly greeting = computed(() => {
    const h = new Date().getHours();
    return h < 12 ? 'Good morning' : h < 18 ? 'Good afternoon' : 'Good evening';
  });

  /** Your own row in the table, for the points and goal difference beside the greeting. */
  protected readonly mine = computed(() => this.home()?.table.find(r => r.yours) ?? null);

  protected async load() {
    this.home.set(await this.api.home());
  }

  /** "Tomorrow", "In 5 days", or the date itself when it is further off than a fortnight. */
  protected whenNext(h: HomeView): string {
    const today = h.career.date;
    const next = h.next?.date;
    if (!today || !next) return '—';
    const days = Math.round((Date.parse(next + 'T12:00:00') - Date.parse(today + 'T12:00:00')) / 86_400_000);
    if (days <= 0) return 'Today';
    if (days === 1) return 'Tomorrow';
    return days <= 14 ? `In ${days} days` : this.shortDay(next);
  }

  /** Fri 20 Nov — the date without the year, which the strip has no room for. */
  protected shortDay(iso: string | null | undefined): string {
    if (!iso) return '—';
    return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { weekday: 'short', day: 'numeric', month: 'short' });
  }

  protected async simulateMatch(fixtureId: number) {
    if (await this.notify.guard(() => this.api.simulate(fixtureId))) await this.state.changed();
  }

  protected openInbox() {
    this.router.navigateByUrl('/inbox');
  }
}
