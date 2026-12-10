import { Component, computed, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { Router, RouterLink } from '@angular/router';
import { day, ordinal, outcome, score } from '../core/format';
import { Fixture, ManagerView, TrophiesView } from '../core/models';
import { CareerPage } from '../shared/career-page';
import { padFocus, sectionStep } from '../shared/pad-list';

/**
 * You, as the football world sees you: no number, but what you are known for, where, and your
 * record season by season against what was asked (docs/manager-market.md). Then the matches just
 * gone, and ending the career.
 */
@Component({
  selector: 'fl-manager',
  imports: [MatButtonModule, RouterLink],
  template: `
    @if (m(); as m) {
      <div class="screen no-tabs manager">
        <div class="scroll-all">
          <!-- who you are, without a number: what you are known for, where, and the record behind it -->
          <div class="cv-row">
            <section tabindex="0" data-read class="panel who">
              <div class="me">
                <span class="plate">{{ initials(m.name) }}</span>
                <div><h1>{{ m.name }}</h1>
                  <small>{{ summaryLine(m) }}</small>
                  <div class="chips"><span class="chip club">{{ m.managing ? m.club : 'Between jobs' }}</span></div>
                </div>
              </div>
              <span class="label">What you are known for</span>
              @for (l of m.labels ?? []; track l.key) {
                <div class="lab" [class.fade]="l.fading">
                  <b><i class="dot" [class]="l.tone"></i>{{ l.title }}</b>
                  <small>{{ l.why }}</small>
                </div>
              } @empty {
                <p class="muted">Nothing yet. A season or two and the game will have a word for you.</p>
              }
              <span class="label">Where you are known</span>
              <div>
                @for (k of m.known ?? []; track k.nationId) {
                  <div class="kn" [class.rest]="k.continent">
                    <b>{{ k.country }}</b>
                    <span class="lvl"><small>{{ k.words }}</small><span class="lv">@for (i of [1, 2, 3, 4]; track i) {<i [class.on]="i <= k.level"></i>}</span></span>
                    <small class="w">{{ k.why }}</small>
                  </div>
                } @empty {
                  <p class="muted">Nobody yet. Your first season will change that.</p>
                }
              </div>
            </section>

            <section tabindex="0" data-read class="panel record">
              <div class="rec-head"><h2 class="title">Your record</h2><small class="muted">What every board reads before it calls</small></div>
              <div class="sum">
                <div><small>Titles</small><b>{{ totals(m).titles }}</b></div>
                <div><small>Cups</small><b>{{ totals(m).cups }}</b></div>
                <div><small>Promotions</small><b>{{ totals(m).promotions }}</b></div>
                <div><small>Did what was asked</small><b>{{ totals(m).met }} of {{ totals(m).asked }}</b></div>
                <div><small>Sacked</small><b [class.bad]="totals(m).sacked > 0">{{ totals(m).sacked }}</b></div>
              </div>
              <div class="cv h"><span>Season</span><span>Job</span><span>Asked</span><span>Finished</span><span>Beyond the league</span><span>What a board reads</span></div>
              <div class="cv-list">
                @for (r of m.record ?? []; track $index) {
                  <div class="cv" tabindex="0" data-read [class.nt]="r.kind === 'nation'">
                    <span class="y">{{ r.season }}</span>
                    <span class="c"><b>{{ r.job }}</b><small>{{ r.league }}</small></span>
                    <span>{{ r.asked }}</span>
                    <span class="f">{{ r.finished }}</span>
                    <span class="x">{{ r.beyond }}</span>
                    <span><span class="pill" [class]="r.tone">{{ r.verdict }}</span></span>
                  </div>
                } @empty {
                  <p class="muted">No seasons yet. Your record starts when your first season is written up.</p>
                }
              </div>
              <div class="say">
                <b>The last twelve months:</b>
                {{ (m.lately ?? []).length ? (m.lately ?? []).join(' ') : 'Nothing has changed in how the game sees you.' }}
                @if (m.watching > 0) {
                  <a routerLink="/jobs/watching">{{ m.watching === 1 ? 'One club is' : m.watching + ' clubs are' }} keeping an eye on you →</a>
                } @else {
                  <a routerLink="/jobs/watching">Who is watching you →</a>
                }
              </div>
            </section>
          </div>

          <div class="mgr-row">
            <div class="mgr-col">
              <section tabindex="0" data-read class="panel">
                <span class="label">Career record</span>
                <div class="six">
                  <div class="tile"><span class="label">Games</span><b class="n">{{ m.played }}</b></div>
                  <div class="tile"><span class="label">Wins</span><b class="n good">{{ m.won }}</b></div>
                  <div class="tile"><span class="label">Draws</span><b class="n">{{ m.drawn }}</b></div>
                  <div class="tile"><span class="label">Losses</span><b class="n bad">{{ m.lost }}</b></div>
                  <div class="tile"><span class="label">Seasons</span><b class="n accent">{{ m.seasons.length }}</b></div>
                  <div class="tile"><span class="label">Win %</span><b class="n info">{{ m.played ? ((m.won * 100) / m.played).toFixed(0) : '—' }}</b></div>
                </div>
                <div class="wdl">
                  <span class="w" [style.width.%]="share(m.won, m.played)"></span>
                  <span class="d" [style.width.%]="share(m.drawn, m.played)"></span>
                  <span class="l" [style.width.%]="share(m.lost, m.played)"></span>
                </div>
                <div class="wdl-key">
                  <span>{{ share(m.won, m.played) }}% won</span>
                  <span>{{ share(m.drawn, m.played) }}% drawn</span>
                  <span>{{ share(m.lost, m.played) }}% lost</span>
                </div>
              </section>
            </div>

            <div class="mgr-col">
              <section tabindex="0" data-read class="panel grow">
                <span class="label">Career path</span>
                <div class="path">
                  @for (p of path(m); track p.key) {
                    <div class="spell" [class.now]="p.now">
                      <i [style.background]="p.colour" [style.boxShadow]="'0 0 0 4px ' + p.halo"></i>
                      <span class="what"><b>{{ p.club }}</b><small>{{ p.span }}{{ p.league ? ' · ' + p.league : '' }}</small></span>
                      <span class="figures">
                        <span><b class="n">{{ p.games }}</b><small>games</small></span>
                        <span><b class="n good">{{ p.win }}</b><small>win %</small></span>
                        <span><b class="n accent">{{ p.best }}</b><small>best</small></span>
                      </span>
                    </div>
                  }
                  @if (path(m).length === 0) { <p class="muted">Your first job is the one you are in.</p> }
                </div>
              </section>
            </div>

            <div class="mgr-col">
              <section tabindex="0" data-read class="panel">
                <div class="cab-head"><span class="label">Trophy cabinet</span><a routerLink="/manager/trophies">All trophies →</a></div>
                <div class="cabinet">
                  @for (t of cabinet(m); track t.key + t.year) {
                    <div class="trophy" [class.won]="t.won">
                      <svg viewBox="0 0 34 40" aria-hidden="true">
                        <path d="M8 3h18v9c0 6-4 11-9 11S8 18 8 12z" [attr.fill]="t.colour" />
                        <path d="M8 6H3c0 6 3 9 6 9M26 6h5c0 6-3 9-6 9" [attr.stroke]="t.colour" stroke-width="2.5" fill="none" />
                        <rect x="14" y="23" width="6" height="8" [attr.fill]="t.colour" />
                        <rect x="9" y="31" width="16" height="5" rx="1.5" [attr.fill]="t.colour" />
                      </svg>
                      <div class="name">{{ t.key }}</div>
                      <div class="year">{{ t.year }}</div>
                    </div>
                  }
                </div>
              </section>
            </div>
          </div>

          <div class="two">
            <!-- the diary -->
            <article class="paper diary">
              <header>
                <b class="title">Manager's diary</b>
                <span class="sig">{{ surname(m.name) }}</span>
              </header>
              <div class="strip">
                <div><span>Season</span><b>{{ season() }}</b></div>
                <div><span>Played</span><b>{{ m.played }}</b></div>
                <div><span>W–D–L</span><b>{{ m.won }}–{{ m.drawn }}–{{ m.lost }}</b></div>
                <div><span>League pos.</span><b>{{ ordinal(state.info()?.position) }}</b></div>
              </div>
              <h3 class="month">{{ month() }}</h3>
              @for (f of recent(); track f.id) {
                <div class="entry">
                  <span class="date">{{ dayMonth(f.date) }}</span>
                  <i class="mark" [class]="result(f)"></i>
                  <div>
                    <b>{{ f.home }} {{ score(f) }} {{ f.away }}</b>
                    <em>{{ f.competition ?? 'League' }}{{ f.stage ? ' · ' + f.stage : '' }}</em>
                  </div>
                </div>
              } @empty {
                <p class="quiet">Nothing played yet. The matches you take charge of will be written here.</p>
              }
            </article>

            <div class="stack">
              <section tabindex="0" data-read class="panel rule-loss end">
                <div class="panel-head"><h2 class="title">End career</h2></div>
                <p class="muted">Retire {{ m.name }}. This save is closed for good. The world keeps the transfers you made, and a
                  snapshot of the database is taken first. Other saves are not affected.</p>
                <div class="actions">
                  @if (confirm()) {
                    <button matButton="filled" class="danger-button" (click)="end()">Press again to end it</button>
                    <button matButton="outlined" (click)="confirm.set(false)">Keep playing</button>
                  } @else {
                    <button matButton="outlined" class="danger-button" (click)="confirm.set(true)">End this career…</button>
                  }
                </div>
              </section>
            </div>
          </div>
        </div>
      </div>
    }
  `,
  styles: `
    .cab-head { display: flex; justify-content: space-between; align-items: baseline; }
    .cab-head a { font-size: 12px; color: var(--accent); text-decoration: none; }
    /* ------------------------------------------- the career, in the canvas's three columns */
    .mgr-row { display: grid; grid-template-columns: minmax(0, .95fr) minmax(0, 1.15fr) minmax(0, .9fr); gap: 18px; }
    .mgr-col { display: flex; flex-direction: column; gap: 18px; min-width: 0; }
    .mgr-col > .panel { display: flex; flex-direction: column; gap: 12px; }
    .mgr-col > .panel.grow { flex: 1; }
    .mgr-row .muted { color: var(--faint); font-size: 12px; }
    .mgr-row .tile { padding: 12px 14px; border-radius: 12px; background: rgba(255, 255, 255, .03); border: 1px solid var(--line); }
    .mgr-row .tile b { display: block; margin-top: 4px; font-size: 24px; }
    .mgr-row .n.good { color: #6fe6d3; } .mgr-row .n.bad { color: var(--pink); }
    .mgr-row .n.accent { color: var(--accent); } .mgr-row .n.info { color: #8cc4ff; }

    /* ------------------------------------------- you, as board 43 lays it out */
    .cv-row { display: grid; grid-template-columns: minmax(340px, 430px) minmax(0, 1fr); gap: 18px; margin-bottom: 18px; }
    .who, .record { display: flex; flex-direction: column; gap: 10px; min-width: 0; }
    .who .me { display: flex; align-items: center; gap: 14px; }
    .who .plate { width: 58px; height: 58px; border-radius: 50%; display: grid; place-items: center; flex: none;
      background: linear-gradient(160deg, #2a3346, #161d2c); font: 700 20px var(--heading); color: #f2e6d6; }
    .who h1 { font-size: 25px; margin: 0; }
    .who .me small { color: var(--faint); font-size: 12.5px; }
    .who .chips { display: flex; gap: 8px; margin-top: 6px; }
    .who .chip { font-size: 12px; padding: 4px 10px; border-radius: 8px; background: var(--fill); }
    .who .chip.club { background: rgba(196, 140, 98, .18); color: #e3b48c; }
    .who .label { margin-top: 6px; }
    .lab { display: flex; flex-direction: column; gap: 2px; padding: 9px 12px; border-radius: 12px; background: rgba(0, 0, 0, .22);
      border: 1px solid var(--line); }
    .lab b { font: 700 15px var(--heading); display: flex; align-items: center; gap: 8px; }
    .lab small { color: var(--faint); font-size: 12.5px; line-height: 1.35; }
    .lab.fade { opacity: .62; }
    .dot { width: 9px; height: 9px; border-radius: 50%; background: var(--muted); }
    .dot.good { background: var(--good); } .dot.bad { background: var(--loss); } .dot.even { background: #8cc4ff; }
    .kn { display: grid; grid-template-columns: minmax(0, 1fr) auto; gap: 2px 10px; align-items: center; font-size: 13px;
      padding: 6px 0; border-bottom: 1px solid var(--line); }
    .kn b { font: 700 14.5px var(--heading); }
    .kn.rest b { color: var(--muted); }
    .kn small { color: var(--faint); font-size: 12px; }
    .kn .w { grid-column: 1 / -1; }
    .kn .lvl { display: flex; align-items: center; gap: 8px; }
    .kn .lvl small { color: var(--muted); }
    .lv { display: inline-flex; gap: 3px; }
    .lv i { width: 16px; height: 6px; border-radius: 3px; background: rgba(255, 255, 255, .1); }
    .lv i.on { background: #8cc4ff; }
    .rec-head { display: flex; align-items: baseline; gap: 12px; }
    .rec-head small { margin-left: auto; }
    .sum { display: grid; grid-template-columns: repeat(5, minmax(0, 1fr)); gap: 10px; }
    .sum > div { padding: 10px 12px; border-radius: 12px; background: rgba(255, 255, 255, .03); border: 1px solid var(--line); }
    .sum small { display: block; font-size: 10.5px; text-transform: uppercase; letter-spacing: .1em; color: var(--faint); }
    .sum b { display: block; margin-top: 3px; font: 700 22px var(--heading); }
    .sum b.bad { color: var(--loss); }
    .cv-list { display: flex; flex-direction: column; gap: 6px; }
    .cv { display: grid; grid-template-columns: 70px minmax(0, 1.2fr) 80px 92px minmax(0, 1.6fr) 120px; gap: 12px; align-items: center;
      padding: 9px 14px; border-radius: 12px; border: 1px solid var(--line); background: rgba(0, 0, 0, .2); font-size: 13.5px; }
    .cv.h { background: none; border-color: transparent; padding: 0 14px; font: 600 10.5px var(--body-font); letter-spacing: .12em;
      text-transform: uppercase; color: var(--faint); }
    .cv:focus { outline: none; border-color: var(--accent); background: rgba(245, 184, 61, .09); }
    .cv .y { font: 700 14px var(--heading); color: var(--muted); }
    .cv .c b { display: block; font: 700 15px var(--heading); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .cv .c small { color: var(--faint); font-size: 12px; }
    .cv .f { font: 800 16px var(--heading); }
    .cv .x { color: var(--muted); font-size: 12.5px; line-height: 1.35; }
    .cv.nt { background: rgba(155, 123, 255, .06); }
    .pill { display: inline-block; font-size: 12px; font-weight: 600; padding: 3px 10px; border-radius: 999px;
      background: rgba(255, 255, 255, .06); color: var(--muted); }
    .pill.good { background: rgba(61, 217, 193, .14); color: #6fe6d3; }
    .pill.bad { background: rgba(255, 140, 151, .14); color: #ff8c97; }
    .pill.even { background: rgba(140, 196, 255, .12); color: #8cc4ff; }
    .say { margin-top: auto; padding: 12px 14px; border-radius: 12px; background: rgba(90, 169, 255, .07);
      border: 1px solid rgba(90, 169, 255, .25); font-size: 14px; line-height: 1.45; color: var(--muted); }
    .say b { color: var(--text); }
    .say a { display: block; margin-top: 6px; color: var(--accent); text-decoration: none; font-size: 13px; }
    @media (max-width: 1250px) { .cv-row { grid-template-columns: minmax(0, 1fr); } }

    .six { display: grid; grid-template-columns: repeat(6, minmax(0, 1fr)); gap: 10px; }
    .six b { font-size: 26px; }
    .wdl { display: flex; height: 12px; border-radius: 6px; overflow: hidden; }
    .wdl .w { background: var(--good); } .wdl .d { background: var(--draw); } .wdl .l { background: var(--loss); }
    .wdl-key { display: flex; gap: 18px; font-size: 12px; color: var(--faint); }

    .path { display: flex; flex-direction: column; gap: 8px; overflow-y: auto; min-height: 0; }
    .spell { display: grid; grid-template-columns: 16px minmax(0, 1fr) auto; gap: 12px; align-items: center;
      padding: 12px 14px; border-radius: 12px; background: rgba(255, 255, 255, .025); border: 1px solid var(--line); }
    .spell.now { background: rgba(245, 184, 61, .07); border-color: var(--accent-line); }
    .spell i { width: 14px; height: 14px; border-radius: 50%; }
    .spell .what b { display: block; font-weight: 600; font-size: 15px; }
    .spell .what small { display: block; font-size: 12px; color: var(--faint); margin-top: 3px; }
    .spell .figures { display: flex; gap: 16px; text-align: right; }
    .spell .figures b { display: block; font-size: 18px; }
    .spell .figures small { font-size: 10px; color: var(--faint); }

    .cabinet { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 10px; }
    .trophy { border-radius: 12px; padding: 14px 10px; text-align: center; background: rgba(255, 255, 255, .02);
      border: 1px solid var(--line); opacity: .6; }
    .trophy.won { background: rgba(245, 184, 61, .06); border-color: rgba(245, 184, 61, .25); opacity: 1; }
    .trophy svg { width: 28px; height: 32px; }
    .trophy .name { font-size: 12px; font-weight: 600; margin-top: 6px; }
    .trophy .year { font-size: 10px; color: var(--faint); margin-top: 2px; }

    @media (max-width: 1500px) { .mgr-row { grid-template-columns: minmax(0, 1fr) minmax(0, 1fr); } }
    .manager { min-height: 0; }

    .hero { display: grid; grid-template-columns: auto 1fr minmax(260px, 360px); gap: 22px; align-items: center;
      padding: 18px 22px; border: 1px solid var(--line); border-radius: var(--radius);
      background: linear-gradient(100deg, var(--panel-2), #241a4e 70%); }
    .hero .plate { display: grid; place-items: center; width: 78px; height: 86px; background: var(--accent); color: var(--accent-ink);
      font: 700 32px var(--heading); clip-path: polygon(14% 0, 100% 0, 86% 100%, 0 100%); }
    .hero .eyebrow { display: block; font: 600 9.5px var(--body-font); text-transform: uppercase; letter-spacing: .12em; color: var(--muted); }
    .hero h1 { margin: 3px 0 0; font: 700 42px/1 var(--heading); }
    .hero p { margin: 6px 0 0; color: var(--muted); font-size: 13.5px; }

    .tile-strip b.win { color: var(--win); }
    .tile-strip b.loss { color: var(--loss); }
    .tile-strip b.accent { color: var(--accent); }

    .two { display: grid; grid-template-columns: minmax(0, 1fr) minmax(0, 1fr); gap: 14px; align-items: start; }

    /* the diary */
    .diary header { display: flex; align-items: baseline; gap: 12px; padding-bottom: 10px; border-bottom: 2px solid var(--paper-ink); }
    .diary .title { font: 700 22px var(--heading); }
    .diary .sig { margin-left: auto; font-family: var(--serif); font-style: italic; font-size: 19px; }
    .diary .strip { display: grid; grid-auto-flow: column; grid-auto-columns: 1fr; gap: 10px; margin: 12px 0 18px;
      padding: 10px 12px; background: #1e2a56; border-radius: 3px; }
    .diary .strip span { display: block; font: 600 8.5px var(--body-font); text-transform: uppercase; letter-spacing: .12em; color: #9fb0e0; }
    .diary .strip b { display: block; margin-top: 2px; font: 700 18px var(--heading); color: #f0e5cf; }
    .diary .month { margin: 0 0 8px; font-family: var(--serif); font-style: italic; font-size: 26px; color: var(--paper-red); font-weight: 400; }
    .diary .entry { display: grid; grid-template-columns: 64px 22px 1fr; gap: 12px; align-items: center; padding: 8px 0;
      border-bottom: 1px solid var(--paper-line); }
    .diary .date { display: grid; place-items: center; height: 22px; border: 1px solid var(--paper-red); border-radius: 2px;
      font: 600 9.5px var(--body-font); letter-spacing: .06em; color: var(--paper-red); text-transform: uppercase; }
    .diary .mark { width: 20px; height: 20px; border-radius: 3px; background: #8793bf; }
    .diary .mark.W { background: #2f9e5e; } .diary .mark.L { background: #c0394f; } .diary .mark.D { background: #6d79a8; }
    .diary .entry b { display: block; font-family: var(--serif); font-size: 16px; }
    .diary .entry em { font-family: var(--serif); font-size: 13px; color: var(--paper-muted); }
    .diary .quiet { color: var(--paper-muted); font-style: italic; }

    .good { color: var(--good); }
    .end .actions { margin-top: 10px; }

    @media (max-width: 1250px) { .two { grid-template-columns: minmax(0, 1fr); } .hero { grid-template-columns: auto 1fr; } }
  `,
})
export class ManagerPage extends CareerPage {
  private readonly router = inject(Router);
  protected override readonly hints = '✥ Panels · LT / RT Sections · Y Who is watching you';
  protected override readonly hasSecondary = true;

  /** Y: the clubs keeping an eye on you. */
  protected override secondary() {
    void this.router.navigate(['/jobs/watching']);
  }

  /** LT / RT: who you are, your record, the career in figures, the path, the cabinet. */
  protected override tabStep(step: number) {
    return sectionStep('.manager section.panel', step);
  }
  protected readonly m = signal<ManagerView | null>(null);

  /** A share of the whole, rounded, for the win–draw–loss bar. */
  protected share(part: number, whole: number): number {
    return whole > 0 ? Math.round((part / whole) * 100) : 0;
  }

  /**
   * Every job you have held, newest first, with the one you are in at the top. The spells the
   * career keeps carry the record; the season rows say where each one finished.
   */
  protected path(m: ManagerView) {
    const spells = m.spells ?? [];
    const best = (club: string) => {
      // where a club finished: a season you left before its end is not a finish
      const finishes = m.seasons.filter(s => s.club === club && !s.left).map(s => s.position);
      return finishes.length ? ordinal(Math.min(...finishes)) : '—';
    };
    return spells.map((sp, i) => {
      const played = sp.record.played;
      return {
        key: sp.club + sp.started,
        club: sp.club,
        span: `${this.dayMonth(sp.started)} – ${sp.ended ? this.dayMonth(sp.ended) : 'now'}`,
        league: sp.kind === 'nation' ? 'National team' : (sp.ended ? sp.why : 'in the job'),
        games: played,
        win: played ? Math.round((sp.record.won / played) * 100) : 0,
        best: best(sp.club),
        now: !sp.ended,
        colour: !sp.ended ? '#F5B83D' : ['#5AA9FF', '#8B7CFF', '#3DD9C1', '#FF8C97'][i % 4],
        halo: !sp.ended ? 'rgba(245,184,61,.25)' : 'rgba(255,255,255,.04)',
      };
    });
  }

  /**
   * The cabinet: the trophies you have won, newest first (CareerGame.Trophies), and empty shelves
   * for the rest. The whole list, with your best in every competition, is on the Trophies tab.
   */
  protected cabinet(_m: ManagerView) {
    const colours: Record<string, string> = { league: '#F5B83D', cup: '#3DD9C1', continental: '#5AA9FF', international: '#8B7CFF' };
    const cabinet = (this.honours()?.trophies ?? [])
      .map(t => ({ key: t.competition, year: t.season, won: true, colour: colours[t.kind] ?? '#F5B83D' }));
    while (cabinet.length < 6) {
      cabinet.push({ key: cabinet.length < 3 ? 'Still to win' : 'Empty shelf', year: '—', won: false, colour: '#3A4458' });
    }
    return cabinet.slice(0, 6).map((t, i) => ({ ...t, key: t.key, year: t.year, id: i }));
  }
  protected readonly played = signal<Fixture[]>([]);
  protected readonly honours = signal<TrophiesView | null>(null);
  protected readonly confirm = signal(false);
  protected readonly day = day;
  protected readonly ordinal = ordinal;
  protected readonly score = score;
  protected readonly season = computed(() => this.state.info()?.season ?? '');
  protected readonly nation = computed(() => this.state.info()?.nation ?? '');

  /** The last few matches, newest first: what the diary is a diary of. */
  protected readonly recent = computed(() =>
    this.played().filter(f => f.homeGoals !== null).slice(-7).reverse());

  protected readonly month = computed(() => {
    const d = this.recent()[0]?.date ?? this.state.info()?.date;
    return d ? new Date(d + 'T12:00:00').toLocaleDateString('en-GB', { month: 'long', year: 'numeric' }) : '';
  });

  protected result(f: Fixture): string {
    return outcome(f, this.state.info()?.clubId ?? null);
  }

  /** "5 seasons · 2 clubs · 1 country": the career in a line. */
  protected summaryLine(m: ManagerView): string {
    const spells = m.spells ?? [];
    const clubs = new Set(spells.filter(s => s.kind === 'club').map(s => s.club)).size;
    const countries = new Set(spells.filter(s => s.kind === 'nation').map(s => s.club)).size;
    const n = (k: number, one: string, many: string) => `${k} ${k === 1 ? one : many}`;
    return [n(m.seasons.length, 'season', 'seasons'), n(clubs, 'club', 'clubs'), countries ? n(countries, 'country', 'countries') : '']
      .filter(Boolean).join(' · ');
  }

  /** The figures over the record: titles, cups, promotions, asks met, sackings. */
  protected totals(m: ManagerView) {
    const rows = (m.record ?? []).filter(r => r.tone !== 'now');
    const clubs = rows.filter(r => r.kind === 'club');
    const asked = clubs.filter(r => r.asked !== '—' && r.verdict !== 'Left mid-season');
    return {
      titles: clubs.filter(r => r.finished === '1st' && r.verdict !== 'Left mid-season').length,
      cups: rows.reduce((n, r) => n + (r.beyond.match(/(^|· )Won the /g)?.length ?? 0), 0),
      promotions: clubs.filter(r => r.verdict === 'Went up').length,
      met: asked.filter(r => r.tone === 'good').length,
      asked: asked.length,
      sacked: rows.filter(r => r.verdict === 'Sacked').length,
    };
  }

  protected initials(name: string): string {
    const words = name.split(' ').filter(w => w.length > 1);
    return (words.length > 1 ? words[0][0] + words[words.length - 1][0] : name.slice(0, 2)).toUpperCase();
  }

  protected surname(name: string): string {
    return name.split(' ').pop() ?? name;
  }

  protected dayMonth(iso: string): string {
    return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { day: '2-digit', month: 'short' }).toUpperCase();
  }

  protected async load() {
    const club = this.state.info()?.clubId ?? null;
    const [m, fixtures, honours] = await Promise.all([
      this.api.manager(),
      this.api.fixtures({ clubId: club ?? undefined, all: true }).catch(() => [] as Fixture[]),
      this.api.trophies().catch(() => null),
    ]);
    this.m.set(m);
    this.honours.set(honours);
    // `all` widens the answer to the whole competition, so the diary picks its own club back out
    this.played.set(club === null ? fixtures : fixtures.filter(f => f.homeId === club || f.awayId === club));
    padFocus('.manager [data-read]');
  }

  protected async end() {
    await this.notify.guard(async () => {
      const r = await this.api.end();
      this.notify.info(`Career ended. Snapshot: ${r.snapshot}`);
      await this.state.changed();
      this.router.navigateByUrl('/new');
    });
  }
}
