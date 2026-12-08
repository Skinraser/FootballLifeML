import { Component, HostListener, OnDestroy, computed, inject, input, signal } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { MatButtonModule } from '@angular/material/button';
import { Router } from '@angular/router';
import { wentToPens } from '../core/format';
import { INSTRUCTION_CHOICES, InstructionKey, LivePlayer, LiveView } from '../core/models';
import { CareerPage } from '../shared/career-page';
import { firstValue, openCareerDialog } from '../shared/dialogs';
import { InstructionsData, InstructionsDialog, SubData, SubDialog } from '../shared/match-dialogs';
import { listKey, padFocus } from '../shared/pad-list';
import { Crest } from '@ui/shared/crest';

const ICONS: Record<string, string> = {
  goal: '⚽', save: '🧤', chance: '↗', yellow: '🟨', red: '🟥', injury: '✚', sub: '⇄', kickoff: '▶', half: '⏸', full: '⏹',
};

/** How fast the clock runs: milliseconds of real time per minute of the match. */
const SPEEDS: { label: string; ms: number }[] = [
  { label: 'Slow', ms: 1100 },
  { label: 'Normal', ms: 450 },
  { label: 'Fast', ms: 160 },
];

/**
 * Watching a match. The engine plays a minute at a time on the server, and this screen reads out
 * what happened; between any two minutes you can make substitutions or change the instructions,
 * and they play from the next minute. It stops by itself at half-time and at the end.
 */
