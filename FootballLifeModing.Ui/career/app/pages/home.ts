import { Component, computed, inject, signal } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { Router, RouterLink } from '@angular/router';
import { Crest } from '@ui/shared/crest';
import { day, money, ordinal, outcome } from '../core/format';
import { DressingRoomView, Fixture, HomeView, MatchView, Message, OfferView, PlaceMark, SquadRow, StandingRow, Ticker } from '../core/models';
import { openCareerDialog } from '../shared/dialogs';
import { PaperData, PaperDialog } from '../shared/paper-dialog';
import { CareerPage } from '../shared/career-page';
import { TeamLink } from '../shared/team-link';
import { listKey, padFocus } from '../shared/pad-list';

/** What playing at home is worth, in the same points the two XIs' strengths are counted in. */
const HomeAdvantage = 1.2;

/** One thing waiting on you before the career moves on, as the canvas's desk list draws it. */
interface Todo {
  tag: string;
  tone: string;
  when: string;
  title: string;
  sub: string;
  action: string;
  to: string;
  done: boolean;
}

/** A row of the head-to-head tape: the same number for both clubs, with a bar each way. */
interface Tape {
  key: string;
  left: string;
  right: string;
  leftWidth: string;
  rightWidth: string;
}

/**
 * Home, as the design canvas draws it: the match in front of you across the top left, what is
 * waiting on your desk beside it, and underneath the table, the season so far, the club's pulse
 * and the run-in.
 */
