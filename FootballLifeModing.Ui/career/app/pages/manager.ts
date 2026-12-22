import { Component, computed, inject, signal } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { Router, RouterLink } from '@angular/router';
import { ordinal } from '../core/format';
import { DiaryMonth, KnownIn, ManagerLabel, ManagerView, RecordLine, ReviewSeasonView, Spell, WatchingClub } from '../core/models';
import { openSeasonReview } from '../shared/season-review-dialog';
import { DiaryData, DiaryDialog } from '../shared/diary-dialog';
import { openCareerDialog } from '../shared/dialogs';
import { CareerPage } from '../shared/career-page';
import { listKey, padFocus } from '../shared/pad-list';
import { TabBar } from '../shared/tab-bar';

/** A row of the Known for list: something you are known for, or a country that knows you. */
type KnownRow = { key: string; label?: ManagerLabel; known?: KnownIn };

/**
 * You, as the football world sees you, laid out as the Board page is: who you are and the career
 * in figures on the left, the one list that takes the focus in the middle, and the row you are on
 * in full on the right. LT / RT switch the list between your record season by season, the path
 * through the jobs, and what you are known for and where (docs/manager-market.md). No number:
 * every board reads the same record you see here. A opens the club of the row; Y, who is watching.
 */
@Component({
  selector: 'fl-manager',
  imports: [RouterLink, TabBar],
  template: `
    @if (m(); as m) {
      <div class="screen no-tabs board-screen manager">
        <div class="tabsrow">
          <fl-tab-bar [tabs]="tabs" [selected]="tab()" (pick)="selectTab($event)" />
          <span class="season">{{ m.name }} · {{ m.managing ? m.club + ' since ' + monthYear(m.since) : 'between jobs' }}</span>
        </div>

        <div class="bd">
          <!-- left, on every tab: you, and the career in figures -->
          <section class="pn mgr-l">
            <div class="me">
              <span class="plate">{{ initials(m.name) }}</span>
              <div><h1>{{ m.name }}</h1><small>{{ summaryLine(m) }}</small>
                <div class="chips"><span class="chip club">{{ m.managing ? m.club : 'Between jobs' }}</span></div>
              </div>
            </div>
            <span class="k">Career record</span>
            <div class="six">
              <div class="tile"><span class="k">Games</span><b class="n">{{ m.played }}</b></div>
              <div class="tile"><span class="k">Wins</span><b class="n good">{{ m.won }}</b></div>
              <div class="tile"><span class="k">Draws</span><b class="n">{{ m.drawn }}</b></div>
              <div class="tile"><span class="k">Losses</span><b class="n bad">{{ m.lost }}</b></div>
              <div class="tile"><span class="k">Seasons</span><b class="n accent">{{ m.seasons.length }}</b></div>
              <div class="tile"><span class="k">Win %</span><b class="n info">{{ m.played ? share(m.won, m.played) : '—' }}</b></div>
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
            <span class="spacer"></span>
            <div class="say">
              <b>The last twelve months:</b>
              {{ (m.lately ?? []).length ? (m.lately ?? []).join(' ') : 'Nothing has changed in how the game sees you.' }}
              <a routerLink="/jobs/watching"><kbd>Y</kbd>{{ watchingLine(m.watching) }} →</a>
            </div>
          </section>

          @switch (tab()) {
            @case (0) {
              <!-- your record: every season and every country's campaign -->
              <section class="mid">
                <div class="hdr"><span class="k">What every board reads before it calls</span></div>
                <div class="sum">
                  <div><small>Titles</small><b>{{ totals().titles }}</b></div>
                  <div><small>Cups</small><b>{{ totals().cups }}</b></div>
                  <div><small>Promotions</small><b>{{ totals().promotions }}</b></div>
                  <div><small>Did what was asked</small><b>{{ totals().met }} of {{ totals().asked }}</b></div>
                  <div><small>Sacked</small><b [class.bad]="totals().sacked > 0">{{ totals().sacked }}</b></div>
                  <div><small>Awards</small><b>{{ m.awards?.length ?? 0 }}</b></div>
                </div>
                <div class="asks" data-pad-list [attr.data-tab]="tab()">
                  @for (r of record(); track $index) {
                    <button type="button" class="ob" data-pad-row [class.nt]="r.kind === 'nation'" [class.on]="$index === recordAt()"
                            (focus)="recordFocus.set($index)" (click)="recordFocus.set($index)" (keydown)="recordKey($event, r)">
                      <span class="pri" [style.background]="stripe(r.tone)"></span>
                      <div><b>{{ r.season }} · {{ r.job }}</b><small>{{ r.league }}{{ r.asked !== '—' ? ' · asked: ' + r.asked : '' }}</small></div>
                      <span class="st"><b>{{ r.finished }}</b><span class="pill" [class]="'pill ' + r.tone">{{ r.verdict }}</span></span>
                    </button>
                  } @empty {
                    <p class="quiet">No seasons yet. Your record starts when your first season is written up.</p>
                  }
                </div>
              </section>

              <section class="pn detail">
                @if (seasonShown(); as s) {
                  <div class="tag"><span class="pill" [class]="'pill ' + s.r.tone">{{ s.r.verdict }}</span>
                    <span class="k">{{ s.r.kind === 'nation' ? 'National team' : 'Season' }} {{ s.r.season }}</span></div>
                  <h4>{{ s.r.job }}</h4>
                  <p class="said">{{ s.r.league }}{{ s.r.asked !== '—' ? ' · the board asked: ' + s.r.asked : '' }}</p>
                  <div class="facts">
                    <div><small>Asked</small><b>{{ cap(s.r.asked) }}</b></div>
                    <div><small>Finished</small><b [class]="s.r.tone">{{ s.r.finished }}</b></div>
                    <div><small>Points</small><b>{{ s.row?.points ?? '—' }}</b></div>
                  </div>
                  @if (s.row || s.next) {
                    <div class="facts two">
                      <div><small>{{ s.r.tone === 'now' ? 'The board now' : s.row?.left ? 'The board when you left' : 'The board at the end' }}</small>
                        <b class="accent">{{ s.row ? s.row.confidence + '%' : '—' }}</b></div>
                      <div><small>Next season it asked</small><b>{{ s.next ? cap(s.next) : '—' }}</b></div>
                    </div>
                  }
                  @if (s.r.beyond) {
                    <div class="box"><span class="rule" [class]="'rule ' + (s.r.tone === 'bad' ? 'bad' : 'good')"></span>
                      <div><b>{{ s.r.tone === 'now' ? 'So far' : s.row?.left ? 'How it ended' : 'Beyond the league' }}</b><small>{{ s.r.beyond }}</small></div></div>
                  }
                  <!-- what the season won you as a manager (docs/awards.md) -->
                  @for (h of awardsShown(); track $index) {
                    <div class="box"><span class="rule good"></span>
                      <div><b>{{ h.award }}{{ h.league ? ' · ' + h.league : '' }}</b><small>{{ h.why ?? '' }}</small></div></div>
                  }
                  <!-- the season's months, each a page of the diary (docs/news-and-stories.md) -->
                  @if (monthsShown().length) {
                    <div class="months"><small>The months · the diary</small>
                      @for (dm of monthsShown(); track dm.month) {
                        <button type="button" class="month" (click)="openDiary(dm.month)"><span>{{ dm.label }}</span><b>{{ dm.line ?? '' }}</b></button>
                      }
                    </div>
                  }
                  @if (reviewOf(s.r); as rv) {
                    <button type="button" class="month review" tabindex="-1" (click)="openReview(s.r)"><span>A</span><b>Season review · the board, your season, the league</b></button>
                  }
                  @if (s.r.clubId > 0) { <p class="note">{{ reviewOf(s.r) ? 'A opens the season review · X opens ' + s.r.job : 'A opens ' + s.r.job }}.</p> }
                } @else {
                  <p class="quiet">Your first season shows here once it is written up.</p>
                }
              </section>
            }

            @case (1) {
              <!-- the path: every job, newest first, with what it won on its row -->
              <section class="mid">
                <div class="hdr"><span class="k">Every job, newest first</span></div>
                <div class="asks" data-pad-list [attr.data-tab]="tab()">
                  @for (p of path(); track p.key) {
                    <button type="button" class="ob job" data-pad-row [class.nt]="p.spell.kind === 'nation'" [class.on]="$index === pathAt()"
                            (focus)="pathFocus.set($index)" (click)="pathFocus.set($index)" (keydown)="rowKey($event, p.spell.clubId)">
                      <span class="pri" [style.background]="p.colour"></span>
                      <div>
                        <b>{{ p.spell.club }}</b>
                        <small>{{ p.years }} · {{ p.seasons.length }} {{ p.seasons.length === 1 ? 'season' : 'seasons' }} · {{ p.league }}</small>
                        <span class="hon">
                          @for (h of p.honours; track $index) { <span class="hchip" [class]="'hchip ' + h.kind">{{ h.text }}</span> }
                          @if (!p.honours.length) { <span class="hchip none">No trophies</span> }
                        </span>
                      </div>
                      <span class="st"><b>{{ p.games }} <small class="unit">games</small></b>
                        <small class="sub">{{ p.win }}% won · best {{ p.best }}</small>
                        <span class="pill" [class]="'pill ' + p.endTone">{{ p.ending }}</span></span>
                    </button>
                  } @empty {
                    <p class="quiet">Your first job is the one you are in.</p>
                  }
                </div>
                @if (strip(); as st) {
                  <span class="spacer"></span>
                  <section class="pn line-card">
                    <div class="hdr"><span class="k">Your career, year by year</span><span class="spacer"></span>
                      <span class="legend"><i class="lg-bar"></i>a job <i class="lg-cup"></i>a trophy won</span></div>
                    <div class="tl" [style.height.px]="st.lanes * 34 + 6">
                      @for (y of st.ticks; track y.year) { <span class="tick" [style.left.%]="y.left"></span> }
                      @for (b of st.bars; track $index) {
                        <span class="bar" [class.on]="b.index === pathAt()" [style.left.%]="b.left" [style.width.%]="b.width"
                              [style.top.px]="b.lane * 34" [style.background]="b.colour" [title]="b.name + ' · ' + b.years">
                          <b>{{ b.name }}</b><small>{{ b.years }}</small></span>
                      }
                      @for (c of st.cups; track $index) {
                        <span class="cup" [style.left.%]="c.left" [style.top.px]="c.lane * 34 - 5" [title]="c.text"></span>
                      }
                    </div>
                    <div class="years">@for (y of st.ticks; track y.year) { <span [style.left.%]="y.left">{{ y.year }}</span> }</div>
                  </section>
                }
              </section>

              <section class="pn detail">
                @if (pathShown(); as p) {
                  <div class="tag"><span class="pill" [class]="'pill ' + p.endTone">{{ p.ending }}</span>
                    <span class="k">{{ p.seasons.length }} {{ p.seasons.length === 1 ? 'season' : 'seasons' }} · {{ p.league }}</span></div>
                  <h4>{{ p.spell.club }}</h4>
                  <p class="said">{{ longDay(p.spell.started) }} – {{ p.spell.ended ? longDay(p.spell.ended) : 'now' }}
                    · {{ p.games }} games, {{ p.spell.record.won }} won, {{ p.spell.record.drawn }} drawn, {{ p.spell.record.lost }} lost ({{ p.win }}%)</p>
                  <div class="facts">
                    <div><small>Titles</small><b [class.accent]="p.titles > 0">{{ p.titles }}</b></div>
                    <div><small>Cups won</small><b [class.accent]="p.cups > 0">{{ p.cups }}</b></div>
                    <div><small>Best finish</small><b>{{ p.best }}</b></div>
                  </div>
                  <span class="k">Season by season</span>
                  <div class="seasons-list">
                    @for (r of p.rows; track $index) {
                      <div class="srow" [class.gold]="r.gold">
                        <span class="sy">{{ r.season }}</span>
                        <div class="sm">
                          <div class="sl"><b>{{ r.place }}</b><span class="muted">{{ r.league }}{{ r.asked !== '—' ? ' · asked ' + r.asked : '' }}</span></div>
                          @if (r.cups.length) {
                            <div class="sc">@for (c of r.cups; track $index) {
                              <span class="hchip" [class]="'hchip ' + (c.won ? 'cup' : 'ran')">{{ c.text }}</span>
                            }</div>
                          }
                        </div>
                        <span class="pill" [class]="'pill ' + r.tone">{{ r.verdict }}</span>
                      </div>
                    } @empty {
                      <p class="quiet">No season here has been written up yet.</p>
                    }
                  </div>
                  @if (p.spell.clubId > 0) { <p class="note">A opens {{ p.spell.club }}.</p> }
                }
              </section>
            }

            @case (2) {
              <!-- known for, and where: one list in two groups -->
              <section class="mid">
                <div class="hdr"><span class="k">How the football world sees you, in words</span></div>
                <div class="asks" data-pad-list [attr.data-tab]="tab()">
                  <span class="grp">What you are known for</span>
                  @for (row of labelRows(); track row.key) {
                    @let l = row.label!;
                    <button type="button" class="ob slim" data-pad-row [class.fade]="l.fading" [class.on]="row.key === knownKey()"
                            (focus)="knownFocus.set(row.key)" (click)="knownFocus.set(row.key)" (keydown)="rowKey($event, 0)">
                      <i class="dot" [class]="'dot ' + l.tone"></i>
                      <div><b>{{ l.title }}</b><small>{{ l.why }}</small></div>
                      <span class="st">@if (l.fading) { <span class="pill">fading</span> }</span>
                    </button>
                  } @empty {
                    <p class="quiet">Nothing yet. A season or two and the game will have a word for you.</p>
                  }
                  <span class="grp">Where you are known</span>
                  @for (row of countryRows(); track row.key) {
                    @let k = row.known!;
                    <button type="button" class="ob slim" data-pad-row [class.rest]="k.continent" [class.on]="row.key === knownKey()"
                            (focus)="knownFocus.set(row.key)" (click)="knownFocus.set(row.key)" (keydown)="rowKey($event, 0)">
                      <i class="dot even"></i>
                      <div><b>{{ k.country }}</b><small>{{ k.why }}</small></div>
                      <span class="st"><small class="words">{{ k.words }}</small>
                        <span class="lv">@for (i of [1, 2, 3, 4]; track i) {<i [class.on]="i <= k.level"></i>}</span></span>
                    </button>
                  } @empty {
                    <p class="quiet">Nobody yet. Your first season will change that.</p>
                  }
                </div>
              </section>

              <section class="pn detail">
                @if (knownShown(); as row) {
                  @if (row.label; as l) {
                    <div class="tag"><span class="pill" [class]="'pill ' + l.tone">{{ toneWord(l.tone) }}</span>
                      <span class="k">What you are known for</span></div>
                    <h4>{{ l.title }}</h4>
                    <p class="quote">{{ l.why }}</p>
                    @if (l.fading) {
                      <div class="box"><span class="rule bad"></span><div><b>Fading</b>
                        <small>A bad one fades two years on: boards still read it, less every month.</small></div></div>
                    }
                    <p class="note">Every board reads these against what it wants: a club after a builder of young players weighs a
                      different word from one that wants a title now.</p>
                  } @else if (row.known; as k) {
                    <div class="tag"><span class="pill even">{{ k.words }}</span>
                      <span class="lv">@for (i of [1, 2, 3, 4]; track i) {<i [class.on]="i <= k.level"></i>}</span>
                      <span class="k">Where you are known</span></div>
                    <h4>{{ k.country }}</h4>
                    <p class="said">{{ k.why }}</p>
                    @if (seasonsIn(k).length) {
                      <span class="k">Your seasons there</span>
                      <table class="mini">
                        <thead><tr><th>Season</th><th>Job</th><th>Asked</th><th>Finished</th><th class="r">The board read</th></tr></thead>
                        <tbody>
                          @for (r of seasonsIn(k); track $index) {
                            <tr><td class="n">{{ r.season }}</td><td>{{ r.job }}</td><td>{{ cap(r.asked) }}</td><td class="n">{{ r.finished }}</td>
                              <td class="r"><span class="pill" [class]="'pill ' + r.tone">{{ r.verdict }}</span></td></tr>
                          }
                        </tbody>
                      </table>
                    }
                    @if (watchingIn(k); as w) {
                      <div class="box"><span class="rule good"></span><div><b>Keeping an eye on you there</b>
                        <small>{{ w }}. Y shows what each has seen.</small></div></div>
                    }
                  }
                } @else {
                  <p class="quiet">Nothing to show until the game has a word for you.</p>
                }
              </section>
            }
          }
        </div>
      </div>
    }
  `,
  styles: `
    /* ------------------------------------------- the Board page's layout (club.ts): left card, the one list, the row in full */
    .board-screen { min-height: 0; height: 100%; display: flex; flex-direction: column; gap: 14px; }
    .tabsrow { display: flex; align-items: center; gap: 12px; }
    .tabsrow .season { margin-left: auto; font-size: 13px; color: var(--faint); }
    .spacer { flex: 1; }
    .k { font: 600 10.5px var(--body-font); letter-spacing: .14em; text-transform: uppercase; color: var(--faint); }
    .quiet { color: var(--faint); font-size: 13px; font-style: italic; margin: 4px 0; }
    .note { margin: 0; font-size: 12.5px; color: var(--faint); line-height: 1.5; }
    kbd { min-width: 20px; height: 20px; padding: 0 4px; box-sizing: border-box; border-radius: 6px; display: inline-grid; place-items: center;
      font: 800 10px var(--heading); background: rgba(255, 255, 255, .1); color: var(--muted); }
    .bd { display: grid; grid-template-columns: clamp(340px, 24vw, 420px) minmax(0, 1fr) minmax(0, 1fr); gap: 16px; flex: 1; min-height: 0; }
    .pn { background: var(--panel); border: 1px solid var(--line); border-radius: 18px; padding: 16px 18px;
      display: flex; flex-direction: column; gap: 12px; min-height: 0; overflow: auto; }
    .mid { display: flex; flex-direction: column; gap: 10px; min-height: 0; }
    .hdr { display: flex; align-items: center; gap: 10px; }
    .asks { display: flex; flex-direction: column; gap: 10px; overflow: auto; min-height: 0; padding: 2px; }
    .ob { display: grid; grid-template-columns: auto minmax(0, 1fr) auto; gap: 12px; align-items: center; padding: 12px 14px;
      border-radius: 14px; background: rgba(0, 0, 0, .22); border: 1px solid var(--line); color: inherit; font: inherit; text-align: left; cursor: pointer; }
    .ob b { display: block; font: 700 17px var(--heading); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .ob small { color: var(--faint); font-size: 12.5px; }
    .ob .st { display: flex; flex-direction: column; align-items: flex-end; gap: 4px; text-align: right; white-space: nowrap; }
    .ob .st b { font: 800 20px var(--heading); }
    .ob .st .unit { font: 600 11px var(--body-font); color: var(--faint); }
    .ob .st .words { color: var(--muted); font-size: 12px; }
    .ob.on { border-color: rgba(245, 184, 61, .45); }
    .ob:focus { outline: none; border-color: var(--accent); background: rgba(245, 184, 61, .1); box-shadow: 0 0 0 1px var(--accent) inset; }
    .ob.nt { background: rgba(155, 123, 255, .06); }
    .ob.slim { padding: 9px 14px; }
    .ob.slim b { font-size: 16px; }
    .ob.slim small { display: block; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .ob.fade { opacity: .62; }
    .ob.rest b { color: var(--muted); }
    .pri { width: 8px; height: 38px; border-radius: 4px; }
    .grp { font: 600 10.5px var(--body-font); letter-spacing: .14em; text-transform: uppercase; color: var(--faint); margin: 4px 0 -2px; }
    .detail { gap: 14px; }
    .detail .tag { display: flex; align-items: center; gap: 10px; }
    .detail h4 { margin: 0; font: 800 30px/1.1 var(--heading); }
    .quote { margin: 0; font-size: 17px; line-height: 1.55; color: var(--text); }
    .said { margin: 0; font-size: 14px; line-height: 1.5; color: var(--muted); }
    .facts { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 10px; }
    .facts.two { grid-template-columns: repeat(2, minmax(0, 1fr)); }
    .facts div { padding: 10px 12px; border-radius: 12px; background: rgba(0, 0, 0, .25); border: 1px solid var(--line); min-width: 0; }
    .facts small { display: block; color: var(--faint); font-size: 11px; letter-spacing: .08em; text-transform: uppercase; }
    .facts b { display: block; font: 800 22px/1.2 var(--heading); margin-top: 2px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .facts b.good { color: #6fe6d3; } .facts b.bad { color: #ff8c97; } .facts b.accent { color: var(--accent); }
    .box { display: flex; gap: 12px; padding: 12px 14px; border-radius: 12px; background: rgba(0, 0, 0, .25); border: 1px solid var(--line); }
    .box .rule { width: 4px; border-radius: 2px; flex: none; }
    .box .rule.good { background: var(--good); } .box .rule.bad { background: var(--danger); }
    .box b { display: block; font: 600 11px var(--body-font); color: var(--faint); letter-spacing: .06em; text-transform: uppercase; }
    .box small { display: block; margin-top: 3px; font-size: 14px; color: var(--muted); line-height: 1.45; }
    .detail .note { margin-top: auto; }
    .months { display: flex; flex-direction: column; gap: 2px; }
    .months small { font: 600 11px var(--body-font); text-transform: uppercase; letter-spacing: .14em; color: var(--faint); margin-bottom: 4px; }
    .month { display: flex; justify-content: space-between; gap: 10px; padding: 5px 10px; border-radius: 8px; border: 1px solid transparent;
      background: rgba(255, 255, 255, .02); font: inherit; font-size: 13px; color: var(--text-2); cursor: pointer; text-align: left; }
    .month b { color: var(--text); white-space: nowrap; }
    .month.review { margin-top: 4px; border-color: var(--accent-soft); background: var(--accent-soft); }
    .month.review span { font-weight: 700; color: var(--accent); }
    .month:focus, .month:hover { outline: none; border-color: var(--accent-line); background: var(--accent-soft); }
    @media (max-width: 1200px) { .bd { grid-template-columns: minmax(0, 1fr); } }

    /* ------------------------------------------- you, the figures, the verdicts (as the Manager screen had them) */
    .mgr-l .tile { padding: 10px 12px; border-radius: 12px; background: rgba(255, 255, 255, .03); border: 1px solid var(--line); }
    .mgr-l .tile b { display: block; margin-top: 4px; font-size: 26px; }
    .n.good { color: #6fe6d3; } .n.bad { color: var(--pink); } .n.accent { color: var(--accent); } .n.info { color: #8cc4ff; }
    .me { display: flex; align-items: center; gap: 14px; }
    .plate { width: 58px; height: 58px; border-radius: 50%; display: grid; place-items: center; flex: none;
      background: linear-gradient(160deg, #2a3346, #161d2c); font: 700 20px var(--heading); color: #f2e6d6; }
    .me h1 { font-size: 25px; margin: 0; }
    .me small { color: var(--faint); font-size: 12.5px; }
    .me .chips { display: flex; gap: 8px; margin-top: 6px; }
    .me .chip { font-size: 12px; padding: 4px 10px; border-radius: 8px; background: rgba(196, 140, 98, .18); color: #e3b48c; }
    .six { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 10px; }
    .wdl { display: flex; height: 12px; border-radius: 6px; overflow: hidden; flex: none; background: rgba(255, 255, 255, .06); }
    .wdl .w { background: var(--good); } .wdl .d { background: var(--draw); } .wdl .l { background: var(--loss); }
    .wdl-key { display: flex; gap: 18px; font-size: 12px; color: var(--faint); }
    .say { flex: none; padding: 12px 14px; border-radius: 12px; background: rgba(90, 169, 255, .07);
      border: 1px solid rgba(90, 169, 255, .25); font-size: 14px; line-height: 1.45; color: var(--muted); }
    .say b { color: var(--text); }
    .say a { display: flex; align-items: center; gap: 8px; margin-top: 6px; color: var(--accent); text-decoration: none; font-size: 13px; }
    .say a kbd { background: var(--accent); color: var(--accent-ink); border-radius: 50%; }
    .sum { display: grid; grid-template-columns: repeat(5, minmax(0, 1fr)); gap: 10px; flex: none; }
    .sum > div { padding: 10px 12px; border-radius: 12px; background: rgba(255, 255, 255, .03); border: 1px solid var(--line); }
    .sum small { display: block; font-size: 10.5px; text-transform: uppercase; letter-spacing: .1em; color: var(--faint); }
    .sum b { display: block; margin-top: 3px; font: 700 22px var(--heading); }
    .sum b.bad { color: var(--loss); }
    .pill { display: inline-block; font-size: 12px; font-weight: 600; padding: 3px 10px; border-radius: 999px; white-space: nowrap;
      background: rgba(255, 255, 255, .06); color: var(--muted); }
    .pill.good { background: rgba(61, 217, 193, .14); color: #6fe6d3; }
    .pill.bad { background: rgba(255, 140, 151, .14); color: #ff8c97; }
    .pill.even { background: rgba(140, 196, 255, .12); color: #8cc4ff; }
    .pill.now { background: rgba(245, 184, 61, .14); color: var(--accent); }
    .dot { width: 9px; height: 9px; border-radius: 50%; background: var(--muted); }
    .dot.good { background: var(--good); } .dot.bad { background: var(--loss); } .dot.even { background: #8cc4ff; }
    .lv { display: inline-flex; gap: 3px; }
    .lv i { width: 16px; height: 6px; border-radius: 3px; background: rgba(255, 255, 255, .1); }
    .lv i.on { background: #8cc4ff; }
    .mini { width: 100%; border-collapse: collapse; font-size: 13.5px; }
    .mini th { font: 600 10.5px var(--body-font); letter-spacing: .1em; text-transform: uppercase; color: var(--faint); text-align: left; padding: 0 8px 6px; }
    .mini td { padding: 8px; border-top: 1px solid var(--line); }
    .mini td.n { font: 700 15px var(--heading); }
    .mini .r { text-align: right; }
    .line-card { flex: none; gap: 10px; overflow: visible; }
    .legend { display: inline-flex; align-items: center; gap: 6px; font-size: 11.5px; color: var(--faint); }
    .legend i { display: inline-block; margin-left: 8px; }
    .lg-bar { width: 18px; height: 8px; border-radius: 3px; background: #5aa9ff; }
    .lg-cup { width: 9px; height: 9px; transform: rotate(45deg); background: var(--accent); }
    .tl { position: relative; flex: none; }
    .tl .tick { position: absolute; top: -4px; bottom: -4px; width: 1px; background: rgba(255, 255, 255, .08); }
    .tl .bar { position: absolute; height: 30px; box-sizing: border-box; border-radius: 7px; padding: 0 9px; display: flex; align-items: center;
      gap: 6px; color: #0b1220; white-space: nowrap; overflow: hidden; opacity: .78; }
    .tl .bar.on { opacity: 1; box-shadow: 0 0 0 2px var(--text); }
    .tl .bar b { font: 700 12.5px var(--heading); overflow: hidden; text-overflow: ellipsis; }
    .tl .bar small { font: 600 11px var(--body-font); opacity: .75; }
    .tl .cup { position: absolute; width: 11px; height: 11px; margin-left: -6px; transform: rotate(45deg); background: var(--accent);
      border: 2px solid #121a2c; z-index: 2; }
    .years { position: relative; height: 14px; flex: none; }
    .years span { position: absolute; transform: translateX(-50%); font-size: 11px; color: var(--faint); }
    .years span:first-child { transform: none; }
    .ob.job { align-items: start; }
    .ob.job .pri { height: 100%; min-height: 38px; }
    .ob .st .sub { font-size: 12px; color: var(--muted); }
    .hon { display: flex; flex-wrap: wrap; gap: 5px; margin-top: 7px; }
    .hchip { font: 600 11.5px var(--body-font); padding: 2px 8px; border-radius: 6px; white-space: nowrap; background: rgba(255, 255, 255, .06); color: var(--muted); }
    .hchip.cup { background: rgba(245, 184, 61, .16); color: var(--accent); }
    .hchip.up { background: rgba(61, 217, 193, .14); color: #6fe6d3; }
    .hchip.ran { background: rgba(140, 196, 255, .1); color: #8cc4ff; }
    .hchip.none { background: none; padding-left: 0; color: var(--faint); }
    .seasons-list { display: flex; flex-direction: column; gap: 6px; }
    .srow { display: grid; grid-template-columns: 70px minmax(0, 1fr) auto; gap: 12px; align-items: start; padding: 9px 12px;
      border-radius: 12px; background: rgba(0, 0, 0, .22); border: 1px solid var(--line); }
    .srow.gold { border-color: rgba(245, 184, 61, .4); background: rgba(245, 184, 61, .06); }
    .srow .sy { font: 700 15px var(--heading); color: var(--muted); padding-top: 1px; }
    .srow .sl { display: flex; align-items: baseline; gap: 10px; min-width: 0; }
    .srow .sl b { font: 800 17px var(--heading); white-space: nowrap; }
    .srow .sl .muted { font-size: 12.5px; color: var(--faint); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .srow .sc { display: flex; flex-wrap: wrap; gap: 5px; margin-top: 6px; }
  `,
})
export class ManagerPage extends CareerPage {
  private readonly router = inject(Router);
  protected override readonly tabs = ['Your record', 'Career path', 'Known for'];
  protected override readonly hints = '▲ ▼ Seasons · A Season review · X Open the club · Y Who is watching you';
  protected override readonly hasSecondary = true;

