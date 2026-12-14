import { Component, inject, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { ordinal } from '../core/format';
import { ManagerView } from '../core/models';
import { CareerPage } from '../shared/career-page';
import { padFocus, sectionStep } from '../shared/pad-list';

/**
 * You, as the football world sees you: no number, but what you are known for, where, and your
 * record season by season against what was asked (docs/manager-market.md), and the path through
 * the jobs. Ending the career is on the Saves screen.
 */
@Component({
  selector: 'fl-manager',
  imports: [RouterLink],
  template: `
    @if (m(); as m) {
      <div class="screen no-tabs manager">
        <div class="scroll-all">
          <!-- you, without a number, and the career in figures on the left; the record and the path on the right -->
          <div class="mgr">
            <div class="mgr-col left">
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

              <section tabindex="0" data-read class="panel numbers">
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
          </div>
        </div>
      </div>
    }
  `,
  styles: `
    /* ------------------------------------------- two columns from the left edge: you and your figures, then the record and the path */
    .mgr { display: grid; grid-template-columns: minmax(340px, 430px) minmax(0, 1fr); gap: 18px; align-items: start; }
    .mgr-col { display: flex; flex-direction: column; gap: 18px; min-width: 0; }
    .mgr-col > .panel { display: flex; flex-direction: column; gap: 12px; }
    .mgr .muted { color: var(--faint); font-size: 12px; }
    .mgr .tile { padding: 10px 12px; border-radius: 12px; background: rgba(255, 255, 255, .03); border: 1px solid var(--line); }
    .mgr .tile b { display: block; margin-top: 4px; font-size: 24px; }
    .mgr .n.good { color: #6fe6d3; } .mgr .n.bad { color: var(--pink); }
    .mgr .n.accent { color: var(--accent); } .mgr .n.info { color: #8cc4ff; }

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
    @media (max-width: 1250px) { .mgr { grid-template-columns: minmax(0, 1fr); } }

    .six { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 10px; }
    .six b { font-size: 26px; }
    .wdl { display: flex; height: 12px; border-radius: 6px; overflow: hidden; }
    .wdl .w { background: var(--good); } .wdl .d { background: var(--draw); } .wdl .l { background: var(--loss); }
    .wdl-key { display: flex; gap: 18px; font-size: 12px; color: var(--faint); }

    .path { display: flex; flex-direction: column; gap: 8px; }
    .spell { display: grid; grid-template-columns: 16px minmax(0, 1fr) auto; gap: 12px; align-items: center;
      padding: 12px 14px; border-radius: 12px; background: rgba(255, 255, 255, .025); border: 1px solid var(--line); }
    .spell.now { background: rgba(245, 184, 61, .07); border-color: var(--accent-line); }
    .spell i { width: 14px; height: 14px; border-radius: 50%; }
    .spell .what b { display: block; font-weight: 600; font-size: 15px; }
    .spell .what small { display: block; font-size: 12px; color: var(--faint); margin-top: 3px; }
    .spell .figures { display: flex; gap: 16px; text-align: right; }
    .spell .figures b { display: block; font-size: 18px; }
    .spell .figures small { font-size: 10px; color: var(--faint); }

    .manager { min-height: 0; }

    .good { color: var(--good); }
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

  /** LT / RT: who you are, the career in figures, your record, the path. */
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

  protected dayMonth(iso: string): string {
    return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { day: '2-digit', month: 'short' }).toUpperCase();
  }

  protected async load() {
    this.m.set(await this.api.manager());
    padFocus('.manager [data-read]');
  }
}