@Component({
  selector: 'fl-home',
  imports: [RouterLink, Crest, TeamLink],
  template: `
    @if (home(); as h) {
      <div class="home">

        <!-- ---------------------------------------------------- the next match -->
        <section class="panel preview" aria-label="Match preview">
          <div class="glow" aria-hidden="true"></div>
          <svg class="pitch" viewBox="0 0 1100 300" preserveAspectRatio="none" aria-hidden="true">
            <rect x="30" y="20" width="1040" height="260" /><path d="M550 20v260" />
            <circle cx="550" cy="150" r="70" /><rect x="30" y="80" width="120" height="140" /><rect x="950" y="80" width="120" height="140" />
          </svg>

          @if (h.next; as n) {
            <div class="pre-head">
              <span class="comp"><i></i>{{ n.competition ?? h.career.competition }}@if (n.round) { <span> · Round {{ n.round }}</span> }</span>
              <span class="muted">{{ atHome() ? 'Home' : 'Away' }} · {{ day(n.date) }}</span>
              <span class="spacer"></span>
              <span class="label">Kick-off in</span>
              <span class="n hot">{{ untilNext() }}</span>
            </div>

            <div class="sides">
              <div class="side">
                <fl-crest kind="clubs" [id]="n.homeId" [flTeam]="n.homeId" [name]="n.home" style="--crest-size: 72px" />
                <div>
                  <div class="club">{{ n.home }}</div>
                  <div class="under">
                    @if (rowOf(n.homeId); as r) {
                      <span class="n">{{ ordinal(r.position) }}</span><span>{{ r.points }} pt{{ r.points === 1 ? '' : 's' }} · home</span>
                    } @else { <span>home</span> }
                  </div>
                  <div class="form">@for (f of formOf(n.homeId); track $index) { <span class="res" [class]="f">{{ f }}</span> }</div>
                </div>
              </div>

              <div class="middle">
                <div class="label">{{ weekday(n.date) }}</div>
                <div class="n kick">{{ kickTime() }}</div>
                @if (odds(); as o) {
                  <div class="xi">
                    <span>XI <b class="n">{{ o.homeXi }}</b></span>
                    <span><b class="n">{{ o.awayXi }}</b> XI</span>
                  </div>
                  <div class="odds">
                    <div class="meter">
                      <span [style.width.%]="o.home"></span><span class="draw" [style.width.%]="o.draw"></span><span class="away" [style.width.%]="o.away"></span>
                    </div>
                    <div class="legend">
                      <span><b class="n">{{ o.home }}%</b> win</span>
                      <span><b class="n draw">{{ o.draw }}%</b> draw</span>
                      <span><b class="n away">{{ o.away }}%</b> win</span>
                    </div>
                  </div>
                }
              </div>

              <div class="side away">
                <div>
                  <div class="club">{{ n.away }}</div>
                  <div class="under">
                    @if (rowOf(n.awayId); as r) {
                      <span>{{ r.points }} pt{{ r.points === 1 ? '' : 's' }} · away</span><span class="n">{{ ordinal(r.position) }}</span>
                    } @else { <span>away</span> }
                  </div>
                  <div class="form">@for (f of formOf(n.awayId); track $index) { <span class="res" [class]="f">{{ f }}</span> }</div>
                </div>
                <fl-crest kind="clubs" [id]="n.awayId" [flTeam]="n.awayId" [name]="n.away" style="--crest-size: 72px" />
              </div>
            </div>

            <div class="pre-foot" [class.single]="tape().length === 0">
              <!-- the comparison needs both clubs in one table, which a national team's match hasn't -->
              @if (tape().length) {
              <div class="tape">
                @for (r of tape(); track r.key) {
                  <div class="tape-row">
                    <span class="n left">{{ r.left }}</span>
                    <span class="bar l"><i [style.width]="r.leftWidth"></i></span>
                    <span class="key">{{ r.key }}</span>
                    <span class="bar r"><i [style.width]="r.rightWidth"></i></span>
                    <span class="n right">{{ r.right }}</span>
                  </div>
                }
              </div>
              }

              <div class="battle">
                <span class="label">Top scorers</span>
                @for (p of battle(); track p.id) {
                  <div class="man">
                    <span class="rating" [class]="(p.level ? ratingClass(p.level) : 'rating unseen') + (('' + (p.levelRead ?? '')).includes('–') ? ' range' : '')">{{ p.levelRead ?? p.level }}</span>
                    <div>
                      <b>{{ p.name }}</b>
                      <small>{{ p.position }} · {{ p.side }} · {{ p.apps }} games</small>
                    </div>
                    <span class="n goals">{{ p.goals }}</span>
                  </div>
                }
                <div class="out">
                  <span class="label">Out</span>
                  <span class="who">
                    @for (p of outs().ours; track p.id) { <span><b>{{ p.name }}</b> {{ p.unavailable }}</span> }
                    @if (outs().ours.length === 0) { <span>nobody of ours</span> }
                    <span class="sep">·</span>
                    <span>theirs:</span>
                    @for (p of outs().theirs; track p.id) { <span><b>{{ p.name }}</b> {{ p.unavailable }}</span> }
                    @if (outs().theirs.length === 0) { <span>nobody</span> }
                  </span>
                </div>
              </div>
            </div>
          } @else {
            <div class="pre-head"><span class="comp"><i></i>{{ h.career.competition }}</span></div>
            <p class="empty-state">Nothing left to play this season.</p>
          }
        </section>

        <!-- ------------------------------------------------ before you advance -->
        <section class="panel desk" aria-label="Before you advance">
          <div class="desk-head">
            <div class="ring" role="img" [attr.aria-label]="doneCount() + ' of ' + todos().length + ' done'"
                 [style.background]="ring()">
              <span class="n">{{ doneCount() }}/{{ todos().length }}</span>
            </div>
            <div>
              <span class="label hot">Before you advance</span>
              <h2>Your desk today</h2>
            </div>
            <span class="chip" [class.bad]="waiting() > 0" [class.good]="waiting() === 0">
              {{ waiting() === 0 ? 'All clear' : waiting() + ' waiting' }}</span>
          </div>
          <div class="todos" data-pad-list>
            <!-- the latest paper, one line at the top of the desk (docs/news-and-stories.md) -->
            @if (ticker(); as tk) {
              <button class="todo ticker" data-pad-row (keydown)="listKey($event)" (click)="openPaper(tk.editionId)">
                <span class="icon paper">P</span>
                <div class="what">
                  <span class="line"><small class="tag paper">The paper</small><small class="when">{{ tk.kind === 'midweek' ? 'Midweek' : 'Monday' }}</small></span>
                  <b>{{ tk.headlines[0] }}</b>
                  @if (tk.headlines.length > 1) { <small class="sub">{{ tk.headlines.slice(1, 3).join(' · ') }}</small> }
                </div>
                <span class="go">Read ›</span>
              </button>
            }
            @for (t of todos(); track t.title) {
              <button class="todo" [class.done]="t.done" data-pad-row [attr.data-open]="t.done ? null : ''" (keydown)="listKey($event)" [routerLink]="t.to">
                <span class="icon" [style.background]="t.tone + '22'" [style.color]="t.tone">
                  <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round">
                    <path [attr.d]="icon(t.tag)" />
                  </svg>
                </span>
                <div class="what">
                  <span class="line">
                    <small class="tag" [style.background]="t.tone + '22'" [style.color]="t.tone">{{ t.tag }}</small>
                    <small class="when">{{ t.when }}</small>
                  </span>
                  <b>{{ t.title }}</b>
                  <small class="sub">{{ t.sub }}</small>
                </div>
                <span class="go">{{ t.action }} ›</span>
              </button>
            }
          </div>
          <div class="pulse" aria-label="Club pulse">
            @for (g of gauges(); track g.key) {
              <div class="pk">
                <div><span>{{ g.key }}</span><b class="n">{{ g.value }}</b></div>
                <span class="bar"><i [style.width.%]="g.pct" [style.background]="g.colour"></i></span>
              </div>
            }
            <div class="purse">
              <span>Transfer budget <b class="n accent">{{ money(h.finances?.transferBudget) }}</b></span>
              <span>Wages used <b class="n">{{ wagesUsed() }}%</b></span>
            </div>
          </div>
          <button class="go-on" (click)="state.continue()" [disabled]="state.busy()">
            <kbd class="x">X</kbd>
            <span><b>Continue</b><small>{{ continueNote() }}</small></span>
          </button>
        </section>

        <!-- --------------------------------------------------------- the table -->
        <div class="row2">
          <section class="panel table-card" aria-label="League table">
            <div class="card-head">
              <i class="dot"></i>
              <span class="label strong">{{ h.career.competition }}</span>
              <span class="muted">after {{ mine()?.played ?? 0 }} matches</span>
              <span class="spacer"></span>
              <a routerLink="/competition">Full table ›</a>
            </div>
            <div class="t-head">
              <span>#</span><span>Club</span><span class="num">P</span><span class="num">GD</span><span class="num">Pts</span><span class="num">Form</span>
            </div>
            <div class="t-body">
              @for (r of nearMe(); track r.clubId) {
                <div class="t-row" [attr.data-yours]="r.yours ? '' : null" [class.yours]="r.yours" [class.next]="isNextOpponent(r.clubId)" [style.--zone]="zoneOf(r.clubId)">
                  <span class="n pos">{{ r.position }}</span>
                  <span class="club">
                    <fl-crest kind="clubs" [id]="r.clubId" [flTeam]="r.clubId" [name]="r.club" style="--crest-size: 16px" />
                    <span class="name" [flTeam]="r.clubId">{{ r.club }}</span>
                  </span>
                  <span class="n num played">{{ r.played }}</span>
                  <span class="n num">{{ r.goalDifference > 0 ? '+' : '' }}{{ r.goalDifference }}</span>
                  <span class="n num pts">{{ r.points }}</span>
                  <span class="num form">@for (f of (r.form || '').slice(-5).split(''); track $index) { <i [class]="f"></i> }</span>
                </div>
              }
            </div>
            <div class="zones">
              @for (z of zoneKeys(); track z.label) { <span><i [style.background]="z.colour"></i>{{ z.label }}</span> }
            </div>
          </section>

          <!-- ---------------------------------------- the season: behind you and ahead -->
          <section class="panel season" aria-label="Your season">
            <div class="card-head">
              <span class="label strong">Your season</span>
              <span class="spacer"></span>
              <span class="muted"><b class="good">{{ record().w }}W</b> · {{ record().d }}D · <b class="bad">{{ record().l }}L</b> · goals {{ record().gf }}:{{ record().ga }}</span>
            </div>
            <span class="label">Last {{ played().length || '' }}</span>
            <div class="strip">
              @for (m of played(); track m.id) {
                <div [class]="'tile ' + m.result" [attr.aria-label]="m.result + ' ' + m.score + ' against ' + m.oppName">
                  <b class="n">{{ m.score }}</b><small>{{ m.opp }} · {{ m.ha }}</small>
                </div>
              }
              @empty { <p class="empty-state">Nothing played yet.</p> }
            </div>
            <span class="label">{{ h.next ? 'After ' + weekday(h.next.date) : 'Still to play' }}</span>
            <div class="ahead">
              @for (f of runIn(); track f.id) {
                <a class="fix" routerLink="/fixtures">
                  <span class="n when">{{ shortDate(f.date) }}</span>
                  <fl-crest kind="clubs" [id]="f.oppId" [flTeam]="f.oppId" [name]="f.opp" style="--crest-size: 18px" />
                  <span class="opp">{{ f.opp }} <span class="muted">{{ f.ha }}</span></span>
                  <span [class]="'kind ' + f.kind">{{ f.tag }}</span>
                  <span class="n place">{{ f.place }}</span>
                </a>
              }
              @if (runIn().length === 0) { <p class="empty-state">No more matches this season.</p> }
            </div>
          </section>
        </div>
      </div>
    }
  `,
  styles: `
    /* the match on top left, the desk down the right, the table and the season under the match;
       the app has to live with windows shorter than 1080, so the rows keep a floor and the page scrolls */
    /* as the canvas: the match over the table and the season, the desk down the right; the rows
       are fixed so a long league scrolls inside its card rather than pushing Continue off the screen */
    .home { display: grid; grid-template-columns: minmax(0, 1fr) clamp(440px, 31vw, 600px);
      grid-template-rows: minmax(0, 1.3fr) minmax(0, 1fr); gap: 16px; height: 100%; min-height: 0; }
    .row2 > .panel { overflow: hidden; }
    .res { width: 22px; height: 22px; border-radius: 6px; display: inline-grid; place-items: center;
      font: 800 12px var(--heading); color: #0b1220; background: var(--draw); }
    .res.W { background: var(--win); }
    .res.L { background: var(--loss); }
    .spacer { flex: 1; }
    .muted { color: var(--faint); font-size: 12px; }
    .label.hot { color: var(--accent); }
    .label.strong { color: var(--text); }

    /* ------------------------------------------------------------- the preview */
    .preview { display: flex; flex-direction: column; padding: 0; min-height: 0; }
    .preview .glow { position: absolute; inset: 0;
      background: radial-gradient(520px 300px at 18% 34%, rgba(150, 96, 64, .3), transparent 70%),
                  radial-gradient(520px 300px at 82% 34%, rgba(30, 138, 85, .26), transparent 70%); }
    .preview .pitch { position: absolute; left: 0; top: 0; width: 100%; height: 300px; fill: none;
      stroke: rgba(255, 255, 255, .05); stroke-width: 1.5; }
    .preview > :not(.glow):not(.pitch) { position: relative; }

    .pre-head { display: flex; align-items: center; gap: 12px; padding: 14px 20px 0; flex: none; }
    .pre-head .comp { display: flex; align-items: center; gap: 8px; height: 28px; padding: 0 12px; border-radius: 999px;
      background: rgba(255, 255, 255, .06); border: 1px solid var(--line); font-size: 12px; font-weight: 600; }
    .pre-head .comp i { width: 8px; height: 8px; border-radius: 2px; background: var(--accent); }
    .pre-head .n.hot { font-size: 20px; color: var(--accent); }

    .sides { display: grid; grid-template-columns: minmax(0, 1fr) 250px minmax(0, 1fr); align-items: center; gap: 16px; padding: 6px 22px 0; flex: none; }
    .side { display: flex; align-items: center; gap: 16px; min-width: 0; }
    .side > div { min-width: 0; }
    .side fl-crest { flex: none; }
    .side.away { justify-content: flex-end; text-align: right; }
    /* one line, as on the canvas: a long name is cut rather than wrapped onto a second */
    .side .club { font: 800 30px/1.1 var(--heading); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .side .under { display: flex; align-items: baseline; gap: 8px; margin-top: 6px; font-size: 13px; color: var(--muted); }
    .side.away .under { justify-content: flex-end; }
    .side .under .n { font-size: 16px; color: var(--text); }
    .side .form { display: flex; gap: 3px; margin-top: 6px; }
    .side.away .form { justify-content: flex-end; }

    .middle { text-align: center; }
    .middle .kick { font-size: 36px; line-height: 1; margin-top: 4px; letter-spacing: .02em; }
    .xi { display: flex; justify-content: space-between; margin-top: 8px; font-size: 11px; color: var(--faint); }
    .xi b { font-size: 15px; color: var(--text); }
    .odds { margin-top: 6px; }
    .odds .meter { display: flex; height: 8px; border-radius: 4px; overflow: hidden; gap: 2px; }
    .odds .meter span { background: var(--accent); }
    .odds .meter .draw { background: var(--draw); }
    .odds .meter .away { background: var(--win); }
    .odds .legend { display: flex; justify-content: space-between; margin-top: 6px; font-size: 11px; color: var(--faint); }
    .odds .legend b { font-size: 14px; color: var(--accent); }
    .odds .legend b.draw { color: var(--muted); }
    .odds .legend b.away { color: #7fdca9; }

    .pre-foot { flex: 1; min-height: 0; margin: 12px 16px 16px; display: grid; overflow: hidden;
      grid-template-columns: minmax(0, 1.25fr) minmax(0, 1fr); gap: 14px; }
    .pre-foot.single { grid-template-columns: minmax(0, 1fr); }
    .tape { background: var(--inset); border: 1px solid var(--line); border-radius: var(--radius);
      padding: 10px 14px; display: flex; flex-direction: column; justify-content: space-around; gap: 4px; min-height: 0; }
    .tape-row { display: grid; grid-template-columns: 34px minmax(0, 1fr) 110px minmax(0, 1fr) 34px; align-items: center; gap: 8px; }
    .tape-row .n { font-size: 15px; }
    .tape-row .right { text-align: right; }
    .tape-row .key { text-align: center; font-size: 12px; color: var(--faint); }
    .tape-row .bar { height: 6px; border-radius: 3px; background: rgba(255, 255, 255, .06); display: flex; overflow: hidden; }
    .tape-row .bar.l { justify-content: flex-end; }
    .tape-row .bar i { display: block; height: 100%; border-radius: 3px; }
    .tape-row .bar.l i { background: linear-gradient(90deg, rgba(196, 140, 98, .4), #d9a57c); }
    .tape-row .bar.l i { background: var(--accent); }
    .tape-row .bar.r i { background: var(--info); }

    .battle { display: flex; flex-direction: column; gap: 6px; min-width: 0; min-height: 0; background: var(--inset);
      border: 1px solid var(--line); border-radius: var(--radius); padding: 10px 14px; }
    .man { display: grid; grid-template-columns: auto minmax(0, 1fr) auto; gap: 10px; align-items: center; }
    /* the canvas's small ringed square; a scouted range ("78–81") widens it rather than spilling out */
    .man .rating { min-width: 34px; height: 34px; padding: 0 5px; box-sizing: border-box; border-radius: 9px; font: 800 15px var(--heading);
      display: grid; place-items: center; white-space: nowrap; }
    .man .rating.range { font-size: 12px; }
    .man b { display: block; font: 700 15px var(--heading); overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .man small { display: block; font-size: 12px; color: var(--faint); margin-top: 2px;
      overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .man .goals { font-size: 18px; }
    .out { display: flex; gap: 10px; align-items: baseline; margin-top: auto; padding-top: 8px; border-top: 1px solid var(--line);
      font-size: 12px; color: var(--faint); }
    .out .who { display: flex; flex-wrap: wrap; gap: 4px 6px; min-width: 0; }
    .out b { color: var(--text); font-weight: 600; }

    /* ---------------------------------------------------------------- the desk */
    .desk { grid-column: 2; grid-row: 1 / span 2; display: flex; flex-direction: column; padding: 0; min-height: 0; }
    .todo.ticker { border-color: var(--accent-line); background: var(--accent-soft); }
    .icon.paper { background: var(--accent-soft); color: var(--accent); font: 800 15px var(--heading); }
    .tag.paper { background: var(--accent-soft); color: var(--accent); }
    .desk-head { display: flex; align-items: center; gap: 16px; padding: 20px 22px 14px; }
    .desk-head .ring { width: 54px; height: 54px; border-radius: 50%; display: grid; place-items: center; flex: none; }
    .desk-head .ring .n { width: 44px; height: 44px; border-radius: 50%; background: #111827; display: grid;
      place-items: center; font-size: 16px; }
    .desk-head > div { flex: 1; }
    .desk-head h2 { font-size: 26px; margin-top: 6px; }
    .todos { flex: 1; min-height: 0; overflow-y: auto; padding: 0 14px 14px; display: flex; flex-direction: column; gap: 8px; }
    .todo { width: 100%; font: inherit; color: inherit; text-align: left; cursor: pointer; }
    .todo:focus { outline: none; border-color: var(--accent) !important; background: rgba(245, 184, 61, .09) !important; }
    .todo:focus .go { color: var(--accent); }
    .todo { display: grid; grid-template-columns: 42px minmax(0, 1fr) auto; gap: 14px; align-items: center;
      padding: 12px 14px; border-radius: var(--radius); background: var(--inset); border: 1px solid var(--line); }
    .todo.done { opacity: .55; }
    .todo.done b { text-decoration: line-through; }
    .todo .icon { width: 42px; height: 42px; border-radius: 11px; display: grid; place-items: center; }
    .todo .icon svg { width: 20px; height: 20px; }
    .todo .line { display: flex; align-items: center; gap: 8px; }
    .todo .tag { font-size: 10px; font-weight: 700; letter-spacing: .12em; padding: 2px 7px; border-radius: 5px; }
    .todo .when { font-size: 12px; color: var(--faint); }
    .todo b { display: block; font: 700 17px var(--heading); margin-top: 3px; }
    .todo .sub { display: block; font-size: 12px; color: var(--faint); margin-top: 2px;
      white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .todo .go { color: var(--faint); font: 700 13px var(--heading); white-space: nowrap; text-decoration: none; }
    .todo:hover .go { color: var(--accent); }

    .pulse { margin: 0 14px; padding: 12px 14px; border-radius: var(--radius); border: 1px solid var(--line);
      display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 10px 14px; }
    .pk { display: flex; flex-direction: column; gap: 6px; font-size: 12px; color: var(--faint); }
    .pk > div { display: flex; justify-content: space-between; align-items: baseline; }
    .pk .n { font-size: 18px; color: var(--text); }
    .pk .bar { height: 6px; border-radius: 3px; background: rgba(255, 255, 255, .08); overflow: hidden; }
    .pk .bar i { display: block; height: 100%; border-radius: 3px; }
    .purse { grid-column: 1 / -1; display: flex; justify-content: space-between; padding-top: 8px;
      border-top: 1px solid var(--line); font-size: 12px; color: var(--faint); }
    .purse .n { font-size: 15px; color: var(--text); margin-left: 6px; }
    .purse .n.accent { color: var(--accent); }
    .go-on { margin: 10px 14px 14px; display: flex; align-items: center; gap: 12px; padding: 12px 18px; border: 0;
      border-radius: 14px; text-align: left; cursor: pointer; color: var(--accent-ink);
      background: linear-gradient(180deg, var(--accent-2), var(--accent-lip));
      box-shadow: 0 8px 20px rgba(245, 184, 61, .25), inset 0 1px 0 rgba(255, 255, 255, .45); }
    .go-on:disabled { opacity: .6; cursor: default; }
    .go-on kbd { font: 800 11px var(--body-font); width: 24px; height: 24px; border-radius: 50%; flex: none;
      display: inline-grid; place-items: center; background: #5AA9FF; color: #1A1205; }
    .go-on b { display: block; font: 800 20px var(--heading); }
    .go-on small { display: block; font-size: 12px; opacity: .8; }

    /* --------------------------------------------------------- the second row */
    .row2 { grid-column: 1; display: grid; grid-template-columns: minmax(0, 1fr) minmax(0, 1fr); gap: 18px; min-height: 0; }
    .row2 > .panel { display: flex; flex-direction: column; gap: 8px; min-height: 0; }
    .card-head { display: flex; align-items: center; gap: 10px; }
    .card-head a { font-size: 12px; font-weight: 600; color: var(--accent); text-decoration: none; }
    .card-head .dot { width: 8px; height: 8px; border-radius: 2px; background: var(--accent); }

    .t-head, .t-row { display: grid; grid-template-columns: 24px 1fr 28px 40px 40px 74px; gap: 8px; align-items: center; }
    .t-head { padding: 0 10px; font: 600 10px var(--body-font); letter-spacing: .12em; text-transform: uppercase; color: var(--faint); }
    .t-head .num, .t-row .num { text-align: right; }
    .t-body { flex: 1; min-height: 0; overflow-y: auto; display: flex; flex-direction: column; gap: 2px; }
    .t-row { min-height: 23px; padding: 0 10px; border-radius: 8px; box-shadow: inset 3px 0 0 var(--zone, transparent); }
    .t-row.yours { background: rgba(245, 184, 61, .1); }
    .t-row.next { outline: 1px dashed var(--line-strong); outline-offset: -1px; }
    .t-row .pos { font-size: 14px; color: var(--faint); }
    .t-row.yours .pos, .t-row.yours .name { color: var(--accent); }
    .t-row .club { display: flex; align-items: center; gap: 8px; min-width: 0; }
    .t-row .name { font-size: 13px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .t-row.yours .name { font-weight: 700; }
    .t-row .played { color: var(--faint); }
    .t-row .pts { font-size: 15px; }
    .t-row .form { display: flex; gap: 3px; justify-content: flex-end; }
    .t-row .form i { width: 10px; height: 10px; border-radius: 3px; background: var(--draw); }
    .t-row .form i.W { background: var(--win); }
    .t-row .form i.L { background: var(--loss); }
    .zones { display: flex; flex-wrap: wrap; gap: 6px 14px; padding-top: 2px; font-size: 11px; color: var(--faint); }
    .zones i { display: inline-block; width: 8px; height: 8px; border-radius: 2px; margin-right: 5px; }

    .season .muted b.good { color: var(--good); }
    .season .muted b.bad { color: var(--pink); }
    .strip { display: grid; grid-template-columns: repeat(8, minmax(0, 1fr)); gap: 6px; }
    /* before a match is played the strip holds only its note, across the whole row */
    .strip .empty-state { grid-column: 1 / -1; margin: 0; }
    .tile { display: flex; flex-direction: column; align-items: center; gap: 3px; padding: 7px 0 6px; border-radius: 9px;
      background: var(--inset); border: 1px solid var(--line); border-top: 3px solid var(--draw); min-width: 0; }
    .tile.W { border-top-color: var(--win); }
    .tile.L { border-top-color: var(--loss); }
    .tile .n { font-size: 16px; }
    .tile small { font-size: 10.5px; color: var(--faint); letter-spacing: .04em; white-space: nowrap; }
    .season > .label { margin-top: 4px; }
    .ahead { display: flex; flex-direction: column; }
    .fix { display: grid; grid-template-columns: 52px 18px minmax(0, 1fr) auto 40px; gap: 10px; align-items: center;
      height: 32px; border-bottom: 1px solid var(--line); text-decoration: none; color: var(--text); }
    .fix:last-child { border-bottom: 0; }
    .fix:hover .opp { color: var(--accent); }
    .fix .when { font-size: 13px; color: var(--faint); }
    .fix .opp { font-size: 13px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .fix .kind { font-size: 9.5px; font-weight: 700; letter-spacing: .08em; text-transform: uppercase; padding: 2px 6px;
      border-radius: 5px; max-width: 150px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis;
      background: rgba(245, 184, 61, .13); color: var(--accent); }
    .fix .kind.cup { background: rgba(61, 217, 193, .13); color: #3DD9C1; }
    .fix .kind.continental { background: rgba(90, 169, 255, .13); color: #5AA9FF; }
    .fix .place { text-align: right; font-size: 13px; color: var(--muted); }

    @media (max-width: 1450px) {
      .row2 { grid-template-columns: minmax(0, 1fr); }
    }
    @media (max-width: 1150px) {
      .home { grid-template-columns: minmax(0, 1fr); grid-template-rows: auto; }
      .row2 { grid-template-columns: minmax(0, 1fr); }
      .desk, .row2 { grid-column: auto; grid-row: auto; }
    }
  `,
})
export class HomePage extends CareerPage {
  private readonly router = inject(Router);
  protected override readonly hints = 'A Open · X Continue · Y Set line-up · View Full table';
  protected override readonly hasSecondary = true;
  protected override readonly hasThird = true;
  protected readonly listKey = listKey;