  protected readonly m = signal<ManagerView | null>(null);
  /** Every month of the diary, for the season in focus to list its own. */
  private readonly diaryMonths = signal<DiaryMonth[]>([]);
  private readonly dialog = inject(MatDialog);

  /** Your awards for the season in focus: Manager of the season there, Manager of the year that year. */
  protected readonly awardsShown = computed(() => {
    const s = this.seasonShown();
    if (!s || s.r.kind !== 'club') return [];
    const start = Number(s.r.season.slice(0, 4));
    return (this.m()?.awards ?? []).filter(h => h.year === start && (h.club === null || h.club === s.r.job));
  });

  /** The months of the season in focus that the diary kept, at that club. */
  protected readonly monthsShown = computed(() => {
    const s = this.seasonShown();
    if (!s || s.r.kind !== 'club') return [];
    const start = Number(s.r.season.slice(0, 4));
    const calendar = !s.r.season.includes('/');
    const from = calendar ? `${start}-01` : `${start}-07`, to = calendar ? `${start}-12` : `${start + 1}-06`;
    return this.diaryMonths().filter(d => d.club === s.r.job && d.month >= from && d.month <= to).slice().reverse();
  });

  protected openDiary(month: string) {
    openCareerDialog<DiaryDialog, DiaryData, void>(this.dialog, DiaryDialog, { month },
      { width: 'min(1180px, 94vw)', maxWidth: '94vw', maxHeight: '92vh', panelClass: ['career-dialog', 'stop-card'] });
  }
  private readonly watching = signal<WatchingClub[]>([]);
  protected readonly recordFocus = signal(0);
  protected readonly pathFocus = signal(0);
  protected readonly knownFocus = signal<string | null>(null);

