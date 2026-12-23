import { Component, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { reason, reasonShort, reasonTag, money, status } from '../core/format';
import { DressingRoomView, PlayerCard, SquadRow } from '../core/models';
import { CareerPage } from '../shared/career-page';
import { PlayerActions } from '../shared/player-actions';
import {
  LINES, SquadFlow, barColour, endingSoon, firstName, fitColour, initials, lastName, lineColour, monthYear, shortName, tier,
} from './squad-common';

/** The groups LT / RT step through: what needs you first, then everybody, then each line. */
const GROUPS = ['Needs attention', 'All', ...LINES.map(l => l.name)];

/** What Y steps the order through, and what the list header calls each. */
const SORTS: { key: string; label: string }[] = [
  { key: 'pos', label: 'Position' }, { key: 'ovr', label: 'Level' }, { key: 'pot', label: 'Potential' }, { key: 'age', label: 'Age' },
  { key: 'form', label: 'Form' }, { key: 'fit', label: 'Fitness' }, { key: 'apps', label: 'Appearances' }, { key: 'value', label: 'Value' },
  { key: 'ends', label: 'Contract' },
];

/** Keeper first, forwards last, as a squad list reads (CareerGame.Order). */
const POSITIONS = ['GK', 'LB', 'CB', 'RB', 'DMF', 'CMF', 'LMF', 'RMF', 'AMF', 'LWF', 'RWF', 'SS', 'CF'];
const order = (position: string) => {
  const i = POSITIONS.indexOf(position);
  return i < 0 ? POSITIONS.length : i;
};

/** The columns of the squad list, and how a row is read for sorting by each; position sorts by the list's own order. */
const COLUMNS: { key: string; label: string; title: string; num?: boolean; value?: (r: SquadRow) => number | string | null }[] = [
  { key: 'pos', label: 'Pos', title: 'Position' },
  { key: 'name', label: 'Player', title: 'Name', value: r => r.name },
  { key: 'age', label: 'Age', title: 'Age', num: true, value: r => r.age },
  { key: 'ovr', label: 'Ovr', title: 'Level', num: true, value: r => r.level },
  { key: 'pot', label: 'Pot', title: 'What the staff think he can become', num: true,
    value: r => (r.potential ? Number(r.potential.split(/[^0-9]+/).filter(Boolean).pop()) : null) },
  { key: 'chg', label: '±', title: 'Level gained since the season began', num: true, value: r => r.levelChange },
  { key: 'fit', label: 'Fit', title: 'Fitness', num: true, value: r => r.fitness },
  { key: 'form', label: 'Form', title: 'Form over the last five', num: true, value: r => r.form },
  { key: 'apps', label: 'Apps', title: 'Appearances this season', num: true, value: r => r.apps },
  { key: 'goals', label: 'G', title: 'Goals this season', num: true, value: r => r.goals },
  { key: 'ast', label: 'A', title: 'Assists this season', num: true, value: r => r.assists },
  { key: 'rating', label: 'Rtg', title: 'Average match rating', num: true, value: r => r.rating },
  { key: 'value', label: 'Value', title: 'Market value', num: true, value: r => r.value },
  { key: 'wage', label: 'Wage', title: 'Wage a week', num: true, value: r => r.wage },
  { key: 'role', label: 'Role', title: 'Squad status', value: r => r.status },
  { key: 'ends', label: 'Contract', title: 'When his contract ends', num: true, value: r => r.contractEnds },
];

/**
 * The B team's columns (docs/b-team-plan.md, mockup 119): the club's, with his games for the first
 * team this season beside his level.
 */
const RESERVE_COLUMNS: typeof COLUMNS = [
  ...COLUMNS.slice(0, 4),
  { key: 'first', label: '1st', title: 'Games for the first team this season', num: true, value: r => r.firstTeam ?? 0 },
  ...COLUMNS.slice(4),
];

/**
 * A national squad's columns: no contracts, wages or potential — a country pays nobody and
 * develops nobody — but each man's club, and his caps, goals and ratings for the country.
 */
const NATION_COLUMNS: typeof COLUMNS = [
  COLUMNS[0], COLUMNS[1],
  { key: 'club', label: 'Club', title: 'The club he plays for', value: r => r.club ?? '' },
  COLUMNS[2], COLUMNS[3],
  { key: 'fit', label: 'Fit', title: 'Fitness', num: true, value: r => r.fitness },
  { key: 'form', label: 'Form', title: 'Form over the last five', num: true, value: r => r.form },
  { key: 'apps', label: 'Caps', title: 'Caps for the country', num: true, value: r => r.apps },
  { key: 'goals', label: 'G', title: 'Goals for the country', num: true, value: r => r.goals },
  { key: 'ast', label: 'A', title: 'Assists for the country', num: true, value: r => r.assists },
  { key: 'rating', label: 'Rtg', title: 'Average rating for the country', num: true, value: r => r.rating },
  { key: 'value', label: 'Value', title: 'Market value', num: true, value: r => r.value },
];

/** Columns that read best smallest first when you first sort by them. */
const ASCENDING = new Set(['pos', 'name', 'age', 'ends', 'role', 'club']);

/** The six sides of the radar, and the abilities each one averages. */
const RADAR: [string, string[]][] = [
  ['Attack', ['Offensive Awareness', 'Finishing', 'Heading']],
  ['Technique', ['Ball Control', 'Dribbling', 'Tight Possession', 'Curl']],
  ['Passing', ['Low Pass', 'Lofted Pass', 'Place Kicking']],
  ['Speed', ['Speed', 'Acceleration']],
  ['Physical', ['Physical Contact', 'Jump', 'Stamina', 'Balance']],
  ['Defence', ['Defensive Awareness', 'Ball Winning', 'Aggression']],
];

/**
 * The squad: the shape of it across the top, one list of every player under that (by position
 * until you sort it by another column), and the player you have picked opened out beside it.
 *
 * On a pad (docs/mockups/team-gamepad.html) the list is the one thing that takes the focus: up
 * and down move the row and the card beside it follows; LT / RT step through the groups, Y the
 * order, and A opens his page, where the things you can do with him are.
 */
@Component({
  selector: 'fl-squad',
  template: `
    <div class="squad">
      <!-- --------------------------------------------------- the shape of it -->
      <div class="strip">
        <div class="title">
          <span class="label team">{{ nation() ? 'National squad' : reserve() ? state.info()?.reserve : 'First team' }} · {{ rows().length }} players</span>
          <h1>Squad</h1>
          <p>Avg level <b class="n">{{ averages().level }}</b> · age <b class="n">{{ averages().age }}</b>
             · value <b class="n">{{ money(averages().value) }}</b></p>
        </div>

        @for (m of minis(); track m.title) {
          <section class="panel mini">
            <div class="mini-head"><span class="label">{{ m.title }}</span><span class="muted">{{ m.note }}</span></div>
            <div class="bars" role="img" [attr.aria-label]="m.aria">
              @for (b of m.bars; track b.key) {
                <div class="col">
                  <span class="n">{{ b.value }}</span>
                  <span class="bar" [style.height.%]="b.height" [style.background]="b.colour"></span>
                  <span class="key">{{ b.key }}</span>
                </div>
              }
            </div>
          </section>
        }

        <section class="panel warnings">
          <span class="label hot">Squad warnings</span>
          @for (w of warnings(); track w.text) {
            <div class="warn">
              <i [style.background]="w.colour" [style.boxShadow]="'0 0 0 3px ' + w.halo"></i>
              <span><b>{{ w.text }}</b> <span class="muted">{{ w.sub }}</span></span>
            </div>
          }
          @if (warnings().length === 0) { <p class="muted">Nothing to worry about today.</p> }
        </section>
      </div>

      <!-- ------------------------------------------------------- the squad list -->
      <div class="body">
        <section class="panel list" aria-label="Squad list">
          <div class="groups" role="tablist">
            <span class="lt">LT</span>
            @for (g of groupNames; track g; let gi = $index) {
              <button role="tab" tabindex="-1" class="group" [class.on]="tab() === gi" [class.hot]="gi === 0 && attention().length > 0"
                      [attr.aria-selected]="tab() === gi" (click)="selectTab(gi)">{{ g }} · {{ groupCount(gi) }}</button>
            }
            <span class="lt">RT</span>
            <span class="spacer"></span>
            <span class="sorted">Sorted by <b>{{ sortLabel() }}</b> <span class="lt">Y</span></span>
          </div>
          <div class="scroll">
            <table>
              <thead>
                <tr>
                  @for (c of cols(); track c.key) {
                    <th [class.num]="c.num" [class.on]="sort().key === c.key" [title]="c.title" (click)="sortBy(c.key)">{{ c.label }}{{ arrow(c.key) }}</th>
                  }
                </tr>
              </thead>
              <tbody>
                @for (p of list(); track p.id; let i = $index) {
                  <tr [class.on]="p.id === picked()" [class.gap]="newLine(i)" (click)="pick(p.id)" (dblclick)="open(p.id)"
                      [attr.tabindex]="p.id === picked() ? 0 : -1" [attr.data-row]="p.id" (focus)="focusRow(p.id)"
                      (keydown)="rowKey($event, i)" [attr.aria-selected]="p.id === picked()">
                    <td><span class="pos" [style.background]="lineColour(p.position) + '22'" [style.color]="lineColour(p.position)">{{ p.position }}</span></td>
                    <td class="name">
                      <span class="nm">{{ p.name }}</span>
                      @if (p.slot) { <span class="xi" title="In your starting XI">XI</span> }
                      @if (p.unavailable) { <span class="flag out" [title]="reason(p.unavailable)">{{ reasonTag(p.unavailable) }}</span> }
                      @if (p.loan) { <span class="flag loan" [title]="p.loan">LOAN</span> }
                      @if (p.leaving) { <span class="flag loan" [title]="p.leaving">LEAVING</span> }
                      @if (p.overAge) { <span class="flag over" title="Over 23: one of the three over-age men the B team may field">23+</span> }
                      @if (p.picked) { <span class="flag first" title="Named for the first team's next match">1ST</span> }
                    </td>
                    @if (nation()) { <td class="club">{{ p.club }}</td> }
                    <td class="num">{{ p.age }}</td>
                    <td class="num"><span class="ovr n" [class]="tier(p.level)">{{ p.level }}</span></td>
                    @if (reserve()) { <td class="num">{{ p.firstTeam || '' }}</td> }
                    @if (!nation()) {
                      <td class="num pot">{{ p.potential ?? '' }}</td>
                      <td class="num" [class.up]="p.levelChange > 0" [class.down]="p.levelChange < 0">{{ p.levelChange > 0 ? '+' + p.levelChange : p.levelChange || '' }}</td>
                    }
                    <td class="num" [style.color]="fitColour(p.fitness)">{{ p.fitness }}%</td>
                    <td class="num">{{ p.form.toFixed(1) }}</td>
                    <td class="num">{{ p.apps }}</td>
                    <td class="num">{{ p.goals }}</td>
                    <td class="num">{{ p.assists }}</td>
                    <td class="num">{{ p.rating?.toFixed(2) ?? '—' }}</td>
                    <td class="num">{{ money(p.value) }}</td>
                    @if (!nation()) {
                      <td class="num">{{ money(p.wage) }}</td>
                      <td class="role">{{ status(p.status) }}</td>
                      <td class="num" [class.ends]="endingSoon(p)">{{ ends(p.contractEnds) }}</td>
                    }
                  </tr>
                } @empty {
                  <tr><td class="empty-state" [attr.colspan]="cols().length">{{ tab() === 0 ? 'Nobody needs you today.' : 'Nobody in the squad.' }}</td></tr>
                }
              </tbody>
            </table>
          </div>
        </section>

        <!-- ------------------------------------------------ the chosen player -->
        <aside class="panel man" aria-label="Selected player">
          @if (card(); as p) {
            <div class="man-head" [style.background]="'radial-gradient(420px 220px at 22% 40%, ' + glow(p) + ', transparent 70%)'">
              <span class="shirt n" aria-hidden="true">{{ p.level }}</span>
              <div class="man-top">
                <span class="disc big" [style.background]="'conic-gradient(from 220deg, ' + lineColour(p.position) + ', rgba(255,255,255,.25), ' + lineColour(p.position) + ')'">
                  <span>{{ initials(p.name) }}</span>
                </span>
                <div class="names">
                  <div class="line1">
                    <span class="pos" [style.background]="lineColour(p.position) + '22'" [style.color]="lineColour(p.position)">{{ p.position }}</span>
                    <span class="muted">{{ p.nation ?? 'No nationality' }} · {{ p.age }} yrs · {{ p.foot }} foot · {{ p.height }} cm</span>
                  </div>
                  <div class="first">{{ firstName(p.name) }}</div>
                  <h2>{{ lastName(p.name) }}</h2>
                  @if (p.unavailable) { <div class="out-line">{{ reason(p.unavailable) }}</div> }
                </div>
              </div>
              <div class="man-pills">
                <span class="pill" [class]="tier(p.level)"><b class="n">{{ p.level }}</b><small>OVR</small></span>
                @if (p.potential) { <span class="pill pot"><b class="n">{{ p.potential }}</b><small>POT</small></span> }
                <span class="spacer"></span>
                @if (nation()) {
                  <span class="role"><small>Club</small><b>{{ row()?.club ?? p.club ?? 'Free agent' }}</b></span>
                } @else if (p.contract) { <span class="role"><small>Role</small><b>{{ status(p.contract.status) }}</b></span> }
              </div>
            </div>

            <div class="man-body">
              <div class="shape">
                <svg class="radar" viewBox="0 0 200 200" role="img" [attr.aria-label]="'What ' + p.name + ' is good at'">
                  @for (g of radarGrid(); track $index) { <polygon [attr.points]="g" class="grid" /> }
                  <polygon [attr.points]="radar(p)" class="web" [style.fill]="lineColour(p.position) + '33'" [style.stroke]="lineColour(p.position)" />
                </svg>
                <div class="attrs">
                  @for (a of topAbilities(p); track a.label) {
                    <div class="attr">
                      <span>{{ a.label }}</span>
                      <span class="bar"><i [style.width.%]="a.value" [style.background]="barColour(a.value)"></i></span>
                      <span class="n">{{ a.value }}</span>
                    </div>
                  }
                </div>
              </div>

              <div class="stats">
                @for (s of stats(p); track s.key) {
                  <div class="stat"><div class="n">{{ s.value }}</div><div class="muted">{{ s.key }}</div></div>
                }
              </div>

              <div class="two">
                <div class="box">
                  <div class="box-head"><span class="label">Form · last five</span><span class="n good">{{ (row()?.form ?? 0).toFixed(1) }}</span></div>
                  <div class="meter"><i [style.width.%]="(row()?.form ?? 0) * 10" ></i></div>
                  <div class="muted small">Average match rating {{ row()?.rating?.toFixed(2) ?? '—' }} from {{ row()?.apps ?? 0 }} games</div>
                </div>
                <div class="box">
                  <div class="row-line"><span class="muted">Fitness</span><b class="n" [style.color]="fitColour(row()?.fitness ?? 0)">{{ row()?.fitness ?? 0 }}%</b></div>
                  <div class="meter"><i [style.width.%]="row()?.fitness ?? 0" [style.background]="fitColour(row()?.fitness ?? 0)"></i></div>
                  <div class="row-line"><span class="muted">Morale</span><b [style.color]="moodColour()">{{ mood() }}</b></div>
                </div>
              </div>

              <!-- his contract is his club's business, and so is selling him: a country has neither -->
              @if (!nation() && p.contract; as k) {
                <div class="box contract">
                  <div class="box-head">
                    <span class="label">Contract</span>
                    <span><b>{{ money(k.wage) }}</b><span class="muted"> / week · value </span><b>{{ money(p.value) }}</b></span>
                  </div>
                  <div class="years">
                    <div class="track"></div>
                    <div class="run" [style.width.%]="contractRun(k.starts, k.ends)"></div>
                    <div class="now" [style.left.%]="contractNow(k.starts, k.ends)"></div>
                  </div>
                  <div class="scale"><span>{{ k.starts.slice(0, 4) }}</span><span class="muted">signed</span><span>{{ k.ends.slice(0, 4) }}</span></div>
                </div>
              }

            </div>

            <div class="man-foot">
              @if (listedAt(); as asking) { <div class="listed">Up for sale at <b>{{ money(asking) }}</b></div> }
              @if (row()?.leaving; as leaving) { <div class="listed">{{ leaving }}.</div> }
              @if (row()?.loan?.startsWith('On loan from')) { <div class="listed">{{ row()!.loan }}: he isn't yours to sell or release.</div> }
              @if (acts().length) {
                <div class="acts" role="group" aria-label="What you can do with him">
                  @for (a of acts(); track a.key; let i = $index) {
                    <button class="act" [class.danger]="a.danger" [attr.data-act]="a.key" [attr.title]="a.sub"
                            (click)="act(a.key)" (keydown)="actKey($event, i)">
                      <b>{{ a.short }}</b><small>{{ a.sub }}</small>
                    </button>
                  }
                </div>
              }
              <button class="btn-g his" (click)="open(p.id)"><span class="kbd">A</span> His page</button>
            </div>
          } @else {
            <p class="empty-state">Choose a player from the list.</p>
          }
        </aside>
      </div>
    </div>
  `,
  styles: `
    :host { display: block; min-width: 0; height: 100%; contain: inline-size; }
    .squad { display: flex; flex-direction: column; gap: 18px; height: 100%; }
    .muted { color: var(--faint); font-size: 12px; }
    .small { font-size: 11px; }
    .label.hot { color: var(--pink); }
    .label.team { color: var(--good); }
    .spacer { flex: 1; }

    /* ---------------------------------------------------------- the top strip */
    .strip { display: flex; gap: 18px; height: 124px; flex: none; }
    .strip .title { flex: 0 0 290px; display: flex; flex-direction: column; justify-content: center; }
    .strip h1 { font-size: 46px; margin-top: 8px; }
    .strip .title p { margin: 8px 0 0; font-size: 13px; color: var(--faint); }
    .strip .title b { color: var(--text); font-size: 15px; }

    .mini { flex: 1; padding: 14px 18px; display: flex; flex-direction: column; gap: 8px; min-width: 0; }
    .mini-head { display: flex; justify-content: space-between; align-items: baseline; }
    .bars { flex: 1; display: grid; grid-auto-flow: column; grid-auto-columns: minmax(0, 1fr); gap: 6px; align-items: end; }
    .bars .col { display: flex; flex-direction: column; align-items: center; gap: 4px; height: 100%; justify-content: flex-end; }
    .bars .n { font-size: 13px; color: var(--text-2); }
    .bars .bar { width: 100%; border-radius: 5px 5px 2px 2px; min-height: 3px; }
    .bars .key { font-size: 10px; color: var(--faint); white-space: nowrap; }

    .warnings { flex: 1.1; padding: 14px 18px; display: flex; flex-direction: column; gap: 8px; min-width: 0; }
    .warn { display: flex; align-items: center; gap: 10px; font-size: 12px; }
    .warn i { width: 8px; height: 8px; border-radius: 50%; flex: none; }
    .warn b { font-weight: 600; }

    /* --------------------------------------------------------- the squad list */
    .body { flex: 1; min-height: 0; display: flex; gap: 18px; }
    .list { flex: 1; min-width: 0; min-height: 0; padding: 0; overflow: hidden; }
    .scroll { height: 100%; width: 100%; overflow: auto; }
    table { width: 100%; border-collapse: separate; border-spacing: 0; font-size: 13px; font-variant-numeric: tabular-nums; }
    th { position: sticky; top: 0; z-index: 1; background: var(--card-face, #121a2c); text-align: left; padding: 12px 10px;
      font: italic 800 11px 'Barlow', sans-serif; letter-spacing: .1em; text-transform: uppercase; color: var(--accent);
      border-bottom: 2px solid var(--warning); white-space: nowrap; cursor: pointer; user-select: none; }
    th.on { color: var(--text); }
    td { padding: 6px 10px; border-bottom: 1px solid var(--row-line, rgba(255, 255, 255, .06)); white-space: nowrap; }
    .num { text-align: right; }
    tbody tr { cursor: pointer; }
    tbody tr:hover td { background: rgba(255, 255, 255, .03); }
    tbody tr.gap td { border-top: 1px solid var(--line-strong); }
    tbody tr.on td { background: rgba(245, 184, 61, .08); }
    tbody tr.on td:first-child { box-shadow: inset 3px 0 0 var(--accent); }
    td .pos { display: inline-block; min-width: 34px; text-align: center; font-size: 10.5px; font-weight: 700;
      letter-spacing: .06em; padding: 2px 6px; border-radius: 5px; }
    td.name { max-width: 240px; overflow: hidden; text-overflow: ellipsis; }
    td.name .nm { font-weight: 600; }
    td.name .xi, td.name .flag { margin-left: 6px; font-size: 9px; font-weight: 700; letter-spacing: .08em; padding: 1px 5px;
      border-radius: 4px; vertical-align: 1px; }
    td.name .xi { background: var(--accent-soft); color: var(--accent); }
    td.name .flag.out { background: var(--danger-soft); color: var(--pink); }
    td.name .flag.loan { background: rgba(90, 169, 255, .14); color: var(--info); }
    td.name .flag.over { background: var(--fill); color: var(--muted); }
    td.name .flag.first { background: var(--accent-soft); color: var(--accent); }
    td.pot { color: #b3a8ff; }
    td.up { color: var(--good); }
    td.down { color: var(--pink); }
    td.ends { color: var(--accent); font-weight: 700; }
    td.role { color: var(--muted); }
    td.club { color: var(--muted); max-width: 180px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .ovr { display: inline-grid; place-items: center; min-width: 30px; height: 24px; border-radius: 7px; font-size: 14px; }
    .out-line { margin-top: 6px; display: inline-block; padding: 3px 10px; border-radius: 999px;
      background: var(--danger-soft); color: var(--danger); font: 600 11.5px var(--body-font); }
    .empty-state { text-align: center; padding: 30px; }

    .ovr.t90 { background: rgba(43, 182, 115, .18); color: #7fdca9; box-shadow: inset 0 0 0 1px rgba(43, 182, 115, .35); }
    .ovr.t80 { background: rgba(61, 217, 193, .16); color: #6fe6d3; box-shadow: inset 0 0 0 1px rgba(61, 217, 193, .32); }
    .ovr.t70 { background: rgba(245, 184, 61, .16); color: var(--accent); box-shadow: inset 0 0 0 1px rgba(245, 184, 61, .32); }
    .ovr.t60 { background: rgba(255, 162, 122, .14); color: #ffa27a; box-shadow: inset 0 0 0 1px rgba(255, 162, 122, .3); }
    .ovr.t50 { background: rgba(255, 92, 108, .14); color: var(--pink); box-shadow: inset 0 0 0 1px rgba(255, 92, 108, .3); }

    /* ------------------------------------------------------ the chosen player */
    .man { flex: 0 0 520px; display: flex; flex-direction: column; padding: 0; min-height: 0; }
    .man-head { position: relative; height: 196px; overflow: hidden; flex: none; }
    .man-head .shirt { position: absolute; right: 14px; top: -34px; font-size: 220px; line-height: 1; color: transparent;
      -webkit-text-stroke: 1.5px rgba(255, 255, 255, .12); }
    .man-top { position: absolute; left: 24px; top: 24px; right: 24px; display: flex; gap: 20px; align-items: center; }
    .disc.big { width: 104px; height: 104px; padding: 3px; flex: none; }
    .disc.big > span { background: radial-gradient(circle at 35% 30%, #26304a, #121a2c); font: 700 34px var(--heading); color: var(--text); }
    .names { flex: 1; min-width: 0; }
    .names .line1 { display: flex; gap: 8px; align-items: center; }
    .names .pos { font-size: 11px; font-weight: 700; letter-spacing: .1em; padding: 3px 8px; border-radius: 6px; }
    .names .first { font-size: 15px; color: var(--muted); margin-top: 10px; }
    .names h2 { font-size: 36px; margin-top: 2px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .man-pills { position: absolute; left: 24px; right: 24px; bottom: 16px; display: flex; gap: 8px; align-items: center; }
    .man-pills .pill { display: flex; align-items: baseline; gap: 6px; padding: 6px 12px; border-radius: 10px; }
    .man-pills .pill b { font-size: 24px; }
    .man-pills .pill small { font-size: 10px; font-weight: 700; letter-spacing: .1em; }
    .man-pills .pill.pot { background: rgba(139, 124, 255, .14); box-shadow: inset 0 0 0 1px rgba(139, 124, 255, .3); color: #b3a8ff; }
    .man-pills .pill.t90 { background: rgba(43, 182, 115, .18); color: #7fdca9; box-shadow: inset 0 0 0 1px rgba(43, 182, 115, .35); }
    .man-pills .pill.t80 { background: rgba(61, 217, 193, .16); color: #6fe6d3; box-shadow: inset 0 0 0 1px rgba(61, 217, 193, .32); }
    .man-pills .pill.t70 { background: rgba(245, 184, 61, .16); color: var(--accent); box-shadow: inset 0 0 0 1px rgba(245, 184, 61, .32); }
    .man-pills .pill.t60 { background: rgba(255, 162, 122, .14); color: #ffa27a; box-shadow: inset 0 0 0 1px rgba(255, 162, 122, .3); }
    .man-pills .pill.t50 { background: rgba(255, 92, 108, .14); color: var(--pink); box-shadow: inset 0 0 0 1px rgba(255, 92, 108, .3); }
    .man-pills .role { display: flex; flex-direction: column; justify-content: center; padding: 4px 12px; border-radius: 10px;
      background: var(--fill); }
    .man-pills .role small { font-size: 10px; color: var(--faint); }
    .man-pills .role b { font-size: 13px; font-weight: 600; }

    .man-body { flex: 1; min-height: 0; overflow-y: auto; padding: 16px 22px; display: flex; flex-direction: column; gap: 16px; }
    .shape { display: grid; grid-template-columns: 180px 1fr; gap: 18px; align-items: center; }
    .radar { width: 180px; height: 180px; }
    .radar .grid { fill: none; stroke: rgba(255, 255, 255, .08); stroke-width: 1; }
    .radar .web { stroke-width: 2; stroke-linejoin: round; }
    .attrs { display: flex; flex-direction: column; gap: 7px; }
    .attr { display: grid; grid-template-columns: 1fr 80px 30px; gap: 10px; align-items: center; font-size: 13px; color: var(--muted); }
    .attr .bar { height: 5px; border-radius: 3px; background: rgba(255, 255, 255, .07); overflow: hidden; }
    .attr .bar i { display: block; height: 100%; border-radius: 3px; }
    .attr .n { font-size: 15px; text-align: right; color: var(--text); }

    .stats { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 8px; }
    .stat { padding: 10px 12px; border-radius: 12px; background: rgba(255, 255, 255, .03); border: 1px solid var(--line); }
    .stat .n { font-size: 24px; line-height: 1; }
    .stat .muted { margin-top: 4px; }

    .two { display: grid; grid-template-columns: 1fr 1fr; gap: 14px; }
    .box { padding: 12px 14px; border-radius: 12px; background: rgba(255, 255, 255, .03); border: 1px solid var(--line);
      display: flex; flex-direction: column; gap: 8px; }
    .box-head { display: flex; justify-content: space-between; align-items: baseline; }
    .box-head .n.good { color: var(--good); font-size: 15px; }
    .row-line { display: flex; justify-content: space-between; font-size: 12px; }
    .meter { height: 5px; border-radius: 3px; background: rgba(255, 255, 255, .07); overflow: hidden; }
    .meter i { display: block; height: 100%; border-radius: 3px; background: var(--good); }

    .contract .years { position: relative; height: 22px; margin-top: 2px; }
    .contract .track { position: absolute; left: 0; right: 0; top: 9px; height: 4px; border-radius: 2px; background: rgba(255, 255, 255, .07); }
    .contract .run { position: absolute; left: 0; top: 9px; height: 4px; border-radius: 2px;
      background: linear-gradient(90deg, var(--info), var(--good)); }
    .contract .now { position: absolute; top: 4px; width: 14px; height: 14px; margin-left: -7px; border-radius: 50%;
      background: #f5f7fa; box-shadow: 0 0 0 4px rgba(245, 247, 250, .15); }
    .contract .scale { display: flex; justify-content: space-between; font-size: 11px; color: var(--faint); }

    .groups { display: flex; align-items: center; gap: 6px; padding: 10px 12px; border-bottom: 1px solid var(--line); flex-wrap: wrap; }
    .groups .group { height: 34px; padding: 0 14px; border-radius: 10px; border: 1px solid transparent; background: none; cursor: pointer;
      color: var(--muted); font: 600 13.5px var(--body-font); white-space: nowrap; }
    .groups .group.on { background: var(--accent-soft); border-color: var(--accent-line); color: var(--accent); }
    .groups .group.hot:not(.on) { color: var(--pink); }
    .lt { font: 800 10px var(--body-font); padding: 3px 6px; border-radius: 5px; background: var(--fill); color: var(--faint); }
    .sorted { font-size: 12.5px; color: var(--faint); display: inline-flex; gap: 6px; align-items: center; }
    .sorted b { color: var(--text); }
    .list { display: flex; flex-direction: column; }
    .list .scroll { flex: 1; min-height: 0; height: auto; }
    tbody tr:focus { outline: none !important; box-shadow: none !important; }
    tbody tr:focus td { background: rgba(245, 184, 61, .13); }
    tbody tr:focus td:first-child { box-shadow: inset 4px 0 0 var(--accent); }
    .listed { padding: 9px 12px; border-radius: 10px; background: var(--accent-soft); color: var(--accent); font-size: 13px; }
    .man-foot { flex: none; padding: 12px 22px 16px; border-top: 1px solid var(--line); display: flex; flex-direction: column; gap: 8px; }
    .acts { display: grid; grid-template-columns: 1fr 1fr; gap: 8px; }
    .act { display: flex; flex-direction: column; align-items: flex-start; gap: 2px; padding: 9px 12px; border-radius: 11px; text-align: left;
      border: 1px solid var(--line-strong); background: var(--fill); color: var(--text); cursor: pointer; font: inherit; min-width: 0; }
    .act b { font: 700 14.5px var(--heading); }
    .act small { color: var(--faint); font-size: 11.5px; line-height: 1.3; width: 100%; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .act:hover { background: rgba(255, 255, 255, .08); }
    .act:focus { outline: none; background: var(--accent-soft); border-color: var(--accent-line); }
    .act.danger b { color: var(--danger); }
    .his { display: inline-flex; align-items: center; justify-content: center; gap: 10px; }
    .kbd { font: 800 11px var(--body-font); width: 20px; height: 20px; border-radius: 50%; display: inline-grid; place-items: center;
      background: #2bb673; color: #fff; }
    .btn-g { height: 42px; border-radius: 11px; border: 1px solid var(--line-strong); background: var(--fill);
      color: var(--text); font: 600 13px var(--body-font); cursor: pointer; }
    .btn-g:hover { background: rgba(255, 255, 255, .08); }
    .btn-g.danger { color: var(--pink); border-color: rgba(255, 92, 108, .35); }

    @media (max-width: 1500px) {
      .squad { height: auto; min-height: 100%; }
      .body { flex-direction: column; }
      .man { flex: none; }
      .list { flex: none; height: 520px; }
    }
  `,
})
export class SquadPage extends CareerPage {
  protected override readonly hints = 'A His page · ▶ Actions · Y Sort · LT / RT Groups';
  protected override readonly tabs = GROUPS;
  protected override readonly hasSecondary = true;
  protected readonly groupNames = GROUPS;
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly flow = inject(SquadFlow);
  private readonly doing = inject(PlayerActions);

  protected readonly rows = signal<SquadRow[]>([]);
  protected readonly room = signal<DressingRoomView | null>(null);
  protected readonly picked = signal<number | null>(null);
  protected readonly card = signal<PlayerCard | null>(null);
  /** What you are asking for the picked player, when he is up for sale (docs/selling.md). */
  protected readonly listedAt = signal<number | null>(null);
  protected readonly money = money;
  protected readonly reason = reason;
  protected readonly reasonTag = reasonTag;
  protected readonly reasonShort = reasonShort;
  protected readonly status = status;

  protected readonly row = computed(() => this.rows().find(r => r.id === this.picked()) ?? null);

  // ---------------------------------------------------------- the top strip

  protected readonly averages = computed(() => {
    const list = this.rows();
    if (!list.length) return { level: 0, age: 0, value: 0 };
    const avg = (f: (r: SquadRow) => number) => Math.round((list.reduce((n, r) => n + f(r), 0) / list.length) * 10) / 10;
    return { level: avg(r => r.level), age: avg(r => r.age), value: list.reduce((n, r) => n + r.value, 0) };
  });

  /** The three little charts: how the squad is spread by age, by level and by minutes. */
  protected readonly minis = computed(() => {
    const list = this.rows();
    const band = (name: string, of: (r: SquadRow) => boolean, colour: string) =>
      ({ key: name, value: list.filter(of).length, colour });
    const ages = [
      band('U21', r => r.age <= 21, '#3DD9C1'), band('22-25', r => r.age > 21 && r.age <= 25, '#5AA9FF'),
      band('26-29', r => r.age > 25 && r.age <= 29, '#F5B83D'), band('30+', r => r.age > 29, '#FF8C97'),
    ];
    const levels = [
      band('< 60', r => r.level < 60, '#FF8C97'), band('60s', r => r.level >= 60 && r.level < 70, '#FFA27A'),
      band('70s', r => r.level >= 70 && r.level < 80, '#F5B83D'), band('80+', r => r.level >= 80, '#3DD9C1'),
    ];
    const minutes = [...list].sort((a, b) => b.minutes - a.minutes).slice(0, 6)
      .map(r => ({ key: this.shortName(r.name).split(' ').pop() ?? '', value: Math.round(r.minutes / 90), colour: '#8B7CFF' }));
    const scale = (bars: { key: string; value: number; colour: string }[]) => {
      const top = Math.max(1, ...bars.map(b => b.value));
      return bars.map(b => ({ ...b, height: Math.max(4, Math.round((b.value / top) * 100)) }));
    };
    return [
      { title: 'By age', note: `${list.filter(r => r.age <= 23).length} under 24`, aria: 'The squad by age', bars: scale(ages) },
      { title: 'By level', note: `best ${Math.max(0, ...list.map(r => r.level))}`, aria: 'The squad by level', bars: scale(levels) },
      { title: 'Most played', note: 'matches', aria: 'Who has played most', bars: scale(minutes) },
    ];
  });

  protected readonly warnings = computed(() => {
    const list = this.rows();
    const out: { text: string; sub: string; colour: string; halo: string }[] = [];
    const hurt = list.filter(r => r.unavailable);
    if (hurt.length) out.push({ text: `${hurt.length} unavailable`, sub: hurt.map(p => this.shortName(p.name)).slice(0, 3).join(', '), colour: '#FF5C6C', halo: 'rgba(255,92,108,.18)' });
    const ending = list.filter(r => this.endingSoon(r) && !r.leaving);
    if (ending.length) out.push({ text: `${ending.length} contract${ending.length === 1 ? '' : 's'} ending`, sub: 'they leave on a free unless they sign', colour: '#F5B83D', halo: 'rgba(245,184,61,.18)' });
    const tired = list.filter(r => r.fitness < 70);
    if (tired.length) out.push({ text: `${tired.length} under 70% fit`, sub: 'rest them or risk a knock', colour: '#FFA27A', halo: 'rgba(255,162,122,.18)' });
    const unhappy = (this.room()?.players ?? []).filter(p => p.unhappy || p.asked);
    if (unhappy.length) out.push({ text: `${unhappy.length} unhappy`, sub: unhappy.map(p => this.shortName(p.name)).slice(0, 3).join(', '), colour: '#8B7CFF', halo: 'rgba(139,124,255,.18)' });
    for (const l of LINES) {
      const n = this.rows().filter(r => l.of.includes(r.position)).length;
      if (n < (l.key === 'GK' ? 2 : 4)) out.push({ text: `Thin at ${l.name.toLowerCase()}`, sub: `only ${n} in the squad`, colour: '#5AA9FF', halo: 'rgba(90,169,255,.18)' });
    }
    return out.slice(0, 5);
  });

  // --------------------------------------------------------- the squad list

  /** The country you manage on show: its call-ups, read like a club's squad (CareerState.side). */
  protected readonly nation = computed(() => this.state.side() === 'nation');
  /** Your B team on show (docs/b-team-plan.md): its squad, with each man's games for the first team. */
  protected readonly reserve = computed(() => this.state.side() === 'reserve');
  /** What you can do with the man on the card; a country has no contracts to offer or players to sell. */
  protected readonly acts = computed(() => this.nation() ? [] : this.doing.acts(this.card(), this.row(), this.listedAt()));
  protected readonly cols = computed(() => this.nation() ? NATION_COLUMNS : this.reserve() ? RESERVE_COLUMNS : COLUMNS);
  /** The column the list is sorted by; by position, keeper first, until you pick another. */
  protected readonly sort = this.flow.sort;
  protected override readonly tab = this.flow.tab;

  /** Who needs you: out, out of contract soon, tired, unhappy. */
  protected readonly attention = computed(() => {
    const unhappy = new Set((this.room()?.players ?? []).filter(p => p.unhappy || p.asked).map(p => p.id));
    return this.rows().filter(r => r.unavailable || this.endingSoon(r) || r.fitness < 70 || unhappy.has(r.id));
  });

  private inGroup(i: number): SquadRow[] {
    if (i === 0) return this.attention();
    if (i === 1) return this.rows();
    const line = LINES[i - 2];
    return this.rows().filter(r => line.of.includes(r.position));
  }

  protected groupCount(i: number): number {
    return this.inGroup(i).length;
  }

  protected readonly sortLabel = computed(() => SORTS.find(x => x.key === this.sort().key)?.label
    ?? this.cols().find(c => c.key === this.sort().key)?.title ?? '');

  protected readonly list = computed(() => {
    const rows = this.inGroup(this.tab());
    const { key, desc } = this.sort();
    const byPos = (a: SquadRow, b: SquadRow) => order(a.position) - order(b.position) || b.level - a.level;
    const col = this.cols().find(c => c.key === key);
    if (!col?.value) return [...rows].sort((a, b) => (desc ? -1 : 1) * byPos(a, b));
    const get = col.value;
    return [...rows].sort((a, b) => {
      const x = get(a), y = get(b);
      if (x === y) return byPos(a, b);
      if (x === null) return 1;
      if (y === null) return -1;
      const c = typeof x === 'string' ? x.localeCompare(y as string) : x - (y as number);
      return desc ? -c : c;
    });
  });

  /** A rule above the first man of each line, while the list reads by position. */
  protected newLine(i: number): boolean {
    if (i === 0 || this.sort().key !== 'pos') return false;
    const l = this.list();
    return this.lineOf(l[i].position) !== this.lineOf(l[i - 1].position);
  }

  private lineOf(position: string): string {
    return LINES.find(l => l.of.includes(position))?.key ?? '';
  }

  protected sortBy(key: string) {
    this.sort.update(s => (s.key === key ? { key, desc: !s.desc } : { key, desc: !ASCENDING.has(key) }));
  }

  protected arrow(key: string): string {
    const s = this.sort();
    return s.key === key ? (s.desc ? ' ▾' : ' ▴') : '';
  }

  protected readonly ends = monthYear;
  protected readonly lineColour = lineColour;
  protected readonly tier = tier;
  protected readonly barColour = barColour;
  protected readonly fitColour = fitColour;
  protected readonly initials = initials;
  protected readonly shortName = shortName;
  protected readonly firstName = firstName;
  protected readonly lastName = lastName;

  protected glow(p: PlayerCard): string {
    return this.lineColour(p.position) + '33';
  }

  protected endingSoon(r: SquadRow): boolean {
    return endingSoon(r.contractEnds, this.state.info()?.season ?? '');
  }

  // ------------------------------------------------------- the chosen player

  /** The three rings behind the radar, drawn once. */
  protected readonly radarGrid = computed(() =>
    [0.33, 0.55, 0.78, 1].map(scale => this.polygon(RADAR.map(() => scale * 100))));

  protected radar(p: PlayerCard): string {
    const by = new Map(p.abilities.map(a => [a.label, a.value]));
    return this.polygon(RADAR.map(([, keys]) => {
      const vals = keys.map(k => by.get(k) ?? 0).filter(v => v > 0);
      return vals.length ? vals.reduce((a, b) => a + b, 0) / vals.length : 0;
    }));
  }

  /** Six points around a circle of 200, at the share of 100 each value is. */
  private polygon(values: number[]): string {
    return values.map((v, i) => {
      const angle = (Math.PI * 2 * i) / values.length - Math.PI / 2;
      const r = (Math.max(0, Math.min(100, v)) / 100) * 86;
      return `${(100 + Math.cos(angle) * r).toFixed(1)},${(100 + Math.sin(angle) * r).toFixed(1)}`;
    }).join(' ');
  }

  protected topAbilities(p: PlayerCard) {
    return [...p.abilities].sort((a, b) => b.value - a.value).slice(0, 6);
  }

  protected stats(p: PlayerCard) {
    const r = this.row();
    return [
      { key: 'Apps', value: r?.apps ?? 0 },
      { key: 'Goals', value: p.goals },
      { key: 'Assists', value: p.assists },
      { key: 'Rating', value: r?.rating?.toFixed(2) ?? '—' },
    ];
  }

  protected readonly mood = computed(() =>
    this.room()?.players.find(p => p.id === this.picked())?.mood ?? 'settled');

  protected moodColour(): string {
    const m = this.mood();
    return m === 'furious' || m === 'unhappy' ? '#FF8C97' : m === 'restless' ? '#F5B83D' : '#6FE6D3';
  }

  protected contractRun(starts: string, ends: string): number {
    const a = Date.parse(starts + 'T12:00:00'), b = Date.parse(ends + 'T12:00:00');
    return b > a ? 100 : 0;
  }

  protected contractNow(starts: string, ends: string): number {
    const a = Date.parse(starts + 'T12:00:00'), b = Date.parse(ends + 'T12:00:00');
    const now = Date.parse((this.state.info()?.date ?? starts) + 'T12:00:00');
    return b > a ? Math.max(0, Math.min(100, ((now - a) / (b - a)) * 100)) : 0;
  }

  // ------------------------------------------------------------------ doing

  private picking = 0;

  protected async pick(id: number) {
    this.picked.set(id);
    this.flow.focused.set(id);
    const ticket = ++this.picking;
    await this.notify.guard(async () => {
      const [card, selling] = await Promise.all([this.api.player(id), this.nation() ? null : this.api.selling().catch(() => null)]);
      if (ticket !== this.picking) return;
      this.card.set(card);
      this.listedAt.set(selling?.listed.find(l => l.playerId === id)?.asking ?? null);
    });
  }

  /** The row under the pad: the card follows it, a moment after it stops, so running down the list stays quick. */
  private follow?: ReturnType<typeof setTimeout>;
  protected focusRow(id: number) {
    if (id === this.picked()) return;
    this.picked.set(id);
    this.flow.focused.set(id);
    clearTimeout(this.follow);
    this.follow = setTimeout(() => void this.pick(id), 140);
  }

  protected rowKey(e: KeyboardEvent, i: number) {
    const l = this.list();
    if (e.key === 'ArrowRight' && this.acts().length && this.card()?.id === l[i]?.id) { e.preventDefault(); this.focusAct(); return; }
    const to = e.key === 'ArrowDown' ? i + 1 : e.key === 'ArrowUp' ? i - 1 : e.key === 'PageDown' ? i + 10 : e.key === 'PageUp' ? i - 10 : null;
    if (e.key === 'Enter') { e.preventDefault(); this.open(l[i].id); return; }
    if (to === null) return;
    e.preventDefault();
    this.focusOn(l[Math.max(0, Math.min(l.length - 1, to))]?.id);
  }

  private focusOn(id: number | undefined, pick = true) {
    if (id === undefined) return;
    if (pick) this.focusRow(id);
    // at once when the row is there, so quick presses each move a row; after drawing when it is not yet
    const go = () => {
      const el = document.querySelector<HTMLElement>(`fl-squad tr[data-row="${id}"]`);
      el?.focus({ preventScroll: true });
      el?.scrollIntoView({ block: 'nearest' });
      return !!el;
    };
    if (!go()) setTimeout(go);
  }

  // ------------------------------------------------------- the card's actions

  /** ▲ ▼ ◀ ▶ move in the two columns of actions; ◀ from the left one, or B, goes back to his row. */
  protected actKey(e: KeyboardEvent, i: number) {
    const n = this.acts().length;
    const left = i % 2 === 0;
    let to: number | null = null;
    if (e.key === 'ArrowLeft' && left || e.key === 'Escape') {
      e.preventDefault();
      e.stopPropagation();
      if (this.picked() !== null) this.focusOn(this.picked()!, false);
      return;
    }
    if (e.key === 'ArrowLeft') to = i - 1;
    else if (e.key === 'ArrowRight' && left) to = i + 1;
    else if (e.key === 'ArrowDown') to = i + 2;
    else if (e.key === 'ArrowUp') to = i - 2;
    if (e.key.startsWith('Arrow')) e.preventDefault();
    if (to === null || to < 0 || to >= n) return;
    this.focusAct(this.acts()[to].key);
  }

  private focusAct(key?: string) {
    const go = () => {
      const el = document.querySelector<HTMLElement>(key ? `fl-squad .act[data-act="${key}"]` : 'fl-squad .act');
      el?.focus();
      return !!el;
    };
    if (!go()) setTimeout(go, 30);
  }

  protected async act(key: string) {
    const p = this.card();
    if (!p) return;
    const out = await this.doing.run(key, p, this.rows());
    if (out === 'none') { this.focusAct(key); return; }
    if (out === 'released') {
      this.picked.set(null);
      this.flow.focused.set(null);
      this.card.set(null);
    }
    await this.load();
    await this.state.refresh();
    if (out === 'changed') this.focusAct(key);
  }

  /** His page, where the contract, the sale and the release are; ◀ ▶ there walks this list. */
  protected open(id: number) {
    this.flow.list.set(this.list().map(r => r.id));
    this.flow.focused.set(id);
    void this.router.navigate(['/squad/player', id]);
  }

  protected override selectTab(i: number) {
    this.tab.set(i);
    const first = this.list()[0];
    if (first) this.focusOn(this.list().some(r => r.id === this.picked()) ? this.picked()! : first.id);
  }

  /** Y: the next order; the same order again turns it round. */
  protected override secondary() {
    const keys = SORTS.filter(x => this.cols().some(c => c.key === x.key)).map(x => x.key);
    const at = keys.indexOf(this.sort().key);
    const key = keys[(at + 1) % keys.length];
    this.sort.set({ key, desc: !ASCENDING.has(key) });
    if (this.picked() !== null) this.focusOn(this.picked()!, false);
  }

  protected async load() {
    const nation = this.nation();
    const [rows, room] = await Promise.all([
      nation ? this.api.squad(undefined, 'nation') : this.reserve() ? this.api.squad(this.state.teamId() ?? undefined) : this.api.squad(),
      nation || this.reserve() ? Promise.resolve(null) : this.api.dressingRoom().catch(() => null),
    ]);
    this.rows.set(rows);
    this.room.set(room);
    // the one you had; on opening, the man another screen sent you to (?player=, the dressing room)
    const sent = Number(this.route.snapshot.queryParamMap.get('player')) || this.flow.focused();
    const keep = rows.find(r => r.id === this.picked())
      ?? (this.picked() === null ? rows.find(r => r.id === sent) : undefined)
      ?? rows.find(r => r.slot) ?? rows[0];
    if (keep) {
      if (!this.list().some(r => r.id === keep.id)) this.tab.set(1);
      this.focusOn(keep.id, false);
      await this.pick(keep.id);
    }
  }
}