  /** X: on with the career, as Start does everywhere. */
  protected override primary() {
    void this.state.continue();
  }

  /** Y: the team sheet for the next match. */
  protected override secondary() {
    void this.router.navigateByUrl('/tactics');
  }

  /** View: the whole table. */
  protected override third() {
    void this.router.navigateByUrl('/competition');
  }
  protected readonly home = signal<HomeView | null>(null);
  /** The latest edition's headlines, for the line at the top of the desk. */
  protected readonly ticker = signal<Ticker | null>(null);
  private readonly dialog = inject(MatDialog);
  protected readonly day = day;
  protected readonly money = money;
  protected readonly ordinal = ordinal;

  private readonly offers = signal<OfferView[]>([]);
  private readonly squad = signal<SquadRow[]>([]);
  private readonly theirSquad = signal<SquadRow[]>([]);
  /** Your side in the next match: the club's squad, or the country's on its match day. */
  private readonly ourSquad = signal<SquadRow[] | null>(null);
  private readonly room = signal<DressingRoomView | null>(null);
  private readonly fixtures = signal<Fixture[]>([]);
  private readonly places = signal<PlaceMark[]>([]);
  private readonly preview = signal<MatchView | null>(null);

  /** Your own row in the table, which most of this screen is measured against. */
  protected readonly mine = computed(() => this.home()?.table.find(r => r.yours) ?? null);
  /**
   * Which of your teams plays the next match: your club, or the country you manage beside it,
   * whose qualifiers and tournaments come up on Home as your club's matches do.
   */
  protected readonly ours = computed(() => {
    const h = this.home(), n = h?.next;
    const nation = h?.career.nationTeamId ?? null;
    return n && nation !== null && (n.homeId === nation || n.awayId === nation) ? nation : h?.career.clubId ?? null;
  });
  protected readonly atHome = computed(() => this.home()?.next?.homeId === this.ours());