  /** Y: the clubs keeping an eye on you. */
  protected override secondary() {
    void this.router.navigate(['/jobs/watching']);
  }

  /** LT / RT: the list in the middle, its focus where it was left. */
  protected override selectTab(i: number) {
    this.tab.set(i);
    // the new tab's list, not the one still on screen until the switch is drawn
    padFocus(`.manager [data-tab="${i}"] [data-pad-row].on`, { take: true });
  }

  /** Your seasons that have a review (CareerGame.SeasonReviewParts). */
  private readonly reviews = signal<ReviewSeasonView[]>([]);

  /** The review of a season in your record, if the career wrote one: club seasons only. */
  protected reviewOf(r: RecordLine): ReviewSeasonView | null {
    if (r.kind !== 'club' || r.clubId <= 0) return null;
    const mine = this.reviews().filter(v => v.clubId === r.clubId);
    return mine.find(v => v.label === r.season) ?? mine.find(v => v.label.slice(0, 4) === r.season.slice(0, 4)) ?? null;
  }

  protected openReview(r: RecordLine) {
    const v = this.reviewOf(r);
    if (v) void openSeasonReview(this.dialog, this.api, v.season, v.clubId);
  }

  /** A on a season of your record: its review, or its club where the season has none. */
  protected recordKey(e: KeyboardEvent, r: RecordLine) {
    if (listKey(e)) return;
    if (e.key === 'Enter' && this.reviewOf(r)) {
      e.preventDefault();
      this.openReview(r);
      return;
    }
    this.rowKey(e, r.clubId);
  }

