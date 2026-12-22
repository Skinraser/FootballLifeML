import { Component, computed, inject, signal } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { Router, RouterLink } from '@angular/router';
import { Crest } from '@ui/shared/crest';
import { day, money, ordinal, outcome } from '../core/format';
import { DressingRoomView, Fixture, HomeView, MatchView, NewsFeed, NewsFeedItem, OfferView, PlaceMark, SquadRow, StandingRow, Ticker } from '../core/models';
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

/**
 * Home: the next match on one line and the world's news since you last pressed Continue across
 * the top left, what is waiting on your desk beside it, and underneath the table and the season
 * so far. The match itself — the two sides, the odds, the scorers — is match day's first step
 * (shared/match-preview.ts): you read it on the way to picking the team, not every day before.
 */
@Component({
  selector: 'fl-home',
  imports: [RouterLink, Crest, TeamLink],
  template: `
    @if (home(); as h) {
      <div class="home">

        <div class="home-left">
          <!-- ------------------------------------------------ the next match, one line -->
          <!-- the match itself is match day's first step (shared/match-preview.ts); Home only says when -->
          <section class="panel next-line" [class.today]="matchDay()" aria-label="Next match">
            <span class="label">Next</span>
            @if (h.next; as n) {
              <div class="pair">
                <fl-crest kind="clubs" [id]="n.homeId" [flTeam]="n.homeId" [name]="n.home" style="--crest-size: 34px" />
                <b>{{ n.home }}</b><span class="v">v</span><b>{{ n.away }}</b>
                <fl-crest kind="clubs" [id]="n.awayId" [flTeam]="n.awayId" [name]="n.away" style="--crest-size: 34px" />
              </div>
              <div class="info">
                <span>{{ compLine(n) }}</span>
                <small>{{ atHome() ? 'Home' : 'Away' }} · {{ shortDay(n.date) }}{{ standing() }}</small>
              </div>
              <span class="spacer"></span>
              @if (matchDay()) {
                <span class="chip accent">Today</span>
                <button class="go-match" (click)="state.goToMatch()"><kbd>X</kbd>Go to the match</button>
              } @else {
                @if (odds(); as o) {
                  <div class="mini">
                    <div class="meter"><span [style.width.%]="o.home"></span><span class="draw" [style.width.%]="o.draw"></span><span class="away" [style.width.%]="o.away"></span></div>
                    <small><b>{{ o.home }}%</b> · {{ o.draw }}% draw · {{ o.away }}%</small>
                  </div>
                }
                <div class="until"><span class="label">Kick-off in</span><span class="n">{{ untilNext() }}</span></div>
              }
            } @else {
              <span class="muted">Nothing left to play this season.</span>
            }
          </section>

          <!-- ------------------------------------- the world's news since you last pressed Continue -->
          <section class="panel news" aria-label="Around the world">
            <div class="card-head">
              <i class="dot"></i>
              <span class="label strong">Around the world</span>
              <span class="range">{{ newsRange() }}</span>
              <span class="spacer"></span>
              <span class="muted">{{ newsCount() }}</span>
              @if (ticker(); as tk) { <a (click)="openPaper(tk.editionId)">The paper ›</a> }
            </div>
            <div class="news-list" data-pad-list>
              @for (s of news()?.items ?? []; track s.id) {
                <button class="story" data-pad-row (keydown)="listKey($event)" (click)="openStory(s)">
                  @if (s.clubId) { <fl-crest kind="clubs" [id]="s.clubId" [name]="s.club ?? ''" style="--crest-size: 20px" /> } @else { <span></span> }
                  <div class="what">
                    <span class="line"><small class="kind" [class]="'kind ' + kindOf(s.kind).tone">{{ kindOf(s.kind).label }}</small>@if (s.text) { <small class="txt">{{ s.text }}</small> }</span>
                    <b>{{ s.headline }}</b>
                  </div>
                  <span class="day">{{ weekdayShort(s.date) }}</span>
                </button>
              } @empty {
                <p class="empty-state">Nothing from the rest of the world since you last pressed Continue.</p>
              }
            </div>
          </section>
        </div>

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
          <!-- your match is today: the desk's button goes to it (CareerState.matchToday) -->
          <button class="go-on" (click)="state.continue()" [disabled]="state.busy()">
            <kbd class="x">X</kbd>
            @if (matchDay()) {
              <span><b>Go to the match</b><small>{{ h.next?.home }} v {{ h.next?.away }} · the match, then your team</small></span>
            } @else {
              <span><b>Continue</b><small>{{ continueNote() }}</small></span>
            }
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
            <span class="label">{{ h.next ? (matchDay() ? 'After today' : 'After ' + weekday(h.next.date)) : 'Still to play' }}</span>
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

    /* --------------------------------------------- the next match and the news */
    .home-left { grid-column: 1; grid-row: 1; display: flex; flex-direction: column; gap: 12px; min-height: 0; }
    .panel.next-line { flex: none; display: flex; flex-direction: row; align-items: center; gap: 16px; padding: 12px 18px; }
    .next-line .pair { display: flex; align-items: center; gap: 10px; min-width: 0; }
    .next-line .pair b { font: 800 22px var(--heading); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .next-line .pair .v { color: var(--faint); font: 600 14px var(--heading); }
    .next-line .info { display: flex; flex-direction: column; line-height: 1.3; min-width: 0; }
    .next-line .info span, .next-line .info small { white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .next-line .info small { color: var(--faint); font-size: 12px; }
    .next-line .mini { width: 170px; flex: none; display: flex; flex-direction: column; gap: 4px; }
    .next-line .mini .meter { display: flex; height: 6px; border-radius: 3px; overflow: hidden; gap: 2px; }
    .next-line .mini .meter span { background: var(--accent); }
    .next-line .mini .meter .draw { background: var(--draw); }
    .next-line .mini .meter .away { background: var(--win); }
    .next-line .mini small { font-size: 11px; color: var(--faint); }
    .next-line .mini small b { color: var(--accent); font: 700 13px var(--heading); }
    .next-line .until { text-align: right; flex: none; }
    .next-line .until .n { display: block; font-size: 20px; color: var(--accent); }
    .next-line.today { border-color: var(--accent-line); background: linear-gradient(180deg, rgba(245, 184, 61, .12), #0e1422); }
    .next-line .go-match { flex: none; display: flex; align-items: center; gap: 10px; height: 44px; padding: 0 16px; border: 0;
      border-radius: 12px; cursor: pointer; color: var(--accent-ink); font: 800 17px var(--heading); white-space: nowrap;
      background: linear-gradient(180deg, var(--accent-2), var(--accent-lip));
      box-shadow: 0 8px 20px rgba(245, 184, 61, .25), inset 0 1px 0 rgba(255, 255, 255, .45); }
    .next-line .go-match kbd { font: 800 11px var(--body-font); width: 22px; height: 22px; border-radius: 50%;
      display: inline-grid; place-items: center; background: #5AA9FF; color: #1A1205; }

    .panel.news { flex: 1; min-height: 0; display: flex; flex-direction: column; gap: 10px; }
    .news .range { font: 700 15px var(--heading); color: var(--text); }
    .news .card-head a { cursor: pointer; }
    .news-list { flex: 1; min-height: 0; overflow-y: auto; display: grid; grid-template-columns: minmax(0, 1fr) minmax(0, 1fr);
      grid-auto-rows: min-content; gap: 6px 14px; padding: 2px; }
    .news-list .empty-state { grid-column: 1 / -1; margin: 0; }
    .story { display: grid; grid-template-columns: 20px minmax(0, 1fr) auto; gap: 10px; align-items: center; padding: 7px 10px;
      border-radius: 10px; background: var(--inset); border: 1px solid var(--line); color: var(--text); font: inherit;
      text-align: left; cursor: pointer; min-width: 0; }
    .story:focus { outline: none; border-color: var(--accent); background: rgba(245, 184, 61, .09); }
    .story:hover b { color: var(--accent); }
    .story .what { min-width: 0; }
    .story .line { display: flex; align-items: center; gap: 8px; min-width: 0; }
    .story b { display: block; font: 700 15px var(--heading); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .story .txt { font-size: 11px; color: var(--faint); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; min-width: 0; }
    .story .day { font: 700 12px var(--heading); color: var(--faint); }
    .story .kind { flex: none; font-size: 9px; font-weight: 700; letter-spacing: .08em; text-transform: uppercase; padding: 1px 6px;
      border-radius: 5px; white-space: nowrap; background: var(--fill); color: var(--muted); }
    .kind.bad { background: var(--danger-soft); color: var(--pink); }
    .kind.gold { background: var(--accent-soft); color: var(--accent); }
    .kind.info { background: var(--info-soft); color: #8cc4ff; }
    .kind.good { background: var(--good-soft); color: var(--good); }
    .kind.purple { background: var(--purple-soft); color: #b3a8ff; }

    /* ---------------------------------------------------------------- the desk */
    .desk { grid-column: 2; grid-row: 1 / span 2; display: flex; flex-direction: column; padding: 0; min-height: 0; }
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

  /** X: on with the career, as Start does everywhere; on match day, to the match. */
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
  /** The latest edition, which the news card's head opens. */
  protected readonly ticker = signal<Ticker | null>(null);
  /** The world's stories from the day you last pressed Continue to today (CareerGame.Feed). */
  protected readonly news = signal<NewsFeed | null>(null);
  private readonly dialog = inject(MatDialog);
  protected readonly day = day;
  protected readonly money = money;
  protected readonly ordinal = ordinal;

  private readonly offers = signal<OfferView[]>([]);
  private readonly squad = signal<SquadRow[]>([]);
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

  /** Your next match is today and still to play: Home says so, and its buttons go to it. */
  protected readonly matchDay = computed(() => {
    const h = this.home(), n = h?.next;
    return !!n && n.homeGoals === null && n.date === h?.career.date;
  });

  /** "Premier League · Round 18", or the cup and its round. */
  protected compLine(n: Fixture): string {
    const comp = n.competition ?? this.home()?.career.competition ?? '';
    return [comp, n.stage ?? (n.round ? `Round ${n.round}` : '')].filter(x => x).join(' · ');
  }

  /** " · 4th v 5th", where both are in your table. */
  protected readonly standing = computed(() => {
    const n = this.home()?.next;
    const a = n ? this.rowOf(n.homeId)?.position : undefined, b = n ? this.rowOf(n.awayId)?.position : undefined;
    return a && b ? ` · ${ordinal(a)} v ${ordinal(b)}` : '';
  });

  // ---------------------------------------------------------------- the news

  /** "Tue 15 → Thu 17 Dec": the days the card covers, from the day you last pressed Continue. */
  protected readonly newsRange = computed(() => {
    const f = this.news();
    if (!f) return '';
    const from = this.shortDay(f.from), to = this.shortDay(f.to);
    return from === to ? to : `${from} → ${to}`;
  });

  protected readonly newsCount = computed(() => {
    const f = this.news();
    if (!f || f.count === 0) return '';
    const shown = f.items.length;
    return `${f.count} ${f.count === 1 ? 'story' : 'stories'} since you pressed Continue` + (f.count > shown ? ` · the biggest ${shown}` : '');
  });

  /** What a story is, in the chip's few letters and colour. */
  protected kindOf(kind: string): { label: string; tone: string } {
    return ({
      sacked: { label: 'Sacked', tone: 'bad' }, appointed: { label: 'Appointed', tone: 'info' },
      retired: { label: 'Retires', tone: '' }, record: { label: 'Record', tone: 'gold' },
      title: { label: 'Champions', tone: 'good' }, relegated: { label: 'Down', tone: 'bad' },
      ballon: { label: "Ballon d'Or", tone: 'gold' }, sold: { label: 'Sold', tone: 'purple' },
      homecoming: { label: 'Home', tone: 'purple' }, result: { label: 'Result', tone: '' },
      haul: { label: 'Hat-trick', tone: 'good' }, retiring: { label: 'Retiring', tone: '' },
      saga: { label: 'Saga', tone: 'purple' }, jeered: { label: 'Jeered', tone: 'bad' },
    } as Record<string, { label: string; tone: string }>)[kind] ?? { label: kind, tone: '' };
  }

  /** A: a story's club, or the paper when it has none. */
  protected openStory(s: NewsFeedItem) {
    if (s.clubId) void this.router.navigate(['/team'], { queryParams: { id: s.clubId } });
    else { const tk = this.ticker(); if (tk) this.openPaper(tk.editionId); }
  }

  protected weekdayShort(iso: string): string {
    return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { weekday: 'short' });
  }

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
    this.state.noteHome(home);
    this.setHints(this.matchDay() ? 'A Open · X Go to the match · Y Set line-up · View Full table' : this.hints);
    void this.api.ticker().then(t => this.ticker.set(t)).catch(() => this.ticker.set(null));
    void this.api.news().then(f => this.news.set(f)).catch(() => this.news.set(null));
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

    // the two XIs' strengths, for the odds on the next-match line
    const next = home.next;
    this.preview.set(next && next.id > 0 ? await this.api.match(next.id).catch(() => null) : null);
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