  protected rowOf(clubId: number): StandingRow | undefined {
    return this.home()?.table.find(r => r.clubId === clubId);
  }

  // ------------------------------------------------------------- the next match

  /** Days until the next match, said the way the bar says it. */
  protected readonly untilNext = computed(() => {
    const h = this.home();
    if (!h?.next || !h.career.date) return '—';
    const days = Math.round((Date.parse(h.next.date + 'T12:00:00') - Date.parse(h.career.date + 'T12:00:00')) / 86_400_000);
    return days <= 0 ? 'Today' : days === 1 ? '1 day' : `${days} days`;
  });

  /**
   * The career keeps a date, not a clock. Rather than invent a kick-off time, the middle of the
   * card carries the day itself, which is the thing you are counting down to.
   */
  protected readonly kickTime = computed(() => {
    const d = this.home()?.next?.date;
    return d ? new Date(d + 'T12:00:00').toLocaleDateString('en-GB', { day: 'numeric', month: 'short' }) : '—';
  });

  /**
   * What the match looks like from the two XIs, which is the only honest basis the career has for
   * a forecast: the strengths the match screen itself shows, turned into three percentages.
   * They are read as the card is laid out — the home side's chance on the left, the away side's
   * on the right — so each end of the bar is a club's own chance of winning, whichever of them
   * is yours, and the draw sits between them.
   */
  protected readonly odds = computed(() => {
    const m = this.preview();
    if (m?.homeStrength == null || m.awayStrength == null) return null;
    const edge = m.homeStrength - m.awayStrength + HomeAdvantage;
    const draw = Math.max(14, 30 - Math.abs(edge) * 2.2);
    const home = Math.round(Math.max(3, Math.min(97 - draw, 50 + edge * 4.4 - draw / 2)));
    const d = Math.round(draw);
    return { home, draw: d, away: Math.max(0, 100 - home - d),
      homeXi: Math.round(m.homeStrength), awayXi: Math.round(m.awayStrength) };
  });