  /** X: on your record, the club of the season in focus. */
  protected override primary() {
    const s = this.seasonShown();
    if (this.tab() === 0 && s && s.r.clubId > 0) void this.router.navigate(['/team'], { queryParams: { id: s.r.clubId } });
  }

  /** ▲ ▼ move through the one list; A on a season or a job opens its club. */
  protected rowKey(e: KeyboardEvent, clubId: number) {
    if (listKey(e)) return;
    if (e.key === 'Enter' && clubId > 0) {
      e.preventDefault();
      void this.router.navigate(['/team'], { queryParams: { id: clubId } });
    }
  }

  // ---------------------------------------------------------------- your record

  protected readonly record = computed(() => this.m()?.record ?? []);
  protected readonly recordAt = computed(() => Math.min(this.recordFocus(), Math.max(0, this.record().length - 1)));

  /**
   * The season in focus, with its row from the league (points, the board's confidence at the end)
   * and what the same club asked next: the line above it in a list read newest first.
   */
  protected readonly seasonShown = computed(() => {
    const m = this.m();
    const rows = this.record();
    const i = this.recordAt();
    const r = rows[i];
    if (!m || !r) return null;
    const row = r.kind === 'club' ? m.seasons.find(s => s.season === r.season && s.club === r.job) ?? null : null;
    const next = r.kind === 'club' ? rows.slice(0, i).reverse().find(x => x.clubId === r.clubId && x.kind === 'club')?.asked ?? null : null;
    return { r, row, next: next && next !== '—' ? next : null };
  });