/** "Nowicki scores for St. Pauli!" → "Nowicki": the name at the front of a goal's line. */
function scorerName(text: string): string {
  // the line opens "GOAL! Name scores…", and the name is what is wanted
  text = text.replace(/^GOAL!\s*/, '');
  return /^([\p{L}'’.\- ]+?)\s+(?:scores|heads|slots|taps|curls|fires|converts|makes|nets|doubles|pulls|equalises|finishes)/u.exec(text)?.[1]?.trim()
    ?? text.split(/[\s,]/)[0];
}

@Component({
  selector: 'fl-match',
  imports: [MatButtonModule, Crest],
  template: `
    @if (live(); as m) {
      <div class="match">
        <section class="board">
          <div class="side">
            <div class="who">
              <b>{{ m.fixture.home }}</b>
              <small>{{ scorersFor(m, true) }}</small>
            </div>
            <fl-crest kind="clubs" [id]="m.fixture.homeId" [name]="m.fixture.home" style="--crest-size: 54px" />
          </div>
          <div class="middle">
            <span class="live" [class.running]="playing()" [class.done]="m.finished">
              <i></i>{{ m.finished ? 'Full time' : 'Live · ' + m.minute + "'" }}</span>
            <div class="score">{{ m.homeGoals }}<span>-</span>{{ m.awayGoals }}</div>
            @if (wentToPens(m)) { <div class="pens">{{ m.pensHome }}–{{ m.pensAway }} on penalties</div> }
            <div class="where">{{ m.fixture.competition ?? state.info()?.competition }}@if (m.fixture.stage) { <span> · {{ m.fixture.stage }}</span> } @else if (m.fixture.round) { <span> · MD{{ m.fixture.round }}</span> } · {{ m.fixture.home }}</div>
            <div class="possession" [title]="'Possession ' + m.stats.homePossession + '%'">
              <i [style.width.%]="m.stats.homePossession"></i>
            </div>
            <small class="muted">{{ m.stats.homePossession }}% · {{ (100 - m.stats.homePossession).toFixed(1) }}% possession</small>
          </div>
          <div class="side away">
            <fl-crest kind="clubs" [id]="m.fixture.awayId" [name]="m.fixture.away" style="--crest-size: 54px" />
            <div class="who">
              <b>{{ m.fixture.away }}</b>
              <small>{{ scorersFor(m, false) }}</small>
            </div>
          </div>
        </section>

        <!-- what has happened -->
        <section class="panel feed-panel rule-loss">
          <div class="panel-head"><h2 class="title">Timeline</h2></div>
          <div class="feed">
            @for (f of reversed(m); track $index) {
              <div class="line" [class.big]="f.kind === 'goal'">
                <span class="min">{{ f.minute }}'</span>
                <i class="mark" [class]="f.kind" [class.away]="f.home === false"></i>
                <div class="what">
                  <b>{{ headline(f) }}</b>
                  <small>{{ f.text }}</small>
                </div>
              </div>
            } @empty { <p class="empty-state">Not under way yet.</p> }
          </div>
        </section>

        <!-- how it is going -->
        <section class="panel stats-panel rule-accent">
          <div class="panel-head">
            <h2 class="title">{{ code(m.fixture.home) }}</h2><span class="spacer"></span>
            <h2 class="title">Stats</h2><span class="spacer"></span>
            <h2 class="title">{{ code(m.fixture.away) }}</h2>
          </div>
          <div class="stats">
            <div class="stat">
              <b>{{ m.stats.homePossession }}%</b>
              <span class="label">Possession</span>
              <b class="right">{{ (100 - m.stats.homePossession).toFixed(0) }}%</b>
              <div class="pair"><i class="h" [style.width.%]="m.stats.homePossession"></i><i class="a" [style.width.%]="100 - m.stats.homePossession"></i></div>
            </div>
            @for (s of stats(); track s.label) {
              <div class="stat">
                <b>{{ s.home }}</b>
                <span class="label">{{ s.label }}</span>
                <b class="right">{{ s.away }}</b>
                <div class="pair"><i class="h" [style.width.%]="s.share"></i><i class="a" [style.width.%]="100 - s.share"></i></div>
              </div>
            }
          </div>

          <div class="ins-head"><h3 class="section">Instructions</h3><span class="spacer"></span>
            <button class="ins-open" (click)="openInstructions()"><kbd>View</kbd>change</button></div>
          <div class="ins">
            @for (k of quickKeys; track k) {
              <div><span class="label">{{ titles[k] }}</span><b>{{ choices[k][m.instructions[k]] }}</b></div>
            }
          </div>
          <p class="note">A change plays from the next minute.</p>
        </section>

        <!-- your eleven -->
        <section class="panel team-panel rule-good">
          <div class="panel-head"><h2 class="title">Your team<span class="sub">{{ m.yoursIsHome ? m.fixture.home : m.fixture.away }}</span></h2></div>
          <div class="team" data-pad-list>
            @for (p of onPitch(); track p.playerId; let i = $index) {
              <button class="man" [class.hurt]="p.injured" data-pad-row [attr.data-man]="i" (keydown)="listKey($event)"
                      (click)="takeOff(p)" [disabled]="m.finished">
                <span class="pos">{{ p.position }}</span>
                <b class="name">{{ p.name }}</b>
                <span class="tags">
                  @if (p.goals) { <i class="g">G{{ p.goals > 1 ? p.goals : '' }}</i> }
                  @if (p.assists) { <i class="a">A{{ p.assists > 1 ? p.assists : '' }}</i> }
                  @if (p.yellow) { <i class="yc">YC</i> } @if (p.red) { <i class="rc">RC</i> }
                  @if (p.injured) { <i class="inj">INJ</i> }
                </span>
                <span class="fit" [class]="fitBand(p.fitness)">{{ p.fitness }}%</span>
              </button>
            } @empty { <p class="empty-state">No line-up yet.</p> }
          </div>
          @if (gone().length) {
            <h3 class="section">Came off</h3>
            <div class="team">
              @for (p of gone(); track p.playerId) {
                <div class="man off"><span class="pos">{{ p.position }}</span><b class="name">{{ p.name }}</b>
                  <span class="tags"></span><span class="fit">{{ p.minuteOff }}'</span></div>
              }
            </div>
          }
        </section>

        <!-- changes -->
        <section class="panel subs-panel rule-info">
          <div class="panel-head">
            <h2 class="title">Changes</h2><span class="spacer"></span>
            <span class="chip" [class.good]="m.subsLeft > 0" [class.bad]="m.subsLeft === 0">{{ m.subsLeft }} left</span>
          </div>
          @if (madeSubs(m).length) {
            <div class="made">
              @for (f of madeSubs(m); track $index) {
                <div class="swap"><span class="min">{{ f.minute }}'</span>{{ f.text }}</div>
              }
            </div>
          }
          @if (!madeSubs(m).length) { <p class="empty-state">None yet.</p> }
          <p class="hint-line">{{ m.finished ? 'Full time.' : m.subsLeft === 0 ? 'No changes left.' : 'A on a man in your team takes him off and chooses who comes on.' }}</p>        </section>

        <section class="panel controls">
          @if (m.finished) {
            <b class="result">Full time: {{ m.fixture.home }} {{ m.homeGoals }}–{{ m.awayGoals }} {{ m.fixture.away }}@if (wentToPens(m)) { , {{ m.pensHome }}–{{ m.pensAway }} on penalties }</b>
            <button matButton="filled" (click)="finish()" [disabled]="busy()">Confirm the result (X)</button>
          } @else {
            <button matButton="filled" (click)="toggle()" [disabled]="busy()">{{ playing() ? 'Pause' : m.minute === 0 ? 'Kick off (X)' : 'Play (X)' }}</button>
            <button matButton="tonal" (click)="skip()" [disabled]="busy()">
              {{ m.minute < 45 ? 'Skip to half-time (Y)' : 'Skip to the end (Y)' }}</button>
            <div class="speeds">
              @for (s of speeds; track s.label) {
                <button [class.on]="speed() === $index" (click)="speed.set($index)">{{ s.label }}</button>
              }
            </div>
            @if (m.stopped === 'half-time') { <span class="stopped">Half-time — make your changes, then play on.</span> }
            <span class="muted small">LT / RT speed</span>
            <button matButton (click)="leave()">Leave it for now (B)</button>
          }
        </section>
      </div>
    } @else {
      <p class="muted">Loading the match…</p>
    }
  `,
  styles: `
    .match { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); grid-template-rows: auto minmax(0, 1fr) auto;
      gap: 14px; height: 100%; min-height: 0; }
    .spacer { flex: 1; }
    .board { grid-column: 1 / -1; display: flex; flex-direction: row; align-items: center; justify-content: center; gap: 32px;
      padding: 16px 26px; border: 1px solid var(--line); border-radius: var(--radius); overflow: hidden;
      background: linear-gradient(100deg, #3d2016 0%, #1b2450 46%, #123528 100%); }
    .board .side { display: flex; align-items: center; gap: 14px; flex: 1; justify-content: flex-end; }
    .board .side.away { justify-content: flex-start; }
    .board .who b { display: block; font: 700 28px/1 var(--heading); letter-spacing: .02em; }
    .board .who small { display: block; margin-top: 3px; font-size: 11.5px; color: var(--muted); }
    .board .side.away .who { text-align: left; }
    .board .side:not(.away) .who { text-align: right; }
    .middle { display: flex; flex-direction: column; align-items: center; gap: 3px; min-width: 210px; }
    .live { display: inline-flex; align-items: center; gap: 6px; padding: 3px 10px; border-radius: 4px; background: var(--panel-3);
      color: var(--muted); font: 600 10px var(--body-font); text-transform: uppercase; letter-spacing: .12em; }
    .live i { width: 7px; height: 7px; border-radius: 50%; background: currentColor; }
    .live.running { background: var(--loss); color: #fff; }
    .live.done { background: var(--panel-3); color: var(--muted); }
    .score { padding: 2px 22px; border-radius: 6px; background: rgba(5, 8, 22, .72);
      font: 700 52px/1.05 var(--heading); letter-spacing: .02em; }
    .score span { margin: 0 8px; color: var(--muted); }
    .pens { margin-top: 4px; font-size: 12px; letter-spacing: .04em; text-transform: uppercase; color: var(--accent); }
    .where { font: 600 10px var(--body-font); text-transform: uppercase; letter-spacing: .1em; color: var(--muted); }
    .possession { width: 170px; height: 5px; border-radius: 3px; background: var(--danger); overflow: hidden; margin-top: 4px; }
    .possession i { display: block; height: 100%; background: var(--accent); }
    .feed-panel, .stats-panel, .team-panel, .subs-panel { min-height: 0; overflow: auto; display: flex; flex-direction: column; }

    /* the timeline */
    .feed { overflow: auto; min-height: 0; }
    .line { display: grid; grid-template-columns: 32px 12px 1fr; gap: 9px; align-items: start; padding: 8px 2px;
      border-bottom: 1px solid var(--line); }
    .line .min { font: 600 13px var(--body-font); color: var(--text); font-variant-numeric: tabular-nums; }
    .line .mark { width: 11px; height: 11px; margin-top: 3px; border-radius: 2px; background: var(--info); }
    .line .mark.goal { background: var(--good); border-radius: 50%; }
    .line .mark.goal.away { background: var(--loss); }
    .line .mark.yellow { background: var(--accent); }
    .line .mark.red { background: var(--loss); }
    .line .mark.injury { background: var(--warning); }
    .line .what b { display: block; font-size: 12.5px; font-weight: 600; }
    .line .what small { display: block; margin-top: 1px; font-size: 11.5px; color: var(--muted); line-height: 1.35; }
    .line.big .what b { color: var(--accent); }

    /* the stats */
    .stats { display: flex; flex-direction: column; gap: 10px; }
    .stat { display: grid; grid-template-columns: auto 1fr auto; gap: 2px 8px; align-items: baseline; }
    .stat b { font: 600 13px var(--body-font); font-variant-numeric: tabular-nums; }
    .stat b.right { text-align: right; }
    .stat .label { text-align: center; font-size: 11px; color: var(--muted); text-transform: uppercase; letter-spacing: .05em; }
    .stat .pair { grid-column: 1 / -1; display: flex; gap: 3px; height: 5px; }
    .stat .pair i { display: block; height: 100%; border-radius: 2px; }
    .stat .pair .h { background: var(--accent); }
    .stat .pair .a { background: var(--good); margin-left: auto; }

    /* your eleven */
    .team { display: flex; flex-direction: column; }
    .man { width: 100%; font: inherit; color: inherit; text-align: left; background: none; border: 1px solid transparent; border-radius: 8px; cursor: pointer; }
    .man:focus { outline: none; border-color: var(--accent); background: rgba(245, 184, 61, .1); }
    .man:disabled { cursor: default; }
    .ins-head { display: flex; align-items: center; }
    .ins-open { border: 0; background: none; color: var(--muted); font: 600 12px var(--body-font); cursor: pointer; }
    .ins-open kbd { font: 700 10px var(--body-font); padding: 2px 6px; border-radius: 5px; background: #2a3247; color: var(--text); margin-right: 5px; }
    .ins { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 8px; }
    .ins div { padding: 8px 10px; border-radius: 10px; background: var(--inset, rgba(0, 0, 0, .25)); display: flex; flex-direction: column; gap: 2px; }
    .ins .label { font: 600 9.5px var(--body-font); letter-spacing: .12em; text-transform: uppercase; color: var(--faint); }
    .ins b { font: 700 15px var(--heading); color: var(--accent); }
    .man { display: grid; grid-template-columns: 38px 1fr auto auto; gap: 8px; align-items: center; padding: 6px 4px;
      border-bottom: 1px solid var(--line); }
    .man .pos { font: 600 10.5px var(--body-font); text-transform: uppercase; letter-spacing: .06em; color: var(--faint); }
    .man .name { font-size: 12.5px; font-weight: 600; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .man .tags { display: flex; gap: 3px; }
    .man .tags i { font: 600 9px var(--body-font); font-style: normal; padding: 1px 4px; border-radius: 3px; }
    .man .tags .g { background: var(--good); color: #06230f; }
    .man .tags .a { background: var(--info); color: #061225; }
    .man .tags .yc { background: var(--accent); color: var(--accent-ink); }
    .man .tags .rc, .man .tags .inj { background: var(--loss); color: #fff; }
    .man .fit { min-width: 40px; text-align: center; padding: 1px 6px; border-radius: 4px; font: 600 11.5px var(--body-font);
      background: var(--panel-3); color: var(--muted); }
    .man .fit.ok { background: var(--good-soft); color: var(--good); }
    .man .fit.low { background: var(--warning-soft); color: var(--warning); }
    .man .fit.out { background: var(--danger-soft); color: var(--loss); }
    .man.off { opacity: .55; }
    .man.hurt .name { color: var(--loss); }

    /* substitutions */
    .made { display: flex; flex-direction: column; gap: 3px; margin-bottom: 10px; }
    .swap { display: flex; gap: 8px; padding: 5px 9px; border-radius: 5px; background: var(--panel-2); font-size: 11.5px; color: var(--muted); }
    .swap .min { font-weight: 700; color: var(--text); }
    .two-cols { display: grid; grid-template-columns: 1fr 1fr; gap: 10px; }
    .two-cols .section { margin-top: 0; }
    .pick { display: flex; align-items: center; justify-content: space-between; gap: 6px; width: 100%; margin-bottom: 3px;
      padding: 6px 8px; border: 1px solid var(--line); border-radius: 6px; background: var(--panel-2); color: var(--text);
      text-align: left; font: inherit; cursor: pointer; }
    .pick b { font-size: 12px; font-weight: 600; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .pick .pos, .pick .fit { font-size: 10.5px; color: var(--muted); flex: none; }
    .pick:not(:disabled):hover { border-color: var(--accent-line); }
    .pick:disabled { opacity: .5; cursor: default; }
    .pick.off.on { border-color: var(--loss); background: var(--danger-soft); }
    .pick.hurt b { color: var(--loss); }
    .hint-line { margin: 10px 0 0; font-size: 11.5px; color: var(--faint); }
    .section { font: 700 13px var(--heading); text-transform: uppercase; letter-spacing: .05em; color: var(--muted); margin: 14px 0 4px;
      display: flex; justify-content: space-between; align-items: baseline; }
    .section .hint { font: 400 11px var(--body, inherit); text-transform: none; letter-spacing: 0; }
    .players { display: flex; flex-direction: column; gap: 2px; }
    .player { display: grid; grid-template-columns: 40px 1fr auto; gap: 8px; align-items: center; padding: 5px 8px; border: 0; border-radius: 7px;
      background: var(--panel-2); color: var(--text); text-align: left; font: inherit; font-size: 13px; cursor: pointer; }
    .player:disabled { cursor: default; opacity: .55; }
    .player:not(:disabled):hover { background: var(--hover); }
    .player.selected { box-shadow: inset 0 0 0 2px var(--accent); }
    .player.hurt { color: var(--danger); }
    .player.out { opacity: .5; cursor: default; }
    .player .pos { color: var(--muted); font-size: 11px; }
    .player .name { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .player .fit { color: var(--muted); font-size: 12px; }
    .player .fit.tired { color: var(--warning); }
    .tag { margin-left: 4px; font-size: 11px; }
    .controls { grid-column: 1 / -1; display: flex; flex-direction: row; align-items: center; gap: 12px; padding: 12px 16px; }
    .controls .result { font: 700 16px var(--heading); margin-right: auto; }
    .speeds { display: flex; gap: 2px; margin-left: auto; }
    .speeds button { padding: 5px 10px; border: 0; border-radius: 6px; background: var(--panel-2); color: var(--muted); font: inherit; font-size: 12px; cursor: pointer; }
    .speeds button.on { background: var(--accent); color: #0b0e13; font-weight: 700; }
    .stopped { color: var(--warning); font-size: 13px; }
    .choice { margin-bottom: 8px; }
    .choice .label { display: flex; justify-content: space-between; gap: 8px; font-size: 11px; text-transform: uppercase;
      letter-spacing: .05em; color: var(--muted); margin-bottom: 3px; }
    .choice .label em { font-style: normal; color: var(--accent); text-transform: none; letter-spacing: 0; }
    .segments { display: flex; gap: 2px; }
    .segments button { flex: 1; padding: 5px 2px; border: 0; border-radius: 6px; background: var(--panel-2); color: var(--muted);
      font: inherit; font-size: 11px; cursor: pointer; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .segments button.on { background: var(--accent); color: #0b0e13; font-weight: 700; }
  `,
})
export class MatchPage extends CareerPage implements OnDestroy {
  protected readonly wentToPens = wentToPens;
  private readonly router = inject(Router);

  /** The match to watch, from ?fixture=. */
  readonly fixture = input<string | undefined>();


  /**
   * Who scored for a side, as the scoreboard writes it under the club's name. The live view
   * keeps no goal list of its own, so it is read back out of the commentary.
   */
  protected scorersFor(m: LiveView, home: boolean): string {
    const goals = m.feed.filter(f => f.kind === 'goal' && f.home === home);
    if (goals.length === 0) return '';
    return goals.map(g => `${scorerName(g.text)} ${g.minute}'`).join(', ');
  }

  private readonly dialog = inject(MatDialog);
  protected override readonly hints = 'A Take him off · X Play / Pause · Y Skip · View Instructions · LT / RT Speed · B Leave it';
  protected override readonly hasSecondary = true;
  protected override readonly hasThird = true;
  protected readonly listKey = listKey;

  protected readonly live = signal<LiveView | null>(null);
  protected readonly playing = signal(false);
  protected readonly busy = signal(false);
  protected readonly speed = signal(1);
  protected readonly speeds = SPEEDS;
  protected readonly choices = INSTRUCTION_CHOICES;
  protected readonly quickKeys: InstructionKey[] = ['mentality', 'pressing', 'line'];
  protected readonly titles: Record<InstructionKey, string> = {
    mentality: 'Mentality', pressing: 'Pressing', line: 'Defensive line', tempo: 'Tempo', width: 'Width', passing: 'Passing',
  };

  private timer: ReturnType<typeof setTimeout> | null = null;

  /** The feed newest first, which is how a timeline is read. */
  protected reversed(m: LiveView) {
    return [...m.feed].reverse();
  }

  /** The changes already made, for the list above the two columns. */
  protected madeSubs(m: LiveView) {
    return m.feed.filter(f => f.kind === 'sub');
  }

  /** A short title for a line of commentary: its kind, said as a heading. */
  protected headline(f: { kind: string; home: boolean | null; text: string; minute: number }) {
    const live = this.live();
    const side = f.home === null || !live ? '' : f.home ? live.fixture.home : live.fixture.away;
    switch (f.kind) {
      case 'goal': return side ? `Goal · ${side}` : 'Goal';
      case 'yellow': return 'Yellow card';
      case 'red': return 'Red card';
      case 'injury': return 'Injury';
      case 'sub': return 'Substitution';
      case 'chance': return 'Chance';
      default: return f.minute === 0 ? 'Kick-off' : side || 'Match';
    }
  }

  /** The three letters a scoreboard uses for a club. */
  protected code(name: string): string {
    const words = name.replace(/[^\p{L}\p{N} ]/gu, ' ').split(' ').filter(w => w.length > 1);
    return (words.length >= 3 ? words.slice(0, 3).map(w => w[0]).join('')
      : words.length === 2 ? words[0].slice(0, 2) + words[1][0]
      : name.slice(0, 3)).toUpperCase();
  }

  /** Which band a fitness reading is in, so the number carries its own warning. */
  protected fitBand(fitness: number): string {
    return fitness >= 80 ? 'ok' : fitness >= 65 ? 'low' : 'out';
  }

  protected readonly onPitch = computed(() => this.live()?.pitch.filter(p => p.onPitch) ?? []);
  protected readonly gone = computed(() => this.live()?.pitch.filter(p => !p.onPitch) ?? []);

  /** The two sides' numbers, each with how much of the pair is the home side's. */
  protected readonly stats = computed(() => {
    const s = this.live()?.stats;
    if (!s) return [];
    const rows: { label: string; home: number | string; away: number | string }[] = [
      { label: 'Shots', home: s.homeShots, away: s.awayShots },
      { label: 'On target', home: s.homeOnTarget, away: s.awayOnTarget },
      { label: 'Expected goals', home: s.homeXg.toFixed(2), away: s.awayXg.toFixed(2) },
      { label: 'Corners', home: s.homeCorners, away: s.awayCorners },
      { label: 'Fouls', home: s.homeFouls, away: s.awayFouls },
    ];
    return rows.map(r => {
      const h = Number(r.home);
      const a = Number(r.away);
      return { ...r, share: h + a > 0 ? (h / (h + a)) * 100 : 50 };
    });
  });

  protected icon(kind: string) {
    return ICONS[kind] ?? '•';
  }

  private id(): number | null {
    const id = Number(this.fixture());
    return Number.isFinite(id) && id > 0 ? id : null;
  }

  protected async load() {
    const id = this.id();
    if (id === null) {
      await this.router.navigateByUrl('/fixtures');
      return;
    }
    this.live.set(await this.api.live(id));
    padFocus('.team [data-man]:not(:disabled)');
  }

  override ngOnDestroy() {
    this.stop();
    super.ngOnDestroy();
  }

  // ---- the clock ----

  protected toggle() {
    if (this.playing()) this.stop();
    else this.run();
  }

  protected override primary() {
    if (this.live()?.finished) void this.finish();
    else this.toggle();
  }

  protected override secondary() {
    void this.skip();
  }

  private stop() {
    this.playing.set(false);
    if (this.timer !== null) clearTimeout(this.timer);
    this.timer = null;
  }

  private run() {
    this.playing.set(true);
    const tick = async () => {
      if (!this.playing()) return;
      const m = await this.step(1);
      // a break — either half-time — and the end are where the match waits for you
      if (!m || m.finished || m.stopped) {
        this.stop();
        return;
      }
      this.timer = setTimeout(() => void tick(), SPEEDS[this.speed()].ms);
    };
    void tick();
  }

  /** Plays on; a break is passed over when the clock is already standing in it. */
  private async step(minutes: number): Promise<LiveView | null> {
    const id = this.id();
    if (id === null) return null;
    const before = this.live();
    let m: LiveView;
    try {
      m = await this.api.advance(id, minutes);
    } catch (e) {
      this.notify.error(e);
      this.stop();
      return null;
    }
    this.live.set(m);
    // standing still at the break means the second half has to be asked for again
    if (before && m.minute === before.minute && m.stopped) return { ...m, stopped: null };
    return m;
  }

  protected async skip() {
    this.stop();
    this.busy.set(true);
    await this.step(90);
    this.busy.set(false);
  }

  // ---- changes ----

  /** A on a man of yours: the clock stops, and the popup asks who comes on for him. */
  protected async takeOff(p: LivePlayer) {
    const m = this.live();
    const id = this.id();
    if (!m || id === null || m.finished) return;
    if (m.subsLeft === 0) {
      this.notify.info('No changes left');
      return;
    }
    this.stop();
    const ref = openCareerDialog<SubDialog, SubData, number | undefined>(this.dialog, SubDialog,
      { off: p, bench: m.bench, subsLeft: m.subsLeft, minute: m.minute }, { width: 'min(940px, 94vw)', autoFocus: false, maxHeight: '90vh' });
    const on = await firstValue(ref.afterClosed());
    if (on !== undefined) await this.notify.guard(async () => this.live.set(await this.api.liveSub(id, p.playerId, on)));
    padFocus('.team [data-man]:not(:disabled)', { take: true });
  }

  /** View: the instructions, one row each; every change plays from the next minute. */
  protected async openInstructions() {
    const m = this.live();
    if (!m) return;
    const ref = openCareerDialog<InstructionsDialog, InstructionsData, void>(this.dialog, InstructionsDialog,
      { instructions: m.instructions, set: (k, v) => void this.setInstruction(k, v) }, { width: 'min(720px, 92vw)', autoFocus: false });
    await firstValue(ref.afterClosed());
    padFocus('.team [data-man]:not(:disabled)', { take: true });
  }

  protected override third() {
    void this.openInstructions();
  }

  /** LT / RT: the clock's speed. */
  protected override tabStep(step: number): boolean {
    this.speed.set(Math.max(0, Math.min(SPEEDS.length - 1, this.speed() + step)));
    return true;
  }

  /** B: leave it for now, unless a popup of its own is open (that one closes instead). */
  @HostListener('document:keydown.escape')
  protected onEscape() {
    if (this.dialog.openDialogs.length) return;
    void this.leave();
  }

  protected async setInstruction(key: InstructionKey, value: number) {
    const m = this.live();
    if (!m) return;
    const instructions = { ...m.instructions, [key]: value };
    this.live.set({ ...m, instructions });
    // the country's match changes the country's instructions, not the club's
    const nation = this.state.info()?.nationTeamId ?? null;
    const side = nation !== null && (m.fixture.homeId === nation || m.fixture.awayId === nation) ? 'nation' : 'club';
    await this.notify.guard(() => this.api.setInstructions(instructions, side));
  }

  // ---- leaving ----

  protected async finish() {
    const id = this.id();
    if (id === null) return;
    this.busy.set(true);
    const done = await this.notify.guard(() => this.api.finishLive(id));
    this.busy.set(false);
    if (!done) return;

    // away first, so this screen isn't reloaded for a match that has just been played
    await this.router.navigate(['/fixtures'], { queryParams: { fixture: id } });
    await this.state.changed();
  }

  protected async leave() {
    this.stop();
    await this.router.navigateByUrl('/fixtures');
  }
}