  /** The last five results of a club, as its form string reads them. */
  protected formOf(clubId: number): string[] {
    return (this.rowOf(clubId)?.form ?? '').slice(-5).split('');
  }

  /** The four numbers the two clubs are compared on, each scaled against the bigger of the two. */
  protected readonly tape = computed<Tape[]>(() => {
    const h = this.home();
    const n = h?.next;
    if (!h || !n) return [];
    const a = this.rowOf(n.homeId);
    const b = this.rowOf(n.awayId);
    if (!a || !b) return [];
    const formPoints = (f: string) => f.slice(-5).split('').reduce((p, c) => p + (c === 'W' ? 3 : c === 'D' ? 1 : 0), 0);
    const rows: [string, number, number][] = [
      ['Points', a.points, b.points],
      ['Scored', a.goalsFor, b.goalsFor],
      ['Conceded', a.goalsAgainst, b.goalsAgainst],
      ['Last five (pts)', formPoints(a.form ?? ''), formPoints(b.form ?? '')],
    ];
    return rows.map(([key, l, r]) => {
      const span = Math.max(Math.abs(l), Math.abs(r), 1);
      return {
        key,
        left: String(Math.abs(l)),
        right: String(Math.abs(r)),
        leftWidth: `${Math.round((Math.abs(l) / span) * 100)}%`,
        rightWidth: `${Math.round((Math.abs(r) / span) * 100)}%`,
      };
    });
  });

