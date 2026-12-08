import { Component, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { Crest } from '@ui/shared/crest';

import { reason, reasonTag } from '../core/format';
import { CountryView, International, NationalPlayer } from '../core/models';
import { CareerPage } from '../shared/career-page';

/** The four lines of a squad, the positions each takes, and the colour it is drawn in. */
const LINES: { key: string; line: string; short: string; one: string; colour: string }[] = [
  { key: 'GK', line: 'Goalkeepers', short: 'Keepers', one: 'keeper', colour: '#F5B83D' },
  { key: 'DEF', line: 'Defenders', short: 'Defenders', one: 'defender', colour: '#5AA9FF' },
  { key: 'MID', line: 'Midfielders', short: 'Midfield', one: 'midfielder', colour: '#3DD9C1' },
  { key: 'FWD', line: 'Forwards', short: 'Forwards', one: 'forward', colour: '#FF8C97' },
];

/** Keeper first, forwards last, as a squad list reads. */
const POSITIONS = ['GK', 'LB', 'CB', 'RB', 'DMF', 'CMF', 'LMF', 'RMF', 'AMF', 'LWF', 'RWF', 'SS', 'CF'];
const NAMES: Record<string, string> = {
  GK: 'keeper', LB: 'left back', CB: 'centre back', RB: 'right back', DMF: 'holding midfielder', CMF: 'central midfielder',
  LMF: 'left midfielder', RMF: 'right midfielder', AMF: 'attacking midfielder', LWF: 'left winger', RWF: 'right winger',
  SS: 'second striker', CF: 'centre forward',
};

type SortKey = 'pos' | 'name' | 'club' | 'age' | 'level' | 'form' | 'minutes' | 'caps' | 'goals' | 'fitness' | 'last';

/** The columns of the pool, and how a row is read for sorting by each. */
const COLUMNS: { key: SortKey; label: string; title: string; num?: boolean; value: (p: NationalPlayer) => number | string | null }[] = [
  { key: 'pos', label: 'Pos', title: 'Position', value: p => POSITIONS.indexOf(p.position) },
  { key: 'name', label: 'Player', title: 'Name', value: p => p.name },
  { key: 'club', label: 'Club', title: 'His club and its league', value: p => p.club },
  { key: 'age', label: 'Age', title: 'Age', num: true, value: p => p.age },
  { key: 'level', label: 'Ovr', title: 'Level', num: true, value: p => p.level },
  { key: 'form', label: 'Form', title: 'Form over his last five', num: true, value: p => p.form },
  { key: 'minutes', label: 'Club minutes', title: 'His share of his club\'s minutes this season', num: true, value: p => p.minutesShare },
  { key: 'caps', label: 'Caps', title: 'Caps for the country', num: true, value: p => p.caps },
  { key: 'goals', label: 'G', title: 'Goals for the country', num: true, value: p => p.intlGoals },
  { key: 'fitness', label: 'Fit', title: 'Fitness', num: true, value: p => (p.available ? p.fitness : -1) },
  { key: 'last', label: 'Last in', title: 'The last window he was called up for', value: p => p.lastCalled },
];
const ASCENDING = new Set<SortKey>(['pos', 'name', 'club', 'age']);

/**
 * Call-ups: who goes into the country's squad for a window (docs/mockups/national-call-ups.html).
 * The squad and the side are read on the Team tab's Squad and Tactics, so this screen is only the
 * choosing: what the window asks of the squad, everyone who could be picked read the way a
 * selector reads them — playing or not, in form or not — the 23 as they stand, and what is wrong
 * with them before they are named.
 */
@Component({
  selector: 'fl-country',
  imports: [Crest],
  template: `
    @if (country(); as k) {
      <div class="calls">
        <!-- ============================================================ the window -->
        <section class="strip">
          <div class="panel win">
            <span class="k">The window</span>
            <h1>{{ windowName(k.next?.id) }}</h1>
            <div class="state">
              @if (k.next; as w) {
                @if (w.locked) { <span class="pill">Squad fixed · played in</span> }
                @else if (w.open) { <span class="pill good"><i></i>Open · {{ short(w.from) }}–{{ short(w.to) }}</span> }
                @else { <span class="pill">Opens {{ short(w.from) }}</span> }
                @if (w.locksOn && !w.locked) { <span class="pill warn">Locks at kick-off, {{ short(w.locksOn) }}</span> }
              } @else { <span class="pill">No window ahead</span> }
            </div>
            <p>{{ ordinal(k.rank) }} in the world · W{{ k.record.won }} D{{ k.record.drawn }} L{{ k.record.lost }} since you took over</p>
          </div>

          <div class="panel games-card">
            <div class="head"><span class="k">What the squad is for</span><span class="muted">{{ gamesNote() }}</span></div>
            <div class="games">
              @for (m of windowMatches(); track m.id) {
                <div class="game" [class.played]="m.homeGoals !== null" [class.clash]="clashes().has(m.date)">
                  <span class="d"><b>{{ dayOf(m.date) }}</b><small>{{ monthOf(m.date) }}</small></span>
                  <span class="vs">{{ m.homeId === k.id ? 'v' : 'at' }} {{ opponent(k, m) }}
                    @if (m.homeGoals !== null) { <b class="sc">{{ m.homeGoals }}–{{ m.awayGoals }}</b> }</span>
                  <span class="c">{{ m.kind === 'friendly' ? 'Friendly' : m.kind }}</span>
                  @if (due(m)) { <button class="play" (click)="play(m)">Play</button> }
                </div>
              } @empty { <p class="empty-state">No matches in this window.</p> }
            </div>
          </div>

          <div class="panel meter">
            <div class="meter-head"><span class="k">Your squad</span>
              <span class="big n" [class.over]="chosen().size > limit">{{ chosen().size }}<small> / {{ limit }}</small></span></div>
            <div class="lines">
              @for (l of lineCounts(); track l.key) {
                <div class="line-meter">
                  <div class="t">{{ l.short }} <b [class.short]="l.have < l.want">{{ l.have }}/{{ l.want }}</b></div>
                  <div class="bar"><i [style.width.%]="Math.min(100, l.have / Math.max(1, l.want) * 100)" [style.background]="l.colour"></i></div>
                </div>
              }
            </div>
            <div class="acts">
              <button class="btn" [disabled]="!editable()" (click)="selectors()" title="Who the selectors would take today (Y)">Selectors' pick</button>
              <button class="btn" [disabled]="!editable() || !(k.lastSquad?.length)" (click)="last()"
                      [title]="k.lastWindow ? 'The squad of ' + windowName(k.lastWindow) : 'No squad named before'">Last squad</button>
              <button class="btn" [disabled]="!editable()" (click)="clear()">Clear</button>
              <button class="btn p" [disabled]="!editable() || chosen().size === 0 || chosen().size > limit" (click)="save()">Name the squad</button>
            </div>
          </div>
        </section>

        <!-- ================================================== the pool, and the squad -->
        <section class="body">
          <div class="panel pool">
            <div class="filters">
              <div class="seg" role="tablist" aria-label="Line">
                @for (f of lineFilters(); track f.key) {
                  <button role="tab" [class.on]="line() === f.key" [attr.aria-selected]="line() === f.key" (click)="line.set(f.key)">{{ f.label }}</button>
                }
              </div>
              <input class="search" type="search" placeholder="Search a name or club" [value]="query()" (input)="query.set($any($event.target).value)" />
              @for (t of toggles; track t.key) {
                <button class="tog" [class.on]="on().has(t.key)" [attr.aria-pressed]="on().has(t.key)" (click)="flip(t.key)">{{ t.label }}</button>
              }
              <span class="count muted">{{ shown().length }} of {{ k.poolTotal }}</span>
            </div>
            <div class="scroll">
              <table>
                <thead><tr>
                  <th></th>
                  @for (c of columns; track c.key) {
                    <th [class.num]="c.num" [class.sorted]="sort().key === c.key" [title]="c.title" (click)="sortBy(c.key)">
                      {{ c.label }}@if (sort().key === c.key) { {{ sort().desc ? '▼' : '▲' }} }</th>
                  }
                </tr></thead>
                <tbody>
                  @for (p of shown(); track p.id) {
                    <tr [class.in]="chosen().has(p.id)" [class.out]="!p.available" [class.open]="peek() === p.id" (click)="open(p)">
                      <td><button class="tick" [class.on]="chosen().has(p.id)" [disabled]="!editable() || (!p.available && !chosen().has(p.id))"
                                  [attr.aria-label]="(chosen().has(p.id) ? 'Let go ' : 'Call up ') + p.name" (click)="$event.stopPropagation(); toggle(p)">
                        {{ chosen().has(p.id) ? '✓' : p.available ? '+' : '–' }}</button></td>
                      <td><span class="pos" [style.color]="colourOf(p.line)" [style.background]="colourOf(p.line) + '22'">{{ p.position }}</span></td>
                      <td class="name"><span class="nm">{{ p.name }}</span>
                        @for (t of tagsOf(p); track t.text) { <span [class]="'tag ' + t.cls" [title]="t.title">{{ t.text }}</span> }</td>
                      <td class="club"><fl-crest kind="clubs" [id]="p.clubId || null" [name]="p.club" style="--crest-size: 16px" />
                        <span>{{ p.club }}@if (p.league) { <small> · {{ p.league }}</small> }</span></td>
                      <td class="num">{{ p.age }}</td>
                      <td class="num"><span class="ovr" [class.fair]="p.level < 77">{{ p.level }}</span></td>
                      <td class="num"><span class="form" [class.hot]="p.form >= 7.2" [class.cold]="p.form < 6.3">{{ p.form.toFixed(1) }}</span></td>
                      <td class="num">
                        @if (p.minutesShare !== null) {
                          <span class="mins"><span class="bar"><i [style.width.%]="p.minutesShare" [style.background]="p.minutesShare < 40 ? 'var(--accent)' : 'var(--good)'"></i></span>{{ p.minutesShare }}%</span>
                        } @else { <span class="muted">{{ p.clubId ? '—' : 'no club' }}</span> }
                      </td>
                      <td class="num">{{ p.caps }}</td>
                      <td class="num">{{ p.intlGoals }}</td>
                      <td class="num fit" [style.color]="p.available ? fitColour(p.fitness) : 'var(--danger)'">{{ p.available ? p.fitness + '%' : 'out' }}</td>
                      <td class="muted">{{ p.lastCalled ? windowShort(p.lastCalled) : 'never' }}</td>
                    </tr>
                    @if (peek() === p.id) {
                      <tr class="peek"><td [attr.colspan]="columns.length + 1"><div class="peek-in">
                        <div><span class="k">At his club</span>
                          <b>{{ p.clubId ? (p.seasonApps + ' apps, ' + p.seasonGoals + ' goals') : 'Without a club' }}</b>
                          <span class="why">{{ clubLine(p) }}</span></div>
                        <div><span class="k">In your XI he'd play</span>
                          <b>{{ p.bestSlot }} · {{ p.levelThere }}</b>
                          <span class="why">{{ xiLine(p) }}</span></div>
                        <div><span class="k">Room for him</span>
                          <b>{{ shortOf(p.line) }} {{ countOf(p.line) }} / {{ wantOf(p.line) }}</b>
                          <span class="why">{{ roomLine(p) }}</span></div>
                        <div><span class="k">Club and country</span>
                          <b>{{ p.clubPlaysInWindow ? 'His club plays in the window' : 'No clash' }}</b>
                          <span class="why">{{ p.clubPlaysInWindow ? 'He misses a club match to join you.' : 'Nothing of his club\\'s falls in the window.' }}</span>
                          <div class="peek-acts">
                            @if ((p.available || chosen().has(p.id)) && editable()) {
                              <button class="btn p" (click)="toggle(p)">{{ chosen().has(p.id) ? 'Let him go' : 'Call him up' }}</button>
                            }
                            @if (p.clubId) { <button class="btn" (click)="go('/team', p.clubId)">His club</button> }
                          </div></div>
                      </div></td></tr>
                    }
                  } @empty {
                    <tr><td [attr.colspan]="columns.length + 1" class="empty-state">Nobody fits those filters.</td></tr>
                  }
                </tbody>
              </table>
            </div>
          </div>

          <aside class="panel squad">
            <div class="squad-head"><h2>The {{ limit }}</h2>
              @if (squadSummary(); as s) { <span class="muted">avg {{ s.level }} · age {{ s.age }} · {{ s.caps }} caps</span> }</div>
            <div class="scroll">
              @for (g of groups(); track g.key) {
                <div class="group">
                  <h3>{{ g.line }} <b [class.short]="g.men.length < g.want">{{ g.men.length }} / {{ g.want }}</b></h3>
                  <div class="slots">
                    @for (p of g.men; track p.id) {
                      <div class="slot" [class.hurt]="!p.available || p.fitness < 85" (click)="open(p)">
                        <span class="pos" [style.color]="colourOf(p.line)" [style.background]="colourOf(p.line) + '22'">{{ p.position }}</span>
                        <span class="who"><b>{{ p.name }}</b><small>{{ p.club }} · {{ p.available ? (p.fitness < 85 ? p.fitness + '% fit' : p.caps + ' caps') : 'out' }}</small></span>
                        @if (p.inXi) { <span class="tag t-xi" title="In your XI on Tactics">XI</span> } @else if (p.caps === 0) { <span class="tag t-new">NEW</span> } @else { <span></span> }
                        @if (editable()) { <button class="x" [attr.aria-label]="'Let go ' + p.name" (click)="$event.stopPropagation(); toggle(p)">×</button> } @else { <span></span> }
                      </div>
                    }
                    @for (e of g.empty; track $index) {
                      <button class="slot empty" [disabled]="!editable()" (click)="line.set(g.key)">+ A {{ g.one }}</button>
                    }
                  </div>
                </div>
              }

              <div class="group">
                <h3>Before you name it</h3>
                <div class="checks">
                  @for (c of checks(); track c.text) {
                    <div class="check">
                      <i [style.background]="c.colour"></i>
                      <span>{{ c.text }}<small>{{ c.sub }}</small></span>
                      @if (c.link; as l) { <button class="link" (click)="l.run()">{{ l.label }} ›</button> } @else { <span></span> }
                    </div>
                  } @empty { <p class="muted small">Nothing to worry about.</p> }
                </div>
              </div>
            </div>
          </aside>
        </section>
      </div>
    } @else {
      <div class="calls empty">
        <section class="panel"><p class="muted">
          You manage no country. National jobs appear on the Jobs screen alongside the club ones.
        </p></section>
      </div>
    }
  `,
  styles: `
    :host { display: block; height: 100%; }
    .calls { display: flex; flex-direction: column; gap: 16px; height: 100%; min-height: 0; }
    .calls.empty { display: block; }
    .k { font: 600 10px var(--body-font); letter-spacing: .14em; text-transform: uppercase; color: var(--faint); }
    .muted { color: var(--faint); font-size: 12px; }
    .small { font-size: 11px; }
    .n { font-family: var(--heading); font-variant-numeric: tabular-nums; }
    .scroll { flex: 1; min-height: 0; overflow-y: auto; }

    /* ---------------------------------------------------------------- the window strip */
    .strip { display: grid; grid-template-columns: 320px minmax(0, 1fr) 460px; gap: 16px; flex: none; }
    .win h1 { margin: 6px 0 2px; font: 800 30px/1 var(--heading); }
    .win .state { display: flex; gap: 8px; margin-top: 10px; flex-wrap: wrap; }
    .win p { margin: 10px 0 0; color: var(--faint); font-size: 12px; }
    .pill { display: inline-flex; align-items: center; gap: 6px; padding: 4px 10px; border-radius: 999px; font: 600 11px var(--body-font);
      background: rgba(255,255,255,.04); border: 1px solid var(--line-strong); color: var(--muted); white-space: nowrap; }
    .pill.good { background: var(--good-soft); border-color: transparent; color: var(--good); }
    .pill.warn { background: var(--accent-soft); border-color: transparent; color: var(--accent); }
    .pill i { width: 6px; height: 6px; border-radius: 50%; background: currentColor; }
    .games-card .head { display: flex; justify-content: space-between; align-items: center; margin-bottom: 10px; gap: 10px; }
    .games { display: grid; grid-template-columns: repeat(auto-fill, minmax(180px, 1fr)); gap: 10px; }
    .game { position: relative; padding: 10px 12px; border-radius: 12px; background: rgba(255,255,255,.03); border: 1px solid var(--line);
      display: grid; grid-template-columns: 40px minmax(0, 1fr); gap: 2px 10px; align-items: center; }
    .game.clash { border-color: rgba(255, 92, 108, .45); }
    .game.played { opacity: .6; }
    .game .d { grid-row: span 2; text-align: center; }
    .game .d b { display: block; font: 700 22px/1 var(--heading); }
    .game .d small { font-size: 10px; color: var(--faint); letter-spacing: .1em; }
    .game .vs { font-weight: 600; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .game .sc { margin-left: 6px; font-family: var(--heading); }
    .game .c { font-size: 11px; color: var(--faint); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .game .play { position: absolute; right: 8px; top: 8px; padding: 3px 10px; border: 0; border-radius: 8px; cursor: pointer;
      background: var(--accent); color: var(--accent-ink); font: 700 12px var(--heading); }
    .meter-head { display: flex; align-items: baseline; justify-content: space-between; }
    .meter-head .big { font: 800 32px/1 var(--heading); }
    .meter-head .big small { font-size: 17px; color: var(--faint); }
    .meter-head .big.over { color: var(--danger); }
    .lines { display: grid; grid-template-columns: repeat(4, 1fr); gap: 8px; margin-top: 10px; }
    .line-meter { padding: 7px 9px; border-radius: 10px; background: rgba(255,255,255,.03); border: 1px solid var(--line); }
    .line-meter .t { display: flex; justify-content: space-between; font-size: 11px; color: var(--muted); }
    .line-meter .t b { font: 700 14px var(--heading); color: var(--text); }
    .bar { height: 5px; border-radius: 3px; background: rgba(255,255,255,.07); margin-top: 6px; overflow: hidden; }
    .bar i { display: block; height: 100%; border-radius: 3px; }
    b.short { color: var(--accent) !important; }
    .acts { display: flex; gap: 8px; margin-top: 12px; }
    .btn { flex: 1; padding: 8px 10px; border-radius: 10px; border: 1px solid var(--line-strong); background: rgba(255,255,255,.04);
      color: var(--text); font: 600 12px var(--body-font); cursor: pointer; white-space: nowrap; }
    .btn:hover:not(:disabled) { background: var(--hover); }
    .btn:disabled { opacity: .4; cursor: default; }
    .btn.p { background: var(--accent); color: var(--accent-ink); border-color: transparent; font: 700 14px var(--heading); flex: 1.4; }

    /* ---------------------------------------------------------------- the pool */
    .body { display: grid; grid-template-columns: minmax(0, 1fr) 460px; gap: 16px; flex: 1; min-height: 0; }
    .pool, .squad { min-height: 0; display: flex; flex-direction: column; }
    .filters { display: flex; gap: 8px; align-items: center; flex-wrap: wrap; margin-bottom: 10px; flex: none; }
    .seg { display: flex; padding: 3px; border-radius: 10px; background: rgba(255,255,255,.04); border: 1px solid var(--line); }
    .seg button { padding: 5px 11px; border: 0; border-radius: 7px; background: transparent; color: var(--muted); font: 600 12px var(--body-font); cursor: pointer; }
    .seg button.on { background: rgba(255,255,255,.1); color: var(--text); }
    .search { width: 210px; padding: 7px 12px; border-radius: 10px; background: rgba(7,10,18,.55); border: 1px solid var(--line); color: var(--text); font: inherit; }
    .tog { padding: 5px 10px; border-radius: 999px; font: 600 11px var(--body-font); border: 1px solid var(--line-strong); background: transparent; color: var(--muted); cursor: pointer; }
    .tog.on { background: var(--info-soft); border-color: transparent; color: var(--info); }
    .count { margin-left: auto; }
    table { width: 100%; border-collapse: collapse; }
    th { position: sticky; top: 0; z-index: 1; background: #111827; text-align: left; font: 600 10px var(--body-font); letter-spacing: .1em;
      text-transform: uppercase; color: var(--faint); padding: 6px 8px 8px; border-bottom: 1px solid var(--line); white-space: nowrap; cursor: pointer; }
    th.num, td.num { text-align: right; }
    th.sorted { color: var(--accent); }
    td { padding: 6px 8px; border-bottom: 1px solid var(--row-line); white-space: nowrap; vertical-align: middle; font-size: 13px; }
    tbody tr { cursor: pointer; }
    tbody tr:hover td { background: var(--hover); }
    tr.in td { background: rgba(245, 184, 61, .05); }
    tr.out td { opacity: .5; }
    tr.open td { background: rgba(90, 169, 255, .07); border-bottom: none; }
    .tick { width: 22px; height: 22px; border-radius: 6px; border: 0; display: grid; place-items: center; cursor: pointer;
      background: rgba(255,255,255,.08); color: var(--muted); font: 700 12px var(--body-font); }
    .tick.on { background: var(--accent); color: var(--accent-ink); }
    .tick:disabled { cursor: default; }
    .pos { display: inline-block; min-width: 36px; text-align: center; padding: 2px 6px; border-radius: 6px; font: 700 10px var(--body-font); }
    td.name { max-width: 300px; overflow: hidden; text-overflow: ellipsis; }
    .nm { font-weight: 600; }
    .tag { display: inline-block; margin-left: 6px; padding: 1px 6px; border-radius: 5px; font: 700 9px var(--body-font); letter-spacing: .06em; vertical-align: 1px; }
    .t-new { background: var(--purple-soft); color: #B3A8FF; }
    .t-form { background: var(--good-soft); color: var(--good); }
    .t-bench { background: var(--accent-soft); color: var(--accent); }
    .t-out { background: var(--danger-soft); color: var(--danger); }
    .t-xi { background: rgba(255,255,255,.1); color: var(--text); }
    td.club { color: var(--muted); max-width: 260px; overflow: hidden; text-overflow: ellipsis; }
    td.club fl-crest { vertical-align: -3px; margin-right: 6px; }
    td.club small { color: var(--faint); }
    .ovr { display: inline-block; min-width: 30px; text-align: center; padding: 2px 0; border-radius: 6px; font: 700 14px var(--heading);
      background: var(--good-soft); color: #6FE6D3; }
    .ovr.fair { background: var(--accent-soft); color: var(--accent); }
    .form { font-family: var(--heading); font-size: 14px; }
    .form.hot { color: var(--good); } .form.cold { color: var(--accent); }
    .mins { display: inline-flex; align-items: center; gap: 6px; }
    .mins .bar { width: 54px; margin: 0; }
    .fit { font-weight: 600; }
    .peek td { padding: 2px 8px 12px; background: rgba(90, 169, 255, .07); cursor: default; }
    .peek-in { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 12px; padding: 10px 12px; border-radius: 12px;
      background: rgba(7,10,18,.45); border: 1px solid var(--line); white-space: normal; }
    .peek-in b { display: block; font: 700 16px var(--heading); margin-top: 2px; }
    .peek-in .why { color: var(--muted); font-size: 12px; }
    .peek-acts { display: flex; gap: 8px; margin-top: 8px; }
    .peek-acts .btn { flex: 0 0 auto; padding: 6px 14px; }

    /* ---------------------------------------------------------------- the squad */
    .squad-head { display: flex; align-items: baseline; justify-content: space-between; margin-bottom: 8px; flex: none; }
    .squad-head h2 { margin: 0; font: 700 20px var(--heading); }
    .group { margin-bottom: 12px; }
    .group h3 { margin: 4px 0 6px; display: flex; justify-content: space-between; font: 600 10px var(--body-font); letter-spacing: .14em;
      text-transform: uppercase; color: var(--faint); }
    .group h3 b { font: 700 13px var(--heading); letter-spacing: 0; color: var(--muted); }
    .slots { display: grid; grid-template-columns: 1fr 1fr; gap: 6px; }
    .slot { display: grid; grid-template-columns: 34px minmax(0, 1fr) auto 16px; gap: 8px; align-items: center; padding: 6px 8px;
      border-radius: 9px; background: rgba(255,255,255,.035); border: 1px solid var(--line); cursor: pointer; }
    .slot .who { min-width: 0; }
    .slot .who b { display: block; font-size: 12px; font-weight: 600; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .slot .who small { display: block; font-size: 10px; color: var(--faint); overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .slot .tag { margin: 0; }
    .slot .x { border: 0; background: none; color: var(--faint); cursor: pointer; font-size: 14px; padding: 0; }
    .slot .x:hover { color: var(--danger); }
    .slot.hurt { border-color: rgba(255, 92, 108, .35); }
    .slot.empty { display: block; border-style: dashed; border-color: var(--accent-line); background: transparent; color: var(--accent);
      font: 600 12px var(--body-font); text-align: center; }
    .slot.empty:disabled { opacity: .5; cursor: default; }
    .checks { display: flex; flex-direction: column; gap: 8px; }
    .check { display: grid; grid-template-columns: 8px minmax(0, 1fr) auto; gap: 10px; align-items: center; padding: 8px 10px;
      border-radius: 10px; background: rgba(255,255,255,.03); border: 1px solid var(--line); font-size: 12px; }
    .check i { width: 8px; height: 8px; border-radius: 50%; }
    .check small { display: block; color: var(--faint); font-size: 11px; margin-top: 1px; }
    .check .link { border: 0; background: none; color: var(--accent); font: 600 11px var(--body-font); cursor: pointer; white-space: nowrap; }

    @media (max-width: 1500px) {
      .strip { grid-template-columns: 280px minmax(0, 1fr) 400px; }
      .body { grid-template-columns: minmax(0, 1fr) 400px; }
    }
  `,
})
export class CountryPage extends CareerPage {
  private readonly router = inject(Router);
  protected override readonly hints = 'A Call up · X Name the squad · Y Selectors\' pick';
  protected override readonly hasSecondary = true;
  protected readonly Math = Math;
  protected readonly limit = 23;
  protected readonly columns = COLUMNS;

  protected readonly country = signal<CountryView | null>(null);
  protected readonly chosen = signal<Set<number>>(new Set());
  /** The player opened out under his row. */
  protected readonly peek = signal<number | null>(null);

  // ---- the window ----

  /** The squad can be changed: the window is open and the country has not played in it yet. */
  protected readonly editable = computed(() => !!this.country()?.next?.open && !this.country()?.next?.locked);

  protected readonly windowMatches = computed(() => this.country()?.windowMatches ?? []);

  /** Days the country plays twice: a clash the squad has to be deep enough for. */
  protected readonly clashes = computed(() => {
    const seen = new Map<string, number>();
    for (const m of this.windowMatches()) seen.set(m.date, (seen.get(m.date) ?? 0) + 1);
    return new Set([...seen].filter(([, n]) => n > 1).map(([d]) => d));
  });

  protected readonly gamesNote = computed(() => {
    const list = this.windowMatches();
    if (!list.length) return '';
    const days = Math.round((Date.parse(list[list.length - 1].date) - Date.parse(list[0].date)) / 86_400_000) + 1;
    return `${list.length} match${list.length === 1 ? '' : 'es'} in ${days} day${days === 1 ? '' : 's'}`;
  });

  protected due(m: International) {
    return m.homeGoals === null && m.date <= (this.state.info()?.date ?? '');
  }

  // ---- the pool ----

  protected readonly line = signal('ALL');
  protected readonly query = signal('');
  protected readonly on = signal<Set<string>>(new Set(['fit']));
  protected readonly toggles = [
    { key: 'fit', label: 'Fit only' }, { key: 'starting', label: 'Starting for his club' },
    { key: 'uncapped', label: 'Uncapped' }, { key: 'young', label: 'Under 23' }, { key: 'xi', label: 'In your XI' },
  ];
  protected readonly sort = signal<{ key: SortKey; desc: boolean }>({ key: 'level', desc: true });

  protected readonly lineFilters = computed(() => {
    const pool = this.country()?.pool ?? [];
    return [{ key: 'ALL', label: 'All' }, ...LINES.map(l => ({ key: l.key, label: `${l.key} ${pool.filter(p => p.line === l.line).length}` }))];
  });

  protected readonly shown = computed(() => {
    const k = this.country();
    if (!k) return [];
    const line = LINES.find(l => l.key === this.line())?.line;
    const q = this.query().trim().toLowerCase();
    const on = this.on();
    const chosen = this.chosen();
    const list = k.pool.filter(p =>
      (!line || p.line === line)
      && (!q || p.name.toLowerCase().includes(q) || p.club.toLowerCase().includes(q))
      && (!on.has('fit') || p.available || chosen.has(p.id))
      && (!on.has('starting') || (p.minutesShare ?? 0) >= 60)
      && (!on.has('uncapped') || p.caps === 0)
      && (!on.has('young') || p.age < 23)
      && (!on.has('xi') || p.inXi));
    const { key, desc } = this.sort();
    const col = COLUMNS.find(c => c.key === key)!;
    return [...list].sort((a, b) => {
      const x = col.value(a), y = col.value(b);
      if (x === y) return b.level - a.level;
      if (x === null) return 1;
      if (y === null) return -1;
      const c = typeof x === 'string' ? x.localeCompare(y as string) : x - (y as number);
      return desc ? -c : c;
    });
  });

  protected sortBy(key: SortKey) {
    const now = this.sort();
    this.sort.set(now.key === key ? { key, desc: !now.desc } : { key, desc: !ASCENDING.has(key) });
  }

  protected flip(key: string) {
    this.on.update(set => {
      const next = new Set(set);
      if (next.has(key)) next.delete(key); else next.add(key);
      return next;
    });
  }

  protected tagsOf(p: NationalPlayer) {
    const tags: { text: string; cls: string; title: string }[] = [];
    if (!p.available) tags.push({ text: reasonTag(p.unavailable) || 'OUT', cls: 't-out', title: reason(p.unavailable) });
    if (p.inXi) tags.push({ text: 'XI', cls: 't-xi', title: 'In your XI on Tactics' });
    if (p.caps === 0) tags.push({ text: 'UNCAPPED', cls: 't-new', title: 'Never played for the country' });
    if (p.form >= 7.2) tags.push({ text: 'IN FORM', cls: 't-form', title: `Form ${p.form.toFixed(1)} over his last five` });
    if (p.clubId && p.minutesShare !== null && p.minutesShare < 30)
      tags.push({ text: 'NOT PLAYING', cls: 't-bench', title: `${p.minutesShare}% of his club's minutes` });
    return tags;
  }

  protected open(p: NationalPlayer) {
    this.peek.set(this.peek() === p.id ? null : p.id);
  }

  protected clubLine(p: NationalPlayer) {
    if (!p.clubId) return 'A free agent: fit, but with no matches behind him.';
    const share = p.minutesShare === null ? 'No minutes counted yet this season' : `${p.minutesShare}% of his club's minutes`;
    return `${share}; form ${p.form.toFixed(1)} over his last five.`;
  }

  protected xiLine(p: NationalPlayer) {
    if (p.inXi) return 'He is in your XI already.';
    if (!p.occupant) return 'The place is empty: he would walk in.';
    const diff = (p.levelThere ?? 0) - (p.occupantLevel ?? 0);
    return diff > 0 ? `Better there than ${p.occupant} (${p.occupantLevel}).`
      : diff === 0 ? `Level with ${p.occupant} there.` : `${p.occupant} is better there (${p.occupantLevel}): cover, not a starter.`;
  }

  protected roomLine(p: NationalPlayer) {
    if (this.chosen().has(p.id)) return 'He is in the squad.';
    if (this.chosen().size >= this.limit) return 'The squad is full: someone has to go first.';
    return this.countOf(p.line) < this.wantOf(p.line) ? 'A place is free in his line.' : 'His line is full, but the squad has room.';
  }

  // ---- the squad ----

  private readonly byId = computed(() => new Map((this.country()?.pool ?? []).map(p => [p.id, p])));
  private readonly picked = computed(() => [...this.chosen()].map(id => this.byId().get(id)).filter((p): p is NationalPlayer => !!p));

  protected wantOf(line: string) {
    return this.country()?.shape?.find(s => s.label === line)?.value ?? 0;
  }

  protected countOf(line: string) {
    return this.picked().filter(p => p.line === line).length;
  }

  protected shortOf(line: string) {
    return LINES.find(l => l.line === line)?.short ?? line;
  }

  protected colourOf(line: string) {
    return LINES.find(l => l.line === line)?.colour ?? '#8a94a8';
  }

  protected readonly lineCounts = computed(() =>
    LINES.map(l => ({ ...l, have: this.countOf(l.line), want: this.wantOf(l.line) })));

  protected readonly groups = computed(() => {
    let left = Math.max(0, this.limit - this.chosen().size);
    return LINES.map(l => {
      const men = this.picked().filter(p => p.line === l.line)
        .sort((a, b) => POSITIONS.indexOf(a.position) - POSITIONS.indexOf(b.position) || b.level - a.level);
      const missing = Math.min(left, Math.max(0, this.wantOf(l.line) - men.length));
      left -= missing;
      return { ...l, men, want: this.wantOf(l.line), empty: Array.from({ length: missing }) };
    });
  });

  protected readonly squadSummary = computed(() => {
    const list = this.picked();
    if (!list.length) return null;
    const avg = (f: (p: NationalPlayer) => number) => Math.round(list.reduce((n, p) => n + f(p), 0) / list.length * 10) / 10;
    return { level: avg(p => p.level), age: avg(p => p.age), caps: list.reduce((n, p) => n + p.caps, 0) };
  });

  /** What is wrong with the squad as it stands, worst first. */
  protected readonly checks = computed(() => {
    const k = this.country();
    if (!k) return [];
    const out: { text: string; sub: string; colour: string; link?: { label: string; run: () => void } }[] = [];
    const picked = this.picked();
    const chosen = this.chosen();
    const xi = k.pool.filter(p => p.inXi);
    const gone = xi.filter(p => !chosen.has(p.id) || !p.available);
    if (gone.length && chosen.size > 0)
      out.push({
        text: `${gone.length} of your XI ${gone.length === 1 ? 'is' : 'are'} not in the squad or not fit`,
        sub: gone.map(p => p.name).slice(0, 3).join(', ') + ' — the best left take their places',
        colour: 'var(--danger)', link: { label: 'Tactics', run: () => this.go('/tactics') },
      });
    if (chosen.size > this.limit)
      out.push({ text: `${chosen.size - this.limit} too many`, sub: `A squad is ${this.limit} at most`, colour: 'var(--danger)' });
    // every place your XI plays wants a man behind the one in it
    const places = [...new Set(xi.map(p => p.bestSlot).filter((s): s is string => !!s))];
    for (const place of places) {
      const cover = picked.filter(p => p.position === place && p.available).length;
      if (cover < 2 && chosen.size > 0)
        out.push({
          text: cover === 0 ? `No ${NAMES[place] ?? place}` : `One ${NAMES[place] ?? place}`,
          sub: cover === 0 ? 'Someone plays out of position there' : 'Nobody to rest him or to come on for him',
          colour: 'var(--accent)',
          link: { label: 'Show them', run: () => this.line.set(LINES.find(l => l.line === lineOfPlace(place))?.key ?? 'ALL') },
        });
    }
    const list = this.windowMatches();
    if (list.length >= 3 || this.clashes().size)
      out.push({
        text: `${this.gamesNote()}${this.clashes().size ? ', two on one day' : ''}`,
        sub: 'Take enough to rotate: the same eleven tire match by match', colour: 'var(--accent)',
      });
    const busy = picked.filter(p => p.clubPlaysInWindow);
    if (busy.length)
      out.push({ text: `${busy.length} miss a club match to join you`, sub: busy.map(p => p.name).slice(0, 3).join(', '), colour: 'var(--info)' });
    const own = picked.filter(p => k.myClubId !== null && p.clubId === k.myClubId);
    if (own.length)
      out.push({ text: `Your own club gives up ${own.length}`, sub: own.map(p => p.name).join(', '), colour: 'var(--info)' });
    return out;
  });

  // ---- choosing ----

  protected toggle(p: NationalPlayer) {
    if (!this.editable() || (!p.available && !this.chosen().has(p.id))) return;
    this.chosen.update(set => {
      const next = new Set(set);
      if (next.has(p.id)) next.delete(p.id);
      else if (next.size < this.limit) next.add(p.id);
      return next;
    });
  }

  protected selectors() {
    this.chosen.set(new Set(this.country()?.selectorsPick ?? []));
  }

  /** The squad of the window before, without anyone who cannot be taken now. */
  protected last() {
    const ok = new Set((this.country()?.pool ?? []).filter(p => p.available).map(p => p.id));
    this.chosen.set(new Set((this.country()?.lastSquad ?? []).filter(id => ok.has(id))));
  }

  protected clear() {
    this.chosen.set(new Set());
  }

  protected async save() {
    if (!this.editable()) return;
    const ok = await this.notify.guard(() => this.api.pickNationalSquad([...this.chosen()]));
    if (ok) this.notify.info(`${this.chosen().size} named.`);
    await this.state.changed();
  }

  protected override primary() {
    void this.save();
  }

  protected override secondary() {
    if (this.editable()) this.selectors();
  }

  protected override async load() {
    const k = await this.api.country();
    this.country.set(k);
    // a window with nobody named yet starts from the selectors' pick, as the selectors would send it
    this.chosen.set(new Set(k?.picked?.length ? k.picked : k?.next?.open ? k.selectorsPick ?? [] : []));
  }

  protected go(path: string, id?: number) {
    void this.router.navigate([path], id ? { queryParams: { id } } : {});
  }

  // ---- matches ----

  protected opponent(k: CountryView, m: International) {
    return m.homeId === k.id ? m.away : m.home;
  }

  protected async play(m: International) {
    // a qualifier, a tournament match and a friendly are fixtures of yours like a league match:
    // they are played on match day, where the line-up, the team talk and FL26 are
    const all = await this.api.fixtures({ side: 'nation' });
    const f = all.find(x => x.id > 0 && x.date === m.date && x.homeId === m.homeId && x.awayId === m.awayId);
    if (f || m.kind !== 'friendly') {
      void this.router.navigate(['/matchday'], { queryParams: f ? { fixture: f.id } : {} });
      return;
    }
    let said = '';
    const ok = await this.notify.guard(async () => { said = (await this.api.simulateInternational(m.id)).message; });
    if (ok && said) this.notify.info(said);
    await this.state.changed();
  }

  // ---- words ----

  protected windowName(id: string | null | undefined) {
    if (!id) return 'No window';
    const [y, mo] = id.split('-').map(Number);
    return new Date(y, (mo || 1) - 1, 1).toLocaleDateString('en-GB', { month: 'long', year: 'numeric' });
  }

  protected windowShort(id: string) {
    const [y, mo] = id.split('-').map(Number);
    return new Date(y, (mo || 1) - 1, 1).toLocaleDateString('en-GB', { month: 'short', year: 'numeric' });
  }

  protected short(iso: string) {
    return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { day: 'numeric', month: 'short' });
  }

  protected dayOf(iso: string) {
    return new Date(iso + 'T12:00:00').getDate();
  }

  protected monthOf(iso: string) {
    return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { month: 'short' }).toUpperCase();
  }

  protected ordinal(n: number) {
    const s = n % 100 >= 11 && n % 100 <= 13 ? 'th' : ({ 1: 'st', 2: 'nd', 3: 'rd' } as Record<number, string>)[n % 10] ?? 'th';
    return `${n}${s}`;
  }

  protected fitColour(value: number) {
    return value >= 85 ? 'var(--good)' : value >= 70 ? 'var(--accent)' : 'var(--danger)';
  }
}

/** The line a place in the XI belongs to. */
function lineOfPlace(place: string) {
  return place === 'GK' ? 'Goalkeepers'
    : ['LB', 'CB', 'RB'].includes(place) ? 'Defenders'
    : ['DMF', 'CMF', 'LMF', 'RMF', 'AMF'].includes(place) ? 'Midfielders' : 'Forwards';
}
