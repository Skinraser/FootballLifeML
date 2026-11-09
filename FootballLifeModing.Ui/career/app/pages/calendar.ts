import { Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { Router } from '@angular/router';
import { Crest } from '@ui/shared/crest';
import { day, outcome, score } from '../core/format';
import { CupDate, Fixture, Message } from '../core/models';
import { CareerPage } from '../shared/career-page';
import { PageHead } from '../shared/page-head';

interface KeyDate { label: string; kind: 'window' | 'season' | 'growth' | 'contract' | 'cup' }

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

/** The days the career does something on its own, whatever the league. */
function keyDates(d: Date): KeyDate[] {
  const m = d.getMonth() + 1, n = d.getDate();
  const keys: KeyDate[] = [];
  if (m === 7 && n === 1) keys.push({ label: 'Season starts', kind: 'season' });
  if (m === 6 && n === 1) keys.push({ label: 'Summer window opens', kind: 'window' });
  if (m === 9 && n === 2) keys.push({ label: 'Summer window closed', kind: 'window' });
  if (m === 1 && n === 1) keys.push({ label: 'January window opens', kind: 'window' }, { label: 'Mid-season growth', kind: 'growth' });
  if (m === 2 && n === 1) keys.push({ label: 'January window closed', kind: 'window' });
  if (m === 6 && n === 30) keys.push({ label: 'Season ends · contracts run out', kind: 'contract' }, { label: 'Growth and retirements', kind: 'growth' });
  return keys;
}

/**
 * The season as a calendar: a month at a time (LT / RT), your matches with their results, the
 * league's other matchdays, the transfer windows, the dates the career acts on its own, and what
 * reached your inbox. A day opens on the right; a match opens on Fixtures.
 */
@Component({
  selector: 'fl-calendar',
  imports: [MatButtonModule, Crest, PageHead],
  template: `
    <div class="calendar-screen">
      <fl-page-head eyebrow="Season" heading="Calendar" tone="info"
                    [text]="(state.info()?.club ?? '') + ' · season ' + (state.info()?.season ?? '')" />

      <div class="tile-strip">
        <div style="--rule: var(--loss)"><span>Matches left</span><b>{{ left() }}</b></div>
        <div style="--rule: var(--info)"><span>Home / away</span><b>{{ homeLeft() }} / {{ awayLeft() }}</b><small>still to play</small></div>
        <div style="--rule: var(--accent)"><span>In the next 7 days</span><b>{{ soon() }}</b></div>
        <div style="--rule: var(--good)"><span>Played</span><b>{{ played() }}</b></div>
        <div style="--rule: var(--purple)"><span>Transfer window</span><b>{{ state.info()?.window ?? 'Closed' }}</b></div>
      </div>

      @if (nextMatch(); as n) {
        <div class="next-band">
          <div class="side">
            <fl-crest kind="clubs" [id]="n.homeId" [name]="n.home" style="--crest-size: 36px" />
            <div><b>{{ n.home }}</b><small>{{ n.homeId === state.info()?.clubId ? 'your club' : 'opponent' }}</small></div>
          </div>
          <div class="mid">
            <span class="comp">{{ n.competition ?? state.info()?.competition }}@if (n.round) { <span> · matchday {{ n.round }}</span> }</span>
            <b class="vs">V</b>
            <span class="when">{{ day(n.date) }}</span>
            <span class="chip" [class.accent]="untilNext() <= 1">{{ untilNext() <= 0 ? 'today' : untilNext() === 1 ? 'tomorrow' : 'in ' + untilNext() + ' days' }}</span>
          </div>
          <div class="side right">
            <div><b>{{ n.away }}</b><small>{{ n.awayId === state.info()?.clubId ? 'your club' : 'opponent' }}</small></div>
            <fl-crest kind="clubs" [id]="n.awayId" [name]="n.away" style="--crest-size: 36px" />
          </div>
        </div>
      }

      <div class="calendar">
      <section class="panel month">
        <div class="month-head">
          <button class="nav" (click)="step(-1)" [disabled]="!canStep(-1)" aria-label="Previous month"><span class="pad-btn wide">LT</span> ‹</button>
          <div class="title-block">
            <h2 class="title">{{ monthName() }}</h2>
            <span class="muted">{{ summary() }}</span>
          </div>
          <button class="nav" (click)="step(1)" [disabled]="!canStep(1)" aria-label="Next month">› <span class="pad-btn wide">RT</span></button>
        </div>
        <div class="legend">
          <span><i class="sw win"></i>Win</span><span><i class="sw draw"></i>Draw</span><span><i class="sw loss"></i>Defeat</span>
          <span><i class="sw next"></i>To play</span><span><i class="sw window"></i>Transfer window</span>
          <button class="today-btn" (click)="goToday()">Today</button>
        </div>
        <div class="weekdays">@for (w of weekdays; track w) { <span>{{ w }}</span> }</div>
        <div class="grid">
          @for (c of cells(); track c.iso) {
            <button class="cell" [class.out]="!c.inMonth" [class.today]="c.today" [class.past]="c.past" [class.pending]="c.pending" [class.target]="c.target" [class.window]="c.window"
                    [class.selected]="c.iso === selected()" [class.has-match]="c.matches.length > 0" (click)="selected.set(c.iso)" [attr.aria-label]="c.iso">
              <span class="num">{{ c.day }}</span>
              @if (c.messages) { <span class="dot" [title]="c.messages + ' messages'">{{ c.messages }}</span> }
              @for (m of c.matches; track m.id) {
                <span class="match" [class]="'match ' + (outcome(m) || 'next')" [title]="title(m)">
                  @if (m.kind !== 'league') {
                    <fl-crest class="badge" [kind]="m.badgeKind ?? 'competitions'" [id]="m.badgeId" [name]="m.competition ?? ''" />
                  }
                  <fl-crest class="badge" kind="clubs" [id]="opponentId(m)" [name]="opponent(m)" />
                  <span class="ha">{{ m.homeId === clubId() ? 'H' : 'A' }}</span>
                  <span class="opp">{{ opponent(m) }}</span>
                  <span class="sc">{{ m.homeGoals === null ? '' : yourScore(m) }}</span>
                </span>
              }
              @if (!c.matches.length && c.league) {
                <span class="league">{{ c.league }} league matches</span>
              }
              @for (k of c.keys; track k.label) { <span class="key" [class]="'key ' + k.kind">{{ k.label }}</span> }
            </button>
          }
        </div>
      </section>

      <section class="panel side">
        @if (detail(); as d) {
          <div class="side-date">
            <span class="dow">{{ d.weekday }}</span>
            <b>{{ d.label }}</b>
            @if (d.cell.today) { <span class="chip good">Today</span> }
            @if (d.cell.window) { <span class="chip warn">Transfer window</span> }
          </div>

          @if (canRunTo(d.cell.iso)) {
            <div class="run-to">
              <button matButton="filled" [disabled]="state.busy()" (click)="state.simulateTo(d.cell.iso)">
                {{ state.simulatingTo() ? 'Simulating… ' + progress() : state.busy() ? 'Working…' : 'Simulate to this day' }}
              </button>
              <span class="muted small">Your matches on the way are played for you. It stops early for anything that needs you.</span>
            </div>
          }

          @for (m of d.cell.matches; track m.id) {
            <div class="feature" [class]="'feature ' + (outcome(m) || 'next')">
              <span class="label">
                <fl-crest [kind]="m.badgeKind ?? 'competitions'" [id]="m.badgeId" [name]="m.competition ?? ''"
                          style="--crest-size: 18px; margin-right: 6px; vertical-align: -4px" />
                {{ m.homeGoals === null ? (d.cell.past || d.cell.today ? 'Match day' : 'Coming up') : resultWord(outcome(m)) }} · {{ where(m) }}
              </span>
              <div class="teams">
                <span><fl-crest kind="clubs" [id]="m.homeId" [name]="m.home" style="--crest-size: 26px; margin-right: 8px" />{{ m.home }}</span>
                <b>{{ score(m) }}</b>
                <span>{{ m.away }}<fl-crest kind="clubs" [id]="m.awayId" [name]="m.away" style="--crest-size: 26px; margin-left: 8px" /></span>
              </div>
              @if (m.playedBy) { <span class="muted small">{{ m.playedBy === 'sim' ? 'Simulated' : 'Played in FL26' }}</span> }
              @if (m.id > 0) {
                <div class="actions"><button matButton="filled" (click)="openMatch(m)">{{ m.homeGoals === null ? 'Go to the match' : 'Match report' }}</button></div>
              } @else {
                <span class="muted small">The rest of the world plays its cups on its own; this one is reported, not managed.</span>
              }
            </div>
          }

          @for (k of d.cell.keys; track k.label) { <div class="key-line" [class]="'key-line ' + k.kind">{{ k.label }}</div> }

          @if (d.others.length) {
            <h3 class="section">Around the league</h3>
            <table class="plain">
              @for (f of d.others; track f.id) {
                <tr><td class="end">{{ f.home }}</td><td class="mid">{{ score(f) }}</td><td>{{ f.away }}</td></tr>
              }
            </table>
          }

          @if (d.messages.length) {
            <h3 class="section">Inbox</h3>
            @for (msg of d.messages; track msg.id) {
              <div class="msg"><span class="kind">{{ msg.kind }}</span><b>{{ msg.subject }}</b><p>{{ msg.body }}</p></div>
            }
          }

          @if (!d.cell.matches.length && !d.others.length && !d.messages.length && !d.cell.keys.length) {
            <p class="empty-state">A quiet day.</p>
          }
        }

        @if (next(); as n) {
          <div class="countdown">
            <span class="muted">Next match</span>
            <b>{{ n.homeId === clubId() ? n.away : n.home }} ({{ n.homeId === clubId() ? 'H' : 'A' }})</b>
            <span>{{ day(n.date) }} · {{ daysTo(n.date) }}</span>
          </div>
        }
      </section>
      </div>
    </div>
  `,
  styles: `
    /* the screen fills the window and grows past it when the month cannot be squeezed in:
       then the page is what scrolls, rather than a small window inside the month */
    .calendar-screen { display: flex; flex-direction: column; gap: 14px; min-height: 100%; }
    .calendar-screen > *:not(.calendar) { flex: none; }
    .calendar { display: grid; grid-template-columns: minmax(0, 1fr) 380px; gap: 16px; flex: 1;
      /* six rows of 64px, the weekdays, the head and the legend: what a month needs to be read */
      min-height: 520px; }

    .next-band { display: grid; grid-template-columns: 1fr auto 1fr; align-items: center; gap: 18px; padding: 7px 22px;
      border: 1px solid var(--line); border-radius: var(--radius);
      background: linear-gradient(100deg, #16305a 0%, #1b2450 45%, #4a1c2c 100%); }
    .next-band .side { display: flex; align-items: center; gap: 13px; min-width: 0; }
    .next-band .side.right { justify-content: flex-end; }
    .next-band .side.right > div { text-align: right; }
    .next-band .side b { display: block; font: italic 700 20px/1 var(--heading); text-transform: uppercase; }
    .next-band .side small { display: block; margin-top: 2px; font: 600 9px 'Barlow', sans-serif; text-transform: uppercase;
      letter-spacing: .12em; color: var(--muted); }
    .next-band .mid { display: flex; flex-direction: column; align-items: center; gap: 2px; min-width: 240px; text-align: center; }
    .next-band .comp { font: 600 9px 'Barlow', sans-serif; text-transform: uppercase; letter-spacing: .1em; color: var(--muted); white-space: nowrap; }
    .next-band .vs { font: italic 700 24px/1 var(--heading); color: var(--accent); }
    .next-band .when { font-size: 11.5px; white-space: nowrap; }
    .month { min-height: 0; }
    .month-head { display: flex; align-items: center; gap: 12px; margin-bottom: 8px; }
    .title-block { flex: 1; text-align: center; }
    .title-block .title { font-size: 26px; }
    .title-block .muted { font-size: 13px; }
    .nav { display: inline-flex; align-items: center; gap: 6px; height: 36px; padding: 0 12px; border: 1px solid var(--line); border-radius: 10px;
      background: var(--panel-2); color: var(--text); font: 700 18px var(--heading); cursor: pointer; }
    .nav:disabled { opacity: .35; cursor: default; }
    .legend { display: flex; flex-wrap: wrap; gap: 14px; align-items: center; font-size: 12px; color: var(--muted); margin-bottom: 8px; }
    .legend span { display: inline-flex; align-items: center; gap: 5px; }
    .sw { width: 10px; height: 10px; border-radius: 3px; display: inline-block; }
    .sw.win { background: var(--win); } .sw.draw { background: var(--draw); } .sw.loss { background: var(--loss); }
    .sw.next { background: var(--accent); } .sw.window { background: rgba(251, 191, 36, .25); border: 1px solid var(--accent-line); }
    .today-btn { margin-left: auto; padding: 4px 12px; border-radius: 999px; border: 1px solid var(--line); background: transparent; color: var(--text); cursor: pointer; font: 600 12px 'Barlow', sans-serif; }
    .weekdays { display: grid; grid-template-columns: repeat(7, 1fr); gap: 6px; margin-bottom: 6px; }
    .weekdays span { font-size: 11px; font-weight: 600; text-transform: uppercase; letter-spacing: .08em; color: var(--faint); text-align: center; }
    /* a day with a match needs about 64px: below that its marker is clipped and the month is
       unreadable, so the rows stop shrinking there and the month scrolls instead */
    .grid { flex: 1; min-height: 0; display: grid; grid-template-columns: repeat(7, 1fr);
      grid-auto-rows: minmax(64px, 1fr); gap: 6px; }
    .cell { position: relative; display: flex; flex-direction: column; align-items: stretch; gap: 3px; min-height: 0; overflow: hidden;
      padding: 6px; border: 1px solid var(--line); border-radius: 10px; background: var(--bg-raised); color: var(--text); text-align: left;
      font: inherit; cursor: pointer; transition: border-color .12s, background .12s; }
    .cell:hover { border-color: var(--line-strong); background: var(--hover); }
    .cell.out { opacity: .35; }
    /* a day gone by fades, and fades as it happens: during a run each day greys out as it is done */
    .cell { transition: border-color .12s, background .6s, opacity .9s ease; }
    .cell.past:not(.selected) { opacity: .5; }
    .cell.past:not(.selected):hover { opacity: .85; }
    .cell.out.past { opacity: .2; }
    .cell.pending { border-style: dashed; border-color: var(--accent-line);
      background: repeating-linear-gradient(135deg, transparent 0 8px, rgba(255, 255, 255, .025) 8px 16px), var(--bg-raised); }
    .cell.target { border: 2px solid var(--accent); }
    .cell.past:not(.has-match) .num { color: var(--faint); }
    .cell.window { box-shadow: inset 0 3px 0 rgba(251, 191, 36, .45); }
    .cell.today { border-color: var(--accent); }
    .cell.today .num { background: var(--accent); color: #1a1204; }
    .cell.selected { border-color: var(--accent); background: var(--accent-soft); box-shadow: 0 0 0 2px var(--accent-soft); }
    .num { align-self: flex-start; min-width: 22px; height: 22px; padding: 0 5px; display: grid; place-items: center; border-radius: 6px;
      font: 700 14px var(--heading); }
    .dot { position: absolute; top: 7px; right: 7px; min-width: 16px; height: 16px; padding: 0 4px; border-radius: 8px; font-size: 10px; font-weight: 700;
      display: grid; place-items: center; background: var(--panel-2); color: var(--muted); }
    .match { display: flex; gap: 4px; align-items: center; padding: 3px 5px; border-radius: 7px;
      font-size: 12px; font-weight: 600; color: #0b0e13; }
    .match .opp { flex: 1; min-width: 0; }
    .match .badge { --crest-size: 15px; }
    .match.W { background: var(--win); } .match.D { background: var(--draw); } .match.L { background: var(--loss); }
    .match.next { background: var(--accent-soft); color: var(--accent); border: 1px solid var(--accent-line); }
    .match .ha { font: 700 11px var(--heading); opacity: .75; }
    .match .opp { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .match .sc { font: 700 13px var(--heading); }
    .league { font-size: 11px; color: var(--faint); }
    .key { font-size: 10px; font-weight: 600; padding: 1px 5px; border-radius: 4px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .key.window { color: var(--accent); background: var(--accent-soft); }
    .key.season { color: var(--info); background: rgba(96, 165, 250, .14); }
    .key.growth { color: var(--win); background: rgba(52, 211, 153, .12); }
    .key.contract { color: var(--danger); background: var(--danger-soft); }
    .key.cup { color: var(--info); background: rgba(96, 165, 250, .14); }

    .side { overflow: auto; gap: 12px; }
    .side-date { display: flex; flex-wrap: wrap; align-items: baseline; gap: 8px; }
    .side-date .dow { width: 100%; font-size: 12px; text-transform: uppercase; letter-spacing: .08em; color: var(--faint); }
    .side-date b { font: 700 24px var(--heading); text-transform: uppercase; margin-right: 6px; }
    .feature { padding: 14px; border-radius: 12px; background: var(--panel-2); border-left: 4px solid var(--accent); }
    .feature.W { border-left-color: var(--win); } .feature.D { border-left-color: var(--draw); } .feature.L { border-left-color: var(--loss); }
    .feature .label { font-size: 12px; text-transform: uppercase; letter-spacing: .06em; color: var(--muted); }
    .teams { display: grid; grid-template-columns: 1fr auto 1fr; gap: 10px; align-items: center; margin: 10px 0 4px; font: 700 16px var(--heading); text-transform: uppercase; }
    .teams span:last-child { text-align: right; }
    .teams b { font-size: 28px; color: var(--accent); }
    .small { font-size: 12px; }
    .run-to { display: flex; flex-direction: column; gap: 6px; padding: 12px; border-radius: 12px;
      background: var(--accent-soft); border: 1px solid var(--accent-line); }
    .key-line { padding: 8px 10px; border-radius: 8px; font-size: 13px; font-weight: 600; }
    .key-line.window { color: var(--accent); background: var(--accent-soft); }
    .key-line.season { color: var(--info); background: rgba(96, 165, 250, .12); }
    .key-line.growth { color: var(--win); background: rgba(52, 211, 153, .1); }
    .key-line.contract { color: var(--danger); background: var(--danger-soft); }
    .key-line.cup { color: var(--info); background: rgba(96, 165, 250, .12); }
    .section { font: 700 14px var(--heading); text-transform: uppercase; letter-spacing: .05em; color: var(--muted); margin: 6px 0 0; }
    .end { text-align: right; } .mid { text-align: center; font-weight: 700; width: 52px; }
    .msg { padding: 8px 0; border-top: 1px solid var(--line); }
    .msg .kind { font-size: 10px; text-transform: uppercase; letter-spacing: .08em; color: var(--faint); margin-right: 6px; }
    .msg p { margin: 4px 0 0; font-size: 13px; color: var(--muted); }
    .countdown { margin-top: auto; display: flex; flex-direction: column; gap: 2px; padding: 12px; border-radius: 12px;
      background: linear-gradient(135deg, var(--accent-soft), transparent); border: 1px solid var(--accent-line); }
    .countdown b { font: 700 18px var(--heading); text-transform: uppercase; }
  `,
})
export class CalendarPage extends CareerPage {
  private readonly router = inject(Router);
  protected override readonly hints = 'A Open the day · LT / RT Month';
  protected readonly weekdays = WEEKDAYS;
  protected readonly day = day;
  protected readonly score = score;

  protected readonly mine = signal<Fixture[]>([]);
  protected readonly all = signal<Fixture[]>([]);
  protected readonly messages = signal<Message[]>([]);
  /** The cup rounds you are in that haven't been drawn yet, so the day is still worth marking. */
  protected readonly cups = signal<CupDate[]>([]);
  /** The first of the month shown. */
  protected readonly month = signal(new Date(2026, 6, 1));
  protected readonly selected = signal<string>('');
  protected readonly clubId = computed(() => this.state.info()?.clubId ?? null);
  private readonly today = computed(() => this.state.info()?.date ?? '');

  /** What the strip above the month counts: the rest of your season, and the match next up. */
  private readonly toPlay = computed(() => this.mine().filter(f => f.homeGoals === null));
  protected readonly left = computed(() => this.toPlay().length);
  protected readonly played = computed(() => this.mine().length - this.toPlay().length);
  protected readonly homeLeft = computed(() => this.toPlay().filter(f => f.homeId === this.clubId()).length);
  protected readonly awayLeft = computed(() => this.toPlay().length - this.homeLeft());
  protected readonly nextMatch = computed(() => [...this.toPlay()].sort((a, b) => a.date.localeCompare(b.date))[0] ?? null);
  protected readonly soon = computed(() => {
    const from = this.today();
    if (!from) return 0;
    const to = new Date(Date.parse(from + 'T12:00:00') + 7 * 86_400_000).toISOString().slice(0, 10);
    return this.toPlay().filter(f => f.date >= from && f.date <= to).length;
  });
  protected readonly untilNext = computed(() => {
    const from = this.today(), to = this.nextMatch()?.date;
    if (!from || !to) return 0;
    return Math.round((Date.parse(to + 'T12:00:00') - Date.parse(from + 'T12:00:00')) / 86_400_000);
  });

  /** The season's months: July to June. */
  private readonly season = computed(() => {
    const t = this.today();
    const y = t ? Number(t.slice(0, 4)) - (Number(t.slice(5, 7)) < 7 ? 1 : 0) : 2026;
    return { first: new Date(y, 6, 1), last: new Date(y + 1, 5, 1) };
  });

  protected readonly monthName = computed(() => this.month().toLocaleDateString('en-GB', { month: 'long', year: 'numeric' }));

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
      pencilled.set(c.date, [...(pencilled.get(c.date) ?? []), { label: `${c.competition} · ${c.round}`, kind: 'cup' }]);
    const today = this.today();
    const heading = this.state.simulatingTo();
    // whole weeks, as many as the month needs
    const weeks = Math.ceil(((first.getDay() + 6) % 7 + new Date(first.getFullYear(), first.getMonth() + 1, 0).getDate()) / 7);
    return Array.from({ length: weeks * 7 }, (_, i) => {
      const d = new Date(start);
      d.setDate(start.getDate() + i);
      const key = iso(d);
      const matches = byDate.get(key) ?? [];
      return {
        iso: key, day: d.getDate(), inMonth: d.getMonth() === first.getMonth(), today: key === today, past: key < today,
        pending: !!heading && key > today && key <= heading, target: key === heading,
        window: inWindow(d), matches, league: league.get(key) ?? 0,
        messages: inbox.get(key) ?? 0,
        keys: [...keyDates(d), ...(pencilled.get(key) ?? [])],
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
      label: d.toLocaleDateString('en-GB', { day: 'numeric', month: 'long', year: 'numeric' }),
      others: this.all().filter(f => f.date === cell.iso && !f.yours),
      messages: this.messages().filter(m => m.date === cell.iso),
    };
  });

  protected readonly next = computed(() => this.mine().find(f => f.homeGoals === null) ?? null);

  /**
   * Whether the career can be run on to a day: any day still to come. A season ending is no
   * longer a wall — the run begins the next one and carries on — so the only day it cannot be
   * run to is one it has already reached.
   */
  protected canRunTo(iso: string) {
    const info = this.state.info();
    const t = this.today();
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

  private opened = false;

  protected async load() {
    const [mine, all, messages, cups] = await Promise.all([
      this.api.fixtures(), this.api.fixtures({ all: true }), this.api.inbox(), this.api.cupDates(),
    ]);
    this.mine.set(mine);
    this.all.set(all);
    this.messages.set(messages);
    this.cups.set(cups);
    if (!this.opened) {
      this.opened = true;
      this.goToday();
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
    const target = new Date(m.getFullYear(), m.getMonth() + n, 1);
    this.month.set(target);
    // keep a day of the new month chosen: its first match, or the 1st
    const first = this.cells().find(c => c.inMonth && c.matches.length) ?? this.cells().find(c => c.inMonth);
    if (first) this.selected.set(first.iso);
  }

  /** LT / RT step through the months. */
  protected override tabStep(step: number) {
    this.step(step);
    return true;
  }

  protected opponent(f: Fixture) {
    return f.homeId === this.clubId() ? f.away : f.home;
  }

  protected opponentId(f: Fixture) {
    return f.homeId === this.clubId() ? f.awayId : f.homeId;
  }

  /** How your match went, or nothing while it is still to play. */
  protected outcome(f: Fixture) {
    return outcome(f, this.clubId());
  }

  /** Which round of which competition, for the day's panel. */
  protected where(f: Fixture) {
    if (f.kind === 'league') return `${f.competition ?? 'League'} · round ${f.round}`;
    return [f.competition, f.stage].filter(x => x).join(' · ');
  }

  protected title(f: Fixture) {
    return `${this.where(f)}: ${f.home} v ${f.away}`;
  }

  protected yourScore(f: Fixture) {
    const home = f.homeId === this.clubId();
    return `${home ? f.homeGoals : f.awayGoals}–${home ? f.awayGoals : f.homeGoals}`;
  }

  protected resultWord(r: string) {
    return r === 'W' ? 'Win' : r === 'D' ? 'Draw' : r === 'L' ? 'Defeat' : 'Result';
  }

  protected daysTo(date: string) {
    const t = this.today();
    if (!t) return '';
    const n = Math.round((new Date(date + 'T12:00:00').getTime() - new Date(t + 'T12:00:00').getTime()) / 86_400_000);
    return n === 0 ? 'today' : n === 1 ? 'tomorrow' : `in ${n} days`;
  }

  protected openMatch(f: Fixture) {
    this.router.navigate(['/fixtures'], { queryParams: { fixture: f.id } });
  }
}