  /** The man each side leads the line with: the top scorer of each squad. */
  protected readonly battle = computed(() => {
    const top = (list: SquadRow[]) => [...list].sort((x, y) => y.goals - x.goals || y.level - x.level)[0] ?? null;
    const mine = top(this.ourSquad() ?? this.squad());
    const theirs = top(this.theirSquad());
    const n = this.home()?.next;
    const ourName = n ? (this.atHome() ? n.home : n.away) : '';
    const theirName = n ? (this.atHome() ? n.away : n.home) : '';
    return [
      mine ? { ...mine, side: ourName } : null,
      theirs ? { ...theirs, side: theirName } : null,
    ].filter(p => p != null);
  });

  /** Who can't play on either side, as far as the squads say: two names a side at most. */
  protected readonly outs = computed(() => {
    const out = (list: SquadRow[]) => list.filter(p => p.unavailable).slice(0, 2);
    return { ours: out(this.ourSquad() ?? this.squad()), theirs: out(this.theirSquad()) };
  });

  /** The club you meet next, ringed in the table. */
  protected isNextOpponent(clubId: number): boolean {
    const n = this.home()?.next;
    return !!n && clubId !== this.ours() && (n.homeId === clubId || n.awayId === clubId);
  }

  /** What Continue will run into first: the things on the desk that stop the career. */
  protected readonly continueNote = computed(() => {
    const h = this.home();
    const where = h?.next ? `to ${this.weekday(h.next.date)}'s match day` : 'on through the season';
    const stops = this.todos().filter(t => !t.done && (t.tag === 'INBOX' || t.tag === 'TRANSFER'))
      .map(t => (t.tag === 'INBOX' ? 'the inbox' : 'the bids'));
    return stops.length ? `${where} · stops first for ${stops.join(' and ')}` : where;
  });

  protected ratingClass(level: number): string {
    return 'rating r' + Math.min(90, Math.max(40, Math.floor(level / 10) * 10));
  }

  // ------------------------------------------------------- before you advance

