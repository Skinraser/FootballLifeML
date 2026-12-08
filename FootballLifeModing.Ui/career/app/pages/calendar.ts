import { Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { Router } from '@angular/router';
import { Crest } from '@ui/shared/crest';
import { day, outcome, score } from '../core/format';
import { CupDate, Fixture, Message } from '../core/models';
import { CareerPage } from '../shared/career-page';
import { confirm } from '../shared/dialogs';
import { padFocus } from '../shared/pad-list';

interface KeyDate {
  label: string;
  kind: 'window' | 'season' | 'growth' | 'contract' | 'cup';
  /** A cup round you are still to be drawn in carries its cup's logo. */
  badgeKind?: 'competitions' | 'cups';
  badgeId?: number;
}

interface Cell {
  iso: string;
  day: number;
  inMonth: boolean;
  today: boolean;
  past: boolean;
  /** A day a run to a day is still to go through, and the day it is heading for. */
  pending: boolean;
  target: boolean;
  window: boolean;
  /** Your matches that day: the league one, and a cup tie or a European night. */
  matches: Fixture[];
  league: number;
  messages: number;
  keys: KeyDate[];
}

const WEEKDAYS = ['Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat', 'Sun'];

function iso(d: Date) {
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
}

/** The transfer windows as the engine has them (SeasonCalendar.Window): June to 1 September, and January. */
function inWindow(d: Date) {
  const m = d.getMonth() + 1;
  return m === 6 || m === 7 || m === 8 || (m === 9 && d.getDate() === 1) || m === 1;
}

/**
 * The days the career does something on its own. Your season opens and ends with your league's
 * year: 1 July to 30 June, or 1 January to 31 December in a calendar-year country, whose contracts
 * run to the end of December. The windows and the growth go by the career's year for everybody.
 */
function keyDates(d: Date, calendarYear: boolean): KeyDate[] {
  const m = d.getMonth() + 1, n = d.getDate();
  const keys: KeyDate[] = [];
  const [opens, ends] = calendarYear ? [[1, 1], [12, 31]] : [[7, 1], [6, 30]];
  if (m === opens[0] && n === opens[1]) keys.push({ label: 'Season starts', kind: 'season' });
  if (m === 6 && n === 1) keys.push({ label: 'Summer window opens', kind: 'window' });
  if (m === 9 && n === 2) keys.push({ label: 'Summer window closed', kind: 'window' });
  if (m === 1 && n === 1) keys.push({ label: 'January window opens', kind: 'window' }, { label: 'Mid-season growth', kind: 'growth' });
  if (m === 2 && n === 1) keys.push({ label: 'January window closed', kind: 'window' });
  if (m === ends[0] && n === ends[1]) keys.push({ label: 'Season ends · contracts run out', kind: 'contract' });
  if (m === 6 && n === 30) keys.push({ label: 'Growth and retirements', kind: 'growth' });
  return keys;
}

/** The transfer windows the engine keeps (SeasonCalendar.Window), around a year. */
function windowsAround(year: number) {
  return [year - 1, year, year + 1].flatMap(y => [
    { name: 'Winter', from: new Date(y, 0, 1), to: new Date(y, 1, 1) },
    { name: 'Summer', from: new Date(y, 5, 1), to: new Date(y, 8, 1) },
  ]);
}

/**
 * The season as a calendar: a month at a time (LT / RT), your matches with their results, the
 * transfer windows, the dates the career acts on its own, and what reached your inbox. A day opens
 * on the right; a match opens on Fixtures.
 */
@Component({
  selector: 'fl-calendar',
  imports: [MatButtonModule, Crest],
  template: `
    <div class="calendar-screen">
      <section class="panel month">
        <div class="month-head">
          <button class="ib" tabindex="-1" (click)="step(-1)" [disabled]="!canStep(-1)" aria-label="Previous month">‹</button>
          <h1 class="month-name">{{ monthName() }}</h1>
          <button class="ib" tabindex="-1" (click)="step(1)" [disabled]="!canStep(1)" aria-label="Next month">›</button>
          <button class="today-btn" tabindex="-1" (click)="goToday()">Today (Y)</button>
          <span class="spacer"></span>
          <span class="muted summary">{{ summary() }}</span>
          @for (l of legend; track l.k) {
            <span class="leg"><i [style.background]="l.c"></i>{{ l.k }}</span>
          }
        </div>
        <div class="weekdays">@for (w of weekdays; track w) { <span>{{ w }}</span> }</div>
        <div class="grid">
          @for (c of cells(); track c.iso) {
            <button class="day" [class.out]="!c.inMonth" [class.today]="c.today" [class.past]="c.past" [class.pending]="c.pending"
                    [class.target]="c.target" [class.window]="c.window" [class.selected]="c.iso === selected()"
                    (focus)="selected.set(c.iso)" (click)="selected.set(c.iso)" (keydown.enter)="openDay(c); $event.preventDefault()"
                    [attr.data-day]="c.iso" [attr.aria-pressed]="c.iso === selected()" [attr.aria-label]="c.iso">
              <span class="day-top">
                <span class="num">{{ c.day }}</span>
                @if (c.today) { <span class="today-chip">TODAY</span> }
                @else if (c.messages) { <span class="dot">{{ c.messages }}</span> }
              </span>
              @for (m of c.matches; track m.id) {
                <span class="ev" [class]="'ev ' + (outcome(m) || 'next') + (national(m) ? ' nat' : '')" [style.--comp]="compColour(m)" [title]="title(m)">
                  <span class="comp">
                    <fl-crest class="cbadge" [kind]="m.badgeKind ?? 'competitions'" [id]="m.badgeId" [name]="m.competition ?? 'League'" />
                    <span class="cn">{{ m.competition ?? 'League' }}</span>
                  </span>
                  <span class="vs">
                    <fl-crest class="badge" kind="clubs" [id]="opponentId(m)" [name]="opponent(m)" />
                    <span class="t">{{ opponent(m) }}</span>
                    <span class="s">{{ m.homeGoals === null ? (home(m) ? 'H' : 'A') : yourScore(m) }}</span>
                  </span>
                </span>
              }
              @for (k of c.keys; track k.label) {
                <span class="ev key" [class]="'ev key ' + k.kind" [title]="k.label">
                  @if (k.badgeId) { <fl-crest class="cbadge" [kind]="k.badgeKind ?? 'cups'" [id]="k.badgeId" [name]="k.label" /> }
                  <span class="kl">{{ k.label }}</span>
                </span>
              }
              @if (!c.matches.length && !c.keys.length && c.league) { <span class="league">{{ c.league }} matches</span> }
            </button>
          }
        </div>
      </section>

      <div class="side-col">
        <section class="panel sel">
          @if (detail(); as d) {
            <div class="k gold">{{ d.weekday }}, {{ d.label }}</div>

            @if (canRunTo(d.cell.iso)) {
              <div class="run-to">
                <button matButton="filled" [disabled]="state.busy()" (click)="runTo(d.cell.iso)">
                  {{ state.simulatingTo() ? 'Simulating… ' + progress() : state.busy() ? 'Working…' : 'Simulate until this day (X)' }}
                </button>
                <span class="muted small">Your matches before it are played for you; it stops on this day, with your match on it left to play. It stops early for anything that needs you.</span>
              </div>
            }

            @for (m of d.cell.matches; track m.id) {
              <div class="box event" [style.--rule]="compColour(m)">
                <span class="rule"></span>
                <div class="body">
                  <div class="kind comp-line">
                    <fl-crest [kind]="m.badgeKind ?? 'competitions'" [id]="m.badgeId" [name]="m.competition ?? 'League'" style="--crest-size: 18px" />
                    @if (teamName(m); as team) { <b>{{ team }}</b><span>·</span> }
                    <b>{{ m.competition ?? 'League' }}</b><span>· {{ kindName(m) }} · {{ home(m) ? 'home' : 'away' }}</span>
                  </div>
                  <div class="title">{{ m.home }} {{ m.homeGoals === null ? 'v' : score(m) }} {{ m.away }}</div>
                  <div class="sub">{{ where(m) }}@if (m.playedBy) { <span> · {{ m.playedBy === 'sim' ? 'simulated' : 'played in FL26' }}</span> }</div>
                  @if (m.id > 0) {
                    <button matButton (click)="openMatch(m)">{{ m.homeGoals === null ? 'Go to the match' : 'Match report' }}</button>
                  }
                </div>
              </div>
            }

            @for (k of d.cell.keys; track k.label) {
              <div class="box event" [style.--rule]="keyColour(k.kind)">
                <span class="rule"></span>
                <div class="body"><div class="kind">Career · the season turns</div><div class="title">{{ k.label }}</div></div>
              </div>
            }

            @for (msg of d.messages; track msg.id) {
              <div class="box event" [style.--rule]="'var(--purple)'">
                <span class="rule"></span>
                <div class="body"><div class="kind">Inbox · {{ msg.kind }}</div><div class="title">{{ msg.subject }}</div><div class="sub">{{ msg.body }}</div></div>
              </div>
            }

            @if (d.others.length) {
              <div class="box others">
                <div class="kind">Around the league</div>
                <table class="plain">
                  @for (f of d.others; track f.id) {
                    <tr><td class="end">{{ f.home }}</td><td class="mid">{{ score(f) }}</td><td>{{ f.away }}</td></tr>
                  }
                </table>
              </div>
            }

            @if (!d.cell.matches.length && !d.cell.keys.length && !d.messages.length && !d.others.length) {
              <div class="box quiet">Nothing scheduled. The squad follows the week's training plan.</div>
            }
          }
        </section>

        <section class="panel windows">
          <div class="head-row"><span class="k">Transfer windows</span><span class="note">{{ windowNote() }}</span></div>
          <div class="bar">
            @for (b of bands(); track b.left) {
              <span class="band" [class.open]="b.open" [style.left.%]="b.left" [style.width.%]="b.width">{{ b.name }}</span>
            }
            <span class="now" [style.left.%]="nowPct()"></span>
          </div>
          <div class="months">@for (m of seasonMonths(); track m.k) { <span [class.on]="m.on">{{ m.k }}</span> }</div>
        </section>

        <section class="panel coming">
          <span class="k">Coming up</span>
          <div class="list">
            @for (u of upcoming(); track u.id) {
              <div class="up">
                <span class="when"><b>{{ u.d }}</b><small>{{ u.m }}</small></span>
                <fl-crest kind="clubs" [id]="u.crestId" [name]="u.t" style="--crest-size: 20px" />
                <span class="what"><b>{{ u.t }}</b>
                  <small class="comp-line"><fl-crest [kind]="u.badgeKind" [id]="u.badgeId" [name]="u.comp" style="--crest-size: 12px" />{{ u.s }}</small></span>
                <span class="tag" [style.--tag]="u.c">{{ u.tag }}</span>
              </div>
            } @empty {
              <p class="empty-state">Nothing left on the fixture list.</p>
            }
          </div>
        </section>
      </div>
    </div>
  `,
  styles: `
    .calendar-screen { display: grid; grid-template-columns: minmax(0, 1fr) 460px; gap: 18px; height: 100%; min-height: 560px; }
    .month { min-height: 0; display: flex; flex-direction: column; gap: 0; }
    .month-head { display: flex; align-items: center; gap: 12px; padding-bottom: 14px; flex-wrap: wrap; }
    .month-name { font: 700 32px/1 var(--heading); margin: 0; }
    .ib { width: 36px; height: 36px; border-radius: 10px; border: 1px solid var(--line); background: var(--panel-2); color: var(--text);
      font-size: 16px; cursor: pointer; }
    .ib:disabled { opacity: .35; cursor: default; }
    .today-btn { padding: 5px 12px; border-radius: 999px; border: 1px solid var(--line); background: transparent; color: var(--text);
      cursor: pointer; font: 600 12px var(--body-font); }
    .spacer { flex: 1; }
    .summary { font-size: 12px; }
    .leg { display: inline-flex; align-items: center; gap: 6px; font-size: 12px; color: var(--muted); }
    .leg i { width: 8px; height: 8px; border-radius: 2px; }
    .weekdays { display: grid; grid-template-columns: repeat(7, minmax(0, 1fr)); gap: 8px; padding-bottom: 8px; }
    .weekdays span { font: 600 10px var(--body-font); letter-spacing: .16em; text-transform: uppercase; color: var(--faint); padding-left: 10px; }
    .grid { flex: 1; min-height: 0; display: grid; grid-template-columns: repeat(7, minmax(0, 1fr)); grid-auto-rows: minmax(76px, 1fr); gap: 8px; }
    .day { text-align: left; font: inherit; color: var(--text); cursor: pointer; border-radius: 12px; padding: 8px 10px; min-height: 0; overflow: hidden;
      display: flex; flex-direction: column; gap: 5px; background: rgba(255, 255, 255, .025); border: 1px solid var(--line);
      transition: border-color .12s, background .12s, opacity .6s ease; }
    .day:hover { background: var(--hover); border-color: var(--line-strong); }
    .day.out { opacity: .4; }
    .day.past:not(.selected) { opacity: .55; }
    .day.window { box-shadow: inset 0 3px 0 rgba(139, 124, 255, .4); }
    .day.today { border-color: var(--accent-line); }
    .day.today .num, .day.selected .num { color: var(--accent); }
    .day.selected { background: var(--accent-soft); border-color: var(--accent); }
    .day.pending { border-style: dashed; border-color: var(--accent-line); }
    .day.target { border: 2px solid var(--accent); }
    .day-top { display: flex; justify-content: space-between; align-items: center; width: 100%; }
    .num { font: 700 16px var(--heading); font-variant-numeric: tabular-nums; color: var(--muted); }
    .today-chip { font: 700 9px var(--body-font); letter-spacing: .1em; padding: 2px 6px; border-radius: 5px; background: var(--accent-soft); color: var(--accent); }
    .dot { min-width: 16px; height: 16px; padding: 0 4px; border-radius: 8px; display: grid; place-items: center;
      font: 700 10px var(--body-font); background: var(--panel-2); color: var(--muted); }
    .ev { display: flex; flex-direction: column; gap: 2px; width: 100%; padding: 3px 6px 4px; border-radius: 7px; box-sizing: border-box;
      font: 600 11px var(--body-font); background: rgba(90, 169, 255, .14); color: #8CC4FF;
      border-left: 3px solid var(--comp, transparent); }
    .ev .comp { display: flex; align-items: center; gap: 4px; min-width: 0; font: 600 9.5px var(--body-font);
      letter-spacing: .02em; color: var(--comp, var(--muted)); }
    .ev .cn { white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .ev .cbadge { --crest-size: 11px; flex: none; }
    .ev .vs { display: flex; align-items: center; gap: 6px; min-width: 0; }
    .ev .badge { --crest-size: 12px; flex: none; }
    .ev .t { white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .ev .s { margin-left: auto; font: 700 12px var(--heading); font-variant-numeric: tabular-nums; }
    .ev.W { background: rgba(61, 217, 193, .13); color: #6FE6D3; }
    .ev.D { background: rgba(255, 255, 255, .07); color: var(--text); }
    .ev.L { background: rgba(255, 107, 122, .13); color: #FF8C97; }
    /* the country's matches carry a dotted edge, the club's a solid one */
    .ev.nat { border-left-style: dotted; box-shadow: inset 0 0 0 1px rgba(127, 209, 139, .35); }
    .ev.key { background: rgba(139, 124, 255, .14); color: #B3A8FF; flex-direction: row; align-items: center; gap: 4px; border-left: 0; }
    .ev.key .kl { white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .ev.key.window { background: var(--accent-soft); color: var(--accent); }
    .ev.key.contract { background: var(--danger-soft); color: var(--danger); }
    .ev.key.cup { background: rgba(245, 184, 61, .14); color: #F5B83D; }
    .league { font-size: 11px; color: var(--faint); }

    .side-col { display: flex; flex-direction: column; gap: 18px; min-height: 0; }
    .sel { gap: 12px; overflow-y: auto; flex: 1 1 auto; min-height: 120px; }
    .k { font: 600 11px var(--body-font); letter-spacing: .16em; text-transform: uppercase; color: var(--muted); }
    .k.gold { color: var(--accent); }
    .box { padding: 12px 14px; border-radius: 12px; background: rgba(255, 255, 255, .03); border: 1px solid var(--line); }
    .box.event { display: grid; grid-template-columns: 4px 1fr; gap: 12px; padding: 14px; }
    .box.event .rule { border-radius: 2px; background: var(--rule, var(--accent)); }
    .box .kind { font-size: 11px; color: var(--muted); }
    .comp-line { display: flex; align-items: center; gap: 6px; min-width: 0; }
    .comp-line b { color: var(--text); font-weight: 600; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .comp-line span { white-space: nowrap; }
    .up .what small.comp-line { gap: 5px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .box .title { font: 600 16px var(--body-font); margin-top: 4px; }
    .box .sub { font-size: 12px; color: var(--muted); margin-top: 3px; }
    .box.event button { margin-top: 8px; }
    .box.quiet { font-size: 13px; color: var(--muted); }
    .others table { width: 100%; margin-top: 6px; }
    .end { text-align: right; } .mid { text-align: center; font-weight: 700; width: 52px; }
    .run-to { display: flex; flex-direction: column; gap: 6px; padding: 12px; border-radius: 12px;
      background: var(--accent-soft); border: 1px solid var(--accent-line); }
    .small { font-size: 12px; }

    .windows { gap: 10px; flex: none; }
    .head-row { display: flex; justify-content: space-between; align-items: baseline; }
    .note { font-size: 12px; color: #B3A8FF; }
    .bar { position: relative; height: 34px; border-radius: 9px; background: rgba(255, 255, 255, .04); overflow: hidden; }
    .band { position: absolute; top: 0; bottom: 0; display: flex; align-items: center; justify-content: center; white-space: nowrap;
      font: 600 11px var(--body-font); color: var(--muted); background: rgba(255, 255, 255, .08); }
    .band.open { background: linear-gradient(180deg, #A79BFF, #7B6BF0); color: #120E2E; font-weight: 700; }
    .now { position: absolute; top: 0; bottom: 0; width: 2px; background: var(--accent); box-shadow: 0 0 8px var(--accent); }
    .months { display: grid; grid-template-columns: repeat(12, minmax(0, 1fr)); font-size: 10px; color: var(--faint); }
    .months .on { color: var(--accent); font-weight: 700; }

    .coming { gap: 6px; flex: 0 1 220px; min-height: 120px; }
    .coming .list { overflow-y: auto; display: flex; flex-direction: column; gap: 6px; margin-top: 4px; }
    .up { display: grid; grid-template-columns: 46px 22px minmax(0, 1fr) auto; gap: 12px; align-items: center;
      padding: 8px 10px; border-radius: 10px; background: rgba(255, 255, 255, .025); }
    .up .when { text-align: center; }
    .up .when b { display: block; font: 700 20px/1 var(--heading); font-variant-numeric: tabular-nums; }
    .up .when small { font-size: 10px; color: var(--muted); }
    .up .what { min-width: 0; }
    .up .what b { display: block; font: 600 13px var(--body-font); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .up .what small { display: block; font-size: 11px; color: var(--muted); margin-top: 2px; }
    .up .tag { font: 600 11px var(--body-font); padding: 3px 8px; border-radius: 6px; color: var(--tag); background: color-mix(in srgb, var(--tag) 16%, transparent); }
  `,
})
export class CalendarPage extends CareerPage {
  private readonly router = inject(Router);
  protected override readonly hints = 'A Open the match · X Simulate until this day · Y Today · ✥ Days · LT / RT Month';
  private readonly dialog = inject(MatDialog);
  protected override readonly hasSecondary = true;

  /** Y: back to today, the focus with it. */
  protected override secondary() {
    this.goToday();
    this.focusSelected();
  }

  /** X: run on to the focused day, after saying what it will play for you. */
  protected override primary() {
    const iso = this.selected();
    if (iso && this.canRunTo(iso)) void this.runTo(iso);
  }

  /** A on a day: its first match of yours, played or to come. */
  protected openDay(c: { matches: Fixture[] }) {
    const m = c.matches.find(f => f.id > 0 || f.id < -2_000_000_000);
    if (m) this.openMatch(m);
  }

  /**
   * Running on is not undone, so it asks first: how far, your matches on the way that are played
   * for you, and the one it stops on, left for you to play.
   */
  protected async runTo(iso: string) {
    if (this.state.busy() || !this.canRunTo(iso)) return;
    const t = this.today();
    const on = this.toPlay().filter(f => f.date > t && f.date < iso);
    const stop = this.toPlay().find(f => f.date === iso);
    const days = Math.round((Date.parse(iso) - Date.parse(t)) / 86_400_000);
    const what = (f: Fixture) => `${this.short(f.date)} ${this.opponent(f)} (${this.home(f) ? 'home' : 'away'})`;
    const text = [
      `${days} day${days === 1 ? '' : 's'}.`,
      on.length ? `Played for you on the way: ${on.map(what).join(', ')}.` : 'None of your matches is on the way.',
      stop ? `It stops on the day, with ${this.opponent(stop)} left for you to play.` : '',
      'It stops early for anything that needs you.',
    ].filter(x => x).join(' ');
    const label = new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { weekday: 'long', day: 'numeric', month: 'long' });
    if (await confirm(this.dialog, { title: `Simulate until ${label}?`, text, confirm: 'Simulate', cancel: 'Not now' })) {
      await this.state.simulateTo(iso);
    }
  }

  private short(iso: string) {
    return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { weekday: 'short', day: 'numeric' });
  }

  private focusSelected(take = true) {
    requestAnimationFrame(() => padFocus([`.grid [data-day="${this.selected()}"]`, '.grid .day:not(.out)'], { take }));
  }
  protected readonly weekdays = WEEKDAYS;
  protected readonly day = day;
  protected readonly score = score;
  protected readonly legend = [
    { k: 'League', c: '#5AA9FF' }, { k: 'Cup', c: '#F5B83D' }, { k: 'Continental', c: '#B07CFF' }, { k: 'Friendly', c: '#7FD18B' },
    { k: 'The season turns', c: '#8B7CFF' }, { k: 'Won / lost', c: '#3DD9C1' },
  ];

  protected readonly mine = signal<Fixture[]>([]);
  protected readonly all = signal<Fixture[]>([]);
  protected readonly messages = signal<Message[]>([]);
  /** The cup rounds you are in that haven't been drawn yet, so the day is still worth marking. */
  protected readonly cups = signal<CupDate[]>([]);
  /** The first of the month shown. */
  protected readonly month = signal(new Date(2026, 6, 1));
  protected readonly selected = signal<string>('');
  /**
   * The calendar is the manager's, not one team's: your club's matches and the country's you manage
   * beside it sit in one grid, whichever side the other screens are on.
   */
  private readonly clubTeam = computed(() => this.state.info()?.clubId ?? null);
  private readonly nationTeam = computed(() => this.state.info()?.nationTeamId ?? null);
  /** Both teams at once: the matches then say which of yours plays. */
  protected readonly both = computed(() => this.clubTeam() != null && this.nationTeam() != null);
  private readonly today = computed(() => this.state.info()?.date ?? '');

  private readonly toPlay = computed(() => this.mine().filter(f => f.homeGoals === null));

  /**
   * Whether your league plays its country's calendar year: its season is then named by one year
   * ("2026") rather than two ("2026/27"), and runs January to December.
   */
  protected readonly calendarYear = computed(() => /^\d{4}$/.test(this.state.info()?.season ?? ''));

  /** Your season's months: July to June, or January to December for a calendar-year league. */
  private readonly season = computed(() => {
    const label = this.state.info()?.season ?? '';
    if (this.calendarYear()) {
      const y = Number(label);
      return { first: new Date(y, 0, 1), last: new Date(y, 11, 1), end: new Date(y, 11, 31) };
    }
    const t = this.today();
    const y = t ? Number(t.slice(0, 4)) - (Number(t.slice(5, 7)) < 7 ? 1 : 0) : 2026;
    return { first: new Date(y, 6, 1), last: new Date(y + 1, 5, 1), end: new Date(y + 1, 5, 30) };
  });

  protected readonly monthName = computed(() => this.month().toLocaleDateString('en-GB', { month: 'long', year: 'numeric' }));

  /** Where a day falls along the season's bar, 0 on its first day and 100 on its last. */
  private pct(ms: number) {
    const { first, end } = this.season();
    const start = first.getTime(), stop = end.getTime();
    return Math.max(0, Math.min(100, ((ms - start) / (stop - start)) * 100));
  }

  /** The windows that fall in the season, each drawn across the part of it they cover. */
  private readonly windows = computed(() => {
    const { first, end } = this.season();
    return windowsAround(first.getFullYear()).filter(w => w.to > first && w.from <= end);
  });

  protected readonly bands = computed(() => {
    const t = this.today() ? Date.parse(this.today() + 'T12:00:00') : 0;
    return this.windows().map(b => ({
      name: b.name, left: this.pct(b.from.getTime()), width: this.pct(b.to.getTime()) - this.pct(b.from.getTime()),
      open: t >= b.from.getTime() && t <= b.to.getTime(),
    }));
  });

  protected readonly nowPct = computed(() => this.today() ? this.pct(Date.parse(this.today() + 'T12:00:00')) : 0);

  /** Open, and for how much longer; or shut, and how long until the next one opens. */
  protected readonly windowNote = computed(() => {
    const t = this.today();
    if (!t) return '';
    const now = Date.parse(t + 'T12:00:00');
    const days = (ms: number) => Math.max(0, Math.round((ms - now) / 86_400_000));
    const all = windowsAround(Number(t.slice(0, 4)));
    const open = all.find(w => now >= w.from.getTime() && now <= w.to.getTime());
    if (open) return `closes in ${days(open.to.getTime())} days`;
    const next = all.find(w => w.from.getTime() > now);
    return next ? `opens in ${days(next.from.getTime())} days` : 'closed';
  });

  protected readonly seasonMonths = computed(() => {
    const { first } = this.season();
    const shown = this.month();
    return Array.from({ length: 12 }, (_, i) => {
      const m = new Date(first.getFullYear(), first.getMonth() + i, 1);
      return {
        k: m.toLocaleDateString('en-GB', { month: 'short' }),
        on: m.getMonth() === shown.getMonth() && m.getFullYear() === shown.getFullYear(),
      };
    });
  });

  /** What is still to come: the next matches, and the next date the career turns on its own. */
  protected readonly upcoming = computed(() => {
    const t = this.today();
    const next = [...this.toPlay()].sort((a, b) => a.date.localeCompare(b.date)).slice(0, 8);
    return next.map(f => {
      const d = new Date(f.date + 'T12:00:00');
      return {
        id: f.id, d: d.getDate(), m: d.toLocaleDateString('en-GB', { month: 'short' }).toUpperCase(),
        crestId: this.opponentId(f),
        badgeKind: f.badgeKind ?? 'competitions', badgeId: f.badgeId, comp: f.competition ?? 'League',
        t: `${this.national(f) ? this.teamName(f) + ' v ' : ''}${this.opponent(f)} (${this.home(f) ? 'H' : 'A'})`,
        s: this.where(f), tag: t ? this.daysTo(f.date) : '',
        c: this.compColour(f),
      };
    });
  });

  protected readonly cells = computed<Cell[]>(() => {
    const first = this.month();
    const start = new Date(first);
    start.setDate(1 - ((first.getDay() + 6) % 7));
    const byDate = new Map<string, Fixture[]>();
    for (const f of this.mine()) byDate.set(f.date, [...(byDate.get(f.date) ?? []), f]);
    const league = new Map<string, number>();
    for (const f of this.all()) if (!f.yours) league.set(f.date, (league.get(f.date) ?? 0) + 1);
    const inbox = new Map<string, number>();
    for (const m of this.messages()) inbox.set(m.date, (inbox.get(m.date) ?? 0) + 1);
    // a cup round you are in but haven't been drawn for is still a day to keep free
    const pencilled = new Map<string, KeyDate[]>();
    for (const c of this.cups())
      pencilled.set(c.date, [...(pencilled.get(c.date) ?? []), { label: `${c.competition} · ${c.round}`, kind: 'cup', badgeKind: c.badgeKind as 'competitions' | 'cups', badgeId: c.badgeId }]);
    const today = this.today();
    const heading = this.state.simulatingTo();
    const calendarYear = this.calendarYear();
    const weeks = Math.ceil(((first.getDay() + 6) % 7 + new Date(first.getFullYear(), first.getMonth() + 1, 0).getDate()) / 7);
    return Array.from({ length: weeks * 7 }, (_, i) => {
      const d = new Date(start);
      d.setDate(start.getDate() + i);
      const key = iso(d);
      const matches = byDate.get(key) ?? [];
      return {
        iso: key, day: d.getDate(), inMonth: d.getMonth() === first.getMonth(), today: key === today, past: key < today,
        pending: !!heading && key > today && key < heading, target: key === heading,
        window: inWindow(d), matches, league: league.get(key) ?? 0,
        messages: inbox.get(key) ?? 0,
        keys: [...keyDates(d, calendarYear), ...(pencilled.get(key) ?? [])],
      };
    });
  });

  protected readonly summary = computed(() => {
    const month = this.cells().filter(c => c.inMonth).flatMap(c => c.matches);
    const played = month.map(m => this.outcome(m)).filter(r => r);
    const w = played.filter(r => r === 'W').length, d = played.filter(r => r === 'D').length, l = played.filter(r => r === 'L').length;
    if (month.length === 0) return 'No matches this month';
    return `${month.length} match${month.length === 1 ? '' : 'es'}` + (played.length ? ` · W${w} D${d} L${l}` : '') +
      (month.length > played.length ? ` · ${month.length - played.length} to play` : '');
  });

  protected readonly detail = computed(() => {
    const cell = this.cells().find(c => c.iso === this.selected());
    if (!cell) return null;
    const d = new Date(cell.iso + 'T12:00:00');
    return {
      cell,
      weekday: d.toLocaleDateString('en-GB', { weekday: 'long' }),
      label: d.toLocaleDateString('en-GB', { day: 'numeric', month: 'long' }),
      others: this.all().filter(f => f.date === cell.iso && !f.yours),
      messages: this.messages().filter(m => m.date === cell.iso),
    };
  });

  /**
   * Whether the career can be run on until a day: any day after tomorrow. A season ending is no
   * longer a wall — the run begins the next one and carries on.
   */
  protected canRunTo(iso: string) {
    const info = this.state.info();
    const t = this.today();
    // the run stops on the day picked, so any day after today can be run to
    return !!info?.started && !!t && iso > t;
  }

  /** How far a run has got, for its button: "12 Oct · 9 days to go". */
  protected readonly progress = computed(() => {
    const t = this.today(), to = this.state.simulatingTo();
    if (!t || !to) return '';
    const left = Math.round((Date.parse(to) - Date.parse(t)) / 86400000);
    const now = new Date(t + 'T12:00:00').toLocaleDateString('en-GB', { day: 'numeric', month: 'short' });
    return `${now} · ${left} day${left === 1 ? '' : 's'} to go`;
  });

  /** While time moves on (a run to a day, or Continue) the calendar follows it into the next month. */
  private readonly follow = effect(() => {
    const t = this.today();
    if (!this.state.busy() || !t) return;
    const m = untracked(() => this.month());
    const shown = `${m.getFullYear()}-${String(m.getMonth() + 1).padStart(2, '0')}`;
    if (t.slice(0, 7) > shown) this.month.set(new Date(Number(t.slice(0, 4)), Number(t.slice(5, 7)) - 1, 1));
  });

  /**
   * While time moves on, each day done reloads your own matches — a short list — so a result shows
   * on its day as soon as it is played. The rest of the page (the league's matches, the inbox) is
   * loaded once the run stops, as before: loading it every day cost more than the football.
   */
  private readonly daily = effect(() => {
    const n = this.state.dayDone();
    if (n === 0) return;
    // an answer that comes back after a later day's is older than what is shown, and dropped
    untracked(() => void this.mineNow().then(f => { if (n >= this.shownDay) { this.shownDay = n; this.mine.set(f); } })
      .catch(() => undefined));
  });

  private shownDay = 0;
  private opened = false;

  /** Which of your teams plays a match: the club, or the country (set as the lists load). */
  private readonly teamOf = new WeakMap<Fixture, number>();

  /** Your matches: the club's season and the country's qualifiers, tournaments and friendlies, together. */
  private async mineNow() {
    const club = this.clubTeam(), nation = this.nationTeam();
    const [clubs, nations] = await Promise.all([
      club != null ? this.api.fixtures() : Promise.resolve([]),
      nation != null ? this.api.fixtures({ side: 'nation' }) : Promise.resolve([]),
    ]);
    for (const f of clubs) this.teamOf.set(f, club!);
    for (const f of nations) this.teamOf.set(f, nation!);
    const seen = new Set(clubs.map(f => f.id));
    return [...clubs, ...nations.filter(f => !seen.has(f.id))].sort((a, b) => a.date.localeCompare(b.date));
  }

  protected async load() {
    // the league going on around you and the cup rounds to pencil in are the club's; a country has neither
    const club = this.clubTeam() != null;
    const [mine, all, messages, cups] = await Promise.all([
      this.mineNow(), club ? this.api.fixtures({ all: true }) : Promise.resolve([]), this.api.inbox(),
      club ? this.api.cupDates() : Promise.resolve([]),
    ]);
    this.mine.set(mine);
    this.all.set(all);
    this.messages.set(messages);
    this.cups.set(cups);
    if (!this.opened) {
      this.opened = true;
      this.goToday();
      this.focusSelected(false);
    }
  }

  protected goToday() {
    const t = this.today();
    if (!t) return;
    this.month.set(new Date(Number(t.slice(0, 4)), Number(t.slice(5, 7)) - 1, 1));
    this.selected.set(t);
  }

  protected canStep(n: number) {
    const m = this.month();
    const target = new Date(m.getFullYear(), m.getMonth() + n, 1);
    const { first, last } = this.season();
    return target >= first && target <= last;
  }

  protected step(n: number) {
    if (!this.canStep(n)) return;
    const m = this.month();
    this.month.set(new Date(m.getFullYear(), m.getMonth() + n, 1));
    const first = this.cells().find(c => c.inMonth && c.matches.length) ?? this.cells().find(c => c.inMonth);
    if (first) this.selected.set(first.iso);
    this.focusSelected();
  }

  /** LT / RT step through the months. */
  protected override tabStep(step: number) {
    this.step(step);
    return true;
  }

  /** Your team in a match: the club, or the country you manage. */
  protected ours(f: Fixture) {
    return this.teamOf.get(f) ?? this.clubTeam() ?? this.nationTeam();
  }

  protected home(f: Fixture) {
    return f.homeId === this.ours(f);
  }

  /** Which of your teams plays, said only when you manage two. */
  protected teamName(f: Fixture) {
    if (!this.both()) return '';
    const info = this.state.info();
    return (this.ours(f) === this.nationTeam() ? info?.nationTeam : info?.club) ?? '';
  }

  /** A match of the country you manage, marked apart from the club's in the grid. */
  protected national(f: Fixture) {
    return this.both() && this.ours(f) === this.nationTeam();
  }

  protected opponent(f: Fixture) {
    return this.home(f) ? f.away : f.home;
  }

  protected opponentId(f: Fixture) {
    return this.home(f) ? f.awayId : f.homeId;
  }

  /** How your match went, or nothing while it is still to play. */
  protected outcome(f: Fixture) {
    return outcome(f, this.ours(f));
  }

  /** The colour the competition is drawn in: the league blue, a cup gold, a continental night violet. */
  protected compColour(f: Fixture) {
    return f.kind === 'league' ? '#5AA9FF' : f.kind === 'continental' ? '#B07CFF' : f.kind === 'international' ? '#7FD18B' : '#F5B83D';
  }

  protected kindName(f: Fixture) {
    if (f.kind === 'international') return 'friendly';
    return f.kind === 'league' ? `round ${f.round}` : f.stage ?? (f.kind === 'continental' ? 'continental' : 'cup');
  }

  protected keyColour(kind: string) {
    return kind === 'window' ? 'var(--accent)' : kind === 'contract' ? 'var(--danger)' : kind === 'cup' ? '#F5B83D' : 'var(--purple)';
  }

  /** Which round of which competition, for the day's panel. */
  protected where(f: Fixture) {
    if (f.kind === 'league') return `${f.competition ?? 'League'} · round ${f.round}`;
    return [f.competition, f.stage].filter(x => x).join(' · ');
  }

  protected title(f: Fixture) {
    const team = this.teamName(f);
    return `${team ? team + ' · ' : ''}${this.where(f)}: ${f.home} v ${f.away}`;
  }

  protected yourScore(f: Fixture) {
    const home = this.home(f);
    return `${home ? f.homeGoals : f.awayGoals}–${home ? f.awayGoals : f.homeGoals}`;
  }

  protected daysTo(date: string) {
    const t = this.today();
    if (!t) return '';
    const n = Math.round((new Date(date + 'T12:00:00').getTime() - new Date(t + 'T12:00:00').getTime()) / 86_400_000);
    return n === 0 ? 'today' : n === 1 ? '1 day' : `${n} days`;
  }

  /** A match already played opens its report; one still to come opens on Fixtures. */
  protected openMatch(f: Fixture) {
    // a friendly is not a row of the fixture list: it is read and played from Fixtures
    if (f.id < -2_000_000_000) { this.router.navigate(['/fixtures'], { queryParams: { fixture: f.id } }); return; }
    const where = f.homeGoals === null ? '/matchday' : '/match/report';
    this.router.navigate([where], { queryParams: { fixture: f.id } });
  }
}