  /** The figures over the record: titles, cups, promotions, asks met, sackings. */
  protected readonly totals = computed(() => {
    const rows = this.record().filter(r => r.tone !== 'now');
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
  });

  protected stripe(tone: RecordLine['tone']) {
    return tone === 'good' ? 'var(--good)' : tone === 'bad' ? 'var(--danger)' : tone === 'now' ? 'var(--accent)' : 'var(--info)';
  }

  // ---------------------------------------------------------------- the path

  /**
   * Every job you have held, newest first, with the one you are in at the top. The spells the
   * career keeps carry the record; the record's lines say where each season finished, what the
   * cups and Europe came to, and what was won.
   */
  protected readonly path = computed(() => {
    const m = this.m();
    if (!m) return [];
    return (m.spells ?? []).map((sp, i) => {
      const played = sp.record.played;
      const lines = this.record().filter(r => r.clubId === sp.clubId && (r.tone !== 'now' || !sp.ended));
      const rows = lines.map(r => this.seasonRead(r));
      const finishes = sp.kind === 'club'
        ? m.seasons.filter(s => s.club === sp.club && !s.left).map(s => s.position) : [];
      const titles = rows.filter(r => r.title).length;
      const cups = rows.reduce((n, r) => n + r.cups.filter(c => c.won).length, 0);
      const ups = rows.filter(r => r.up).length;
      const honours: { kind: string; text: string }[] = [
        ...rows.filter(r => r.title).map(r => ({ kind: 'cup', text: `Champions ${r.season}` })),
        ...rows.flatMap(r => r.cups.filter(c => c.won).map(c => ({ kind: 'cup', text: `${c.name} ${r.season}` }))),
        ...rows.filter(r => r.up).map(r => ({ kind: 'up', text: `Promoted ${r.season}` })),
      ];
      const why = sp.why ?? '';
      return {
        key: sp.club + sp.started,
        index: i,
        spell: sp,
        years: this.yearSpan(sp.started, sp.ended),
        league: sp.kind === 'nation' ? 'National team' : lines[0]?.league ?? '',
        games: played,
        win: this.share(sp.record.won, played),
        best: finishes.length ? ordinal(Math.min(...finishes)) : '—',
        seasons: lines,
        rows,
        titles, cups, ups, honours,
        ending: sp.ended ? this.cap(why) : 'In the job',
        endTone: !sp.ended ? 'now' : why.startsWith('sacked') ? 'bad' : '',
        colour: !sp.ended ? '#F5B83D' : sp.kind === 'nation' ? '#9B7BFF' : ['#5AA9FF', '#3DD9C1', '#FF8C97', '#8B7CFF'][i % 4],
      };
    });
  });
  protected readonly pathAt = computed(() => Math.min(this.pathFocus(), Math.max(0, this.path().length - 1)));
  protected readonly pathShown = computed(() => this.path()[this.pathAt()] ?? null);