  /** What is waiting on you, in the order it would stop the career. */
  protected readonly todos = computed<Todo[]>(() => {
    const h = this.home();
    if (!h) return [];
    const list: Todo[] = [];
    const needAnswer = (h.messages ?? []).filter(m => m.importance !== 'normal' && !m.read).length;
    list.push({
      tag: 'INBOX', tone: '#8B7CFF', when: 'today',
      title: needAnswer ? `${needAnswer} message${needAnswer === 1 ? '' : 's'} need an answer` : 'Nothing waiting in the inbox',
      sub: needAnswer ? 'The career stops for these before it moves on' : 'Everything that mattered has been read',
      action: 'Open inbox', to: '/inbox', done: needAnswer === 0,
    });

    const bids = this.offers().length;
    list.push({
      tag: 'TRANSFER', tone: '#5AA9FF', when: h.career.window ?? 'window closed',
      title: bids ? `${bids} bid${bids === 1 ? '' : 's'} for your players` : 'No bids on the table',
      sub: bids ? 'Take it, ask for more, or turn it down' : 'Other clubs bid during the windows',
      action: 'Answer', to: '/transfers', done: bids === 0,
    });

    const ending = this.endingContracts();
    list.push({
      tag: 'CONTRACT', tone: '#3DD9C1', when: 'this season',
      title: ending ? `${ending} contract${ending === 1 ? '' : 's'} end this season` : 'No contracts running out',
      sub: ending ? 'They leave on a free unless they sign again' : 'Nobody is in their last season',
      action: 'Squad', to: '/squad', done: ending === 0,
    });

    // Being unhappy and having said so are two different things: a man asks for a move once, and
    // until then the room is only sullen. The card said somebody was waiting on an answer whether
    // anybody was or not, which sent you to a screen with nothing to answer.
    const room = this.room()?.players ?? [];
    const asked = room.filter(p => p.asked).length;
    const unhappy = room.filter(p => p.unhappy || p.asked).length;
    list.push({
      tag: 'SQUAD', tone: '#FF8C97', when: 'now',
      title: unhappy ? `${unhappy} player${unhappy === 1 ? ' is' : 's are'} unhappy` : 'The dressing room is settled',
      sub: asked
        ? `${asked === 1 ? 'One of them has' : `${asked} of them have`} asked to leave, and ${asked === 1 ? 'he is' : 'they are'} waiting on you`
        : unhappy
          ? 'None of them has asked for anything yet — a word now may be enough'
          : 'Nobody has asked to see you',
      action: 'Dressing room', to: '/dressing-room', done: unhappy === 0,
    });

    const out = this.squad().filter(p => p.unavailable).length;
    list.push({
      tag: 'MEDICAL', tone: '#FFA27A', when: 'match day',
      title: out ? `${out} player${out === 1 ? '' : 's'} unavailable` : 'Everybody is available',
      sub: out ? 'Injured or suspended for the next match' : 'No injuries, no suspensions',
      action: 'Team', to: '/tactics', done: out === 0,
    });
    return list;
  });

  protected readonly doneCount = computed(() => this.todos().filter(t => t.done).length);
  protected readonly waiting = computed(() => this.todos().length - this.doneCount());
  protected readonly ring = computed(() => {
    const pct = this.todos().length ? Math.round((this.doneCount() / this.todos().length) * 100) : 0;
    return `conic-gradient(var(--good) 0 ${pct}%, rgba(255,255,255,.08) ${pct}% 100%)`;
  });

  /** One glyph a line, the way the canvas draws the desk's icons. */
  protected icon(tag: string): string {
    return {
      INBOX: 'M4 6h16v12H4zM4 7l8 6 8-6',
      TRANSFER: 'M3 8h14M14 5l3 3-3 3M21 16H7M10 13l-3 3 3 3',
      CONTRACT: 'M6 3h9l4 4v14H6zM14 3v5h5M9 13h6M9 17h6',
      SQUAD: 'M9 11a3 3 0 1 0 0-6 3 3 0 0 0 0 6ZM3 20c0-3 2.7-5 6-5s6 2 6 5M17 8a2.6 2.6 0 0 1 0 5',
      MEDICAL: 'M12 5v14M5 12h14',
    }[tag] ?? 'M12 5v14M5 12h14';
  }

  private endingContracts(): number {
    // "2026/27" ends in 2027; a calendar-year league's "2027" ends in 2027 too, on 31 December
    const season = this.home()?.career.season ?? '';
    const endsBy = season.includes('/') ? Number(season.slice(0, 4)) + 1 : Number(season);
    return this.squad().filter(p => p.contractEnds && Number(p.contractEnds.slice(-4)) <= endsBy).length;
  }

  // ------------------------------------------------------------ the second row

  /** The whole league, as the canvas has it: the card scrolls to your row when it is longer than the card. */
  protected readonly nearMe = computed(() => this.home()?.table ?? []);

  /**
   * The marks that belong to the table on show. A place is read off the table that settles it, so
   * while the league is still one table — before a season splits into its groups — it carries the
   * marks of the league's own table only, and Europe waits for the championship group that decides
   * it. Once the split has happened the rows carry their group, and the group's marks are these.
   */
  private readonly shown = computed(() => {
    const groups = new Set((this.home()?.table ?? []).map(r => (r.group ?? '').trim()));
    return this.places().filter(m => groups.has((m.group ?? '').trim()));
  });

  /**
   * What each club's place leads to, by the table it stands on. A group's table is numbered from
   * its own first row, so the first club of a relegation group is its 1st even where the league's
   * whole table has it 7th, and that is the number its marks are written against.
   */
  private readonly zoneByClub = computed(() => {
    const colours = new Map<number, string>();
    const seen = new Map<string, number>();
    for (const row of this.home()?.table ?? []) {
      const group = (row.group ?? '').trim();
      const nth = (seen.get(group) ?? 0) + 1;
      seen.set(group, nth);
      const at = row.group ? nth : row.position;
      const mark = this.shown().find(m => m.position === at && (m.group ?? '').trim() === group);
      if (mark) colours.set(row.clubId, this.markColour(mark));
    }
    return colours;
  });

  /** What a place leads to, as the table's own marks colour it. */
  protected zoneOf(clubId: number): string {
    return this.zoneByClub().get(clubId) ?? 'transparent';
  }

  protected readonly zoneKeys = computed(() => {
    const seen = new Map<string, string>();
    for (const m of this.shown()) {
      const name = m.kind === 'playoff' && m.way ? (m.way === 'up' ? 'Promotion play-off' : 'Relegation play-off') : m.short || m.label;
      if (!seen.has(name)) seen.set(name, this.markColour(m));
    }
    return [...seen].slice(0, 6).map(([label, colour]) => ({ label, colour }));
  });

  private markColour(mark: PlaceMark): string {
    const kind = (mark.kind ?? '').toLowerCase();
    if (kind.includes('releg')) return '#FF6B7A';
    if (kind.includes('promo')) return '#3DD9C1';
    if (kind.includes('play')) return mark.way === 'up' ? '#A3E635' : mark.way === 'down' ? '#FB923C' : '#F5B83D';
    const comp = (mark.competition ?? '').toLowerCase();
    if (comp.includes('champions')) return '#5AA9FF';
    return '#8B7CFF';
  }

