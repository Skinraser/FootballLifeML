import { Component, OnDestroy, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { Router, RouterLink } from '@angular/router';
import { Crest } from '@ui/shared/crest';
import { day, reason } from '../core/format';
import { ExportReport, Fixture, GameLinkStatus, MarkTarget, MatchView, OppositionReport, StandingRow, Tactics, TalkOptionsView, TodayXi } from '../core/models';
import { CareerPage } from '../shared/career-page';
import { firstValue, openCareerDialog } from '../shared/dialogs';
import { ScoreData, ScoreDialog, ScoreResult, TalkData, TalkDialog } from '../shared/match-dialogs';
import { listKey, padFocus } from '../shared/pad-list';
import { TodayXiData, TodayXiDialog, xiChanges } from '../shared/today-xi-dialog';
import { MatchPreview } from '../shared/match-preview';

/** The match runner's steps, in words. */
function ordinal(n: number) {
  const s = ['th', 'st', 'nd', 'rd'], v = n % 100;
  return n + (s[(v - 20) % 10] ?? s[v] ?? s[0]);
}

const STAGES: Record<string, string> = {
  launching: 'Starting the game', opening_menu: 'Getting to Kick Off', starting: 'Starting', to_team_selection: 'Opening Kick Off', writing_squads: 'Writing the squads', selecting_teams: 'Selecting the teams',
  marking: 'Setting the marking', kickoff: 'Kicking off', waiting_match: 'Play your match', collecting: 'Reading the stats', done: 'Handing the result over',
  failed: 'The run failed',
};

/**
 * Match day: the one screen for a match of yours that has not been played — the side you are
 * putting out and the side they will, what is left to do before kick-off, and the three ways of
 * playing it: here in the match engine, in FL26 through the link (docs/game-link.md, which
 * exports both sides itself), or by entering the score. One list the pad moves through; the team
 * talk and the score are popups.
 */
@Component({
  selector: 'fl-match-day',
  imports: [Crest, RouterLink, MatchPreview],
  template: `
    @if (match(); as m) {
      <div class="md-screen">
        <!-- which match, and where you are in getting it played -->
        <section class="panel top">
          <!-- as the canvas has it: crest, name, v, name, crest; then where; then the odds from the two XIs -->
          <div class="teams">
            <fl-crest kind="clubs" [id]="m.fixture.homeId" [name]="m.fixture.home" style="--crest-size: 44px" />
            <span class="nm">{{ m.fixture.home }}</span>
            <span class="v">v</span>
            <span class="nm">{{ m.fixture.away }}</span>
            <fl-crest kind="clubs" [id]="m.fixture.awayId" [name]="m.fixture.away" style="--crest-size: 44px" />
          </div>
          <div class="who">
            <span class="k">{{ compLine(m) }}</span>
            <span class="muted">{{ where(m) }}</span>
          </div>
          @if (m.fixture.homeGoals === null) {
            <!-- where you are in getting it played: the match, the team, then playing it -->
            <div class="steps">
              <span [class.on]="onPreview()"><i>1</i>The match</span>
              <span [class.on]="!onPreview()"><i>2</i>Your team</span>
              <span><i>3</i>Play it</span>
            </div>
          }
          @if (!onPreview() && odds(m); as o) {
            <div class="odds">
              <div class="meter"><i [style.width.%]="o.home" class="h"></i><i [style.width.%]="o.draw" class="d"></i><i [style.width.%]="o.away" class="a"></i></div>
              <div class="lg"><span><b>{{ o.home }}%</b> win</span><span><b>{{ o.draw }}%</b> draw</span><span><b>{{ o.away }}%</b> win</span></div>
            </div>
          }
        </section>

        @if (onPreview()) {
          <!-- the first step: the match before the team (shared/match-preview.ts), each side's run beside it -->
          <div class="row">
            <section class="panel preview">
              <fl-match-preview [match]="m" [table]="table()" [ours]="oursId(m)" [nation]="nationPlays(m)" [today]="state.info()?.date ?? null" />
            </section>
            <section class="panel work runs-card" data-pad-list>
              @for (r of runs(); track r.name) {
                <div class="head-row"><span class="k">{{ r.ours ? 'Your last five' : 'Their last five' }}</span><span class="spacer"></span>
                  <span class="muted">{{ r.name }}@if (r.points !== null) { · {{ r.points }} pts }</span></div>
                <div class="runs">
                  @for (f of r.last; track f.id) {
                    <div class="r">
                      <span class="d">{{ f.day }}</span>
                      <fl-crest kind="clubs" [id]="f.oppId" [name]="f.opp" style="--crest-size: 20px" />
                      <span class="o">{{ f.opp }} <span class="muted">{{ f.ha }}</span></span>
                      <span class="s">{{ f.score }}</span>
                      <span class="res" [class]="f.result">{{ f.result }}</span>
                    </div>
                  } @empty { <p class="muted">Nothing played yet this season.</p> }
                </div>
              }
              <button class="pick" data-pad-row data-first (keydown)="listKey($event)" (click)="pickTeam(m)">
                <kbd>X</kbd><span><b>Pick the team</b><small>the XI on the pitch, a word before kick-off, then how you play it</small></span>
                <span class="arrow">›</span>
              </button>
            </section>
          </div>
        } @else {
        <div class="row">
          <!-- the two sides -->
          <section class="panel sides">
            <div class="head-row">
              <span class="k"><i class="dot ours"></i>{{ m.fixture.home }} · {{ yourSide(m, true) ? tactics()?.formation : theirShape() }}</span>
              <span class="muted">{{ yourSide(m, true) ? 'your side' : 'what they are likely to put out' }}</span>
              <span class="spacer"></span>
              <span class="muted">{{ yourSide(m, false) ? 'your side' : 'what they are likely to put out' }}</span>
              <span class="k">{{ m.fixture.away }} · {{ yourSide(m, false) ? tactics()?.formation : theirShape() }}<i class="dot theirs"></i></span>
            </div>
            <div class="pitch">
              <!-- played across rather than up: the two sides face each other, as a team sheet has them -->
              <svg width="100%" height="100%" viewBox="0 0 140 100" preserveAspectRatio="none" aria-hidden="true">
                <g fill="none" stroke="rgba(255,255,255,.2)" stroke-width=".4">
                  <rect x="3" y="3" width="134" height="94" /><line x1="70" y1="3" x2="70" y2="97" />
                  <circle cx="70" cy="50" r="11" /><rect x="3" y="27" width="20" height="46" /><rect x="117" y="27" width="20" height="46" />
                </g>
              </svg>
              @for (t of tokens(m); track t.key) {
                <div class="tok" [class.theirs]="!t.ours" [class.today]="t.today" [style.left.%]="t.x" [style.top.%]="t.y">
                  <span class="n num">{{ t.level }}</span>
                  <span class="nm">{{ t.name }}</span>
                  <!-- his fitness today, for information: in FL26 the game tires its players itself -->
                  @if (t.fit !== null) { <span class="ft num" [class]="fitBand(t.fit)">{{ t.fit }}%</span> }
                </div>
              }
              @if (tokens(m).length === 0) { <p class="empty-state over">No line-up to draw yet.</p> }
            </div>
            <div class="benches">
              <div class="box"><span class="k tiny">{{ xi() ? 'Your bench today' : 'Your bench' }}</span>
                <span class="men">@for (b of bench(); track b.id; let last = $last) {@if (b.today) {<b>{{ b.text }}</b>} @else {{{ b.text }}}@if (!last) { · }} @empty {nobody named}</span></div>
              <div class="box"><span class="k tiny">Danger men</span>
                <span class="men">{{ danger().join(' · ') || 'your scouts have nothing yet' }}</span></div>
            </div>
          </section>

          <!-- what is left to do, and the ways to play it: the one list the pad moves through -->
          <section class="panel work" data-pad-list>
            @if (m.fixture.homeGoals !== null) {
              <div class="k gold">Full time</div>
              <div class="box score-box">
                <b class="n big-score">{{ m.fixture.homeGoals }} – {{ m.fixture.awayGoals }}</b>
                <small>{{ playedHow(m) }}</small>
              </div>
              <button class="check go-row" data-pad-row data-first (keydown)="listKey($event)"
                      [routerLink]="['/match/report']" [queryParams]="{ fixture: m.fixture.id }">
                <span class="tick">›</span><span class="t"><b>Read the report</b><small>the ninety minutes, the goals and the ratings</small></span>
              </button>
              <button class="check go-row" data-pad-row (keydown)="listKey($event)" routerLink="/fixtures">
                <span class="tick">›</span><span class="t"><b>Back to the fixtures</b><small>the rest of the round</small></span>
              </button>
            } @else {
              <div class="head-row"><span class="k">Before you send them out</span><span class="spacer"></span>
                <span class="muted">{{ doneCount(m) }} of {{ checks(m).length + (m.fixture.yours ? 1 : 0) }} done</span></div>
              <div class="checks">
                @for (c of checks(m); track c.t) {
                  <button class="check" [class.done]="c.done" [class.today]="c.open && c.changes" data-pad-row (keydown)="listKey($event)"
                          [attr.data-xi]="c.open ? '' : null" [routerLink]="c.open ? null : c.link" (click)="c.open ? openXi(m) : null">
                    <span class="tick">{{ c.open && c.changes ? c.changes : c.done ? '✓' : '!' }}</span>
                    <span class="t"><b>{{ c.t }}</b><small>{{ c.s }}</small></span>
                    <span class="go">{{ c.linkText }} ›</span>
                  </button>
                }
                <!-- a talk is to the dressing room of whichever side plays: the club, or the country's call-ups -->
                @if (m.fixture.yours) {
                  <button class="check" [class.done]="!!talk()?.said" data-pad-row (keydown)="listKey($event)" (click)="openTalk(m)">
                    <span class="tick">{{ talk()?.said ? '✓' : '!' }}</span>
                    <span class="t"><b>{{ talk()?.said ? 'You have spoken to them' : 'A word before kick-off' }}</b>
                      <small>{{ talkLine() }}</small></span>
                    <span class="go"><kbd>Y</kbd>Team talk ›</span>
                  </button>
                }
                <!-- one of theirs to mark tightly in FL26; each press moves to the next man, then back to nobody -->
                @if (runner() && markTargets().length) {
                  <button class="check" [class.done]="!!marked()" data-pad-row (keydown)="listKey($event)" (click)="nextMark()">
                    <span class="tick">{{ marked() ? '✓' : '–' }}</span>
                    <span class="t"><b>{{ marked() ? 'Tight marking on ' + marked()!.name : 'Nobody marked tightly' }}</b>
                      <small>{{ marked() ? marked()!.position + ' · ' + marked()!.level + ' · from kick-off in FL26' : 'choose one of theirs to be marked in FL26' }}</small></span>
                    <span class="go">Change ›</span>
                  </button>
                }
              </div>

              <div class="head-row"><span class="k">How you play it</span><span class="spacer"></span>
                <span class="muted">{{ today() ? 'the XI can change until kick-off' : 'only on match day: Continue until then' }}</span></div>
              <div class="ways">
                <button class="way" data-pad-row data-way="watch" (keydown)="listKey($event)" [disabled]="!today()"
                        [routerLink]="['/match']" [queryParams]="{ fixture: m.fixture.id }">
                  <span class="k tiny">Here</span><b>Watch it here</b>
                  <small>Minute by minute: changes, instructions and the chances as they come.</small>
                  <span class="go"><kbd>X</kbd>Kick off</span>
                </button>
                <button class="way" data-pad-row (keydown)="listKey($event)" (click)="playInGame(m)"
                        [disabled]="busy() || (link()?.installed && (!today() || !!link()?.play?.running))">
                  <span class="k tiny">In FL26</span>
                  <b>{{ !link()?.installed ? 'Set up the link' : link()?.play?.running ? 'Match in progress' : 'Play match' }}</b>
                  <small>{{ !link()?.installed ? 'The game link is not set up yet, so nothing can be written into FL26.'
                    : runner() ? 'Writes both sides into the game and starts it. The result comes back by itself.'
                    : 'Writes both sides into the two slot clubs, then you play Career Home v Career Away in Kick Off.' }}</small>
                  <span class="go">A · {{ !link()?.installed ? 'The link' : 'Play in FL26' }}</span>
                </button>
                <button class="way" data-pad-row (keydown)="listKey($event)" (click)="enterScore(m)" [disabled]="busy() || !today()">
                  <span class="k tiny">Quick</span><b>Enter the score</b>
                  <small>Count up the score the game finished, or let the engine play it out.</small>
                  <span class="go">A · Score or simulate</span>
                </button>
              </div>

              @if (playing(m); as p) {
                <div class="box" [class.done-box]="p.exitCode === 0">
                  <b>{{ p.running ? stageName(p.stage) : p.exitCode === 0 ? 'The result was delivered' : 'The match run did not finish' }}</b>
                  @if (p.message) { <small>{{ p.message }}</small> }
                  @for (line of p.output; track $index) { <small class="mono">{{ line }}</small> }
                  @if (p.running) { <small>Say Yes to the administrator prompt, then leave the keyboard and pad alone until kick-off, and again after full time.</small> }
                  @if (!p.running) { <button class="ghost" data-pad-row (keydown)="listKey($event)" (click)="checkResult()" [disabled]="busy()">Check for the result</button> }
                </div>
              }
              @if (exported(); as e) {
                <div class="box done-box">
                  <b>{{ e.home.club }} ({{ e.home.players }} players) and {{ e.away.club }} ({{ e.away.players }}) written into FL26</b>
                  <small class="mono">{{ e.nextMatchFile }}</small>
                  @for (w of e.warnings; track $index) { <small class="warn">{{ w }}</small> }
                  @if (!runner()) {
                    <small>Start the game and play Career Home v Career Away in Kick Off. The result comes back by itself when the Sider module writes it.</small>
                    <button class="ghost" data-pad-row (keydown)="listKey($event)" (click)="checkResult()" [disabled]="busy()">Check for the result</button>
                  }
                </div>
              }
              @if (waiting().length) {
                <div class="box done-box"><b>Waiting in the results folder</b><small>{{ waiting().join(', ') }}</small></div>
              }
            }
          </section>
        </div>
        }
      </div>
    } @else {
      <div class="md-screen empty"><section class="panel"><p class="muted">No match to get ready for.</p></section></div>
    }
  `,
  styles: `
    .md-screen { display: flex; flex-direction: column; gap: 18px; height: 100%; min-height: 0; }
    .md-screen.empty { display: block; }
    .k { font: 600 11px var(--body-font); letter-spacing: .16em; text-transform: uppercase; color: var(--muted); }
    .k.tiny { font-size: 9px; } .k.gold { color: var(--accent); }
    .h { font: 700 22px/1 var(--heading); margin: 0; }
    .h.big { font-size: 28px; }
    .muted { color: var(--muted); font-size: 12px; }
    .small { font-size: 11.5px; }
    .mono { font-family: ui-monospace, SFMono-Regular, Menlo, monospace; font-size: 11px; }
    .spacer { flex: 1; }
    .head-row { display: flex; align-items: center; gap: 10px; }
    .box { padding: 12px 14px; border-radius: 12px; background: rgba(255, 255, 255, .03); border: 1px solid var(--line); }
    .box b { display: block; font: 600 15px var(--body-font); }
    .box small { display: block; font-size: 11.5px; color: var(--faint); margin-top: 4px; }
    .ghost { font: 600 13px var(--body-font); padding: 11px 16px; border-radius: 12px; border: 1px solid var(--line);
      background: rgba(255, 255, 255, .04); color: var(--text); cursor: pointer; }
    .ghost:disabled { opacity: .4; cursor: default; }
    .primary { font: 700 13px var(--body-font); padding: 12px 18px; border: 0; border-radius: 12px; cursor: pointer;
      background: linear-gradient(180deg, #FFCD63, #EFA42A); color: #1A1205; }
    .primary:disabled { opacity: .45; cursor: default; }
    .acts { display: flex; align-items: center; gap: 12px; flex-wrap: wrap; margin-top: auto; padding-top: 12px; }

    .top { flex: none; display: flex; align-items: center; gap: 18px; flex-direction: row; padding: 12px 18px; }
    .teams { display: flex; align-items: center; gap: 16px; min-width: 0; }
    .teams .nm { font: 800 26px var(--heading); white-space: nowrap; }
    .teams .v { color: var(--faint); font: 600 16px var(--heading); margin: 0 4px; }
    .who { display: flex; flex-direction: column; min-width: 0; margin-left: 18px; }
    .who .muted { font-size: 13px; }
    .odds { margin-left: auto; display: flex; flex-direction: column; gap: 5px; width: 300px; flex: none; }
    .odds .meter { display: flex; height: 8px; border-radius: 4px; overflow: hidden; }
    .odds .meter i { display: block; height: 100%; }
    .odds .meter .h { background: var(--accent); } .odds .meter .d { background: #8a94a8; } .odds .meter .a { background: var(--info); }
    .odds .lg { display: flex; justify-content: space-between; font-size: 12px; color: var(--faint); }
    .odds .lg b { color: var(--text); font: 700 14px var(--heading); }

    .row { flex: 1; min-height: 0; display: grid; grid-template-columns: minmax(0, 1fr) 560px; gap: 18px; }
    .row > .panel { min-height: 0; }
    .sides .dot { display: inline-block; width: 9px; height: 9px; border-radius: 3px; margin: 0 6px; }
    .dot.ours { background: #F5B83D; } .dot.theirs { background: #8CC4FF; }
    .pitch { position: relative; flex: 1; min-height: 0; margin: 12px 0; border-radius: 14px; overflow: hidden;
      background: repeating-linear-gradient(180deg, #11301F 0 64px, #133621 64px 128px); }
    .pitch svg { position: absolute; inset: 0; }
    .tok { position: absolute; transform: translate(-50%, -50%); display: flex; flex-direction: column; align-items: center; gap: 3px; }
    .tok .num { width: 34px; height: 34px; border-radius: 50%; display: grid; place-items: center; font-size: 13px;
      background: linear-gradient(180deg, #EFA42A, #B97A12); color: #1A1205; box-shadow: 0 6px 12px rgba(0, 0, 0, .4); }
    .tok.theirs .num { background: linear-gradient(180deg, #5AA9FF, #1E5FA8); color: #04121F; }
    .tok .nm { font: 600 11px var(--body-font); padding: 1px 6px; border-radius: 5px; background: rgba(7, 10, 18, .75);
      white-space: nowrap; max-width: 110px; overflow: hidden; text-overflow: ellipsis; }
    .tok .ft { font: 700 10px var(--body-font); padding: 0 5px; border-radius: 4px; line-height: 15px; }
    .tok .ft.ok { background: var(--good-soft); color: var(--good); }
    .tok .ft.low { background: var(--warning-soft); color: var(--warning); }
    .tok .ft.out { background: var(--danger-soft); color: var(--loss); }
    .empty-state.over { position: absolute; inset: 0; display: grid; place-items: center; }
    .benches { display: grid; grid-template-columns: 1fr 1fr; gap: 10px; }
    .benches .men { display: block; font-size: 12px; color: var(--muted); margin-top: 5px; line-height: 1.5; }

    .work { gap: 12px; overflow-y: auto; display: flex; flex-direction: column; }
    .checks { display: flex; flex-direction: column; gap: 8px; }
    .check { display: flex; align-items: center; gap: 12px; padding: 12px 14px; border-radius: 12px; width: 100%;
      background: rgba(255, 255, 255, .03); border: 1px solid var(--line); color: var(--text); font: inherit; text-align: left; cursor: pointer; }
    .check:focus, .way:focus { outline: none; border-color: var(--accent); background: rgba(245, 184, 61, .09); }
    .go-row .tick { background: rgba(245, 184, 61, .15); color: var(--accent); }
    kbd { font: 800 10px var(--body-font); width: 18px; height: 18px; border-radius: 50%; display: inline-grid; place-items: center;
      background: #F5C63D; color: #1A1205; margin-right: 5px; vertical-align: 1px; }
    .check .tick { width: 24px; height: 24px; border-radius: 8px; display: grid; place-items: center; flex: none;
      font: 700 12px var(--body-font); background: var(--danger-soft); color: var(--danger); }
    .check.done .tick { background: rgba(61, 217, 193, .18); color: #6FE6D3; }
    .check.today .tick { background: rgba(245, 184, 61, .15); color: var(--accent); }
    .tok.today .nm { box-shadow: inset 0 0 0 1px var(--accent-line); color: var(--accent); }
    .benches .men b { color: var(--accent); font-weight: 600; }
    .check .t { flex: 1; min-width: 0; }
    .check .t b { display: block; font: 600 14px var(--body-font); }
    .check .t small { display: block; font-size: 11.5px; color: var(--faint); margin-top: 2px; }
    .check .go { font: 600 12px var(--body-font); color: var(--accent); text-decoration: none; white-space: nowrap; }
    .two { display: grid; grid-template-columns: 1fr 1fr; gap: 10px; }
    .ways { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 10px; }
    .way { display: flex; flex-direction: column; gap: 6px; padding: 14px; border-radius: 14px; min-height: 190px; text-align: left;
      background: rgba(255, 255, 255, .03); border: 1px solid var(--line); color: var(--text); font: inherit; cursor: pointer; }
    .way:disabled { opacity: .45; cursor: default; }
    .way b { font: 800 20px/1.1 var(--heading); }
    .way small { color: var(--faint); font-size: 12px; line-height: 1.4; }
    .way .go { margin-top: auto; font: 700 13px var(--heading); color: var(--muted); }
    .way:focus .go { color: var(--accent); }
    .way .go kbd { background: #5AA9FF; }
    .done-box { border-color: rgba(61, 217, 193, .3); }
    .done-box .warn { color: var(--warning); }
    .score-box { text-align: center; }
    .big-score { font: 700 48px var(--heading); letter-spacing: .04em; }

    /* the steps, as the offer popup draws them (offer-dialog.ts) */
    .steps { margin-left: auto; display: flex; gap: 6px; flex: none; }
    .steps + .odds { margin-left: 18px; }
    .steps span { display: flex; align-items: center; gap: 7px; padding: 6px 12px; border-radius: 999px;
      font: 600 13px var(--body-font); color: var(--faint); border: 1px solid var(--line); }
    .steps i { font-style: normal; width: 20px; height: 20px; border-radius: 50%; display: inline-flex; align-items: center;
      justify-content: center; background: var(--fill); font-size: 11px; }
    .steps span.on { color: var(--text); border-color: var(--accent); }
    .steps span.on i { background: var(--accent); color: var(--accent-ink); }

    /* the first step: the match, and each side's run */
    .panel.preview { padding: 0; display: flex; flex-direction: column; border-color: var(--accent-line); }
    .preview fl-match-preview { flex: 1; min-height: 0; }
    .runs-card { gap: 10px; }
    .runs { display: flex; flex-direction: column; }
    .runs .r { display: grid; grid-template-columns: 44px 20px minmax(0, 1fr) auto 22px; gap: 10px; align-items: center;
      height: 30px; border-bottom: 1px solid var(--row-line); font-size: 13px; }
    .runs .d { color: var(--faint); font: 700 12px var(--heading); }
    .runs .o { white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .runs .s { font: 700 15px var(--heading); }
    .res { width: 22px; height: 22px; border-radius: 6px; display: inline-grid; place-items: center;
      font: 800 12px var(--heading); color: #0b1220; background: var(--draw); }
    .res.W { background: var(--win); } .res.L { background: var(--loss); }
    .pick { margin-top: auto; display: flex; align-items: center; gap: 12px; padding: 14px 18px; border: 0; border-radius: 14px;
      text-align: left; cursor: pointer; color: #1A1205; background: linear-gradient(180deg, #FFCD63, #EFA42A);
      box-shadow: 0 8px 20px rgba(245, 184, 61, .25), inset 0 1px 0 rgba(255, 255, 255, .45); }
    .pick:focus { outline: 2px solid var(--accent); outline-offset: 2px; }
    .pick kbd { width: 24px; height: 24px; background: #5AA9FF; margin: 0; }
    .pick b { display: block; font: 800 20px var(--heading); }
    .pick small { display: block; font-size: 12px; opacity: .8; }
    .pick .arrow { margin-left: auto; font: 800 26px var(--heading); }

    @media (max-width: 1500px) { .row { grid-template-columns: minmax(0, 1fr) 420px; } }
  `,
})
export class MatchDayPage extends CareerPage implements OnDestroy {
  private readonly router = inject(Router);
  private watching: ReturnType<typeof setTimeout> | null = null;
  private closed = false;
  private readonly dialog = inject(MatDialog);
  protected override readonly hints = 'A Open · X Kick off here · Y Team talk · View Tactics';
  protected override readonly hasSecondary = true;
  protected override readonly hasThird = true;
  protected readonly listKey = listKey;

  /** The match being got ready, from ?fixture=. */
  readonly fixture = input<string | undefined>();
  /** ?step=team: past the first step, the match, to the team; without it a match to play opens on the match. */
  readonly step = input<string | undefined>();

  /** The first step: a match still to play, before you go on to the team. */
  protected readonly onPreview = computed(() => {
    const m = this.match();
    return !!m && m.fixture.homeGoals === null && this.step() !== 'team';
  });

  /** Each side's last five, yours first, from its own fixtures. */
  protected readonly runs = signal<{ name: string; ours: boolean; points: number | null;
    last: { id: number; day: string; oppId: number; opp: string; ha: string; score: string; result: string }[] }[]>([]);

  constructor() {
    super();
    // the step changes without the match loading again: the hints and the focus follow it
    effect(() => {
      this.step();
      const m = untracked(() => this.match());
      if (!m) return;
      untracked(() => {
        const first = this.onPreview();
        this.setHints(first ? 'X Pick the team · View Tactics' : this.hints);
        if (first && this.runs().length === 0) void this.loadRuns(m);
        padFocus(first ? '.work [data-first]' : ['.work [data-way="watch"]:not(:disabled)', '.work [data-pad-row]:not(:disabled)'], { take: true });
      });
    });
  }

  /** X on the first step: on to the team. The match's step stays one step back (LS) behind it. */
  protected pickTeam(m: MatchView) {
    void this.router.navigate(['/matchday'], { queryParams: { fixture: m.fixture.id, step: 'team' } });
  }

  /** Your side in it: the country you manage when it plays, else your club. */
  protected oursId(m: MatchView): number | null {
    const info = this.state.info();
    return this.nationPlays(m) ? info?.nationTeamId ?? null : info?.clubId ?? null;
  }

  private async loadRuns(m: MatchView) {
    const ours = this.oursId(m);
    const sides = [m.fixture.homeId, m.fixture.awayId].sort((a, b) => (a === ours ? -1 : b === ours ? 1 : 0));
    const lists = await Promise.all(sides.map(id => this.api.fixtures({ clubId: id }).catch(() => [] as Fixture[])));
    this.runs.set(sides.map((id, i) => {
      const played = lists[i].filter(f => f.homeGoals !== null && (f.homeId === id || f.awayId === id)).slice(-5).reverse();
      const fx = played.map(f => {
        const home = f.homeId === id;
        const us = home ? f.homeGoals! : f.awayGoals!, them = home ? f.awayGoals! : f.homeGoals!;
        return { id: f.id, day: new Date(f.date + 'T12:00:00').toLocaleDateString('en-GB', { day: 'numeric', month: 'short' }),
          oppId: home ? f.awayId : f.homeId, opp: home ? f.away : f.home, ha: home ? 'H' : 'A',
          score: `${us}–${them}`, result: us > them ? 'W' : us < them ? 'L' : 'D' };
      });
      const points = fx.length ? fx.reduce((p, f) => p + (f.result === 'W' ? 3 : f.result === 'D' ? 1 : 0), 0) : null;
      return { name: id === m.fixture.homeId ? m.fixture.home : m.fixture.away, ours: id === ours, points, last: fx };
    }));
  }

  protected readonly match = signal<MatchView | null>(null);
  protected readonly tactics = signal<Tactics | null>(null);
  /** Today's XI: the side for this match, when it is your next (docs/today-xi.md); tactics then holds its side. */
  protected readonly xi = signal<TodayXi | null>(null);
  protected readonly link = signal<GameLinkStatus | null>(null);
  protected readonly report = signal<OppositionReport | null>(null);
  protected readonly exported = signal<ExportReport | null>(null);
  protected readonly talk = signal<TalkOptionsView | null>(null);
  protected readonly busy = signal(false);

  /** Who of theirs can be marked tightly in FL26, and the one chosen (null: nobody). */
  protected readonly markTargets = signal<MarkTarget[]>([]);
  protected readonly mark = signal<number | null>(null);
  protected readonly marked = computed(() => this.markTargets().find(t => t.playerId === this.mark()) ?? null);

  protected nextMark() {
    const all = this.markTargets();
    const at = all.findIndex(t => t.playerId === this.mark());
    this.mark.set(all[at + 1]?.playerId ?? null);
  }

  /** Your league's table, read for where the two sides stand. */
  protected readonly table = signal<StandingRow[]>([]);

  protected override async load() {
    const id = Number(this.fixture());
    if (!id) return;
    const [match, link] = await Promise.all([this.api.match(id), this.api.gameLink()]);
    // a match of the country you manage is played with the country's side, not your club's
    const xi = match.fixture.homeGoals === null ? await this.api.todayXi(id).catch(() => null) : null;
    const tactics = xi?.side ?? await this.api.tactics(this.nationPlays(match) ? 'nation' : 'club');
    this.match.set(match);
    this.xi.set(xi);
    this.tactics.set(tactics);
    this.link.set(link);
    void this.api.opposition(id).then(r => this.report.set(r)).catch(() => undefined);
    // where the two stand: the line under the names, and the match's own step. A cup tie between two
    // clubs of your league still has them in it; a club from elsewhere simply has no place shown
    void this.api.home().then(h => this.table.set(h.table)).catch(() => undefined);
    const first = this.onPreview();
    this.setHints(first ? 'X Pick the team · View Tactics' : this.hints);
    if (first) void this.loadRuns(match);
    if (match.fixture.yours && match.fixture.homeGoals === null) void this.loadTalk(id);
    if (link.installed && match.fixture.homeGoals === null) void this.api.markTargets(id).then(t => this.markTargets.set(t)).catch(() => this.markTargets.set([]));
    else this.markTargets.set([]);
    if (link.play.running) this.watch();
    // the focus starts on what comes next: the report once it is played, else kicking off here
    padFocus(match.fixture.homeGoals !== null || first ? '.work [data-first]' : ['.work [data-way="watch"]:not(:disabled)', '.work [data-pad-row]:not(:disabled)']);
  }

  override ngOnDestroy() {
    if (this.watching !== null) clearTimeout(this.watching);
    this.watching = null;
    this.closed = true;
    super.ngOnDestroy();
  }

  /** Reads how the match is going while the runner plays it, and takes the result in when it ends. */
  private watch() {
    if (this.watching !== null) clearTimeout(this.watching);
    this.watching = setTimeout(() => void this.notify.guard(async () => {
      const link = await this.api.gameLink();
      if (this.closed) return;
      this.link.set(link);
      if (link.play.running) return this.watch();
      if (link.play.exitCode !== 0) return;
      // the app may have read the file in by itself already: either way the match is looked at again
      await this.api.importResults();
      await this.state.changed();
      await this.load();
    }), 2000);
  }

  protected async play(m: MatchView) {
    this.busy.set(true);
    await this.notify.guard(async () => {
      this.exported.set(await this.api.playMatch(m.fixture.id, this.marked()?.playerId));
      this.link.set(await this.api.gameLink());
      this.watch();
    });
    this.busy.set(false);
  }

  /** "Erovnuli Liga · Round 14": the competition and the round, over the line that says where. */
  protected compLine(m: MatchView): string {
    const parts = [m.fixture.competition ?? this.state.info()?.competition ?? ''];
    if (m.fixture.stage) parts.push(m.fixture.stage);
    else if (m.fixture.round) parts.push(`Round ${m.fixture.round}`);
    return parts.filter(x => x).join(' · ');
  }

  /** "Saturday 1 August · 3rd v 1st · XI 71 v 74": the day, where the two stand, and the two XIs. */
  protected where(m: MatchView): string {
    const parts = [new Date(m.fixture.date + 'T12:00:00').toLocaleDateString('en-GB', { weekday: 'long', day: 'numeric', month: 'long' })];
    const place = (id: number) => this.table().find(r => r.clubId === id)?.position;
    const a = place(m.fixture.homeId), b = place(m.fixture.awayId);
    if (a && b) parts.push(`${ordinal(a)} v ${ordinal(b)}`);
    if (m.homeStrength !== null) parts.push(`XI ${m.homeStrength} v ${m.awayStrength}`);
    return parts.join(' · ');
  }

  /** The chances read off the two XIs, as on Overview: the home side's on the left. */
  protected odds(m: MatchView) {
    if (m.homeStrength == null || m.awayStrength == null) return null;
    const edge = m.homeStrength - m.awayStrength + 1.2;
    const draw = Math.max(14, 30 - Math.abs(edge) * 2.2);
    const home = Math.round(Math.max(3, Math.min(97 - draw, 50 + edge * 4.4 - draw / 2)));
    const d = Math.round(draw);
    return { home, draw: d, away: Math.max(0, 100 - home - d) };
  }

  /** Whether the match is the country's you manage rather than your club's. */
  protected nationPlays(m: MatchView) {
    const info = this.state.info();
    const nation = info?.nationTeamId ?? null;
    return nation !== null && (m.fixture.homeId === nation || m.fixture.awayId === nation)
      && m.fixture.homeId !== info?.clubId && m.fixture.awayId !== info?.clubId;
  }

  /** Whether the team on that side of the scoreboard is yours: your club, or the country you manage. */
  protected yourSide(m: MatchView, home: boolean) {
    const info = this.state.info();
    const mine = this.nationPlays(m) ? info?.nationTeamId ?? null : info?.clubId ?? null;
    return mine !== null && (home ? m.fixture.homeId : m.fixture.awayId) === mine;
  }

  protected theirShape() {
    return this.report()?.shape ?? 'shape unknown';
  }

  protected readonly today = computed(() => {
    const m = this.match();
    return !!m && m.fixture.date === (this.state.info()?.date ?? '');
  });

  protected readonly waiting = computed(() => this.link()?.waiting ?? []);

  /** Whether your matches are played through the match runner. */
  protected readonly runner = computed(() => !!this.link()?.config?.runnerDir);

  /** The runner's progress on this match, if it has been asked to play it. */
  protected playing(m: MatchView) {
    const p = this.link()?.play;
    return p && p.fixtureId === m.fixture.id ? p : null;
  }

  protected stageName(stage: string | null) {
    return STAGES[stage ?? ''] ?? 'Starting the match runner';
  }

  /** Your bench as it sits today: today's pick, or the one the tactics screen names; a man changed for today marked. */
  protected readonly bench = computed(() => {
    const t = this.tactics();
    const x = this.xi();
    const sheet = new Set([...(x?.sheetBench ?? []), ...(x?.sheetXi ?? []).filter((id): id is number => id !== null)]);
    return (t?.subs ?? t?.bench.slice(0, 12) ?? []).map(p => ({ id: p.id, text: `${p.position} ${p.name}`, today: !!x && !sheet.has(p.id) }));
  });

  /** The men in today's XI who are not in the sheet's. */
  private readonly inToday = computed(() => {
    const x = this.xi();
    if (!x) return new Set<number>();
    const sheet = new Set(x.sheetXi);
    return new Set(x.side.slots.map(s => s.player?.id ?? null).filter((id): id is number => id !== null && !sheet.has(id)));
  });

  /** A: today's XI, a popup over match day; the tactics sheet stays as it is. */
  protected async openXi(m: MatchView) {
    const opponent = this.yourSide(m, true) ? m.fixture.away : m.fixture.home;
    const ha = this.yourSide(m, true) ? 'H' : 'A';
    const when = new Date(m.fixture.date + 'T12:00:00').toLocaleDateString('en-GB', { weekday: 'short', day: 'numeric', month: 'short' });
    const ref = openCareerDialog<TodayXiDialog, TodayXiData, void>(this.dialog, TodayXiDialog,
      { fixtureId: m.fixture.id, opponent: `${opponent} (${ha})`, when }, { width: 'min(1420px, 94vw)', autoFocus: false, maxHeight: '92vh' });
    await firstValue(ref.afterClosed());
    await this.notify.guard(async () => {
      const [x, match] = await Promise.all([this.api.todayXi(m.fixture.id), this.api.match(m.fixture.id)]);
      this.xi.set(x);
      this.tactics.set(x.side);
      this.match.set(match);
    });
    padFocus('.work [data-xi]', { take: true });
  }

  /** The men your scouts say to watch, from the opposition report. */
  protected readonly danger = computed(() =>
    (this.report()?.danger ?? []).slice(0, 6).map(p => `${p.name} (${p.position})`));

  /**
   * Both sides on the one pitch: yours from the tactics screen's slots, theirs from the side your
   * scouts think they will put out. Theirs is drawn in the other half, mirrored, as a team sheet
   * would show it.
   */
  protected tokens(m: MatchView) {
    const ours = this.yourSide(m, true);
    const mine = (this.tactics()?.slots ?? []).filter(s => s.player).map((s, i) => ({
      key: `me-${i}`, ours: true, today: this.inToday().has(s.player!.id),
      name: this.surname(s.player!.name), level: String(s.player!.level), fit: Math.round(s.player!.fitness) as number | null,
      ...this.place(s.x, s.y, ours),
    }));
    const theirs = (this.report()?.likelyXi ?? []).slice(0, 11).map((p, i) => {
      const spot = THEIRS[i] ?? { x: 50, y: 50 };
      // a man your scouts have not watched reads as a range: the token shows its middle, and
      // the range itself is on the token's title
      return {
        key: `them-${i}`, ours: false, today: false, name: this.surname(p.name), level: this.middle(p.level), fit: null as number | null,
        ...this.place(spot.x, spot.y, !ours),
      };
    });
    return [...mine, ...theirs];
  }

  /**
   * A man's place on the pitch, from the way a formation is written — x across his own goal line,
   * y the distance up the pitch from it — to the way this one is drawn, with the two sides facing
   * each other across the halfway line. Each side keeps to its own half, so y never passes 50.
   */
  private place(x: number, y: number, leftHalf: boolean) {
    return leftHalf
      ? { x: 3 + y * 0.45, y: x }
      : { x: 97 - y * 0.45, y: 100 - x };
  }

  /** Which band a fitness at kick-off is in: fresh, worn, or one to think about resting. */
  protected fitBand(fitness: number): string {
    return 'ft num ' + (fitness >= 85 ? 'ok' : fitness >= 70 ? 'low' : 'out');
  }

  /** "61–75" → 68: a level a 34px token can hold. */
  private middle(level: string) {
    const parts = (level.match(/\d+/g) ?? []).map(Number);
    if (parts.length === 0) return '–';
    return String(Math.round(parts.reduce((a, b) => a + b, 0) / parts.length));
  }

  private surname(name: string) {
    const words = name.split(' ');
    return words[words.length - 1];
  }

  /** What is worth checking before they go out, and whether it is done. */
  protected checks(m: MatchView) {
    const t = this.tactics();
    const named = (t?.slots ?? []).filter(s => s.player).length;
    const hurt = [...(t?.bench ?? []), ...(t?.slots ?? []).map(sl => sl.player).filter(p => p !== null)]
      .filter(p => p!.unavailable);
    const x = this.xi();
    const changes = x ? xiChanges(x) : [];
    const surname = (n: string) => n.split(' ').pop() ?? n;
    return [
      x ? {
        // today's XI: the sheet's, or this match's own, changed in a popup (docs/today-xi.md)
        t: changes.length ? `Today's XI · ${changes.length} ${changes.length === 1 ? 'change' : 'changes'} from your sheet` : `Today's XI · as your sheet`,
        done: named === 11, open: true, changes: changes.length,
        s: changes.length
          ? changes.slice(0, 3).map(c => c.bench ? `${surname(c.in)} on the bench` : `${surname(c.in)} for ${c.out ? surname(c.out) : 'nobody'}`).join(' · ') + ' · only this match'
          : named === 11 ? `${t?.formation} · XI strength ${t?.strength} · change it for this match only` : 'the team sheet is short',
        link: '/tactics', linkText: "Pick today's XI",
      } : {
        t: `${named} of 11 named`, done: named === 11, open: false, changes: 0,
        s: named === 11 ? `${t?.formation} · XI strength ${t?.strength}` : 'the team sheet is short',
        link: '/tactics', linkText: 'Team sheet',
      },
      {
        t: 'Instructions set', done: true,
        s: `${t?.shape?.map(x => x.label + ' ' + x.value).join(' · ') ?? 'as they stand'}`,
        link: '/tactics', linkText: 'Tactics', open: false, changes: 0,
      },
      {
        t: hurt.length === 0 ? 'Nobody hurt or banned' : `${hurt.length} cannot play`, done: hurt.length === 0,
        s: hurt.length === 0 ? 'everyone you named can play'
          : hurt.slice(0, 3).map(p => `${p!.name} — ${reason(p!.unavailable)}`).join(' · '),
        link: '/squad', linkText: 'Squad', open: false, changes: 0,
      },
      {
        t: this.report() ? 'Scout report in' : 'No scout report', done: !!this.report(),
        s: this.report()?.says ?? 'nobody has watched them',
        link: '/scouting', linkText: 'Scouting', open: false, changes: 0,
      },
    ];
  }

  protected async exportMatch(m: MatchView) {
    this.busy.set(true);
    await this.notify.guard(async () => {
      this.exported.set(await this.api.exportMatch(m.fixture.id));
      this.notify.info('Written into FL26');
      this.link.set(await this.api.gameLink());
    });
    this.busy.set(false);
  }

  protected async checkResult() {
    this.busy.set(true);
    await this.notify.guard(async () => {
      const outcomes = await this.api.importResults();
      const landed = outcomes.filter(o => o.imported);
      this.notify.info(landed.length ? `${landed.length} result(s) read in` : 'Nothing has come back yet');
      if (landed.length) {
        await this.state.changed();
        await this.load();
      }
    });
    this.busy.set(false);
  }

  /**
   * How the match came to be played. A score typed in is an FL26 score with nothing behind it,
   * which is not the same as one the link read back with its scorers, and saying "came back from
   * FL26" of a score you typed yourself would be telling you something that did not happen.
   */
  protected playedHow(m: MatchView) {
    return m.fixture.playedBy === 'fl26-detail' ? 'came back from FL26'
      : m.fixture.playedBy === 'fl26' ? 'as played in FL26, filled in to fit'
      : 'played here';
  }

  protected async enter(m: MatchView, home: number, away: number) {
    this.busy.set(true);
    await this.notify.guard(async () => {
      this.match.set(await this.api.enterResult(m.fixture.id, home, away));
      await this.state.changed();
    });
    this.busy.set(false);
  }

  protected async simulate(m: MatchView) {
    this.busy.set(true);
    await this.notify.guard(async () => {
      this.match.set(await this.api.simulate(m.fixture.id));
      await this.state.changed();
    });
    this.busy.set(false);
  }

  // ---- the talk, the score and the game ----

  private async loadTalk(id: number) {
    this.talk.set(await this.api.talkOptions(id).catch(() => null));
  }

  /** The talk's line on the list: said, or who is there to hear it and how the week stands. */
  protected readonly talkLine = computed(() => {
    const t = this.talk();
    if (!t) return 'to the eleven and the bench';
    if (t.said) return t.said.title;
    return `not said yet · ${t.inTheRoom} in the room · ${t.underdog ? 'the weaker side today' : 'they are favourites'}`;
  });

  protected doneCount(m: MatchView) {
    return this.checks(m).filter(c => c.done).length + (m.fixture.yours && this.talk()?.said ? 1 : 0);
  }

  protected async openTalk(m: MatchView) {
    const ref = openCareerDialog<TalkDialog, TalkData, void>(this.dialog, TalkDialog,
      { fixtureId: m.fixture.id, opponent: this.yourSide(m, true) ? m.fixture.away : m.fixture.home },
      { width: 'min(1320px, 94vw)', autoFocus: false, maxHeight: '90vh' });
    await firstValue(ref.afterClosed());
    await this.loadTalk(m.fixture.id);
  }

  protected async enterScore(m: MatchView) {
    const ref = openCareerDialog<ScoreDialog, ScoreData, ScoreResult>(this.dialog, ScoreDialog,
      { home: m.fixture.home, away: m.fixture.away }, { width: 'min(840px, 92vw)', autoFocus: false });
    const r = await firstValue(ref.afterClosed());
    if (r === 'simulate') await this.simulate(m);
    else if (r) await this.enter(m, r.home, r.away);
    padFocus('.work [data-first]', { take: true });
  }

  /** FL26: the runner plays it outright; without it both sides are written in for you to play; no link, set one up. */
  protected playInGame(m: MatchView) {
    if (!this.link()?.installed) void this.router.navigateByUrl('/link');
    else if (this.runner()) void this.play(m);
    else void this.exportMatch(m);
  }

  /** X: kick off here, on the day. */
  protected override primary() {
    const m = this.match();
    if (m && this.onPreview()) return this.pickTeam(m);
    if (m && m.fixture.homeGoals === null && this.today())
      void this.router.navigate(['/match'], { queryParams: { fixture: m.fixture.id } });
  }

  /** Y: the team talk. */
  protected override secondary() {
    const m = this.match();
    if (m?.fixture.yours && m.fixture.homeGoals === null) void this.openTalk(m);
  }

  /** View: the team sheet. */
  protected override third() {
    void this.router.navigateByUrl('/tactics');
  }
}

/**
 * Where the other side's eleven stand, when all your scouts give you is a list of names: a 4-3-3
 * written the way a formation is, x across their own goal line and y up the pitch from it.
 */
const THEIRS: { x: number; y: number }[] = [
  { x: 50, y: 4 },
  { x: 16, y: 28 }, { x: 38, y: 22 }, { x: 62, y: 22 }, { x: 84, y: 28 },
  { x: 28, y: 56 }, { x: 50, y: 50 }, { x: 72, y: 56 },
  { x: 20, y: 84 }, { x: 50, y: 92 }, { x: 80, y: 84 },
];