  /**
   * One season as the path reads it: where it finished in words, whether it was a title or a
   * promotion, and each cup or continental run, won or how far it went.
   */
  protected seasonRead(r: RecordLine) {
    const done = r.tone !== 'now' && r.verdict !== 'Left mid-season' && r.verdict !== 'Sacked' && r.verdict !== 'Walked out';
    const title = r.kind === 'club' && done && r.finished === '1st';
    const up = r.verdict === 'Went up';
    const down = r.verdict === 'Went down';
    const cups = (r.beyond ?? '').split(' · ').map(x => x.trim()).filter(Boolean).flatMap(x => {
      if (x.startsWith('Won the ')) { const name = x.slice(8); return [{ won: true, name, text: 'Won the ' + name }]; }
      const at = x.indexOf(': ');
      if (at > 0) return [{ won: false, name: x.slice(0, at), text: `${x.slice(0, at)} · ${x.slice(at + 2)}` }];
      return [];
    });
    const place = r.kind === 'nation' ? (r.finished === '—' ? r.asked : r.finished)
      : title ? '1st · Champions' : up ? `${r.finished} · Promoted` : down ? `${r.finished} · Relegated` : r.finished;
    return { season: r.season, league: r.league, asked: r.asked, place, verdict: r.verdict, tone: r.tone, title, up, cups,
      gold: title || cups.some(c => c.won) };
  }