  /** Every match of yours that has been played, newest last, as the chart reads them. */
  protected readonly played = computed(() => {
    const club = this.home()?.career.clubId;
    if (!club) return [];
    const list = this.fixtures().filter(f => f.homeGoals !== null && (f.homeId === club || f.awayId === club));
    const diffs = list.map(f => (f.homeId === club ? f.homeGoals! - f.awayGoals! : f.awayGoals! - f.homeGoals!));
    return list.slice(-8).map((f, i) => {
      const d = diffs[diffs.length - Math.min(list.length, 8) + i];
      const mineHome = f.homeId === club;
      const oppName = mineHome ? f.away : f.home;
      return {
        id: f.id,
        result: d > 0 ? 'W' : d < 0 ? 'L' : 'D',
        score: `${mineHome ? f.homeGoals : f.awayGoals}-${mineHome ? f.awayGoals : f.homeGoals}`,
        opp: oppName.slice(0, 3).toUpperCase(),
        oppName,
        ha: mineHome ? 'H' : 'A',
      };
    });
  });

  protected readonly record = computed(() => {
    const club = this.home()?.career.clubId;
    const r = { w: 0, d: 0, l: 0, gf: 0, ga: 0 };
    if (!club) return r;
    for (const f of this.fixtures()) {
      if (f.homeGoals === null || (f.homeId !== club && f.awayId !== club)) continue;
      const mineHome = f.homeId === club;
      const me = mineHome ? f.homeGoals! : f.awayGoals!;
      const them = mineHome ? f.awayGoals! : f.homeGoals!;
      r.gf += me; r.ga += them;
      if (me > them) r.w++; else if (me === them) r.d++; else r.l++;
    }
    return r;
  });

  protected readonly gauges = computed(() => {
    const h = this.home();
    const squad = this.squad();
    const fitness = squad.length ? Math.round(squad.reduce((n, p) => n + p.fitness, 0) / squad.length) : 0;
    return [
      { key: 'Board', value: h?.board?.confidence ?? 0, pct: h?.board?.confidence ?? 0, colour: '#F5B83D' },
      { key: 'Dressing room', value: this.room()?.morale ?? 0, pct: this.room()?.morale ?? 0, colour: '#8B7CFF' },
      { key: 'Fitness', value: fitness, pct: fitness, colour: '#3DD9C1' },
    ];
  });

  protected readonly wagesUsed = computed(() => {
    const f = this.home()?.finances;
    return f && f.wageBudget > 0 ? Math.min(140, Math.round((f.wageBill / f.wageBudget) * 100)) : 0;
  });

  /**
   * The five matches after the next one (which the card at the top already shows), each with its
   * competition and where the other club stands in your table, if it is in it.
   */
  protected readonly runIn = computed(() => {
    const h = this.home();
    const club = h?.career.clubId;
    if (!club) return [];
    return this.fixtures()
      .filter(f => f.homeGoals === null && (f.homeId === club || f.awayId === club) && f.id !== h?.next?.id)
      .slice(0, 5)
      .map(f => {
        const mineHome = f.homeId === club;
        const oppId = mineHome ? f.awayId : f.homeId;
        const place = this.rowOf(oppId)?.position;
        const kind = f.kind === 'league' ? 'league' : f.kind === 'cup' ? 'cup' : 'continental';
        return {
          id: f.id, oppId, opp: mineHome ? f.away : f.home, ha: mineHome ? 'home' : 'away',
          date: f.date, kind,
          tag: kind === 'league' ? 'League' : f.stage ?? f.competition ?? 'Cup',
          place: place ? ordinal(place) : '',
        };
      });
  });

  // ------------------------------------------------------------------ loading

  protected openPaper(editionId: number) {
    openCareerDialog<PaperDialog, PaperData, void>(this.dialog, PaperDialog, { editionId },
      { width: 'min(1340px, 95vw)', maxWidth: '95vw', maxHeight: '92vh', panelClass: ['career-dialog', 'stop-card'] });
  }

  protected async load() {
    const [home, offers, squad, room, fixtures, places] = await Promise.all([
      this.api.home(),
      this.api.offers().catch(() => []),
      this.api.squad().catch(() => []),
      this.api.dressingRoom().catch(() => null),
      this.api.fixtures({ all: true }).catch(() => []),
      this.api.tablePlaces().catch(() => []),
    ]);
    this.home.set(home);
    void this.api.ticker().then(t => this.ticker.set(t)).catch(() => this.ticker.set(null));
    // a league longer than the card: your own row brought into view, the card's scroll and not the page's
    requestAnimationFrame(() => {
      const row = document.querySelector<HTMLElement>('.t-body [data-yours]');
      const body = row?.parentElement;
      if (row && body) body.scrollTop = Math.max(0, row.offsetTop - body.offsetTop - body.clientHeight / 2 + row.clientHeight / 2);
    });
    // the desk is what the pad moves through: it starts on the first thing still waiting
    padFocus(['.todos [data-open]', '.todos [data-pad-row]']);
    this.offers.set(offers);
    this.squad.set(squad);
    this.room.set(room);
    this.fixtures.set(fixtures);
    this.places.set(places);

    // the match itself: the two XIs' strengths, and the other club's squad for the key battle
    const next = home.next;
    if (!next) { this.preview.set(null); this.theirSquad.set([]); return; }
    const ours = this.ours();
    const country = ours !== null && ours === home.career.nationTeamId;
    const oppId = next.homeId === ours ? next.awayId : next.homeId;
    const [match, theirs, mine] = await Promise.all([
      next.id > 0 ? this.api.match(next.id).catch(() => null) : Promise.resolve(null),
      this.api.squad(oppId).catch(() => []),
      country ? this.api.squad(undefined, 'nation').catch(() => null) : Promise.resolve(null),
    ]);
    this.preview.set(match);
    this.theirSquad.set(theirs);
    this.ourSquad.set(mine);
  }

  protected shortDay(iso: string | null | undefined): string {
    if (!iso) return '—';
    return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { weekday: 'short', day: 'numeric', month: 'short' });
  }

  protected weekday(iso: string): string {
    return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { weekday: 'long' });
  }

  protected shortDate(iso: string): string {
    return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { day: 'numeric', month: 'short' });
  }
}
