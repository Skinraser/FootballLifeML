import { Location } from '@angular/common';
import { Component, HostListener, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { MatDialog } from '@angular/material/dialog';
import { ratingClass } from '@ui/shared/data-list';
import { ordinal, reason } from '../core/format';
import {
  Dugout, INSTRUCTION_CHOICES, INSTRUCTION_SHORT, InstructionKey, Instructions, SquadRow, Tactics, TakerJob,
} from '../core/models';
import { BetweenJobs } from '../shared/between-jobs';
import { CareerPage } from '../shared/career-page';
import { openCareerDialog } from '../shared/dialogs';
import { TacticsPlanData, TacticsPlanDialog } from '../shared/tactics-plan';
import { TakerData, TakerDialog } from '../shared/taker-dialog';

/** The jobs in the order the left panel lists them. */
const TAKER_JOBS: TakerJob[] = ['captain', 'penalties', 'free_kicks', 'corners'];

/** A man on the list down the right: the place he is in, or null for one who is not playing. */
/** A man of the squad: the place on the pitch he plays in, or the bench place he sits in. */
type Man = SquadRow & { at: number | null; sub: number | null };

/** Bench places are numbered from here, after the pitch's (the engine's own numbering). */
const SUB = 100;
/** How many sit on the bench (CareerGame.BenchSize). */
const BENCH = 12;
/** The bench is shown as two rows of six, so the names still read. */
const BENCH_ROW = 6;

/** The three ways the canvas lets you look at the same eleven. */
const PHASES: { id: 'ko' | 'in' | 'out'; label: string }[] = [
  { id: 'ko', label: 'Kick-off' },
  { id: 'in', label: 'In possession' },
  { id: 'out', label: 'Out of possession' },
];

/**
 * The side, as the design canvas draws it: what you are playing and who you are playing against
 * down the left, the pitch in the middle, and the instructions, the set-piece takers and the
 * bench down the right. Choose a place, then a player from the bench or another place to swap.
 *
 * On a pad (docs/mockups/team-gamepad.html, screens 5–7) the pitch is the one thing that takes the
 * focus: the D-pad moves between the places the way you press, A on one turns the squad column
 * into the men for that place, best there first, and A on one of them puts him in. X confirms the
 * XI, Y opens the plan, View auto-picks, LT / RT switch the phase. Everything else stays on show.
 */
@Component({
  selector: 'fl-tactics',
  imports: [BetweenJobs],
  template: `
    @if (state.info()?.managing === false && state.team() === 'club') {
      <fl-between-jobs what="Picking a side" />
    } @else if (t(); as t) {
      <div class="tactics">

        <!-- ------------------------------------------------------ the left -->
        <aside class="col">
          <section class="panel">
            <div class="head">
              <span class="label">Team strength</span>
              @if (opponent(); as o) { <span class="muted">v {{ o.name }} ({{ o.ha }})</span> }
            </div>
            @for (r of ratings(); track r.key) {
              <div class="rate">
                <span class="muted">{{ r.key }}</span>
                <span class="bar"><i [style.width.%]="r.pct" [style.background]="r.colour"></i></span>
                <span class="n">{{ r.value }}</span>
              </div>
            }
            <p class="note">{{ note() }}</p>
          </section>

          <section class="panel">
            <div class="head">
              <span class="label">Captain and set pieces</span>
              <span class="muted">A to choose</span>
            </div>
            @for (r of t.setPieces?.lines ?? []; track r.job; let ri = $index) {
              <button class="role-line" tabindex="-1" [attr.data-role]="ri" (keydown)="roleKey($event, ri)" (click)="taker(r.job)"
                      [attr.aria-label]="r.title + ', ' + (r.name ?? 'nobody')">
                <span class="muted">{{ r.title }}</span>
                <span class="who"><b>{{ r.name ?? '—' }}</b><small [class.warn]="!!r.note">{{ r.note ?? r.why }}</small></span>
                <span class="tag" [class.gold]="r.chosen">{{ r.chosen ? 'chosen' : 'auto' }}</span>
              </button>
            }
            <p class="muted small">Auto: the best on the pitch when it happens. A man you choose takes it while he is on; off, the next best does.</p>
          </section>

          <section class="panel scout">
            @if (opponent(); as o) {
              <div class="head">
                <i class="crest" [style.background]="'var(--good)'"></i>
                <span class="label good">Opponent scout · {{ o.name }}</span>
              </div>
              @if (dugout(); as d) {
                <p class="line">Expect {{ d.formation }} · {{ d.how.toLowerCase() }}</p>
                <p class="plan muted">{{ d.plan }}</p>
              } @else {
                <p class="line">Nothing scouted yet.</p>
              }
              @for (th of threats(); track th.title) {
                <div class="threat">
                  <i [style.background]="th.colour"></i>
                  <div><b>{{ th.title }}</b><small>{{ th.sub }}</small></div>
                </div>
              }
            } @else {
              <span class="label good">Opponent scout</span>
              <p class="line">No match to prepare for.</p>
            }
          </section>
        </aside>

        <!-- ----------------------------------------------------- the pitch -->
        <section class="panel pitch-card">
          <div class="pitch-head">
            <span class="kb">LT</span>
            <div class="phases" role="group" aria-label="Phase">
              @for (p of phases; track p.id) {
                <button tabindex="-1" [class.on]="phase() === p.id" [attr.aria-pressed]="phase() === p.id" (click)="selectTab($index)">{{ p.label }}</button>
              }
            </div>
            <span class="kb">RT</span>
            <span class="spacer"></span>
            @if (state.team() === 'nation') {
              <!-- a country is measured by the world ranking, not against a league -->
              <span class="muted">Strength <b class="n">{{ t.strength }}</b> · {{ ordinal(t.strengthRank) }} in the world</span>
            } @else {
              <span class="muted">Strength <b class="n">{{ t.strength }}</b> · {{ ordinal(t.strengthRank) }} of {{ t.clubs }}</span>
            }
            <button class="plan-btn" tabindex="-1" (click)="plan()"><span class="kb y">Y</span> {{ t.formation }}@if (t.drill?.[t.formation]; as d) { · drilled {{ d }}% } @else { · the plan }</button>
          </div>

          <div class="pitch" aria-label="Pitch">
            <div class="mark box-out" aria-hidden="true"></div>
            <div class="mark halfway" aria-hidden="true"></div>
            <div class="mark circle" aria-hidden="true"></div>
            <div class="mark pen left" aria-hidden="true"></div>
            <div class="mark pen right" aria-hidden="true"></div>
            <div class="attack-tint" aria-hidden="true"></div>
            <span class="label attack">Attack →</span>

            @for (s of placed(); track s.index) {
              <div class="spot" [style.left.%]="s.x" [style.top.%]="s.y">
                <button class="disc" [class.on]="slot() === s.index" [class.empty]="!s.player" [attr.data-slot]="s.index"
                        [attr.tabindex]="slot() === null ? 0 : -1" (keydown)="discKey($event, s.index)" (focus)="here.set(s.index)"
                        [style.background]="ringFor(s)" (click)="pickSlot(s.index)"
                        [attr.aria-label]="s.player ? s.player.name + ', ' + s.position : 'Empty place, ' + s.position">
                  <span class="inner">
                    @if (s.player) { <span class="n">{{ s.player.level }}</span> } @else { <span class="plus">+</span> }
                  </span>
                  @if (s.player && s.player.id === captainId()) { <span class="armband" aria-label="Captain">C</span> }
                </button>
                <span class="name">{{ s.player ? surname(s.player.name) : 'Empty' }}</span>
                <span class="role" [style.color]="roleColour(s)">{{ s.position }}@if (s.levelThere != null && s.player) { <span> · {{ s.levelThere }}</span> }</span>
              </div>
            }
          </div>

          <div class="subs" aria-label="Substitutes">
            <span class="label">Subs</span>
            @for (p of subs(); track $index; let i = $index) {
              <button class="subd" [class.on]="slot() === SUB + i" [attr.data-slot]="SUB + i" tabindex="-1"
                      (keydown)="subKey($event, i)" (focus)="here.set(SUB + i)" (click)="pickSlot(SUB + i)"
                      [attr.aria-label]="p ? 'Sub ' + (i + 1) + ', ' + p.name : 'Empty bench place'">
                <span class="pos" [style.color]="lineColour(p?.line ?? '')">{{ p?.position ?? '—' }}</span>
                <span class="nm">{{ p ? surname(p.name) : 'Empty' }}</span>
                @if (p) { <span class="ovr n" [class]="band(p.level)">{{ p.level }}</span> }
              </button>
            }
          </div>

          <div class="legend">
            <span>Ring = fitness</span>
            <span><i style="background: var(--good)"></i> 76+</span>
            <span><i style="background: var(--accent)"></i> 70–75</span>
            <span><i style="background: var(--pink)"></i> under 70</span>
            <span class="spacer"></span>
            <span [class.good]="complete()">{{ complete() ? 'Eleven named' : 'Places empty' }}</span>
            <span>{{ slot() === null ? 'A on a place to choose who plays there' : 'Now choose who goes there · B to go back' }}</span>
          </div>
        </section>

        <!-- ----------------------------------------------------- the right -->
        <aside class="col squad-col">
          @if (picking(); as pk) {
          <section class="panel squad picking">
            <div class="head">
              @if (pk.index >= SUB) {
                <span class="label hot">Who sits on the bench · {{ pk.position }}</span>
                <span class="muted">best first</span>
              } @else {
                <span class="label hot">Who plays {{ pk.position }}</span>
                <span class="muted">best there first</span>
              }
            </div>
            <div class="squad-list">
              @for (c of candidates(); track c.id; let ci = $index) {
                <button class="man cand" [class.out]="c.unavailable" [class.playing]="c.at !== null" [attr.data-cand]="ci"
                        (keydown)="candKey($event, ci)" (focus)="candOn.set(ci)" (click)="choose(c)">
                  <span class="pos" [style.color]="lineColour(c.line)">{{ c.position }}</span>
                  <span class="nm">{{ c.name }}@if (c.at !== null) { <small class="xi"> · XI {{ slotName(c.at) }}</small> }@if (c.sub !== null) { <small class="xi"> · Sub {{ c.sub + 1 }}</small> }@if (c.unavailable) { <small> · {{ reason(c.unavailable) }}</small> }</span>
                  <span class="fit"><i [style.width.%]="c.fitness" [style.background]="fitColour(c.fitness)"></i></span>
                  <span class="ovr n" [class]="band(c.there)" [title]="'Level ' + c.level + ' in his own place'">{{ c.there }}</span>
                </button>
              }
            </div>
            @if (compare(); as cmp) {
              <div class="compare">
                <div class="cmp-head"><span class="k">{{ cmp.now ? 'Against ' + surname(cmp.now.name) : 'The place is empty' }}</span></div>
                @for (l of cmp.lines; track l.key) {
                  <div class="cmp-line">
                    <span class="muted">{{ l.key }}</span>
                    <b [class.better]="l.better === 1" [class.worse]="l.better === -1">{{ l.them }}</b>
                    <span class="muted vs">{{ l.now }}</span>
                  </div>
                }
              </div>
            }
            <div class="buttons"><span class="muted">A Put him in · B Back to the pitch</span></div>
          </section>
          } @else {
          <section class="panel squad">
            <div class="head">
              <span class="label">Your squad</span>
              <span class="muted">{{ available() }} of {{ t.bench.length }} off the pitch fit</span>
            </div>
            <div class="squad-list">
              @for (g of groups(); track g.key) {
                <div class="group">{{ g.key }}</div>
                @for (p of g.men; track p.id) {
                  <button class="man" [class.out]="p.unavailable" [class.on]="p.at !== null && p.at === slot()"
                          [class.playing]="p.at !== null" tabindex="-1" (click)="choose(p)" [disabled]="!!p.unavailable && p.at === null">
                    <span class="pos" [style.color]="lineColour(p.line)">{{ p.position }}</span>
                    <span class="nm">{{ p.name }}@if (p.sub !== null) { <small class="xi"> · Sub {{ p.sub + 1 }}</small> }@if (p.unavailable) { <small> · {{ reason(p.unavailable) }}</small> }</span>
                    <span class="fit"><i [style.width.%]="p.fitness" [style.background]="fitColour(p.fitness)"></i></span>
                    <span class="ovr n" [class]="band(p.level)">{{ p.level }}</span>
                  </button>
                }
              }
            </div>
            <div class="buttons">
              <button class="btn-g" tabindex="-1" (click)="auto()"><span class="kb">View</span> Auto-pick</button>
              <button class="btn-p" tabindex="-1" (click)="confirm()" [disabled]="state.busy()"><span class="kb x">X</span> Confirm XI</button>
            </div>
          </section>
          }
        </aside>
      </div>
    }
  `,
  styles: `
    .tactics { display: grid; grid-template-columns: 320px minmax(0, 1fr) 360px; gap: 18px; height: 100%; min-height: 0; }
    .col { display: flex; flex-direction: column; gap: 18px; min-height: 0; overflow-y: auto; }
    /* a panel in a scrolling column keeps its own height: left to shrink, it is squeezed under
       its content and the foot of it — the set-piece takers, the last line of the ratings — is
       cut off with no way to reach it, because the column itself then has nothing to scroll. */
    .col > .panel { display: flex; flex-direction: column; gap: 10px; }
    .col > .panel:not(.squad) { flex: none; }
    .muted { color: var(--faint); font-size: 12px; }
    .small { font-size: 11px; }
    .label.good { color: #6fe6d3; }
    .spacer { flex: 1; }
    .head { display: flex; justify-content: space-between; align-items: center; gap: 10px; }

    .note { margin: 0; font-size: 12px; color: var(--muted); line-height: 1.5; }

    .rate { display: grid; grid-template-columns: 74px 1fr 34px; gap: 10px; align-items: center; }
    .rate .bar { height: 6px; border-radius: 3px; background: rgba(255, 255, 255, .07); overflow: hidden; }
    .rate .bar i { display: block; height: 100%; border-radius: 3px; }
    .rate .n { font-size: 16px; text-align: right; }

    .scout { flex: 1; min-height: 0; overflow-y: auto; }
    .scout .crest { width: 18px; height: 18px; border-radius: 50%; box-shadow: inset 0 0 0 1.5px #fff; }
    .scout .line { margin: 0; font-size: 13px; color: var(--muted); }
    .scout .plan { margin: 0; }
    .threat { display: flex; gap: 10px; align-items: flex-start; padding: 10px 12px; border-radius: 12px;
      background: rgba(255, 255, 255, .03); border: 1px solid var(--line); }
    .threat i { width: 8px; height: 8px; margin-top: 5px; flex: none; border-radius: 50%; }
    .threat b { display: block; font-size: 13px; font-weight: 600; }
    .threat small { display: block; font-size: 12px; color: var(--faint); margin-top: 2px; }

    /* ------------------------------------------------------------ the pitch */
    .pitch-card { display: flex; flex-direction: column; padding: 16px; min-height: 0; }
    .pitch-head { display: flex; align-items: center; gap: 10px; padding: 0 4px 14px; }
    .phases { display: flex; padding: 4px; border-radius: 12px; background: var(--fill); border: 1px solid var(--line); }
    .phases button { height: 34px; padding: 0 16px; border: 0; border-radius: 9px; cursor: pointer; font: 600 13px var(--body-font);
      background: none; color: #9aa4b6; }
    .phases button.on { background: rgba(255, 255, 255, .1); color: #f5f7fa; }
    .pitch-head .n { font-size: 16px; color: var(--text); }
    .plan-btn { height: 34px; padding: 0 16px; border-radius: 10px; cursor: pointer; font: 600 13px var(--body-font);
      background: rgba(245, 184, 61, .12); border: 1px solid var(--accent-line); color: var(--accent); }
    .plan-btn:hover { background: rgba(245, 184, 61, .2); }
    .legend .good { color: #6fe6d3; }

    .pitch { position: relative; flex: 1; min-height: 360px; border-radius: 14px; overflow: hidden;
      background: repeating-linear-gradient(90deg, #0e2a21 0 72px, #10301f 72px 144px);
      box-shadow: inset 0 0 0 1px rgba(255, 255, 255, .06), inset 0 0 120px rgba(0, 0, 0, .55); }
    .pitch .mark { position: absolute; border: 1.5px solid rgba(255, 255, 255, .2); }
    .pitch .box-out { inset: 20px; border-radius: 4px; }
    .pitch .halfway { left: 50%; top: 20px; bottom: 20px; border: 0; border-left: 1.5px solid rgba(255, 255, 255, .2); }
    .pitch .circle { left: 50%; top: 50%; width: 130px; height: 130px; margin: -65px 0 0 -65px; border-radius: 50%; }
    .pitch .pen { top: 26%; bottom: 26%; width: 13%; }
    .pitch .pen.left { left: 20px; border-left: 0; }
    .pitch .pen.right { right: 20px; border-right: 0; }
    .pitch .attack-tint { position: absolute; right: 0; top: 0; bottom: 0; width: 34%;
      background: linear-gradient(90deg, transparent, rgba(245, 184, 61, .06)); }
    .pitch .attack { position: absolute; right: 32px; top: 30px; color: rgba(255, 255, 255, .45); }

    .spot { position: absolute; transform: translate(-50%, -50%); width: 130px; display: flex; flex-direction: column;
      align-items: center; transition: left .25s ease, top .25s ease; }
    .spot .disc { width: 54px; height: 54px; border-radius: 50%; padding: 3px; box-sizing: border-box; border: 0;
      cursor: pointer; box-shadow: 0 8px 18px rgba(0, 0, 0, .45); }
    .spot .disc .inner { width: 100%; height: 100%; border-radius: 50%; display: grid; place-items: center;
      background: radial-gradient(circle at 35% 30%, #2a3550, #141c2e); color: var(--text); }
    .spot .disc .n { font-size: 18px; }
    .spot .disc .plus { font-size: 20px; color: var(--faint); }
    .spot .disc.on { outline: 2px solid var(--accent); outline-offset: 2px; }
    .spot .name { margin-top: 6px; font-size: 12px; font-weight: 600; padding: 3px 9px; border-radius: 7px;
      background: rgba(7, 10, 18, .78); white-space: nowrap; }
    .spot .role { margin-top: 3px; font-size: 10px; font-weight: 600; letter-spacing: .08em; }

    .legend { display: flex; gap: 18px; align-items: center; padding: 12px 6px 0; font-size: 12px; color: var(--faint); }
    .legend i { display: inline-block; width: 8px; height: 8px; border-radius: 50%; margin-right: 4px; }

    .role-line { display: grid; grid-template-columns: 74px minmax(0, 1fr) auto; gap: 10px; align-items: center; padding: 6px 8px;
      border: 1px solid transparent; border-radius: 10px; background: none; color: var(--text); font: inherit; font-size: 13px; text-align: left; cursor: pointer; }
    .role-line:hover { background: rgba(255, 255, 255, .04); }
    .role-line:focus { outline: none; border-color: var(--accent) !important; background: rgba(245, 184, 61, .1); box-shadow: none !important; }
    .role-line .who { min-width: 0; display: flex; flex-direction: column; }
    .role-line .who b { font-weight: 600; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .role-line .who small { font-size: 11px; color: var(--faint); }
    .role-line .who small.warn { color: var(--accent); }
    .role-line .tag { padding: 1px 9px; border-radius: 999px; border: 1px solid var(--line); background: var(--fill); color: var(--muted); font: 600 11px var(--body-font); }
    .role-line .tag.gold { background: linear-gradient(180deg, var(--accent-2), var(--accent-lip)); color: var(--accent-ink); border-color: transparent; }
    .spot .disc { position: relative; }
    .armband { position: absolute; right: -6px; top: -4px; width: 20px; height: 20px; border-radius: 50%; display: grid; place-items: center;
      font: 800 11px var(--body-font); background: var(--accent); color: var(--accent-ink); box-shadow: 0 0 0 2px #0e2a21; }

    /* ------------------------------------------------------------ the squad */
    .squad-col { overflow: hidden; }
    .squad { flex: 1; min-height: 0; }
    .squad-list { flex: 1; min-height: 0; overflow-y: auto; display: flex; flex-direction: column; gap: 3px; }
    .group { position: sticky; top: 0; z-index: 1; padding: 10px 8px 5px; background: var(--card-face);
      font: 700 10px var(--body-font); letter-spacing: .1em; text-transform: uppercase; color: var(--muted); }
    .man { display: grid; grid-template-columns: 34px minmax(0, 1fr) 42px 34px; gap: 10px; align-items: center;
      padding: 7px 8px; border: 0; border-left: 2px solid transparent; border-radius: 10px;
      background: rgba(255, 255, 255, .025); color: var(--text); text-align: left; font: inherit; cursor: pointer; }
    .man:hover:not(:disabled) { background: rgba(255, 255, 255, .06); }
    .man:disabled { opacity: .5; cursor: default; }
    .man.playing { background: rgba(61, 217, 193, .07); border-left-color: rgba(61, 217, 193, .55); }
    .man.on { outline: 2px solid var(--accent); outline-offset: -2px; }
    .man.out .nm { color: var(--faint); }
    .man .pos { font-size: 10px; font-weight: 700; letter-spacing: .08em; }
    .man .nm { font-size: 13px; font-weight: 500; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .man .nm small { color: var(--pink); }
    .man .fit { height: 5px; border-radius: 3px; background: rgba(255, 255, 255, .08); overflow: hidden; }
    .man .fit i { display: block; height: 100%; border-radius: 3px; }
    .man .ovr { text-align: center; border-radius: 7px; font-size: 15px; }
    .ovr.b80 { background: rgba(61, 217, 193, .16); color: #6fe6d3; }
    .ovr.b70 { background: rgba(245, 184, 61, .14); color: var(--accent); }
    .ovr.b60 { background: rgba(255, 140, 90, .14); color: #ffa27a; }

    /* ------------------------------------------------------------ the bench */
    .subs { display: grid; grid-template-columns: auto repeat(6, minmax(0, 1fr)); gap: 6px; align-items: stretch; margin-top: 10px; }
    .subs > .label { align-self: center; padding-right: 4px; grid-row: 1 / span 2; }
    .subd { display: grid; grid-template-columns: 1fr auto; grid-template-rows: auto auto; gap: 2px 6px; align-items: center;
      padding: 6px 8px; border: 1px solid var(--line); border-radius: 10px; background: rgba(255, 255, 255, .03);
      color: var(--text); text-align: left; font: inherit; cursor: pointer; min-width: 0; }
    .subd:hover { background: rgba(255, 255, 255, .06); }
    .subd .pos { font-size: 10px; font-weight: 700; letter-spacing: .08em; }
    .subd .nm { grid-column: 1; font-size: 12px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .subd .ovr { grid-column: 2; grid-row: 1 / span 2; text-align: center; border-radius: 7px; font-size: 13px; padding: 2px 5px; }
    .subd.on { outline: 2px dashed var(--accent); outline-offset: 2px; }
    .subd:focus { outline: 3px solid var(--accent) !important; outline-offset: 2px; background: rgba(245, 184, 61, .1); }

    .buttons { display: flex; gap: 8px; margin-top: auto; padding-top: 8px; }
    .btn-g, .btn-p { height: 44px; border-radius: 12px; cursor: pointer; font: 600 14px var(--body-font); }
    .btn-g { flex: 1; background: var(--fill); border: 1px solid var(--line-strong); color: var(--text); }
    .btn-g:hover { background: rgba(255, 255, 255, .08); }
    .btn-p { flex: 1.3; border: 0; font-weight: 700; color: var(--accent-ink);
      background: linear-gradient(180deg, var(--accent-2), var(--accent-lip));
      box-shadow: 0 8px 20px rgba(245, 184, 61, .25), inset 0 1px 0 rgba(255, 255, 255, .45); }
    .btn-p:disabled { opacity: .6; cursor: default; }

    .kb { font: 800 10px var(--body-font); padding: 3px 6px; border-radius: 5px; background: var(--fill); color: var(--faint); margin: 0 2px; }
    .kb.y { background: #f5b83d; color: #1a1300; border-radius: 50%; padding: 2px 6px; }
    .kb.x { background: rgba(0, 0, 0, .25); color: inherit; border-radius: 50%; padding: 2px 6px; }
    .label.hot { color: var(--accent); }
    .spot .disc:focus { outline: 3px solid var(--accent) !important; outline-offset: 3px; box-shadow: 0 0 0 9px rgba(245, 184, 61, .25) !important; }
    .spot .disc.on { outline: 3px dashed var(--accent); outline-offset: 4px; }
    .man .xi { color: #6fe6d3; }
    .man.cand:focus { outline: 2px solid var(--accent) !important; outline-offset: -2px; background: rgba(245, 184, 61, .1); box-shadow: none !important; }
    .compare { flex: none; padding: 12px 14px; border-radius: 12px; background: rgba(255, 255, 255, .03); border: 1px solid var(--line);
      display: flex; flex-direction: column; gap: 6px; }
    .compare .k { font: 600 10.5px var(--body-font); letter-spacing: .14em; text-transform: uppercase; color: var(--faint); }
    .cmp-line { display: grid; grid-template-columns: 1fr 60px 60px; gap: 8px; align-items: baseline; font-size: 13px; }
    .cmp-line b { text-align: right; font: 700 16px var(--heading); }
    .cmp-line b.better { color: var(--good); } .cmp-line b.worse { color: var(--pink); }
    .cmp-line .vs { text-align: right; }
    .ovr.b50 { background: rgba(255, 92, 108, .14); color: var(--pink); }

    @media (max-width: 1500px) {
      .tactics { grid-template-columns: 260px minmax(0, 1fr) 300px; }
    }
  `,
})
export class TacticsPage extends CareerPage {
  protected readonly reason = reason;
  protected override readonly hints = 'A Who plays here · ◀ from the keeper Captain and set pieces · X Confirm XI · Y The plan · View Auto-pick · LT / RT Phase';
  protected override readonly tabs = PHASES.map(p => p.label);
  protected override readonly hasSecondary = true;
  protected override readonly hasThird = true;
  /** The place the pad is on, so the focus comes back to it. */
  protected readonly here = signal(0);
  /** The candidate the pad is on, for the comparison under the list. */
  protected readonly candOn = signal(0);
  protected readonly t = signal<Tactics | null>(null);
  protected readonly slot = signal<number | null>(null);
  protected readonly phase = signal<'ko' | 'in' | 'out'>('ko');
  protected readonly ordinal = ordinal;
  protected readonly phases = PHASES;
  protected readonly SUB = SUB;
  private readonly dialog = inject(MatDialog);
  private readonly router = inject(Router);
  private readonly location = inject(Location);

  /** The other dugout, read from the next match, and their squad for what to watch out for. */
  private readonly dug = signal<Dugout | null>(null);
  private readonly them = signal<SquadRow[]>([]);
  private readonly their = signal<{ name: string; ha: string } | null>(null);

  protected readonly dugout = this.dug.asReadonly();
  protected readonly opponent = this.their.asReadonly();

  protected readonly band = (v: number) => (v >= 76 ? 'b80' : v >= 70 ? 'b70' : v >= 60 ? 'b60' : 'b50');

  /**
   * The whole squad down the right: the eleven in the order they stand on the pitch, then
   * everybody else by their line. A man playing carries the place he is in, so the list and the
   * pitch are two views of one side rather than a side and a bench.
   */
  protected readonly groups = computed<{ key: string; men: Man[] }[]>(() => {
    const t = this.t();
    if (!t) return [];
    const playing: Man[] = t.slots
      .filter(s => s.player)
      .map(s => ({ ...s.player!, position: s.position, at: s.index, sub: null }));
    const subs = this.subs();
    const sitting: Man[] = subs.flatMap((p, i) => (p ? [{ ...p, at: null, sub: i }] : []));
    const onBench = new Set(sitting.map(p => p.id));
    const rest: Man[] = t.bench.filter(p => !onBench.has(p.id)).map(p => ({ ...p, at: null, sub: null }));
    const lines = ['Goalkeepers', 'Defenders', 'Midfielders', 'Forwards'];
    const out: { key: string; men: Man[] }[] = [
      { key: `On the pitch · ${playing.length} of 11`, men: playing },
      { key: `On the bench · ${sitting.length} of ${BENCH}`, men: sitting },
    ];
    for (const line of lines) {
      const men = rest.filter(p => p.line === line);
      if (men.length) out.push({ key: line, men });
    }
    const other = rest.filter(p => !lines.includes(p.line));
    if (other.length) out.push({ key: 'The rest', men: other });
    return out;
  });

  protected fitColour(fitness: number): string {
    return fitness >= 85 ? '#3DD9C1' : fitness >= 70 ? '#F5B83D' : '#FF8C97';
  }
  /** The twelve bench places, a gap as null. */
  protected readonly subs = computed<(SquadRow | null)[]>(() => {
    const s = this.t()?.subs ?? [];
    return Array.from({ length: BENCH }, (_, i) => s[i] ?? null);
  });

  protected readonly complete = computed(() => this.t()?.slots.every(s => s.player) ?? false);
  protected readonly available = computed(() => this.t()?.bench.filter(p => !p.unavailable).length ?? 0);

  // ------------------------------------------------------------ the formation

  /** The dots the little formation pictures are drawn from: the shape's own places. */
  protected shapeDots(name: string): { x: number; y: number }[] {
    const t = this.t();
    if (name === t?.formation) return t.slots.map(s => ({ x: 4 + (s.x / 100) * 48, y: 66 - (s.y / 100) * 62 }));
    // a shape we are not playing: read its rows from its name, which is what a name is for
    const rows = name.split('-').map(Number).filter(n => n > 0);
    const dots: { x: number; y: number }[] = [{ x: 28, y: 63 }];
    rows.forEach((count, row) => {
      const y = 54 - (row * 44) / Math.max(1, rows.length);
      for (let i = 0; i < count; i++) dots.push({ x: 8 + ((i + 0.5) * 40) / count, y });
    });
    return dots;
  }

  protected readonly note = computed(() => {
    const t = this.t();
    if (!t) return '';
    const back = t.slots.filter(s => ['CB', 'LB', 'RB'].includes(s.position)).length;
    const up = t.slots.filter(s => ['CF', 'SS', 'LWF', 'RWF'].includes(s.position)).length;
    const shape = `${back} at the back, ${up} ahead of the midfield`;
    const miss = t.slots.filter(s => !s.player).length;
    return miss
      ? `${shape}. ${miss} place${miss === 1 ? '' : 's'} still empty — the engine fills them with whoever is left.`
      : this.state.team() === 'nation'
        ? `${shape}. Strength ${t.strength}; the country is ${ordinal(t.strengthRank)} in the world ranking.`
        : `${shape}. Strength ${t.strength}, ${ordinal(t.strengthRank)} of ${t.clubs} in the league.`;
  });

  protected readonly ratings = computed(() => {
    const t = this.t();
    if (!t) return [];
    const colours: Record<string, string> = { Attack: '#FF6B7A', Midfield: '#3DD9C1', Defence: '#5AA9FF' };
    const rows = t.shape.map(s => ({ key: s.label, value: Math.round(s.value), pct: Math.min(100, s.value), colour: colours[s.label] ?? '#8B7CFF' }));
    const fit = t.slots.filter(s => s.player).map(s => s.player!.fitness);
    const avg = fit.length ? Math.round(fit.reduce((a, b) => a + b, 0) / fit.length) : 0;
    return [...rows, { key: 'Fitness', value: avg, pct: avg, colour: '#F5B83D' }];
  });

  // ------------------------------------------------------------- the scouting

  /** What to watch for in their side: their best player, their top scorer, and their shape. */
  protected readonly threats = computed(() => {
    const them = this.them();
    if (!them.length) return [];
    const best = [...them].sort((a, b) => b.level - a.level)[0];
    const scorer = [...them].sort((a, b) => b.goals - a.goals)[0];
    const quick = [...them].sort((a, b) => b.form - a.form)[0];
    const out: { title: string; sub: string; colour: string }[] = [];
    // their best as your scouts read him; with nobody of theirs watched, only what they cost says who it is
    if (best && best.level > 0) out.push({ title: `${best.name} is their best`, sub: `${best.position} · level ${best.levelRead ?? best.level}`, colour: '#FF6B7A' });
    else if (best) {
      const dear = [...them].sort((a, b) => b.value - a.value)[0];
      out.push({ title: `${dear.name} is their most valuable`, sub: `${dear.position} · not scouted`, colour: '#FF6B7A' });
    }
    if (scorer && scorer.goals > 0 && scorer.id !== best?.id) {
      out.push({ title: `${scorer.name} has ${scorer.goals} goals`, sub: `in ${scorer.apps} games this season`, colour: '#F5B83D' });
    }
    if (quick && quick.form > 6.5 && quick.id !== best?.id && quick.id !== scorer?.id) {
      out.push({ title: `${quick.name} is in form`, sub: `rating ${quick.form.toFixed(1)} over his last five`, colour: '#3DD9C1' });
    }
    return out.slice(0, 3);
  });

  // ---------------------------------------------------------------- the pitch

  /**
   * Where the eleven stand in the phase you are looking at. A side in possession pushes up and
   * narrows; out of possession it drops and spreads — the same shape, seen at the two moments
   * the instructions are really about.
   */
  protected readonly placed = computed(() => {
    const t = this.t();
    if (!t) return [];
    const phase = this.phase();
    const push = phase === 'in' ? 1 : phase === 'out' ? -1 : 0;
    const line = (t.instructions.line - 1) * 4;
    return t.slots.map(s => {
      const keeper = s.position === 'GK';
      const shift = keeper ? push * 2 : push * 9 + (push === 0 ? 0 : line);
      const squeeze = keeper ? 0 : (50 - s.x) * (phase === 'in' ? 0.12 : phase === 'out' ? -0.06 : 0);
      return {
        index: s.index, position: s.position, player: s.player, levelThere: s.levelThere,
        x: Math.max(4, Math.min(96, s.y + shift)),
        y: Math.max(6, Math.min(94, 100 - s.x + squeeze)),
      };
    });
  });

  protected ringFor(s: { player: SquadRow | null }): string {
    if (!s.player) return 'rgba(255,255,255,.12)';
    const fit = s.player.fitness;
    const colour = fit >= 85 ? '#3DD9C1' : fit >= 70 ? '#F5B83D' : '#FF8C97';
    return `conic-gradient(${colour} 0 ${fit}%, rgba(255,255,255,.12) ${fit}% 100%)`;
  }

  protected roleColour(s: { player: SquadRow | null }): string {
    if (!s.player) return 'var(--faint)';
    return s.player.level >= 76 ? '#3DD9C1' : s.player.level >= 70 ? '#F5B83D' : '#FF8C97';
  }

  protected lineColour(line: string): string {
    return { Goalkeepers: '#F5B83D', Defenders: '#8CC4FF', Midfielders: '#6FE6D3', Forwards: '#FF8C97' }[line] ?? '#8A94A8';
  }

  /** Who wears the armband in the XI as it stands. */
  protected readonly captainId = computed(() => this.t()?.setPieces?.lines.find(l => l.job === 'captain')?.playerId ?? null);

  // ------------------------------------------------------------------- doing

  protected surname(name: string): string {
    return name.split(' ').pop() ?? name;
  }

  protected async set(key: InstructionKey, value: number) {
    await this.instructions({ ...this.t()!.instructions, [key]: value });
  }

  protected async toggleCounter() {
    const i = this.t()!.instructions;
    await this.instructions({ ...i, counter: !i.counter });
  }

  private async instructions(i: Instructions) {
    await this.notify.guard(async () => this.t.set(await this.api.setInstructions(i, this.state.team())));
  }

  protected async load() {
    // the team on show: your club's side, or the country's (CareerState.side)
    const t = await this.api.tactics(this.state.team());
    this.t.set(t);
    if (!document.querySelector('.cdk-overlay-pane') && this.slot() === null
        && !(document.activeElement as HTMLElement | null)?.closest('fl-tactics')) this.focusSlot(this.here());
    void this.loadScout();
  }

  private async loadScout() {
    if (this.state.team() === 'nation') {
      // the country's next opponent, from its own list; what the other country's staff would put
      // out is not read here, so only the name is shown
      try {
        const team = this.state.teamId();
        const n = (await this.api.fixtures({ side: 'nation' })).find(f => f.homeGoals === null);
        this.their.set(n ? { name: n.homeId === team ? n.away : n.home, ha: n.homeId === team ? 'H' : 'A' } : null);
      } catch { this.their.set(null); }
      this.dug.set(null);
      this.them.set([]);
      return;
    }
    try {
      const h = await this.api.home();
      const n = h.next;
      if (!n) { this.their.set(null); this.dug.set(null); this.them.set([]); return; }
      const mineHome = n.homeId === h.career.clubId;
      const oppId = mineHome ? n.awayId : n.homeId;
      this.their.set({ name: mineHome ? n.away : n.home, ha: mineHome ? 'H' : 'A' });
      const [match, squad] = await Promise.all([
        this.api.match(n.id).catch(() => null),
        this.api.squad(oppId).catch(() => []),
      ]);
      this.dug.set((mineHome ? match?.awayManager : match?.homeManager) ?? null);
      this.them.set(squad);
    } catch { /* the scout is a luxury: the pitch works without it */ }
  }

  private ids(): (number | null)[] {
    return this.t()?.slots.map(s => s.player?.id ?? null) ?? [];
  }

  private benchIds(): (number | null)[] {
    return this.subs().map(p => p?.id ?? null);
  }

  private async save(formation: string, players: (number | null)[], bench?: (number | null)[]) {
    await this.notify.guard(async () => this.t.set(await this.api.setTactics(formation, players, this.state.team(), bench)));
    this.slot.set(null);
  }

  protected async formation(f: string) {
    await this.save(f, this.ids());
  }

  protected async auto() {
    await this.notify.guard(async () => this.t.set(await this.api.autoPick(this.t()?.formation, this.state.team())));
    this.slot.set(null);
  }

  /** X: the XI is right. */
  protected override primary() {
    if (this.slot() !== null) return;
    this.confirm();
  }

  /** Y: the plan. */
  protected override secondary() {
    this.plan();
  }

  /** View: the staff pick the best XI for the shape. */
  protected override third() {
    void this.auto().then(() => this.focusSlot(this.here()));
  }

  /** LT / RT: the phase the pitch shows. */
  protected override selectTab(i: number) {
    this.tab.set(i);
    this.phase.set(PHASES[i].id);
  }

  // ------------------------------------------------------------------ the pad

  /** The place being filled, while the squad column is the men for it. */
  protected readonly picking = computed(() => {
    const i = this.slot();
    if (i === null) return null;
    if (i < SUB) return this.t()?.slots[i] ?? null;
    // a bench place: nobody's level depends on where he sits, so each man is his own level
    return { index: i, position: `Sub ${i - SUB + 1}`, player: this.subs()[i - SUB], levelThere: null,
             levels: {} as Record<number, number> };
  });

  /** Everybody but the man there now, by what he would be worth in the place; the unavailable last. */
  protected readonly candidates = computed(() => {
    const s = this.picking();
    if (!s) return [];
    const men = this.groups().flatMap(g => g.men).filter(m => m.at !== s.index && (m.sub === null || SUB + m.sub !== s.index));
    const levels = s.levels ?? {};
    return men
      .map(m => ({ ...m, there: levels[m.id] ?? m.level }))
      // for a bench place the men not already in the XI come first: a starter is moved there only on purpose
      .sort((a, b) => Number(!!a.unavailable) - Number(!!b.unavailable)
        || (s.index >= SUB ? Number(a.at !== null) - Number(b.at !== null) : 0)
        || b.there - a.there || b.fitness - a.fitness);
  });

  /** The man the pad is on against the one in the place now. */
  protected readonly compare = computed(() => {
    const s = this.picking();
    const c = this.candidates()[this.candOn()];
    if (!s || !c) return null;
    const now = s.player;
    const nowThere = s.levelThere ?? now?.level ?? 0;
    const line = (key: string, them: number, mine: number | null, fmt: (v: number) => string) =>
      ({ key, them: fmt(them), now: mine === null ? '—' : fmt(mine), better: mine === null ? 1 : Math.sign(them - mine) });
    return {
      now,
      lines: [
        line('Level there', c.there, now ? nowThere : null, v => String(v)),
        line('Fitness', c.fitness, now?.fitness ?? null, v => `${v}%`),
        line('Form', c.form, now?.form ?? null, v => v.toFixed(1)),
      ],
    };
  });

  protected slotName(i: number): string {
    return this.t()?.slots[i]?.position ?? '';
  }

  protected discKey(e: KeyboardEvent, i: number) {
    const dir = { ArrowLeft: [-1, 0], ArrowRight: [1, 0], ArrowUp: [0, -1], ArrowDown: [0, 1] }[e.key];
    if (e.key === 'Enter') { e.preventDefault(); this.openSlot(i); return; }
    if (!dir) return;
    // the pitch keeps the focus: the nearest place the way you pressed, or stay put at the edge
    e.preventDefault();
    const spots = this.placed();
    const from = spots.find(p => p.index === i);
    if (!from) return;
    let best: number | null = null, bestScore = Infinity;
    for (const p of spots) {
      if (p.index === i) continue;
      const dx = p.x - from.x, dy = (p.y - from.y) * 0.6;
      const along = dx * dir[0] + dy * dir[1];
      if (along <= 1) continue;
      const side = Math.abs(dx * dir[1]) + Math.abs(dy * dir[0]);
      const score = along + side * 2;
      if (score < bestScore) { bestScore = score; best = p.index; }
    }
    if (best !== null) this.focusSlot(best);
    // left past the keeper: the captain and the set pieces
    else if (e.key === 'ArrowLeft') this.focusRole(0);
    // down past the last line of the pitch: the bench's first row, the place under where you are
    else if (e.key === 'ArrowDown') this.focusSlot(SUB + Math.max(0, Math.min(BENCH_ROW - 1, Math.round((from.x - 4) / 92 * (BENCH_ROW - 1)))));
  }

  /** The captain and set-piece rows on the pad: up and down the list, right back to the pitch, A to choose. */
  protected roleKey(e: KeyboardEvent, i: number) {
    const n = this.t()?.setPieces?.lines.length ?? 0;
    if (e.key === 'Enter') { e.preventDefault(); const r = this.t()?.setPieces?.lines[i]; if (r) this.taker(r.job); }
    else if (e.key === 'ArrowUp' || e.key === 'ArrowDown') { e.preventDefault(); this.focusRole(Math.max(0, Math.min(n - 1, i + (e.key === 'ArrowDown' ? 1 : -1)))); }
    else if (e.key === 'ArrowRight') { e.preventDefault(); this.focusSlot(this.here() >= SUB ? 0 : this.here()); }
  }

  private focusRole(i: number) {
    document.querySelector<HTMLElement>(`fl-tactics .role-line[data-role="${i}"]`)?.focus();
  }

  /** A on a job: who could have it, as a popup. */
  protected taker(job: TakerJob) {
    const ref = openCareerDialog<TakerDialog, TakerData, Tactics | undefined>(
      this.dialog, TakerDialog, { job, side: this.state.team() }, { width: 'min(1120px, 94vw)', autoFocus: false });
    ref.afterClosed().subscribe(t => {
      if (t) this.t.set(t);
      const at = TAKER_JOBS.indexOf(job);
      setTimeout(() => this.focusRole(Math.max(0, at)), 30);
    });
  }

  /** The bench on the pad: left and right along it, down to its second row, up to its first and then the pitch, A to fill a place. */
  protected subKey(e: KeyboardEvent, i: number) {
    if (e.key === 'Enter') { e.preventDefault(); this.openSlot(SUB + i); return; }
    if (e.key === 'ArrowLeft' || e.key === 'ArrowRight') {
      e.preventDefault();
      this.focusSlot(SUB + Math.max(0, Math.min(BENCH - 1, i + (e.key === 'ArrowLeft' ? -1 : 1))));
    } else if (e.key === 'ArrowUp' && i >= BENCH_ROW) {
      e.preventDefault();
      this.focusSlot(SUB + i - BENCH_ROW);
    } else if (e.key === 'ArrowUp') {
      e.preventDefault();
      // the lowest place on the pitch nearest above
      const x = 4 + (i / (BENCH_ROW - 1)) * 92;
      const spots = this.placed();
      const near = [...spots].sort((a, b) => (Math.abs(a.x - x) + (100 - a.y) * 0.5) - (Math.abs(b.x - x) + (100 - b.y) * 0.5))[0];
      if (near) this.focusSlot(near.index);
    } else if (e.key === 'ArrowDown') {
      e.preventDefault();
      if (i + BENCH_ROW < BENCH) this.focusSlot(SUB + i + BENCH_ROW);
    }
  }

  /** A on a place: the squad column becomes the men for it, the best there first. */
  private openSlot(i: number) {
    this.slot.set(i);
    this.candOn.set(0);
    setTimeout(() => document.querySelector<HTMLElement>('fl-tactics .cand[data-cand="0"]')?.focus(), 30);
  }

  protected candKey(e: KeyboardEvent, i: number) {
    const n = this.candidates().length;
    const to = e.key === 'ArrowDown' ? i + 1 : e.key === 'ArrowUp' ? i - 1 : e.key === 'PageDown' ? i + 8 : e.key === 'PageUp' ? i - 8 : null;
    if (e.key === 'ArrowLeft' || e.key === 'ArrowRight') { e.preventDefault(); return; }
    if (to === null) return;
    e.preventDefault();
    const el = document.querySelector<HTMLElement>(`fl-tactics .cand[data-cand="${Math.max(0, Math.min(n - 1, to))}"]`);
    el?.focus();
    el?.scrollIntoView({ block: 'nearest' });
  }

  protected focusSlot(i: number) {
    this.here.set(i);
    const go = () => {
      const el = document.querySelector<HTMLElement>(`fl-tactics [data-slot="${i}"]`);
      el?.focus();
      return !!el && document.activeElement === el;
    };
    // a disc that is not focusable yet (the list was just closed) takes the focus once it is drawn
    if (!go()) setTimeout(go, 30);
  }

  /** B while choosing: back to the pitch, on the place you were filling. */
  @HostListener('document:keydown.escape', ['$event'])
  protected escape(e: Event) {
    if (document.querySelector('.cdk-overlay-pane')) return;
    const i = this.slot();
    if (i === null) return;
    e.preventDefault();
    this.slot.set(null);
    this.focusSlot(i);
  }

  /**
   * Every pick is saved as it is made, so confirming is only a check that the sheet is full and a
   * way back to where you came from (the match day, usually). It must not move the career on:
   * that is Continue's job, and a man still choosing his team is not asking for the day to pass.
   */
  protected confirm() {
    const named = this.ids().filter(id => id !== null).length;
    if (named < 11) {
      this.notify.info(`Only ${named} of 11 named`);
      return;
    }
    this.notify.info('XI confirmed');
    if (this.router.lastSuccessfulNavigation()?.previousNavigation) this.location.back();
    else void this.router.navigateByUrl('/');
  }

  /** A place: choose it, or swap it with the place already chosen. */
  protected async pickSlot(i: number) {
    const chosen = this.slot();
    if (chosen === null || chosen === i) {
      this.slot.set(chosen === i ? null : i);
      return;
    }
    await this.swap(chosen, i);
  }

  /** Who is in a place, the pitch's or the bench's. */
  private whoIn(ids: (number | null)[], bench: (number | null)[], k: number) {
    return k >= SUB ? bench[k - SUB] : ids[k];
  }

  private putIn(ids: (number | null)[], bench: (number | null)[], k: number, id: number | null) {
    if (k >= SUB) bench[k - SUB] = id; else ids[k] = id;
  }

  /** Two places trade their men: two on the pitch, two on the bench, or one of each. */
  private async swap(a: number, b: number) {
    const ids = this.ids(), bench = this.benchIds();
    const ma = this.whoIn(ids, bench, a), mb = this.whoIn(ids, bench, b);
    this.putIn(ids, bench, a, mb);
    this.putIn(ids, bench, b, ma);
    await this.save(this.t()!.formation, ids, a >= SUB || b >= SUB ? bench : undefined);
  }

  /**
   * A man on the list: one already playing is the place he stands in, so choosing him and then a
   * place swaps the two; one who is not playing goes into the place you have chosen.
   */
  protected async choose(p: Man) {
    const chosen = this.slot();
    const his = p.at ?? (p.sub !== null ? SUB + p.sub : null);
    if (his !== null && (chosen === null || chosen === his)) {
      await this.pickSlot(his);
      return;
    }
    if (chosen === null) {
      this.notify.info('Choose a place on the pitch or the bench first');
      return;
    }
    // one already playing or sitting elsewhere swaps places with the man he replaces
    if (his !== null) await this.swap(chosen, his);
    else {
      const ids = this.ids(), bench = this.benchIds();
      this.putIn(ids, bench, chosen, p.id);
      await this.save(this.t()!.formation, ids, chosen >= SUB ? bench : undefined);
    }
    this.focusSlot(chosen);
  }

  /** The shape and the instructions, in a room of their own. */
  protected plan() {
    const t = this.t();
    if (!t) return;
    const ref = openCareerDialog<TacticsPlanDialog, TacticsPlanData, Tactics>(
      this.dialog, TacticsPlanDialog, { tactics: t, side: this.state.team() }, { width: 'min(980px, 94vw)', autoFocus: false });
    ref.afterClosed().subscribe(() => void this.load().then(() => this.focusSlot(this.here())));
  }
}