  /** "2026 – 2028", or "2026" for a job that began and ended in one year, "2029 – now" for the one you are in. */
  protected yearSpan(from: string, to: string | null) {
    const a = from.slice(0, 4), b = to ? to.slice(0, 4) : 'now';
    return a === b ? a : `${a} – ${b}`;
  }

  /**
   * The whole career on a line of years: each job a bar from its first day to its last, labelled
   * with its club and years; jobs held at once (a country and a club) on lanes of their own; a gold
   * mark at the end of each season that won something; a tick at every new year.
   */
  protected readonly strip = computed(() => {
    const path = this.path();
    if (!path.length) return null;
    const today = this.state.info()?.date ?? new Date().toISOString().slice(0, 10);
    const t = (iso: string) => new Date(iso + 'T12:00:00').getTime();
    const firstYear = Math.min(...path.map(p => +p.spell.started.slice(0, 4)));
    const lastYear = Math.max(+today.slice(0, 4), ...path.map(p => +(p.spell.ended ?? today).slice(0, 4)));
    const from = t(`${firstYear}-01-01`), to = t(`${lastYear + 1}-01-01`);
    const span = to - from;
    const pos = (ms: number) => Math.max(0, Math.min(100, ((ms - from) / span) * 100));
    const ends: number[] = [];
    const lanes = new Map<number, number>();
    const bars = [...path].reverse().map(p => {
      const a = t(p.spell.started), b = t(p.spell.ended ?? today);
      let lane = ends.findIndex(e => e <= a);
      if (lane === -1) { lane = ends.length; ends.push(b); } else ends[lane] = b;
      lanes.set(p.index, lane);
      return { index: p.index, name: p.spell.club, years: p.years, colour: p.colour, lane, left: pos(a), width: Math.max(1.5, pos(b) - pos(a)) };
    });
    // a season's honours fall at its end: May for a season across two years, November for a calendar year
    const seasonEnd = (label: string) => /^\d{4}\/\d{2}$/.test(label) ? t(`${+label.slice(0, 4) + 1}-05-31`)
      : /^\d{4}$/.test(label) ? t(`${label}-11-30`) : null;
    const cups = path.flatMap(p => p.rows.filter(r => r.gold).map(r => {
      const at = seasonEnd(r.season);
      const what = [r.title ? 'Champions' : '', ...r.cups.filter(c => c.won).map(c => c.name)].filter(Boolean).join(', ');
      return at === null ? null : { left: pos(at), lane: lanes.get(p.index) ?? 0, text: `${r.season}: ${what}` };
    }).filter(c => c !== null));
    const ticks = Array.from({ length: lastYear - firstYear + 1 }, (_, k) => ({ year: firstYear + k, left: pos(t(`${firstYear + k}-01-01`)) }));
    return { bars, cups, ticks, lanes: Math.max(1, ends.length) };
  });

