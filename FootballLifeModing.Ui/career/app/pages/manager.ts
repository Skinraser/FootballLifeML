import { Component, computed, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { Router, RouterLink } from '@angular/router';
import { day, ordinal, outcome, score } from '../core/format';
import { Fixture, ManagerView, TrophiesView } from '../core/models';
import { CareerPage } from '../shared/career-page';
import { padFocus, sectionStep } from '../shared/pad-list';

/** The five steps a reputation climbs, and where each begins. */
const STANDING = [
  { name: 'Local', at: 0 }, { name: 'Regional', at: 20 }, { name: 'National', at: 40 },
  { name: 'Continental', at: 65 }, { name: 'World class', at: 85 },
];

/** You: your record, the seasons behind you, the matches just gone, and ending the career. */
@Component({
  selector: 'fl-manager',
  imports: [MatButtonModule, RouterLink],
  template: `
    @if (m(); as m) {
      <div class="screen no-tabs manager">
        <div class="scroll-all">
          <!-- who you are, as the canvas lays the career out: you, your record, your cabinet -->
          <div class="mgr-row">
            <div class="mgr-col">
              <section tabindex="0" data-read class="panel profile">
                <div class="ring" role="img" [attr.aria-label]="'Reputation ' + m.reputation + ' of 100'"
                     [style.background]="'conic-gradient(var(--accent) 0 ' + m.reputation + '%, rgba(255,255,255,.07) ' + m.reputation + '%)'">
                  <span class="plate">{{ initials(m.name) }}</span>
                </div>
                <span class="rank-badge">{{ rank() }}</span>
                <h1>{{ m.name }}</h1>
                <p class="under">{{ nation() ? nation() + ' · ' : '' }}career started {{ day(m.startedAt) }}</p>
                <div class="chips">
                  <span class="chip club">{{ m.club }}</span>
                  @if (!m.managing) { <span class="chip">Between jobs</span> }
                </div>
                <div class="three">
                  <div class="tile"><span class="label">Reputation</span><b class="n accent">{{ m.reputation }}</b></div>
                  <div class="tile"><span class="label">Clubs up to</span><b class="n">{{ m.ceiling }}</b></div>
                  <div class="tile"><span class="label">Yours is</span><b class="n info">{{ m.managing ? m.standing : '—' }}</b></div>
                </div>
              </section>

              <section tabindex="0" data-read class="panel grow">
                <span class="label">What your reputation is made of</span>
                <div class="moves">
                  @for (r of (m.history ?? []).slice(0, 8); track r.day + r.reason) {
                    <div class="move">
                      <div class="line"><span class="muted">{{ r.reason }}</span>
                        <span class="n" [style.color]="r.delta >= 0 ? '#6FE6D3' : '#FF8C97'">{{ r.delta > 0 ? '+' : '' }}{{ r.delta }}</span></div>
                      <div class="bar"><i [style.width.%]="r.after" [style.background]="r.delta >= 0 ? '#3DD9C1' : '#FF8C97'"></i></div>
                      <small>{{ r.detail }}</small>
                    </div>
                  }
                  @if ((m.history ?? []).length === 0) {
                    <p class="muted">Nothing has moved it yet. It moves when your first season is written up.</p>
                  }
                </div>
              </section>
            </div>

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
                  @for (t of cabinet(m); track t.key) {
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

              <section tabindex="0" data-read class="panel">
                <span class="label">Your job{{ m.managing ? ' · ' + m.club : '' }}</span>
                <div class="two-tiles">
                  <div class="tile"><span class="label">In the job since</span><b class="n">{{ m.managing ? dayMonth(m.since) : '—' }}</b></div>
                  <div class="tile"><span class="label">Board</span><b class="n accent">{{ state.info()?.confidence ?? 0 }}%</b></div>
                </div>
                <p class="muted">{{ m.managing
                  ? 'Your club stands at ' + m.standing + ' of 100; clubs up to ' + m.ceiling + ' will look at you.'
                  : 'Nobody has you under contract. Apply from the Jobs screen.' }}</p>
              </section>

              <section tabindex="0" data-read class="panel grow">
                <span class="label">Seasons behind you</span>
                <div class="seasons">
                  <!-- newest on top, as the server sends them -->
                  @for (s of m.seasons; track s.season + s.club) {
                    <!-- a season you left before its end: where the club stood the day you went -->
                    <div class="season-row" [class.left]="s.left" [title]="s.left ? 'Where they stood when you left, after ' + s.played + ' matches' : ''">
                      <span class="n yr">{{ s.season }}</span>
                      <span class="club">{{ s.club }}<small>{{ s.competition }}@if (s.left) { · {{ s.why }} {{ dayMonth(s.left) }}, after {{ s.played }} matches }</small></span>
                      <span class="n fin" [class.good]="!s.left && s.position <= 3">{{ ordinal(s.position) }}</span>
                      <span class="n pts">{{ s.points }}</span>
                    </div>
                  }
                  @if (m.seasons.length === 0) { <p class="muted">No finished seasons yet.</p> }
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

    .profile { align-items: center; text-align: center;
      background: radial-gradient(400px 220px at 50% 0%, rgba(245, 184, 61, .16), transparent 70%), var(--card-face); }
    .profile .ring { width: 124px; height: 124px; border-radius: 50%; display: grid; place-items: center; }
    .profile .plate { width: 108px; height: 108px; border-radius: 50%; display: grid; place-items: center;
      background: linear-gradient(160deg, #2a3346, #161d2c); font: 700 38px var(--heading); color: #f2e6d6; }
    .profile .rank-badge { margin-top: -14px; font-size: 11px; font-weight: 700; padding: 4px 12px; border-radius: 8px;
      background: var(--accent); color: var(--accent-ink); text-transform: uppercase; letter-spacing: .06em; }
    .profile h1 { font-size: 32px; margin-top: 10px; }
    .profile .under { margin: 6px 0 0; font-size: 13px; color: var(--faint); }
    .profile .chips { display: flex; gap: 8px; }
    .profile .chip { font-size: 12px; padding: 5px 10px; border-radius: 8px; background: var(--fill); border: 0; }
    .profile .chip.club { background: rgba(196, 140, 98, .18); color: #e3b48c; }
    .profile .three { width: 100%; display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 10px; }
    .profile .three b { font-size: 20px; }

    .moves { display: flex; flex-direction: column; gap: 11px; overflow-y: auto; min-height: 0; }
    .move .line { display: flex; justify-content: space-between; font-size: 13px; }
    .move .bar { height: 6px; border-radius: 3px; background: rgba(255, 255, 255, .06); margin-top: 5px; overflow: hidden; }
    .move .bar i { display: block; height: 100%; border-radius: 3px; }
    .move small { display: block; margin-top: 4px; font-size: 11px; color: var(--faint); }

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

    .two-tiles { display: grid; grid-template-columns: 1fr 1fr; gap: 10px; }
    .two-tiles b { font-size: 20px; }
    .seasons { display: flex; flex-direction: column; gap: 6px; overflow-y: auto; min-height: 0; }
    .season-row { display: grid; grid-template-columns: 58px minmax(0, 1fr) 44px 40px; gap: 10px; align-items: center; font-size: 13px; }
    .season-row .yr { color: var(--faint); font-size: 13px; }
    .season-row .club small { display: block; font-size: 11px; color: var(--faint); }
    .season-row .fin { text-align: right; }
    .season-row .fin.good { color: #6fe6d3; }
    .season-row .pts { text-align: right; color: var(--muted); }
    .season-row.left .fin, .season-row.left .pts { color: var(--faint); font-style: italic; }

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

    .standing .steps { display: flex; gap: 3px; }
    .standing .steps i { flex: 1; height: 7px; border-radius: 2px; background: rgba(255, 255, 255, .1); }
    .standing .steps i.on { background: var(--step, var(--accent)); }
    .standing .names { display: flex; gap: 3px; margin-top: 4px; }
    .standing .names span { flex: 1; font: 600 8.5px var(--body-font); text-transform: uppercase; letter-spacing: .06em;
      color: var(--faint); text-align: center; }
    .standing .names span.on { color: var(--accent); }
    .standing b { display: block; margin-top: 8px; font: 700 26px var(--heading); color: var(--accent); text-align: right; }
    .standing small { display: block; margin-top: 2px; font-size: 11px; color: var(--muted); text-align: right; }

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

    .reputation .lead { margin: 0 0 12px; font-size: 12.5px; line-height: 1.5; }
    .reputation .move { display: grid; grid-template-columns: 46px minmax(0, 1fr) 42px; gap: 12px; align-items: baseline;
      padding: 9px 0; border-top: 1px solid var(--line); }
    .reputation .delta { font: 700 20px var(--heading); color: var(--muted); text-align: right; }
    .reputation .delta.up { color: var(--good); }
    .reputation .delta.down { color: var(--loss); }
    .reputation .move b { display: block; font-size: 13px; }
    .reputation .move em { display: block; margin-top: 2px; font-size: 11.5px; color: var(--muted); font-style: normal; line-height: 1.45; }
    .reputation .after { font: 600 12px var(--body-font); color: var(--faint); text-align: right; }

    .good { color: var(--good); }
    .end .actions { margin-top: 10px; }

    @media (max-width: 1250px) { .two { grid-template-columns: minmax(0, 1fr); } .hero { grid-template-columns: auto 1fr; } }
  `,
})
export class ManagerPage extends CareerPage {
  private readonly router = inject(Router);
  protected override readonly hints = '✥ Panels · LT / RT Sections · Y All trophies';
  protected override readonly hasSecondary = true;

  /** Y: the whole trophy cabinet, season by season. */
  protected override secondary() {
    void this.router.navigate(['/manager/trophies']);
  }

  /** LT / RT: the profile, the record, the path, the cabinet, the job, the seasons behind you. */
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
  protected readonly standing = STANDING;
  protected readonly season = computed(() => this.state.info()?.season ?? '');
  protected readonly nation = computed(() => this.state.info()?.nation ?? '');

  /** Which of the five steps a reputation has reached. */
  protected readonly rank = computed(() => {
    const r = this.m()?.reputation ?? 0;
    return [...STANDING].reverse().find(s => r >= s.at)?.name ?? STANDING[0].name;
  });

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

  protected stepColour(at: number): string {
    return at >= 85 ? 'var(--purple)' : at >= 65 ? 'var(--info)' : at >= 40 ? 'var(--accent)' : at >= 20 ? 'var(--warning)' : 'var(--loss)';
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
