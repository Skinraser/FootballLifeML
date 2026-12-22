import { Component, computed, inject, input, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { Router, RouterLink } from '@angular/router';
import { Crest } from '@ui/shared/crest';
import { Column, DataList } from '@ui/shared/data-list';
import { day, outcome, score } from '../core/format';
import { ExportReport, Fixture, GameLinkStatus, GameOfWeek, MatchStats, MatchView, PlayerLine } from '../core/models';
import { CareerPage } from '../shared/career-page';
import { TeamTalk } from '../shared/team-talk';
import { TeamLink } from '../shared/team-link';
import { listKey, padFocus } from '../shared/pad-list';
import { TabBar } from '../shared/tab-bar';
import { ChoiceRow } from '../shared/stepper';

const EVENT_ICONS: Record<string, string> = { goal: '⚽', yellow: '🟨', red: '🟥', injury: '✚', sub: '⇄' };

/**
 * Your season's matches. On match day you export the two squads to FL26, play the match there,
 * and the result comes back by itself (or you enter the score); or the sim plays it. Played
 * matches show both line-ups with ratings, and what happened minute by minute.
 */
@Component({
  selector: 'fl-fixtures',
  imports: [FormsModule, MatButtonModule, MatFormFieldModule, MatInputModule, RouterLink, Crest, DataList, TeamTalk, TeamLink, TabBar, ChoiceRow],
  template: `
    <div class="screen fixtures">
      <!-- the competitions are the screen's tabs (LT / RT), as on the mockup -->
      <div class="fx-top">
        <fl-tab-bar [tabs]="compLabels()" [selected]="compIndex()" (pick)="pickComp($event)" />
        <span class="muted comp-note">Competition</span>
        <span class="spacer"></span>
        @if (state.side() === 'reserve') {
          <!-- who plays the B team's matches (docs/b-team-plan.md, mockup 122): its coach unless you take them -->
          <fl-choice class="who-plays" label="B team matches" [options]="whoPlays()" [value]="state.info()?.reserveYouPlay ?? false"
                     (valueChange)="setWhoPlays(!!$event)" />
        }
        @if (state.info()?.friendlies) {
          <button type="button" class="chip warn friendlies-chip" (click)="state.openFriendlies()">Pre-season friendlies to choose</button>
        }
        <span class="muted season-note">Season {{ state.info()?.season }} · {{ playedNote() }}</span>
        <span class="chip" [class.good]="link()?.installed" [class.warn]="!link()?.installed">
          {{ link()?.installed ? 'FL26 linked' : 'FL26 not linked' }}</span>
      </div>
      <div class="split fixtures-split">
      <section class="panel season-list">
        <div class="months" data-pad-list>
          @for (r of months(); track r.key) {
            @if (r.head) {
              <div class="month"><span>{{ r.head }}</span><i></i><span class="sum">{{ r.sum }}</span></div>
            } @else if (r.fixture; as f) {
              <button class="fx" data-pad-row [attr.data-fx]="f.id" [class.next]="f.id === matchDay()?.id" [class.on]="f.id === selected()"
                      (keydown)="listKey($event)" (keydown.enter)="openFx(f); $event.preventDefault()" (focus)="choose(f)" (click)="choose(f)">
                <span class="n when">{{ weekDate(f.date) }}</span>
                <span class="comp"><i [style.background]="compColour(f)"></i>{{ f.competition ?? state.info()?.competition }}</span>
                <span class="ha">{{ f.homeId === state.teamId() ? 'HOME' : 'AWAY' }}</span>
                <fl-crest kind="clubs" [id]="oppId(f)" [flTeam]="oppId(f)" [name]="oppName(f)" style="--crest-size: 24px" />
                <span class="opp">{{ oppName(f) }}@if (gotwIds().has(f.id)) { <i class="gotw">Game of the week</i> }</span>
                <span class="n sc" [class.none]="f.homeGoals === null">{{ f.homeGoals === null ? '—' : score(f) }}</span>
                @if (resultOf(f) === 'NEXT') { <span class="next-pill">NEXT</span> }
                @else if (resultOf(f)) { <span class="res" [class]="resultOf(f)" [title]="resultLabel(f)">{{ resultOf(f) }}</span> }
                @else { <span></span> }
              </button>
            }
          }
          @if (fixtures().length === 0) {
            <p class="empty-state">{{ state.info()?.managing === false ? 'You are between jobs — your old club plays on without you.' : 'No matches yet.' }}</p>
          }
        </div>
      </section>
      <div class="right-col">
      <section class="panel season-card">
        @if (state.side() === 'club') {
        <div class="race">
        <div class="race-head">
          <span class="label">Points race · {{ state.info()?.competition }}</span>
          <span class="muted"><i class="mine"></i> you · <i class="euro"></i> {{ race().euroLabel }} · <i class="safe"></i> {{ race().safeLabel }}</span>
        </div>
        <svg viewBox="0 0 500 190" preserveAspectRatio="none" role="img" [attr.aria-label]="race().aria">
          <path d="M0 47h500M0 95h500M0 142h500" class="grid" />
          <polyline [attr.points]="race().euro" class="pace euro" />
          <polyline [attr.points]="race().safe" class="pace safe" />
          <polygon [attr.points]="race().area" class="area" />
          <polyline [attr.points]="race().line" class="line" />
        </svg>
        <div class="race-foot"><span>MD1</span><span>MD{{ Math.max(1, Math.round(race().played / 2)) }}</span><span>MD{{ race().played }}</span></div>
        </div>
        }

        <div class="record">
        <div class="three">
          <div class="tile good"><span class="n">{{ tally().w }}</span><span class="muted">Won</span></div>
          <div class="tile"><span class="n">{{ tally().d }}</span><span class="muted">Drawn</span></div>
          <div class="tile bad"><span class="n">{{ tally().l }}</span><span class="muted">Lost</span></div>
        </div>
        @for (sp of splits(); track sp.key) {
          <div class="split-row">
            <span class="muted">{{ sp.key }}</span>
            <span class="meter"><i class="w" [style.width.%]="sp.w"></i><i class="d" [style.width.%]="sp.d"></i><i class="l" [style.width.%]="sp.l"></i></span>
            <span class="n">{{ sp.text }}</span>
          </div>
        }
        </div>
      </section>

      <section class="panel scroll match-card">
        @if (match(); as m) {
          <div class="card-head">
            <span class="chip">{{ m.fixture.stage ?? 'Round ' + m.fixture.round }} · {{ day(m.fixture.date) }}</span>
            <span class="spacer"></span>
            @if (m.fixture.homeGoals !== null) { <span class="muted played-by">{{ playedBy(m.fixture.playedBy) }}</span> }
          </div>
          <div class="big">
            <span class="t">
              <fl-crest kind="clubs" [id]="m.fixture.homeId" [name]="m.fixture.home" style="--crest-size: 46px" /><span class="nm">{{ m.fixture.home }}</span></span>
            <span class="sc" [class.none]="m.fixture.homeGoals === null">{{ m.fixture.homeGoals === null ? 'v' : score(m.fixture) }}</span>
            <span class="t r"><span class="nm">{{ m.fixture.away }}</span>
              <fl-crest kind="clubs" [id]="m.fixture.awayId" [name]="m.fixture.away" style="--crest-size: 46px" /></span>
          </div>
          <!-- who was in the other dugout: every club of the world has a manager with a style of
               his own, and it is his shape and his instructions the engine plays
               (CareerGame.Managers). It is worth knowing before the match and worth knowing after
               it, so it is said either way -->
          <!-- the week's biggest match in your country, and why (docs/news-and-stories.md) -->
          @if (gotw()?.current; as g) {
            @if (g.fixtureId === m.fixture.id) {
              <div class="gotw-box">
                <small><i class="gotw">Game of the week</i></small>
                <div class="stakes">@for (st of g.stakes; track st) { <span>{{ st }}</span> }</div>
                @if (g.beat?.length) {
                  <small class="muted">Picked ahead of @for (b of g.beat!; track $index; let last = $last) { {{ b.home }} v {{ b.away }} ({{ b.why }})@if (!last) {, } }</small>
                }
              </div>
            }
          }
          <div class="dugouts">
            @for (d of dugouts(m); track d.club) {
              <div class="dugout" [title]="d.manager.plan">
                <small>{{ d.club }}</small>
                <b>{{ d.manager.style }} · {{ d.manager.formation }}</b>
                <small>{{ d.manager.how }}</small>
              </div>
            }
          </div>
          @if (m.fixture.homeGoals === null) {
            @if (m.homeStrength !== null) {
              <p class="center muted">XI strength {{ m.homeStrength }} v {{ m.awayStrength }}</p>
            }
            @if (m.fixture.yours) {
              <div class="actions center">
                <button class="pad-act main" [routerLink]="['/matchday']" [queryParams]="{ fixture: m.fixture.id }"><kbd>A</kbd>Open match day</button>
              </div>
              <!-- what you say to them before they go out, which is said once (docs/dressing-room.md) -->
              @if (m.fixture.homeGoals === null) {
                <fl-team-talk [fixtureId]="m.fixture.id" />
              }
              <h3 class="section">Play it in FL26</h3>
              @if (link(); as l) {
                @if (l.installed) {
                  <ol class="steps">
                    <li>Export the two squads (Y): they go into <b>Career Home</b> and <b>Career Away</b>.</li>
                    <li>Start FL26 and play Career Home v Career Away in Kick Off.</li>
                    <li>The result comes back by itself when the Sider module writes it; or enter the score below.</li>
                  </ol>
                  <div class="actions">
                    <button matButton="filled" (click)="export()">Export to FL26 (Y)</button>
                    <button matButton="tonal" (click)="checkResult()">Check for the result</button>
                  </div>
                  @if (exported(); as e) {
                    <p class="note">Exported {{ e.home.club }} ({{ e.home.players }} players) and {{ e.away.club }} ({{ e.away.players }}).
                      @for (w of e.warnings; track $index) { <br />{{ w }} }</p>
                  } @else if (l.lastExport?.fixtureId === m.fixture.id) {
                    <p class="note">Exported at {{ l.lastExport?.at }}.</p>
                  }
                } @else {
                  <p class="note">The game link isn't set up: <a routerLink="/link">set it up on FL26</a>, or play Career Home v Career Away yourself and
                    enter the score.</p>
                }
              }
              @if (today()) {
                <h3 class="section">Watch it here</h3>
                <p class="note">The match engine plays it minute by minute: you make substitutions, change the instructions, and see
                  the chances as they come.</p>
                <div class="actions">
                  <button matButton="filled" [routerLink]="['/match']" [queryParams]="{ fixture: m.fixture.id }">Watch the match</button>
                </div>
                <h3 class="section">Or play it in FL26</h3>
                <div class="score-entry">
                  <mat-form-field subscriptSizing="dynamic"><mat-label>{{ m.fixture.home }}</mat-label>
                    <input matInput type="number" min="0" max="30" [(ngModel)]="home" /></mat-form-field>
                  <span class="dash">–</span>
                  <mat-form-field subscriptSizing="dynamic"><mat-label>{{ m.fixture.away }}</mat-label>
                    <input matInput type="number" min="0" max="30" [(ngModel)]="away" /></mat-form-field>
                </div>
                <div class="actions">
                  <button matButton="filled" (click)="enter()">Save the score (X)</button>
                  <button matButton="tonal" (click)="simulate()">Simulate instead</button>
                </div>
                <p class="muted small">With the score only, the sim fills in who played, scored and was booked, to fit it.</p>
              } @else {
                <p class="note">The score can be entered on match day: Continue (Start) until then.</p>
              }
            }
          } @else {
            <div class="stats-time">
            @if (m.stats; as s) {
              <div>
              <h3 class="section">Statistics</h3>
              <div class="match-stats">
                @for (row of statRows(s); track row.label) {
                  <div class="stat">
                    <b>{{ row.home }}</b>
                    <div class="meter"><i [style.width.%]="row.share"></i></div>
                    <span class="label">{{ row.label }}</span>
                    <b class="right">{{ row.away }}</b>
                  </div>
                }
              </div>
              </div>
            }
            <div>
            <h3 class="section">Timeline</h3>
            <div class="timeline">
              @for (e of timeline(); track $index) {
                <div class="event" [class.away]="e.away"><span class="min">{{ e.minute }}'</span><span class="icon">{{ e.icon }}</span>{{ e.text }}</div>
              } @empty { <p class="muted">Nothing of note.</p> }
            </div>
            </div>
            </div>
            <div class="card-actions">
              <button class="pad-act main" [routerLink]="['/match/report']" [queryParams]="{ fixture: m.fixture.id }"><kbd>A</kbd>Match report</button>
            </div>
            <div class="lineups">
              @for (side of sides(); track side.name) {
                <div>
                  <h3 class="section">{{ side.name }}</h3>
                  <table class="plain">
                    @for (p of side.players; track p.playerId) {
                      <tr [class.sub]="!p.started">
                        <td class="pos">{{ p.position }}</td>
                        <td>{{ p.name }}
                          @if (p.goals) { <span class="tag">⚽{{ p.goals > 1 ? '×' + p.goals : '' }}</span> }
                          @if (p.assists) { <span class="tag muted">A{{ p.assists > 1 ? '×' + p.assists : '' }}</span> }
                          @if (p.yellow) { <span class="tag">🟨</span> } @if (p.red) { <span class="tag">🟥</span> } @if (p.injured) { <span class="tag inj">✚</span> }
                        </td>
                        <td class="num muted">{{ p.started ? '' : p.minuteOn + "'" }}</td>
                        <td class="num"><span class="mark" [class]="ratingClass(p.rating)">{{ p.rating?.toFixed(1) ?? '–' }}</span></td>
                      </tr>
                    }
                  </table>
                </div>
              }
            </div>
          }
        } @else if (tie(); as t) {
          <div class="card-head">
            <span class="chip">
              <fl-crest [kind]="t.badgeKind ?? 'cups'" [id]="t.badgeId" [name]="t.competition ?? ''"
                        style="--crest-size: 16px; margin-right: 6px; vertical-align: -3px" />
              {{ t.competition }}@if (t.stage) { · {{ t.stage }} } · {{ day(t.date) }}
            </span>
          </div>
          <div class="big">
            <span class="t">
              <fl-crest kind="clubs" [id]="t.homeId" [name]="t.home" style="--crest-size: 46px" /><span class="nm">{{ t.home }}</span></span>
            <span class="sc" [class.none]="t.homeGoals === null">{{ t.homeGoals === null ? 'v' : score(t) }}</span>
            <span class="t r"><span class="nm">{{ t.away }}</span>
              <fl-crest kind="clubs" [id]="t.awayId" [name]="t.away" style="--crest-size: 46px" /></span>
          </div>
          @if (t.kind === 'international') {
            <!-- a friendly of your country's: arranged per window, played from here or from the squad screen -->
            @if (t.homeGoals === null) {
              <p class="muted">A friendly in the {{ shortDate(t.date) }} window. Name the squad for it on the national team's
                Squad screen; the selectors pick for you if you don't.</p>
              <div class="actions center">
                <button matButton="tonal" routerLink="/country">Squad</button>
                @if (t.date <= (state.info()?.date ?? '')) {
                  <button matButton="filled" (click)="playFriendly(t)">Play it</button>
                }
              </div>
            } @else {
              <p class="muted">A friendly: its result moves the ranking, but it keeps no report.</p>
            }
          } @else {
            <p class="muted">The rest of the world plays its cups and its European nights on its own, so this one has a
              result but no report. Your league matches are the ones you manage.</p>
          }
        }
      </section>
      </div>
      </div>
    </div>
  `,
  styles: `
    .fixtures { display: flex; flex-direction: column; gap: 14px; height: 100%; min-height: 0; }
    .fixtures > *:not(.split) { flex: none; }
    .fixtures .split { flex: 1; min-height: 0; }
    .fixtures .split.fixtures-split { grid-template-columns: minmax(0, 1.08fr) minmax(0, 1fr); }
    .spacer { flex: 1; }
    .muted { color: var(--faint); font-size: 12px; }
    .label.info { color: #8cc4ff; }

    /* ------------------------------------------- the competitions, as tabs */
    .fx-top { display: flex; align-items: center; gap: 14px; }
    .fx-top .comp-note, .fx-top .season-note { font-size: 13px; }
    .fx-top .who-plays { width: 420px; }

    /* --------------------------------------------- the season, month by month */
    .season-list { display: flex; flex-direction: column; min-height: 0; padding: 12px; }
    .months { flex: 1; min-height: 0; overflow-y: auto; display: flex; flex-direction: column; gap: 4px; padding: 2px; }
    .month { display: flex; align-items: center; gap: 10px; margin: 6px 0 0; padding: 0 4px;
      font: 600 10.5px var(--body-font); letter-spacing: .14em; text-transform: uppercase; color: var(--faint); }
    .month i { flex: 1; height: 1px; background: var(--line); }
    .month .sum { letter-spacing: 0; text-transform: none; font-size: 12px; }

    .fx { display: grid; grid-template-columns: 62px minmax(0, 150px) 46px 26px minmax(0, 1fr) 62px 30px; gap: 10px; align-items: center;
      flex: none; min-height: 40px; padding: 6px 12px; border: 1px solid transparent; border-radius: 11px; background: none;
      color: var(--text); text-align: left; font: inherit; font-size: 14px; cursor: pointer; }
    .fx:hover { background: rgba(255, 255, 255, .04); }
    .fx.on { background: rgba(255, 255, 255, .06); }
    .fx.next { background: rgba(90, 169, 255, .07); }
    .fx:focus-visible, .fx:focus { outline: none; border-color: var(--accent); background: rgba(245, 184, 61, .09); }
    .fx .when { font: 700 14px var(--heading); color: var(--muted); white-space: nowrap; }
    .fx .comp { display: flex; align-items: center; gap: 7px; font-size: 12.5px; color: var(--faint);
      white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .fx .comp i { width: 8px; height: 8px; border-radius: 2px; flex: none; }
    .fx .ha { font: 700 11px var(--body-font); letter-spacing: .06em; color: var(--faint); }
    .fx .opp { font: 700 15.5px var(--heading); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .gotw { font: 700 9.5px var(--body-font); font-style: normal; letter-spacing: .08em; text-transform: uppercase; padding: 2px 7px; margin-left: 8px;
      border-radius: 999px; background: var(--accent-soft); color: var(--accent); border: 1px solid var(--accent-line); vertical-align: 2px; }
    .gotw-box { display: flex; flex-direction: column; gap: 6px; padding: 10px 12px; margin: 8px 0; border-radius: 12px;
      background: var(--accent-soft); border: 1px solid var(--accent-line); }
    .gotw-box .gotw { margin-left: 0; }
    .gotw-box .stakes { display: flex; flex-wrap: wrap; gap: 6px; }
    .gotw-box .stakes span { font: 700 10px var(--body-font); letter-spacing: .08em; text-transform: uppercase; padding: 3px 8px; border-radius: 999px;
      background: rgba(90, 169, 255, .14); color: #8CC4FF; }
    .fx .sc { font: 800 16px var(--heading); text-align: center; }
    .fx .sc.none { color: var(--faint); }
    .fx .res { justify-self: end; display: inline-grid; place-items: center; width: 24px; height: 24px; border-radius: 6px;
      font: 800 11px var(--heading); color: #0b1220; }
    .fx .res.W { background: var(--good); }
    .fx .res.D { background: #8a94a8; }
    .fx .res.L { background: var(--danger); }
    .fx .next-pill { justify-self: end; padding: 2px 6px; border-radius: 999px; font: 700 10px var(--body-font);
      background: var(--info-soft); color: var(--info); }

    /* ------------------------------------------------------ the right column */
    .right-col { display: flex; flex-direction: column; gap: 14px; min-height: 0; }
    .right-col > .panel.scroll { flex: 1; min-height: 0; }
    .season-card { flex: none; display: grid; grid-template-columns: minmax(0, 1.3fr) minmax(0, 1fr); gap: 16px; align-items: center; padding: 16px 18px; }
    .race { display: flex; flex-direction: column; gap: 6px; min-width: 0; }
    .race-head { display: flex; justify-content: space-between; align-items: baseline; gap: 10px; }
    .race-head .label { font: 600 10.5px var(--body-font); letter-spacing: .14em; text-transform: uppercase; color: var(--faint); }
    .race-head .muted i { display: inline-block; width: 10px; height: 2px; vertical-align: middle; margin-right: 2px; }
    .race-head .mine { background: var(--accent); }
    .race-head .euro { background: var(--good); }
    .race-head .safe { background: var(--danger); }
    .race svg { width: 100%; height: 110px; }
    .race .grid { stroke: rgba(255, 255, 255, .06); fill: none; }
    .race .pace { fill: none; stroke-width: 2; stroke-dasharray: 6 5; vector-effect: non-scaling-stroke; }
    .race .pace.euro { stroke: var(--good); }
    .race .pace.safe { stroke: var(--danger); }
    .race .area { fill: rgba(245, 184, 61, .12); }
    .race .line { fill: none; stroke: var(--accent); stroke-width: 3; stroke-linejoin: round; vector-effect: non-scaling-stroke; }
    .race-foot { display: flex; justify-content: space-between; font-size: 10px; color: var(--faint); }

    .record { display: flex; flex-direction: column; justify-content: center; gap: 8px; }
    .record .three { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 8px; }
    .record .tile { display: flex; flex-direction: column; align-items: center; gap: 0; padding: 8px 10px; border-radius: 12px;
      background: rgba(0, 0, 0, .25); border: 0; }
    .record .tile .n { font: 800 26px/1.1 var(--heading); }
    .record .tile .muted { font-size: 11.5px; }
    .record .tile.good .n { color: var(--good); }
    .record .tile.bad .n { color: var(--danger); }
    .split-row { display: grid; grid-template-columns: 60px 1fr 74px; gap: 10px; align-items: center; font-size: 12.5px; }
    .split-row .muted { font-size: 12.5px; }
    .split-row .meter { display: flex; height: 8px; border-radius: 4px; overflow: hidden; }
    .split-row .meter .w { background: var(--good); }
    .split-row .meter .d { background: #8a94a8; }
    .split-row .meter .l { background: var(--danger); }
    .split-row .n { font: 700 13px var(--heading); color: var(--muted); text-align: right; }

    .match-card { display: flex; flex-direction: column; gap: 12px; padding: 16px 18px; }
    .card-head { display: flex; align-items: center; gap: 10px; }
    .card-head .played-by { font-size: 12px; }
    .big { display: grid; grid-template-columns: minmax(0, 1fr) auto minmax(0, 1fr); align-items: center; gap: 16px; padding: 6px 0; }
    .big .t { display: flex; align-items: center; gap: 12px; min-width: 0; font: 800 22px var(--heading); }
    .big .t.r { justify-content: flex-end; text-align: right; }
    .big .t .nm { white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .big .t fl-crest { flex: none; }
    .big .sc { font: 800 50px/1 var(--heading); letter-spacing: .04em; }
    .big .sc.none { color: var(--faint); font-size: 30px; }
    .dugouts { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 10px; }
    .dugout { display: flex; flex-direction: column; gap: 1px; padding: 10px 12px; border-radius: 12px;
      background: rgba(0, 0, 0, .25); border: 1px solid var(--line); min-width: 0; }
    .dugout small { font-size: 12px; color: var(--faint); }
    .dugout small:first-child { text-transform: uppercase; letter-spacing: .04em; }
    .dugout b { font: 700 15px var(--heading); }
    .card-actions { display: flex; gap: 10px; }
    .pad-act { display: inline-flex; align-items: center; gap: 8px; height: 44px; padding: 0 16px; border-radius: 12px; cursor: pointer;
      background: var(--fill); border: 1px solid var(--line-strong); font: 700 15px var(--heading); color: var(--text); }
    .pad-act.main { background: var(--accent); color: var(--accent-ink); border-color: var(--accent); }
    .pad-act kbd { width: 20px; height: 20px; border-radius: 50%; display: inline-grid; place-items: center;
      font: 800 10px var(--body-font); background: rgba(0, 0, 0, .25); }
    .stats-time { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 18px; }

    .match-day { border: 1px solid #5a2a36; background: #1a1438; }
    .match-day header { display: flex; align-items: center; gap: 14px; padding: 12px 18px;
      background: #3a1a22; border-bottom: 1px solid #5a2a36; }
    .match-day .tag { padding: 4px 10px; background: var(--loss); color: #fff;
      font: 600 11px var(--body-font); letter-spacing: .16em; text-transform: uppercase; }
    .match-day header b { font: 700 24px var(--heading); }
    .match-day header em { font-style: normal; color: var(--faint); font-size: 14px; }
    .match-day .where { font: 600 11px var(--body-font); text-transform: uppercase; letter-spacing: .14em; color: var(--text-2); }
    .steps-row { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); }
    .step { padding: 16px 18px; border-right: 1px solid var(--line-strong); min-height: 196px; box-sizing: border-box;
      display: flex; flex-direction: column; gap: 10px; }
    .step:last-child { border-right: 0; }
    .step.on { background: #22195a; }
    .step .n { display: grid; place-items: center; width: 34px; height: 34px; background: var(--line);
      color: var(--faint); font: 700 18px var(--heading); font-style: normal; }
    .step .n.done { background: var(--accent); color: var(--accent-ink); }
    .step h3 { display: inline; margin-left: 12px; font: 700 20px var(--heading); }
    .step p { margin: 0; font-size: 13px; color: var(--muted); line-height: 1.45; }
    .step .warn-text { color: var(--warning); }
    .step .enter { display: flex; align-items: flex-end; gap: 10px; margin-top: auto; }
    /* the artboard's score boxes: big, square and ringed in the accent */
    .step .score { width: 68px; min-width: 68px; height: 64px; padding: 0; text-align: center;
      border: 2px solid var(--accent); background: var(--inset);
      font: 700 40px var(--heading); font-variant-numeric: tabular-nums; color: #fff; }
    .step .colon { font: 700 30px var(--heading); padding-bottom: 14px; }
    .tile-strip > div:has(b.win) { background: #0f3320; }
    .tile-strip > div:has(b.loss) { background: #3a1220; }
    .tile-strip b.win { color: var(--good); }
    .tile-strip b.loss { color: #ff8c9c; }
    .tile-strip b.small-b { font-size: 14px; }

    .center { text-align: center; }
    .small { font-size: 12px; }
    .section { font: 700 13px var(--heading); text-transform: uppercase; letter-spacing: .05em; color: var(--accent); margin: 12px 0 6px; }
    .steps { padding-left: 20px; line-height: 1.7; margin: 0; }
    .match-stats { display: flex; flex-direction: column; gap: 6px; }
    .match-stats .stat { display: grid; grid-template-columns: 44px 1fr 44px; grid-template-areas: "h meter a" "h label a";
      align-items: center; gap: 2px 10px; }
    .match-stats b { grid-area: h; font-variant-numeric: tabular-nums; }
    .match-stats b.right { grid-area: a; text-align: right; }
    .match-stats .meter { grid-area: meter; height: 5px; border-radius: 3px; background: var(--danger); overflow: hidden; }
    .match-stats .meter i { display: block; height: 100%; background: var(--accent); }
    .match-stats .label { grid-area: label; font-size: 11px; color: var(--muted); text-align: center; text-transform: uppercase; letter-spacing: .04em; }
    .score-entry { display: flex; align-items: center; gap: 12px; margin-top: 14px; }
    .score-entry mat-form-field { flex: 1; }
    .dash { font: 700 28px var(--heading); }
    .timeline { display: flex; flex-direction: column; gap: 3px; }
    .event { display: flex; gap: 8px; align-items: center; font-size: 13px; }
    .event.away { flex-direction: row-reverse; text-align: right; }
    .event .min { width: 34px; color: var(--muted); text-align: right; }
    .event.away .min { text-align: left; }
    .lineups { display: grid; grid-template-columns: 1fr 1fr; gap: 14px; }
    .lineups td { padding: 3px 6px; height: 28px; font-size: 12.5px; }
    .lineups tr.sub td { color: var(--muted); }
    .pos { width: 40px; color: var(--muted); }
    .tag { margin-left: 4px; font-size: 11px; }
    .tag.inj { color: var(--danger); font-weight: 700; }
    .mark { display: inline-block; min-width: 30px; padding: 1px 5px; border-radius: 5px; text-align: center; font-weight: 700; background: var(--panel-2); }
    .mark.great { background: var(--win); color: #0b0e13; }
    .mark.good { background: rgba(52, 211, 153, .25); }
    .mark.poor { background: rgba(248, 113, 113, .3); }
  `,
})
export class FixturesPage extends CareerPage {
  /** ?fixture=12 opens that match (from the calendar). */
  readonly fixture = input<string | undefined>();
  /** ?friendlies=1 opens the pre-season popup (from the message that the clubs have asked). */
  readonly friendlies = input<string | undefined>();

  protected override readonly hints = 'A Match report · ▲ ▼ Matches · LT / RT Competition · X Save the score · Y Export to FL26';
  protected readonly listKey = listKey;
  private readonly router = inject(Router);
  protected readonly fixtures = signal<Fixture[]>([]);
  protected readonly selected = signal<number | null>(null);
  /** This week's game of the week, and every one picked, for the tag on the rows. */
  protected readonly gotw = signal<GameOfWeek | null>(null);
  protected readonly gotwIds = computed(() => {
    // the tag is this week's only: a match already played was its week's, and the paper said so then
    const c = this.gotw()?.current;
    return new Set<number>(c ? [c.fixtureId] : []);
  });
  protected readonly match = signal<MatchView | null>(null);

  /** The managers in a match, yours left out: your dugout is you, and the server sends null for it. */
  protected dugouts(m: MatchView) {
    return [
      ...(m.homeManager ? [{ club: m.fixture.home, manager: m.homeManager }] : []),
      ...(m.awayManager ? [{ club: m.fixture.away, manager: m.awayManager }] : []),
    ];
  }
  protected readonly link = signal<GameLinkStatus | null>(null);
  protected readonly exported = signal<ExportReport | null>(null);
  protected home = 0;
  protected away = 0;
  protected readonly day = day;
  protected readonly score = score;
  protected readonly idOf = (f: Fixture) => f.id;
  protected readonly today = computed(() => {
    const m = this.match();
    return !!m && m.fixture.date <= (this.state.info()?.date ?? '');
  });
  /** Your season in six numbers, for the strip under the page head. */
  protected readonly tally = computed(() => {
    const club = this.state.teamId() ?? null;
    // a friendly is on the list, and counts for none of it
    const played = this.fixtures().filter(f => f.homeGoals !== null && f.kind !== 'friendly');
    const gf = played.reduce((n, f) => n + (f.homeId === club ? f.homeGoals! : f.awayGoals!), 0);
    const ga = played.reduce((n, f) => n + (f.homeId === club ? f.awayGoals! : f.homeGoals!), 0);
    const r = played.map(f => outcome(f, club));
    return {
      w: r.filter(x => x === 'W').length, d: r.filter(x => x === 'D').length, l: r.filter(x => x === 'L').length,
      gf, ga, left: this.fixtures().filter(f => f.homeGoals === null && f.kind !== 'friendly').length,
    };
  });

  /** Your own match that is due today or overdue: the one the three steps are about. */
  protected readonly matchDay = computed(() => {
    const today = this.state.info()?.date ?? '';
    return this.fixtures().find(f => f.yours && f.homeGoals === null && f.date <= today) ?? null;
  });

  protected readonly record = computed(() => {
    const club = this.state.teamId() ?? null;
    const r = this.fixtures().filter(f => f.kind !== 'friendly').map(f => outcome(f, club)).filter(x => x);
    return `W${r.filter(x => x === 'W').length} D${r.filter(x => x === 'D').length} L${r.filter(x => x === 'L').length}`;
  });

  /** The two line-ups: starters in position order, then the subs in the order they came on. */
  protected readonly sides = computed(() => {
    const m = this.match();
    if (!m) return [];
    const side = (club: number, name: string) => ({
      name,
      players: m.players.filter(p => p.clubId === club).sort((a, b) => Number(b.started) - Number(a.started) || a.minuteOn - b.minuteOn),
    });
    return [side(m.fixture.homeId, m.fixture.home), side(m.fixture.awayId, m.fixture.away)];
  });

  /** Goals, cards, injuries and substitutions in minute order, home on the left. */
  protected readonly timeline = computed(() => {
    const m = this.match();
    if (!m) return [];
    const goals = m.goals.map(g => ({ minute: g.minute, away: g.clubId === m.fixture.awayId, icon: EVENT_ICONS['goal'],
      text: (g.scorer ?? 'Own goal') + (g.assist ? ` (${g.assist})` : '') }));
    const rest = m.events.map(e => ({ minute: e.minute, away: e.clubId === m.fixture.awayId, icon: EVENT_ICONS[e.kind] ?? '·',
      text: e.kind === 'sub' ? `${e.player} for ${e.other}` : e.kind === 'injury' ? `${e.player} injured` : e.player }));
    return [...goals, ...rest].sort((a, b) => a.minute - b.minute);
  });

  /** The cup tie or European night chosen in the list, which has no match report of its own. */
  protected readonly tie = computed(() => {
    const id = this.selected();
    return id !== null && id < 0 ? this.fixtures().find(f => f.id === id) ?? null : null;
  });

  /** Which competitions the season has, for the filter the canvas puts in the list's head. */
  protected readonly comp = signal<string>('ALL');
  protected readonly Math = Math;
  protected readonly comps = computed(() => {
    const names = [...new Set(this.fixtures().map(f => f.competition ?? ''))].filter(Boolean);
    return [{ id: 'ALL', label: 'All' }, ...names.map(n => ({ id: n, label: n.length > 18 ? n.slice(0, 17) + '…' : n }))];
  });

  private readonly shownFixtures = computed(() => {
    const only = this.comp();
    return this.fixtures().filter(f => only === 'ALL' || (f.competition ?? '') === only);
  });

  /** The season as the list draws it: a head for each month, then that month's matches. */
  protected readonly months = computed(() => {
    const rows: { key: string; head?: string; sum?: string; fixture?: Fixture }[] = [];
    let last = '';
    for (const f of this.shownFixtures()) {
      const month = f.date.slice(0, 7);
      if (month !== last) {
        const mine = this.shownFixtures().filter(x => x.date.slice(0, 7) === month && x.homeGoals !== null);
        const w = mine.filter(x => this.resultOf(x) === 'W').length;
        const d = mine.filter(x => this.resultOf(x) === 'D').length;
        const l = mine.filter(x => this.resultOf(x) === 'L').length;
        rows.push({
          key: 'h' + month,
          head: new Date(f.date + 'T12:00:00').toLocaleDateString('en-GB', { month: 'long', year: 'numeric' }),
          sum: this.monthSum(month, w, d, l),
        });
        last = month;
      }
      rows.push({ key: 'f' + f.id, fixture: f });
    }
    return rows;
  });

  /** "6 matches · 4 won · 1 drawn · 1 lost", or how many are still to come. */
  private monthSum(month: string, w: number, d: number, l: number) {
    const all = this.shownFixtures().filter(x => x.date.slice(0, 7) === month);
    const played = w + d + l;
    const parts = [`${all.length} match${all.length === 1 ? '' : 'es'}`];
    if (played) parts.push(`${w} won`, ...(d ? [`${d} drawn`] : []), ...(l ? [`${l} lost`] : []));
    if (all.length > played) parts.push(played ? `${all.length - played} to come` : 'to come');
    return parts.join(' · ');
  }

  /** The tab bar's names, and which is on. */
  protected readonly compLabels = computed(() => this.comps().map(c => c.label));
  protected readonly compIndex = computed(() => Math.max(0, this.comps().findIndex(c => c.id === this.comp())));
  protected pickComp(i: number) {
    const c = this.comps()[i];
    if (c) this.comp.set(c.id);
  }

  /** Under the tabs: how far your league season has got. */
  protected readonly playedNote = computed(() => {
    const league = this.fixtures().filter(f => f.kind === 'league');
    const played = league.filter(f => f.homeGoals !== null).length;
    return league.length ? `${played} of ${league.length} league games played` : `${this.fixtures().length} matches`;
  });

  /** "Sat 20": the day of the week and of the month, as the list reads under its month. */
  protected weekDate(iso: string): string {
    return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { weekday: 'short', day: 'numeric' });
  }

  protected oppId(f: Fixture): number {
    return f.homeId === this.state.teamId() ? f.awayId : f.homeId;
  }

  protected oppName(f: Fixture): string {
    return f.homeId === this.state.teamId() ? f.away : f.home;
  }

  protected compColour(f: Fixture): string {
    const name = f.competition ?? '';
    if (f.kind === 'international') return '#7FD18B';
    if (f.kind === 'friendly') return '#8A94A8';
    if (name === this.state.info()?.competition) return '#5AA9FF';
    return f.stage ? '#8B7CFF' : '#F5B83D';
  }

  protected resultOf(f: Fixture): 'W' | 'D' | 'L' | 'NEXT' | '' {
    if (f.homeGoals === null) return f.id === this.matchDay()?.id ? 'NEXT' : '';
    const mineHome = f.homeId === this.state.teamId();
    const me = mineHome ? f.homeGoals : f.awayGoals!;
    const them = mineHome ? f.awayGoals! : f.homeGoals;
    return me > them ? 'W' : me === them ? 'D' : 'L';
  }

  protected resultLabel(f: Fixture): string {
    return { W: 'WIN', D: 'DRAW', L: 'LOSS', NEXT: 'NEXT', '': '—' }[this.resultOf(f)];
  }

  protected shortDate(iso: string): string {
    return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { day: 'numeric', month: 'short' });
  }

  /**
   * The points race: your points after each match, against the pace the places around you are
   * setting. The two dashed lines are the points of the last European place and of the club just
   * above the drop, spread evenly over the season — a pace, not a prediction.
   */
  protected readonly race = computed(() => {
    const club = this.state.teamId();
    const mine = this.fixtures().filter(f => f.homeGoals !== null && f.kind !== 'friendly' && (f.homeId === club || f.awayId === club));
    const table = this.table();
    const size = table.length || 18;
    let points = 0;
    const run = mine.map(f => {
      const r = this.resultOf(f);
      points += r === 'W' ? 3 : r === 'D' ? 1 : 0;
      return points;
    });
    const played = Math.max(1, run.length);
    const top = Math.max(10, points + 6);
    const at = (i: number, v: number) => `${Math.round((i * 500) / Math.max(1, played - 1))},${Math.round(186 - (v / top) * 186)}`;
    const line = run.map((v, i) => at(i, v)).join(' ') || '0,186';
    const euroRow = table[Math.min(table.length - 1, 3)];
    const safeRow = table[Math.max(0, size - 4)];
    const pace = (row?: { points: number; played: number }) => {
      const per = row && row.played > 0 ? row.points / row.played : 0;
      return `0,186 500,${Math.round(186 - ((per * played) / top) * 186)}`;
    };
    return {
      line, area: `0,190 ${line} 500,190`, played,
      euro: pace(euroRow), safe: pace(safeRow),
      euroLabel: euroRow ? `${euroRow.club.split(' ')[0]} pace` : 'Europe pace',
      safeLabel: safeRow ? 'safety pace' : 'safety pace',
      aria: `Your points after each match, ending on ${points} from ${played}`,
    };
  });

  /** How the season splits home and away, as the canvas's two bars read it. */
  protected readonly splits = computed(() => {
    const club = this.state.teamId();
    const of = (home: boolean) => {
      const list = this.fixtures().filter(f => f.homeGoals !== null && (home ? f.homeId === club : f.awayId === club));
      const w = list.filter(f => this.resultOf(f) === 'W').length;
      const d = list.filter(f => this.resultOf(f) === 'D').length;
      const l = list.filter(f => this.resultOf(f) === 'L').length;
      const n = Math.max(1, list.length);
      return { key: home ? 'Home' : 'Away', w: (w / n) * 100, d: (d / n) * 100, l: (l / n) * 100, text: `${w}W ${d}D ${l}L` };
    };
    return [of(true), of(false)];
  });

  private readonly table = signal<{ club: string; points: number; played: number }[]>([]);

  protected readonly columns: Column<Fixture>[] = [
    { label: 'Rd', value: f => (f.kind === 'league' ? f.round : ''), width: '36px', kind: 'muted' },
    { label: 'Date', value: f => f.date, width: '110px', kind: 'muted' },
    {
      // the league, the cup or the European night this match belongs to
      label: 'Competition', value: f => (f.kind === 'league' ? f.competition ?? '' : [f.competition, f.stage].filter(x => x).join(' · ')),
      width: '1.6fr', kind: 'muted',
      crest: f => ({ kind: f.badgeKind ?? 'competitions', id: f.badgeId, name: f.competition ?? '' }),
    },
    { label: '', value: f => (f.homeId === this.state.teamId() ? 'H' : 'A'), width: '24px', align: 'center' },
    {
      label: 'Opponent', value: f => this.opponent(f).name, kind: 'strong',
      crest: f => ({ kind: 'clubs' as const, ...this.opponent(f) }),
    },
    { label: 'Score', value: f => score(f), width: '120px', align: 'center' },
    { label: '', value: f => outcome(f, this.state.teamId() ?? null), width: '28px', align: 'center' },
  ];

  protected async load() {
    const [list, link, home] = await Promise.all([
      // the team on show: a country has no league, so no table either to draw the pace from
      this.api.fixtures(this.state.side() === 'nation' ? { side: 'nation' }
        : this.state.side() === 'reserve' ? { clubId: this.state.teamId() ?? undefined } : {}), this.api.gameLink(),
      this.state.side() !== 'club' ? Promise.resolve(null) : this.api.home().catch(() => null),
    ]);
    this.fixtures.set(list);
    this.link.set(link);
    if (this.state.side() === 'reserve')
      void this.api.sides().then(s => this.coach.set(s.find(x => x.id === this.state.teamId())?.coach ?? null)).catch(() => null);
    void this.api.gameOfWeek().then(g => this.gotw.set(g)).catch(() => this.gotw.set(null));
    // the table is what the pace lines are drawn from (the race card)
    this.table.set((home?.table ?? []).map(r => ({ club: r.club, points: r.points, played: r.played })));
    const asked = Number(this.fixture());
    // a cup tie has no match report behind it, so the screen opens on a league match
    const league = list.filter(f => f.id > 0);
    const current = league.find(f => f.id === (this.selected() ?? asked)) ?? list.find(f => f.id === asked) ?? league.find(f => f.homeGoals === null) ?? league[league.length - 1];
    if (current) await this.choose(current, true);
    const at = this.selected();
    padFocus([`.season-list [data-fx="${at}"]`, '.season-list [data-pad-row]']);
    if (this.friendlies() && this.state.info()?.friendlies) void this.state.openFriendlies();
  }

  /** LT / RT: the competition the list shows, All first. */
  protected override tabStep(step: number) {
    const list = this.comps();
    if (list.length < 2) return false;
    const i = list.findIndex(c => c.id === this.comp());
    this.comp.set(list[(i + step + list.length) % list.length].id);
    requestAnimationFrame(() => padFocus([`.season-list [data-fx="${this.selected()}"]`, '.season-list [data-pad-row]'], { take: true }));
    return true;
  }

  /** A on a row: the report of a played match, match day for the one due, else just the match. */
  protected openFx(f: Fixture) {
    if (f.id > 0 && f.homeGoals !== null) void this.router.navigate(['/match/report'], { queryParams: { fixture: f.id } });
    else if (f.id > 0 && f.id === this.matchDay()?.id) void this.router.navigate(['/matchday'], { queryParams: { fixture: f.id } });
    else void this.choose(f);
  }

  protected async choose(f: Fixture, force = false) {
    // the row takes the focus as the pad walks the list: the same match is not loaded again
    if (!force && f.id === this.selected() && (f.id < 0 || this.match()?.fixture.id === f.id)) return;
    if (f.id !== this.selected()) this.exported.set(null);
    this.selected.set(f.id);
    this.home = 0;
    this.away = 0;
    // the world plays its cups and its European nights on its own: there is a result, not a report
    this.match.set(f.id > 0 ? await this.api.match(f.id) : null);
  }

  /** The other club in one of your matches. */
  private opponent(f: Fixture) {
    const yours = this.state.teamId();
    return f.homeId === yours ? { id: f.awayId, name: f.away } : { id: f.homeId, name: f.home };
  }

  /** The B team's matches: its coach's, or yours. */
  protected readonly whoPlays = computed(() => [
    { key: false, label: `${this.coach() ?? 'Its coach'} plays them` },
    { key: true, label: 'You play them' },
  ]);
  private readonly coach = signal<string | null>(null);

  protected async setWhoPlays(you: boolean) {
    const id = this.state.teamId();
    if (id === null || you === (this.state.info()?.reserveYouPlay ?? false)) return;
    await this.notify.guard(async () => {
      await this.api.setSidePlay(id, you);
      this.notify.info(you ? 'You play the B team\'s matches from now on' : 'The B team\'s coach plays its matches from now on');
      await this.state.refresh();
    });
  }

  protected playedBy(by: string | null) {
    return by === 'coach' ? 'Played by the B team\'s coach'
      : by === 'live' ? 'Played here, minute by minute'
      : by === 'fl26-detail' ? 'Played in FL26'
      : by === 'fl26' ? 'Played in FL26 (score only; the detail is the sim\'s)' : 'Simulated';
  }

  /** The two sides' numbers, each with how much of the pair is the home side's. */
  protected statRows(s: MatchStats) {
    const rows = [
      { label: 'Possession', home: s.homePossession + '%', away: (100 - s.homePossession).toFixed(1) + '%' },
      { label: 'Shots', home: s.homeShots, away: s.awayShots },
      { label: 'On target', home: s.homeOnTarget, away: s.awayOnTarget },
      { label: 'Expected goals', home: s.homeXg.toFixed(2), away: s.awayXg.toFixed(2) },
      { label: 'Corners', home: s.homeCorners, away: s.awayCorners },
      { label: 'Fouls', home: s.homeFouls, away: s.awayFouls },
    ];
    return rows.map(r => {
      const h = parseFloat(String(r.home));
      const a = parseFloat(String(r.away));
      return { ...r, share: h + a > 0 ? (h / (h + a)) * 100 : 50 };
    });
  }

  protected ratingClass(r: number | null) {
    return 'mark ' + (r === null ? '' : r >= 8 ? 'great' : r >= 7 ? 'good' : r < 6 ? 'poor' : '');
  }

  /** Exports the match open in the side panel, or the match-day card's own match. */
  protected async export(f?: Fixture) {
    const fixture = f ?? this.match()?.fixture;
    if (!fixture || fixture.homeGoals !== null || !fixture.yours) return;
    await this.notify.guard(async () => {
      if (f && f.id !== this.selected()) await this.choose(f);
      this.exported.set(await this.api.exportMatch(fixture.id));
      this.notify.info('Exported: play Career Home v Career Away in FL26');
      this.link.set(await this.api.gameLink());
    });
  }

  protected async checkResult() {
    await this.notify.guard(async () => {
      const outcomes = await this.api.importResults();
      if (outcomes.length === 0) this.notify.info('No result from FL26 yet');
      for (const o of outcomes) (o.imported ? this.notify.info(o.message) : this.notify.error(new Error(`${o.file}: ${o.message}`)));
      if (outcomes.some(o => o.imported)) await this.state.changed();
    });
  }

  /**
   * Saves the score typed in, for the match open in the side panel or for the match-day card's own
   * match. The card passes its fixture rather than choosing it first: choosing resets the score
   * boxes to 0–0 and loads the match afterwards, so the save that followed it used to send 0–0, or
   * nothing at all while a different match was open.
   */
  protected async enter(f?: Fixture) {
    const fixture = f ?? this.match()?.fixture;
    const today = this.state.info()?.date ?? '';
    if (!fixture || fixture.homeGoals !== null || !today || fixture.date > today) return;
    const [home, away] = [Number(this.home), Number(this.away)];
    if (await this.notify.guard(async () => {
      this.selected.set(fixture.id);
      this.match.set(await this.api.enterResult(fixture.id, home, away));
    })) {
      this.notify.info('Result saved');
      await this.state.changed();
    }
  }

  /** A friendly is a row of its own table; its id on the list is that row's, made negative. */
  protected async playFriendly(f: Fixture) {
    const id = -f.id - 2_000_000_000;
    if (await this.notify.guard(async () => this.notify.info((await this.api.simulateInternational(id)).message))) await this.state.changed();
  }

  protected async simulate() {
    const m = this.match();
    if (!m) return;
    if (await this.notify.guard(async () => this.match.set(await this.api.simulate(m.fixture.id)))) await this.state.changed();
  }

  protected override primary() {
    void this.enter();
  }

  protected override readonly hasSecondary = true;

  protected override secondary() {
    void this.export();
  }
}