  // ---------------------------------------------------------------- known for

  protected readonly labelRows = computed<KnownRow[]>(() => (this.m()?.labels ?? []).map(l => ({ key: 'l' + l.key, label: l })));
  protected readonly countryRows = computed<KnownRow[]>(() => (this.m()?.known ?? []).map(k => ({ key: 'k' + k.nationId + k.country, known: k })));
  protected readonly knownShown = computed(() => {
    const all = [...this.labelRows(), ...this.countryRows()];
    return all.find(r => r.key === this.knownFocus()) ?? all[0] ?? null;
  });
  protected readonly knownKey = computed(() => this.knownShown()?.key ?? null);

  /** Your seasons in a country: its clubs' and its own campaigns. */
  protected seasonsIn(k: KnownIn) {
    return k.continent ? [] : this.record().filter(r => r.nationId === k.nationId);
  }

  /** The clubs there keeping an eye on you, by name. */
  protected watchingIn(k: KnownIn) {
    const names = this.watching().filter(w => w.country === k.country).map(w => w.club);
    return names.length ? names.length === 1 ? names[0] : names.slice(0, -1).join(', ') + ' and ' + names[names.length - 1] : null;
  }

  protected toneWord(tone: string) {
    return tone === 'good' ? 'For you' : tone === 'bad' ? 'Against you' : 'Either way';
  }

  // ---------------------------------------------------------------- words

  protected watchingLine(n: number) {
    return n === 0 ? 'Who is watching you' : n === 1 ? 'One club is keeping an eye on you' : `${n} clubs are keeping an eye on you`;
  }

  /** A share of the whole, rounded, for the win–draw–loss bar. */
  protected share(part: number, whole: number): number {
    return whole > 0 ? Math.round((part / whole) * 100) : 0;
  }

  /** "6 seasons · 2 clubs · 1 country": the career in a line. */
  protected summaryLine(m: ManagerView): string {
    const spells: Spell[] = m.spells ?? [];
    const clubs = new Set(spells.filter(s => s.kind === 'club').map(s => s.club)).size;
    const countries = new Set(spells.filter(s => s.kind === 'nation').map(s => s.club)).size;
    const n = (k: number, one: string, many: string) => `${k} ${k === 1 ? one : many}`;
    return [n(m.seasons.length, 'season', 'seasons'), n(clubs, 'club', 'clubs'), countries ? n(countries, 'country', 'countries') : '']
      .filter(Boolean).join(' · ');
  }

  protected initials(name: string): string {
    const words = name.split(' ').filter(w => w.length > 1);
    return (words.length > 1 ? words[0][0] + words[words.length - 1][0] : name.slice(0, 2)).toUpperCase();
  }

  protected cap(s: string) {
    return s.length ? s[0].toUpperCase() + s.slice(1) : s;
  }

  protected dayMonth(iso: string): string {
    return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { day: '2-digit', month: 'short', year: 'numeric' }).toUpperCase();
  }

  protected longDay(iso: string): string {
    return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { day: 'numeric', month: 'long', year: 'numeric' });
  }

  protected monthYear(iso: string): string {
    return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { month: 'long', year: 'numeric' });
  }

  protected async load() {
    const [m, watching] = await Promise.all([this.api.manager(), this.api.watching().catch(() => [] as WatchingClub[])]);
    this.m.set(m);
    void this.api.seasonReviews().then(x => this.reviews.set(x)).catch(() => this.reviews.set([]));
    void this.api.diaryMonths().then(x => this.diaryMonths.set(x)).catch(() => this.diaryMonths.set([]));
    this.watching.set(watching);
    padFocus('.manager [data-pad-row].on');
  }
}
