import { Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { Router } from '@angular/router';
import { Crest } from '@ui/shared/crest';
import { day, outcome, score } from '../core/format';
import { CupDate, Fixture, Message } from '../core/models';
import { CareerPage } from '../shared/career-page';
import { firstValue, openCareerDialog } from '../shared/dialogs';
import { RunToData, RunToDialog } from '../shared/run-to-dialog';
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
    <div class="calendar-page">
    <!-- the months are the screen's tabs (LT / RT): the one before, this one, the one after -->
    <div class="cal-top">
      <div class="tab-bar">
        <span class="pad-btn wide">LT</span>
        @if (canStep(-1)) { <button class="tab" tabindex="-1" (click)="step(-1)">{{ monthLabel(-1) }}</button> }
        <button class="tab active" tabindex="-1">{{ monthName() }}</button>
        @if (canStep(1)) { <button class="tab" tabindex="-1" (click)="step(1)">{{ monthLabel(1) }}</button> }
        <span class="pad-btn wide">RT</span>
      </div>
      <span class="spacer"></span>
      <span class="muted summary">{{ summary() }} · {{ windowState() }}</span>
    </div>
    <div class="calendar-screen">
      <section class="panel month">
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
              @if (!c.matches.length && !c.keys.length && c.league) { <span class="league">League matches · {{ c.league }}</span> }
              @if (c.messages) { <span class="msgs">● {{ c.messages }} message{{ c.messages === 1 ? '' : 's' }}</span> }
            </button>
          }
        </div>
        <div class="legend">
          @for (l of legend; track l.k) {
            <span class="leg"><i [style.background]="l.c"></i>{{ l.k }}</span>
          }
        </div>
      </section>

      <div class="side-col">
        <section class="panel sel">
          @if (detail(); as d) {
            <div class="k gold">{{ d.weekday }}, {{ d.label }}</div>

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
                  @if (m.id > 0 && d.cell.matches.length > 1) {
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

            <div class="day-acts">
              @if (canRunTo(d.cell.iso)) {
                <button class="pad-act main" tabindex="-1" [disabled]="state.busy()" (click)="runTo(d.cell.iso)"><kbd>X</kbd>
                  {{ state.simulatingTo() ? 'Simulating… ' + progress() : state.busy() ? 'Working…' : 'Simulate until this day' }}</button>
              }
              @if (firstMatch(d.cell); as m) {
                <button class="pad-act" tabindex="-1" (click)="openMatch(m)"><kbd>A</kbd>{{ m.homeGoals === null ? 'Go to the match' : 'Match report' }}</button>
              }
            </div>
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
    </div>
  `,
  styles: `
    .calendar-page { display: flex; flex-direction: column; gap: 14px; height: 100%; min-height: 0; }
    .cal-top { display: flex; align-items: center; gap: 14px; flex: none; }
    .cal-top .tab-bar .tab { min-width: 120px; }
    .calendar-screen { flex: 1; display: grid; grid-template-columns: minmax(0, 1.75fr) minmax(0, 1fr); gap: 16px; min-height: 0; }
    .month { min-height: 0; display: flex; flex-direction: column; gap: 8px; padding: 12px; }
    .spacer { flex: 1; }
    .summary { font-size: 13px; color: var(--faint); }
    .legend { display: flex; flex-wrap: wrap; gap: 6px 14px; padding: 2px 8px 0; }
    .leg { display: inline-flex; align-items: center; gap: 6px; font-size: 12px; color: var(--muted); }
    .leg i { width: 8px; height: 8px; border-radius: 2px; }
    .weekdays { display: grid; grid-template-columns: repeat(7, minmax(0, 1fr)); gap: 6px; padding: 0 8px; }
    .weekdays span { font: 600 11px var(--body-font); letter-spacing: .12em; text-transform: uppercase; color: var(--faint); }
    .grid { flex: 1; min-height: 0; display: grid; grid-template-columns: repeat(7, minmax(0, 1fr)); grid-auto-rows: minmax(64px, 1fr); gap: 6px; }
    .day { text-align: left; font: inherit; color: var(--text); cursor: pointer; border-radius: 12px; padding: 7px 8px; min-height: 0; overflow: hidden;
      display: flex; flex-direction: column; gap: 4px; background: rgba(0, 0, 0, .22); border: 1px solid var(--line);
      transition: border-color .12s, background .12s, opacity .6s ease; }
    .day:hover { border-color: var(--line-strong); }
    .day.out { opacity: .35; }
    .day.past .num { color: var(--faint); }
    .day.window { background: rgba(61, 217, 193, .05); }
    .day.today { border-color: rgba(90, 169, 255, .6); }
    .day.selected { border-color: var(--accent); box-shadow: 0 0 0 2px var(--accent) inset; background: rgba(245, 184, 61, .1); }
    .day:focus { outline: none; }
    .day.pending { border-style: dashed; border-color: var(--accent-line); }
    .day.target { border: 2px solid var(--accent); }
    .day-top { display: flex; align-items: center; gap: 6px; width: 100%; }
    .num { font: 700 15px var(--heading); font-variant-numeric: tabular-nums; color: var(--muted); }
    .today-chip { font: 700 9px var(--body-font); letter-spacing: .08em; padding: 1px 5px; border-radius: 4px; background: var(--info); color: #0b1220; }
    .msgs { font-size: 11px; color: var(--purple); }
    .ev { display: flex; align-items: center; gap: 6px; width: 100%; padding: 4px 6px; border-radius: 7px; box-sizing: border-box;
      font: 600 12px var(--body-font); background: rgba(255, 255, 255, .05); color: var(--text); white-space: nowrap; overflow: hidden;
      border-left: 3px solid var(--comp, #5aa9ff); flex: none; }
    .ev:not(.key) { flex-direction: column; align-items: stretch; gap: 2px; }
    .ev .comp { display: flex; align-items: center; gap: 4px; min-width: 0; font: 600 9.5px var(--body-font); color: var(--muted); }
    .ev .cn { white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .ev .comp .cbadge { --crest-size: 11px; flex: none; }
    .ev .vs { display: flex; align-items: center; gap: 6px; min-width: 0; }
    .ev .badge { --crest-size: 18px; flex: none; }
    .ev .t { white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .ev .s { margin-left: auto; font: 800 12px var(--heading); font-variant-numeric: tabular-nums; }
    .ev.W .s { color: var(--good); }
    .ev.D .s { color: var(--muted); }
    .ev.L .s { color: var(--danger); }
    /* the country's matches carry a dotted edge, the club's a solid one */
    .ev.nat { border-left-style: dotted; box-shadow: inset 0 0 0 1px rgba(127, 209, 139, .35); }
    .ev.key { background: rgba(255, 255, 255, .05); color: var(--purple); gap: 4px; border-left-color: var(--purple); }
    .ev.key .kl { white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .ev.key .cbadge { --crest-size: 12px; flex: none; }
    .ev.key.window { color: var(--accent); border-left-color: var(--accent); }
    .ev.key.contract { color: var(--danger); border-left-color: var(--danger); }
    .ev.key.cup { color: #F5B83D; border-left-color: #F5B83D; }
    .league { font-size: 11px; color: var(--faint); }

    .side-col { display: flex; flex-direction: column; gap: 14px; min-height: 0; }
    .sel { gap: 10px; overflow-y: auto; flex: 1 1 auto; min-height: 120px; padding: 16px 18px; }
    .k { font: 600 11px var(--body-font); letter-spacing: .16em; text-transform: uppercase; color: var(--muted); }
    .k.gold { color: var(--accent); }
    .box { padding: 12px 14px; border-radius: 12px; background: rgba(0, 0, 0, .25); border: 1px solid var(--line); }
    .box.event { display: grid; grid-template-columns: 4px 1fr; gap: 12px; }
    .box.event .rule { border-radius: 2px; background: var(--rule, var(--accent)); }
    .box .kind { font: 600 11px var(--body-font); letter-spacing: .06em; text-transform: uppercase; color: var(--faint); }
    .comp-line { display: flex; align-items: center; gap: 6px; min-width: 0; }
    .comp-line b { color: var(--text); font-weight: 600; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .comp-line span { white-space: nowrap; }
    .up .what small.comp-line { gap: 5px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .box .title { font: 800 19px var(--heading); margin: 2px 0; }
    .box .sub { font-size: 12.5px; color: var(--faint); }
    .box.event button { margin-top: 8px; }
    .box.quiet { font-size: 13px; color: var(--muted); }
    .others table { width: 100%; margin-top: 6px; }
    .end { text-align: right; } .mid { text-align: center; font-weight: 700; width: 52px; }
    .day-acts { display: flex; gap: 10px; flex-wrap: wrap; margin-top: auto; padding-top: 8px; position: sticky; bottom: -16px;
      background: var(--panel, #131a2a); padding-bottom: 2px; }
    .day-acts:empty { display: none; }
    .pad-act { display: inline-flex; align-items: center; gap: 8px; height: 44px; padding: 0 16px; border-radius: 12px; cursor: pointer;
      background: var(--fill); border: 1px solid var(--line-strong); font: 700 15px var(--heading); color: var(--text); }
    .pad-act.main { background: var(--accent); color: var(--accent-ink); border-color: var(--accent); }
    .pad-act:disabled { opacity: .6; cursor: default; }
    .pad-act kbd { width: 20px; height: 20px; border-radius: 50%; display: inline-grid; place-items: center;
      font: 800 10px var(--body-font); background: rgba(0, 0, 0, .25); }
    .small { font-size: 12px; }

    .windows { gap: 10px; flex: none; }
    .head-row { display: flex; justify-content: space-between; align-items: baseline; }
    .note { font-size: 12px; color: var(--faint); }
    .bar { position: relative; height: 28px; border-radius: 8px; background: rgba(255, 255, 255, .05); overflow: hidden; }
    .band { position: absolute; top: 0; bottom: 0; display: flex; align-items: center; justify-content: center; white-space: nowrap;
      font: 600 11px var(--body-font); color: var(--muted); background: rgba(255, 255, 255, .08); }
    .band { background: rgba(61, 217, 193, .16); color: var(--good); justify-content: flex-start; padding-left: 8px; top: 3px; bottom: 3px; border-radius: 6px; }
    .band.open { background: var(--good); color: #0b1220; font-weight: 700; }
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
  protected override readonly hints = 'A Go to the match · X Simulate until this day · Y Today · ✥ Days · LT / RT Month';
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
    const m = this.firstMatch(c);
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
    const row = (f: Fixture, last: boolean) => ({
      when: this.short(f.date), opponent: this.opponent(f), opponentId: this.opponentId(f), stop: last,
      sub: `${this.teamName(f) ? this.teamName(f) + ' · ' : ''}${this.home(f) ? 'home' : 'away'} · ${f.kind === 'league' ? 'league' : f.competition ?? f.kind}`,
    });
    const label = new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { weekday: 'long', day: 'numeric', month: 'long' });
    const ref = openCareerDialog<RunToDialog, RunToData, boolean>(this.dialog, RunToDialog, {
      label, days, matches: [...on.map(f => row(f, false)), ...(stop ? [row(stop, true)] : [])],
    }, { width: 'min(720px, 92vw)', autoFocus: false });
    if ((await firstValue(ref.afterClosed())) === true) await this.state.simulateTo(iso);
    this.focusSelected();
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

  /** A month either side of the one shown, for the tabs: "September". */
  protected monthLabel(n: number) {
    const m = this.month();
    return new Date(m.getFullYear(), m.getMonth() + n, 1).toLocaleDateString('en-GB', { month: 'long' });
  }

  /** The day's first match of yours: what A opens. */
  protected firstMatch(c: { matches: Fixture[] }) {
    return c.matches.find(f => f.id > 0 || f.id < -2_000_000_000) ?? null;
  }

  /** Beside the month's matches: whether the window is open today. */
  protected readonly windowState = computed(() => {
    const t = this.today();
    return t && inWindow(new Date(t + 'T12:00:00')) ? 'the window is open' : 'the window is shut';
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
    return `${month.length} match${month.length === 1 ? '' : 'es'}` + (played.length ? ` · ${played.length} played · W${w} D${d} L${l}` : '') +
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
