import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { ActivatedRoute, Router } from '@angular/router';
import { day, money } from '../core/format';
import { DangerMan, OppositionReport, Scout, ScoutReport, WorldLeagueRow } from '../core/models';
import { BetweenJobs } from '../shared/between-jobs';
import { CareerPage } from '../shared/career-page';
import { listKey, padFocus } from '../shared/pad-list';
import { TabBar } from '../shared/tab-bar';

const REPORTS = 0, SCOUTS = 1, MATCH = 2;

/** The position groups a report can be cut down to, from the registered position. */
const GROUP: Record<string, string> = {
  GK: 'GK', CB: 'DF', LB: 'DF', RB: 'DF',
  DMF: 'MF', CMF: 'MF', LMF: 'MF', RMF: 'MF', AMF: 'MF',
  LWF: 'FW', RWF: 'FW', SS: 'FW', CF: 'FW',
};

type SortKey = 'grade' | 'player' | 'level' | 'potential' | 'known' | 'age' | 'value' | 'seen';

/** The orders View steps through, each with the way round it reads best first. */
const SORTS: { key: SortKey; label: string; asc: boolean }[] = [
  { key: 'level', label: 'Level', asc: false },
  { key: 'potential', label: 'Could become', asc: false },
  { key: 'seen', label: 'Seen most recently', asc: false },
  { key: 'age', label: 'Youngest', asc: true },
  { key: 'value', label: 'Cheapest', asc: true },
  { key: 'known', label: 'Best known', asc: false },
  { key: 'player', label: 'Name', asc: true },
];

interface Filters {
  group: string | null;
  age: string | null;
  grade: string | null;
  read: 'number' | 'range' | null;
  free: boolean;
  star: boolean;
}

const GROUP_NAME: Record<string, string> = { GK: 'Goalkeepers', DF: 'Defenders', MF: 'Midfielders', FW: 'Forwards' };
const AGE_NAME: Record<string, string> = { u21: 'Under 21', prime: '22–28', old: '29 and over' };
const ageIn = (age: number, band: string) => band === 'u21' ? age <= 21 : band === 'prime' ? age >= 22 && age <= 28 : age >= 29;

const NO_FILTERS: Filters = { group: null, age: null, grade: null, read: null, free: false, star: false };
const KEPT = 'fl.scouting.reports';

/**
 * Scouting (FootballLifeModing.Engine/CareerGame.Scouting.cs, docs/scouting.md).
 *
 * The transfer search used to hand you every player alive with his true level on it: there was
 * nothing to find out, so there was nothing to decide. Now what you see of a player is read
 * through how well you know him, and this is the screen where you do something about it.
 *
 * Three tabs. Reports is the list your scouts have brought back, cut down by the filter bar and
 * ordered by any column, with the picked man read in full beside it. Scouts is the staff, what
 * the network knows and where to send a man next. Next match is what they have on the opponent.
 */
@Component({
  selector: 'fl-scouting',
  imports: [BetweenJobs, FormsModule, MatButtonModule, TabBar],
  template: `
    @if (state.info()?.managing === false) {
      <div class="screen no-tabs"><fl-between-jobs what="A scouting network" /></div>
    } @else {
    <div class="screen">
      <div class="top">
        <h1 class="h">Scouting</h1>
        <span class="muted">{{ sub() }}</span>
        <span class="spacer"></span>
        <fl-tab-bar [tabs]="tabs" [selected]="tab()" (pick)="selectTab($event)" />
      </div>

      @if (tab() === REPORTS) {
      <div class="rep-screen">
        <!-- the filters: one row a choice, each saying how many it would leave; Y jumps here -->
        <aside class="panel rail" aria-label="Filters">
          <div class="rail-head"><span class="rail-title">Filters</span><span class="hint"><span class="pad y">Y</span>jump here</span></div>
          @for (sec of sections(); track sec.k) {
            <div class="fsec" role="group" [attr.aria-label]="sec.k">
              <span class="k">{{ sec.k }}</span>
              <div [class.grid4]="sec.grid">
                @for (o of sec.options; track o.k) {
                  <button class="opt" [class.on]="o.on" [attr.aria-pressed]="o.on" (click)="o.pick()">{{ o.k }}@if (!sec.grid) {<b>{{ o.n }}</b>}</button>
                }
              </div>
            </div>
          }
        </aside>

        <section class="panel list" aria-label="Reports">
          <div class="list-top">
            <span class="count"><b>{{ shown().length }}</b> of {{ reports().length }}</span>
            @for (c of active(); track c.k) {
              <button class="fchip" (click)="c.drop()" [attr.aria-label]="'Remove filter ' + c.k">{{ c.k }}
                <svg aria-hidden="true" width="10" height="10" viewBox="0 0 10 10" stroke="currentColor" stroke-width="1.6"><path d="M1 1l8 8M9 1l-8 8"/></svg></button>
            }
            @if (active().length) { <button class="clear" (click)="clear()">Clear all</button> }
            <span class="spacer"></span>
            <button class="sortbtn" tabindex="-1" (click)="nextSort()"><span class="pad view">VIEW</span>Sort <b>{{ sortLabel() }}</b></button>
          </div>

          <div class="row head" role="row">
            @for (c of cols; track c.keys[0].key) {
              <span role="columnheader" [class]="'hc ' + (c.cls ?? '')">
                @for (h of c.keys; track h.key) {
                  <button class="th" [class.on]="sort().key === h.key" tabindex="-1" (click)="sortBy(h.key)">{{ h.label }} {{ sort().key === h.key ? (sort().asc ? '↑' : '↓') : '' }}</button>
                }
              </span>
            }
            <span></span>
          </div>

          <div class="rows" data-pad-list>
            @for (r of shown(); track r.playerId) {
              <button class="row rep" role="row" data-pad-row [class.on]="r.playerId === selected()?.playerId"
                      (focus)="focused.set(r.playerId)" (click)="rowClick(r)" (dblclick)="open(r)" (keydown)="rowKey($event)">
                <span class="grade" [style.--g]="gradeColour(r)">{{ grade(r) }}</span>
                <span class="who">
                  <span class="nm">{{ r.player }}</span>
                  <span class="sub"><span class="pos">{{ r.position }}</span>{{ r.club ?? 'Free agent' }}</span>
                </span>
                <span class="scale">
                  <span class="nums"><b class="lvn">{{ r.level }}</b><b class="ptn">→ {{ r.potential || '—' }}</b></span>
                  <span class="track">
                    <i class="pt" [style.left.%]="band(r.potential).left" [style.width.%]="band(r.potential).width"></i>
                    <i class="lv" [style.left.%]="band(r.level).left" [style.width.%]="band(r.level).width"></i>
                  </span>
                </span>
                <span class="known">
                  <span class="pips">@for (p of pips(r.known); track $index) { <i [class.on]="p"></i> }</span>
                  <small>{{ r.word }}</small>
                </span>
                <span class="n c age">{{ r.age }}</span>
                <span class="n r val">{{ money(r.value) }}</span>
                <span class="r seen">{{ seenShort(r.seen) }}</span>
                <span class="c"><span class="star" [class.on]="shortlisted().has(r.playerId)" role="button" tabindex="-1"
                      (click)="toggleStar(r, $event)" aria-label="Shortlist">★</span></span>
              </button>
            } @empty {
              <p class="empty-state">{{ reports().length ? 'No report matches these filters. Press Y to change them.' : 'Nobody has been watched yet. Send a scout out on the Scouts tab.' }}</p>
            }
          </div>
          <div class="foot">
            <span class="key"><i class="lv"></i>Level now</span>
            <span class="key"><i class="pt"></i>Could become</span>
            <span>Scale 40–99. A range narrows each time he is watched; a known man reads as one number. The latest {{ reports().length }} reports are kept.</span>
          </div>
        </section>

        <aside class="panel card" aria-label="Picked player">
          @if (selected(); as r) {
            <div class="title">
              <span class="grade big" [style.--g]="gradeColour(r)">{{ grade(r) }}</span>
              <div class="tt">
                <span class="k">{{ r.club ?? 'Free agent' }}</span>
                <h2 class="name">{{ r.player }}</h2>
                <span class="muted">{{ r.position }} · {{ r.age }} years old</span>
              </div>
            </div>

            <div class="bands">
              <div class="bl"><span class="k">Level now</span><b class="lvn">{{ r.level }}</b></div>
              <div class="bl"><span class="k">Could become</span><b class="ptn">{{ r.potential || '—' }}</b></div>
              <span class="track tall">
                <i class="pt" [style.left.%]="band(r.potential).left" [style.width.%]="band(r.potential).width"></i>
                <i class="lv" [style.left.%]="band(r.level).left" [style.width.%]="band(r.level).width"></i>
              </span>
              <div class="ticks"><span>40</span><span>50</span><span>60</span><span>70</span><span>80</span><span>90</span><span>99</span></div>
            </div>

            <div class="cfacts">
              <div class="cfact"><span class="k">How well known</span>
                <span class="pips wide">@for (p of pips(r.known); track $index) { <i [class.on]="p"></i> }</span>
                <b class="small">{{ r.word }} · {{ r.known }}%</b></div>
              <div class="cfact"><span class="k">Market value</span><b class="big purple">{{ money(r.value) }}</b></div>
              <div class="cfact"><span class="k">Last seen</span><b>{{ day(r.seen) }}</b></div>
              <div class="cfact"><span class="k">Contract</span><b>{{ contractText(r) }}</b></div>
            </div>

            <p class="note">{{ readNote(r) }}</p>

            <div class="acts">
              <button class="act primary" (click)="open(r)"><span class="pad dark">A</span>Open player</button>
              <button class="act" (click)="toggleStar(r, $event)"><span class="pad x">X</span>{{ shortlisted().has(r.playerId) ? 'Take off shortlist' : 'Add to shortlist' }}</button>
              <button class="act send" [disabled]="busy() || !canWatch(r)" (click)="watchAgain(r)"><span class="pad a">→</span>{{ watchLabel(r) }}</button>
            </div>
          } @else {
            <p class="empty-state">Pick a report to read it in full.</p>
          }
        </aside>
      </div>
      }

      @if (tab() === SCOUTS) {
      <div class="staff-screen">
        <section class="panel scouts">
          <div class="head"><span class="k">Scouting staff</span><span class="muted">{{ scouts().length }} on the staff · {{ awayCount() }} away</span></div>
          @for (s of scouts(); track s.id) {
            <button class="sct" [class.on]="s.id === chosen()?.id" [attr.aria-pressed]="s.id === chosen()?.id" (click)="picked.set(s.id)">
              <span class="ini">{{ initials(s.name) }}</span>
              <span class="about">
                <span class="line"><span class="nm">{{ s.name }}</span><span class="stars">{{ starText(s.quality) }}</span></span>
                <span class="spec">{{ s.region ? 'Knows ' + s.region : 'No country of his own' }} · {{ money(s.wage) }}/wk</span>
                <span class="state">
                  <span class="what" [style.color]="s.doing ? '#3DD9C1' : '#F5B83D'">{{ s.doing ?? 'Available' }}</span>
                  <span class="bar"><i [style.width.%]="progressOf(s)" [style.background]="s.doing ? '#3DD9C1' : 'transparent'"></i></span>
                  <span class="eta">{{ s.doing ? (s.daysLeft === 0 ? 'back today' : s.daysLeft + 'd') : '—' }}</span>
                </span>
              </span>
            </button>
          } @empty {
            <p class="empty-state">You employ no scouts. Hire one on Team → Development.</p>
          }
        </section>

        <section class="panel">
          <span class="k">Network knowledge</span>
          <div class="regions">
            @for (r of knowledge(); track r.k) {
              <div class="region"><span class="nm">{{ r.k }}</span>
                <span class="bar"><i [style.width.%]="r.v" [style.background]="r.c"></i></span>
                <span class="n">{{ r.v }}%</span></div>
            }
            @if (knowledge().length === 0) { <p class="empty-state">Nothing watched anywhere yet.</p> }
          </div>
          <p class="note small">What your staff know of the players in each country, from where you work and who has been out looking.</p>
        </section>

        <section class="panel assign">
          @if (chosen(); as s) {
            <div><span class="k gold">New assignment</span>
              <div class="for">for <b>{{ s.name }}</b></div></div>

            @if (s.doing) {
              <div class="box">
                <div class="line"><span>Away</span><b>{{ s.doing }}</b></div>
                <div class="sub">Back {{ s.daysLeft === 0 ? 'today' : 'in ' + s.daysLeft + (s.daysLeft === 1 ? ' day' : ' days') }}.</div>
              </div>
              <button matButton="outlined" class="danger-button" [disabled]="busy()" (click)="recall(s)">Call him back</button>
            } @else {
              <div>
                <div class="k small">One player</div>
                <div class="box target">
                  @if (target(); as t) { <b>{{ t.name }}</b><small>picked on Transfers</small> }
                  @else { <b class="faint">No player picked</b><small>pick one on Transfers or in a report, then come back</small> }
                </div>
              </div>

              <div>
                <div class="k small">Or a whole league</div>
                <input class="search" type="search" placeholder="League or country" [value]="leagueQuery()"
                       (input)="leagueQuery.set($any($event.target).value)" aria-label="Search for a league" />
                <div class="chips wrap">
                  @for (l of leagueChoices(); track l.competitionId) {
                    <button class="chip" [class.on]="league() === l.competitionId" (click)="league.set(l.competitionId)">
                      {{ l.name }}<small>{{ l.country }}</small>
                    </button>
                  }
                </div>
              </div>

              <div class="box two">
                <div><div class="k tiny">What he brings back</div>
                  <div class="n v teal">{{ league() ? 'A little on everyone' : target() ? 'Him, fully' : '—' }}</div></div>
                <div><div class="k tiny">Away for</div>
                  <div class="n v purple">{{ league() ? 'weeks' : target() ? 'days' : '—' }}</div></div>
              </div>

              <div class="send-row">
                <button matButton="filled" [disabled]="busy() || !target()" (click)="sendAtPlayer(s)">Watch the player</button>
                <button matButton="tonal" [disabled]="busy() || !league()" (click)="sendAtLeague(s)">Sweep the league</button>
              </div>
            }
          } @else {
            <p class="empty-state">No scout to send.</p>
          }
        </section>
      </div>
      }

      @if (tab() === MATCH) {
      <section class="panel match">
        <!-- what your scouts have on the side you play next -->
        @if (report(); as o) {
          <div class="them">
            <h3 class="who">{{ o.home ? 'Away to' : 'At home to' }} <b>{{ o.club }}</b>
              @if (o.position) { <span class="chip">{{ o.position }}{{ ordinal(o.position) }}</span> }
              <span class="chip">{{ o.form || 'no form yet' }}</span></h3>
            <p class="muted">{{ o.date }} · {{ o.competition }} · {{ o.says }}</p>
          </div>
          <div class="facts">
            <div class="fact"><span>Record</span><b>{{ o.won }}–{{ o.drawn }}–{{ o.lost }}</b></div>
            <div class="fact"><span>Goals</span><b>{{ o.goalsFor }} : {{ o.goalsAgainst }}</b></div>
            @if (o.shape) { <div class="fact"><span>Shape</span><b>{{ o.shape }}</b></div> }
            <div class="fact"><span>Their manager</span><b>{{ o.manager }}</b></div>
            @if (o.numbers; as n) {
              <div class="fact"><span>Scored / xG</span><b>{{ n.scored.toFixed(1) }} · {{ n.xgFor.toFixed(1) }}</b></div>
              <div class="fact"><span>Let in / xGA</span><b>{{ n.conceded.toFixed(1) }} · {{ n.xgAgainst.toFixed(1) }}</b></div>
              <div class="fact"><span>Possession</span><b>{{ n.possession.toFixed(0) }}%</b></div>
              <div class="fact"><span>Shots for / against</span><b>{{ n.shots.toFixed(1) }} · {{ n.shotsAgainst.toFixed(1) }}</b></div>
            }
          </div>
          @if (o.instructions) { <p class="plan">{{ o.manager }}: <i>{{ o.how }}</i> — {{ o.instructions }}.</p> }
          @if (o.verdict.length) {
            <h3 class="section">What your scouts say</h3>
            <ul class="verdict">@for (v of o.verdict; track $index) { <li>{{ v }}</li> }</ul>
          }
          <div class="men-cols">
            @if (o.danger.length) {
              <div>
                <h3 class="section">Who hurts you</h3>
                <table class="men">
                  <tr><th>Pos</th><th class="name">Player</th><th>Age</th><th>Level</th><th>G</th><th>A</th></tr>
                  @for (m of o.danger; track m.playerId) {
                    <tr (click)="openMan(m)"><td class="muted">{{ m.position }}</td><td class="name">{{ m.name }}</td>
                      <td class="muted">{{ m.age }}</td><td>{{ m.level }}</td><td>{{ m.goals }}</td><td>{{ m.assists }}</td></tr>
                  }
                </table>
              </div>
            }
            @if (o.likelyXi.length) {
              <div>
                <h3 class="section">The side they will likely put out</h3>
                <table class="men">
                  <tr><th>Pos</th><th class="name">Player</th><th>Age</th><th>Level</th><th>G</th><th>A</th></tr>
                  @for (m of o.likelyXi; track m.playerId) {
                    <tr (click)="openMan(m)"><td class="muted">{{ m.position }}</td><td class="name">{{ m.name }}</td>
                      <td class="muted">{{ m.age }}</td><td>{{ m.level }}</td><td>{{ m.goals }}</td><td>{{ m.assists }}</td></tr>
                  }
                </table>
              </div>
            }
          </div>
        } @else {
          <p class="empty-state">No match to look at. There is nothing in the diary, or you are between jobs.</p>
        }
      </section>
      }
    </div>
    }
  `,
  styles: `
    :host { display: block; height: 100%; min-height: 0; }
    .top { display: flex; align-items: center; gap: 14px; flex-wrap: wrap; }
    .top .h { font: 700 28px/1 var(--heading); margin: 0; }
    .top .muted { font-size: 13px; }
    .k { font: 600 11px var(--body-font); letter-spacing: .16em; text-transform: uppercase; color: var(--muted); }
    .k.gold { color: var(--accent); } .k.small { font-size: 10px; margin-bottom: 8px; display: block; }
    .k.tiny { font-size: 9px; }
    .spacer { flex: 1; }
    .teal { color: #6FE6D3; } .purple { color: #B3A8FF; } .faint { color: var(--faint); }
    .chip { font: 600 12px var(--body-font); padding: 7px 11px; border-radius: 9px; cursor: pointer;
      background: rgba(255, 255, 255, .03); border: 1px solid var(--line); color: var(--muted); }
    .chip.on { background: var(--accent-soft); border-color: var(--accent-line); color: var(--accent); }
    .chip small { display: block; font-size: 10px; color: var(--faint); font-weight: 500; margin-top: 2px; }
    .chips { display: flex; gap: 6px; flex-wrap: wrap; }
    .link { border: 0; background: none; color: var(--accent); font: 600 12px var(--body-font); cursor: pointer; padding: 0 6px; }
    .note { font-size: 12.5px; color: var(--muted); margin: 0; line-height: 1.45; }
    .note.small { font-size: 11.5px; color: var(--faint); margin-top: 10px; }

    /* ---- reports ---- */
    .pad { display: inline-grid; place-items: center; min-width: 24px; height: 24px; padding: 0 6px; box-sizing: border-box;
      border-radius: 7px; font: 700 11px var(--body-font); color: #0b0f1b; flex: none; }
    .pad.y { background: #f5b83d; } .pad.x { background: #5aa9ff; } .pad.a { background: #2bb673; }
    .pad.view { background: #8a94a8; font-size: 9.5px; height: 20px; } .pad.dark { background: #1a1205; color: #f5b83d; }
    .rep-screen { display: grid; grid-template-columns: 270px minmax(0, 1fr) 440px; gap: 18px; min-height: 0; }

    .rail { gap: 14px; overflow-y: auto; padding: 16px 12px; }
    .rail-head { display: flex; align-items: center; justify-content: space-between; padding: 0 4px; }
    .rail-title { font: 700 18px var(--heading); }
    .hint { display: flex; align-items: center; gap: 6px; font-size: 12px; color: var(--faint); }
    .fsec { display: flex; flex-direction: column; gap: 4px; }
    .fsec > .k { padding: 0 4px 4px; font-size: 10.5px; }
    .fsec > div { display: flex; flex-direction: column; gap: 4px; }
    .fsec > div.grid4 { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); }
    .opt { display: flex; align-items: center; justify-content: space-between; width: 100%; height: 36px; padding: 0 12px;
      border-radius: 9px; border: 1px solid transparent; background: transparent; color: var(--muted);
      font: 500 14px var(--body-font); cursor: pointer; text-align: left; }
    .grid4 .opt { justify-content: center; padding: 0; }
    .opt:hover { background: var(--hover); }
    .opt:focus-visible { outline: 2px solid var(--accent); outline-offset: 1px; }
    .opt.on { background: var(--accent-soft); border-color: var(--accent-line); color: var(--accent); font-weight: 600; }
    .opt b { font: 600 12px var(--body-font); color: var(--faint); }
    .opt.on b { color: var(--accent); }

    .list { min-height: 0; padding: 16px 16px 10px; }
    .list-top { display: flex; align-items: center; gap: 10px; flex-wrap: wrap; min-height: 36px; padding: 0 4px 12px; }
    .count { font-size: 15px; color: var(--muted); }
    .count b { font: 700 22px var(--heading); color: var(--text); }
    .fchip { display: inline-flex; align-items: center; gap: 8px; height: 30px; padding: 0 10px 0 12px; border-radius: 999px;
      border: 1px solid var(--accent-line); background: var(--accent-soft); color: var(--accent); font: 600 13px var(--body-font); cursor: pointer; }
    .clear { border: 0; background: none; color: var(--faint); font: 500 13px var(--body-font); text-decoration: underline; cursor: pointer; }
    .sortbtn { display: inline-flex; align-items: center; gap: 10px; height: 34px; padding: 0 12px; border-radius: 9px;
      border: 1px solid var(--line-strong); background: rgba(255, 255, 255, .03); color: var(--muted); font: 500 13px var(--body-font); cursor: pointer; }
    .sortbtn b { color: var(--accent); }

    .row { display: grid; align-items: center; gap: 14px; box-sizing: border-box;
      grid-template-columns: 44px minmax(0, 1fr) 250px 116px 44px 80px 64px 28px; }
    .head { height: 34px; padding: 0 16px; border-bottom: 1px solid var(--line); }
    .th { border: 0; background: none; padding: 0; cursor: pointer; color: var(--faint);
      font: 600 10.5px var(--body-font); letter-spacing: .12em; text-transform: uppercase; white-space: nowrap; }
    .th.on { color: var(--accent); }
    .hc { display: flex; justify-content: space-between; gap: 8px; } .hc.c { justify-content: center; } .hc.r { justify-content: flex-end; }
    .head .c, .rep .c { text-align: center; } .head .r, .rep .r { text-align: right; }
    .rows { flex: 1; min-height: 0; overflow-y: auto; display: flex; flex-direction: column; gap: 5px; padding-top: 8px; }
    .rep { width: 100%; height: 64px; flex: none; padding: 0 16px; border-radius: 12px; border: 1px solid transparent;
      background: rgba(255, 255, 255, .025); color: var(--text); font: inherit; text-align: left; cursor: pointer; }
    .rep:hover { background: rgba(255, 255, 255, .05); }
    .rep.on { background: rgba(245, 184, 61, .12); border-color: rgba(245, 184, 61, .5); }
    .rep:focus-visible { outline: 2px solid var(--accent); outline-offset: 1px; }
    .grade { width: 42px; height: 42px; border-radius: 11px; display: grid; place-items: center;
      font: 700 21px var(--heading); background: color-mix(in srgb, var(--g) 16%, transparent); color: var(--g); }
    .grade.big { width: 64px; height: 64px; border-radius: 16px; font-size: 34px; flex: none; }
    .who { min-width: 0; }
    .who .nm { display: block; font-weight: 600; font-size: 15.5px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .who .sub { display: flex; gap: 8px; align-items: center; margin-top: 3px; font-size: 12.5px; color: var(--faint);
      white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .pos { padding: 1px 6px; border-radius: 5px; background: rgba(255, 255, 255, .07); color: var(--muted); font-weight: 600; font-size: 11px; }
    .scale { display: flex; flex-direction: column; gap: 6px; }
    .nums { display: flex; justify-content: space-between; font: 700 15px var(--heading); }
    .lvn { color: #8ec5ff; } .ptn { color: #6fe6d3; }
    .track { display: block; position: relative; height: 8px; border-radius: 4px; background: rgba(255, 255, 255, .06); }
    .track.tall { height: 14px; border-radius: 7px; margin-top: 4px; }
    .track i { position: absolute; top: 0; bottom: 0; border-radius: inherit; min-width: 4px; box-sizing: border-box; }
    i.lv { background: #5aa9ff; }
    i.pt { border: 1px dashed rgba(111, 230, 211, .85); }
    .track.tall i.pt { border-width: 1.5px; }
    .known { display: flex; flex-direction: column; gap: 6px; min-width: 0; }
    .known small { font-size: 11.5px; color: var(--muted); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .pips { display: flex; gap: 3px; }
    .pips i { width: 18px; height: 6px; border-radius: 3px; background: rgba(255, 255, 255, .08); }
    .pips i.on { background: #f5b83d; }
    .pips.wide { margin: 8px 0 6px; } .pips.wide i { flex: 1; height: 7px; }
    .age { font: 700 18px var(--heading); }
    .val { font: 700 16px var(--heading); color: #b3a8ff; }
    .seen { font-size: 12.5px; color: var(--faint); white-space: nowrap; }
    .star { cursor: pointer; font-size: 17px; color: rgba(255, 255, 255, .14); }
    .star.on { color: var(--accent); }
    .foot { display: flex; align-items: center; gap: 18px; padding: 10px 4px 0; border-top: 1px solid var(--line); font-size: 12px; color: var(--faint); }
    .foot .key { display: flex; align-items: center; gap: 6px; white-space: nowrap; }
    .foot .key i { position: static; display: inline-block; width: 22px; height: 6px; border-radius: 3px; box-sizing: border-box; }

    .card { gap: 16px; overflow-y: auto; padding: 20px; }
    .card .title { display: flex; gap: 16px; align-items: center; }
    .card .tt { min-width: 0; }
    .card .name { font: 700 30px/1.05 var(--heading); margin: 4px 0; }
    .card .muted { font-size: 14px; }
    .bands { display: flex; flex-direction: column; gap: 12px; padding: 16px 18px; border-radius: 14px; border: 1px solid var(--line); background: var(--inset); }
    .bl { display: flex; justify-content: space-between; align-items: baseline; }
    .bl b { font: 700 28px var(--heading); }
    .ticks { display: flex; justify-content: space-between; font-size: 11px; color: var(--faint); margin-top: -4px; }
    .cfacts { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 10px; }
    .cfact { padding: 12px 14px; border-radius: 12px; background: rgba(255, 255, 255, .03); border: 1px solid var(--line); }
    .cfact .k { display: block; font-size: 10px; }
    .cfact b { display: block; font-size: 15px; font-weight: 600; margin-top: 8px; }
    .cfact b.small { font-size: 13px; font-weight: 500; margin-top: 0; }
    .cfact b.big { font: 700 26px var(--heading); margin-top: 6px; }
    .acts { display: flex; flex-direction: column; gap: 8px; margin-top: auto; }
    .act { display: flex; align-items: center; gap: 12px; height: 50px; padding: 0 16px; border-radius: 12px;
      border: 1px solid var(--line-strong); background: rgba(255, 255, 255, .04); color: var(--text); font: 600 15px var(--body-font);
      cursor: pointer; text-align: left; }
    .act:hover:not(:disabled) { background: var(--hover); }
    .act:focus-visible { outline: 2px solid var(--accent); outline-offset: 2px; }
    .act.primary { border: 0; background: var(--accent); color: var(--accent-ink); font-weight: 700; }
    .act:disabled { opacity: .55; cursor: default; }

    /* ---- scouts ---- */
    .staff-screen { display: grid; grid-template-columns: 420px minmax(0, 1fr) 420px; gap: 18px; min-height: 0; }
    .scouts { gap: 8px; overflow-y: auto; }
    .scouts .head { display: flex; justify-content: space-between; align-items: baseline; padding-bottom: 4px; }
    .scouts .muted { font-size: 12px; }
    .sct { display: grid; grid-template-columns: 44px minmax(0, 1fr); gap: 12px; width: 100%; padding: 12px;
      border-radius: 12px; border: 1px solid var(--line); background: rgba(255, 255, 255, .025);
      color: var(--text); font: inherit; text-align: left; cursor: pointer; }
    .sct.on { background: var(--accent-soft); border-color: var(--accent-line); }
    .sct .ini { width: 44px; height: 44px; border-radius: 12px; display: grid; place-items: center;
      background: rgba(255, 255, 255, .06); font: 700 15px var(--heading); }
    .sct.on .ini { background: var(--accent-soft); color: var(--accent); }
    .sct .about { min-width: 0; }
    .sct .line { display: flex; justify-content: space-between; gap: 8px; }
    .sct .nm { font-weight: 600; font-size: 14px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .sct .stars { color: var(--accent); font-size: 12px; letter-spacing: 1px; }
    .sct .spec { display: block; font-size: 11px; color: var(--faint); margin-top: 3px;
      white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .sct .state { display: flex; align-items: center; gap: 8px; margin-top: 8px; }
    .sct .what { font: 600 11px var(--body-font); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; max-width: 130px; }
    .sct .bar, .region .bar { flex: 1; height: 4px; border-radius: 2px; background: rgba(255, 255, 255, .06); }
    .sct .bar i, .region .bar i { display: block; height: 100%; border-radius: 2px; }
    .sct .eta { font-size: 11px; color: var(--faint); }
    .regions { display: flex; flex-direction: column; gap: 9px; margin-top: 12px; overflow-y: auto; }
    .region { display: grid; grid-template-columns: 160px 1fr 44px; gap: 10px; align-items: center; font-size: 13px; }
    .region .bar { height: 6px; border-radius: 3px; }
    .region .n { text-align: right; font-size: 13px; }

    .assign { gap: 16px; overflow-y: auto; }
    .assign .for { font-size: 13px; color: var(--muted); margin-top: 6px; }
    .assign .for b { color: var(--text); }
    .box { padding: 12px 14px; border-radius: 12px; background: rgba(255, 255, 255, .03); border: 1px solid var(--line); }
    .box .line { display: flex; justify-content: space-between; align-items: baseline; font-size: 12px; color: var(--muted); }
    .box .sub { font-size: 11px; color: var(--faint); margin-top: 4px; }
    .box.target b { display: block; font: 600 15px var(--body-font); }
    .box.target small { display: block; font-size: 11px; color: var(--faint); margin-top: 3px; }
    .box.two { display: grid; grid-template-columns: 1fr 1fr; gap: 10px; margin-top: auto; }
    .box .v { font: 700 18px var(--heading); margin-top: 4px; }
    .chips.wrap { margin-top: 8px; max-height: 190px; overflow-y: auto; }
    .search { width: 100%; box-sizing: border-box; }
    .send-row { display: flex; flex-direction: column; gap: 8px; }

    /* ---- next match ---- */
    .match { overflow-y: auto; }
    .them .who { margin: 0; display: flex; align-items: baseline; gap: 10px; flex-wrap: wrap; font: 700 22px/1.2 var(--heading); }
    .them p { margin: 4px 0 12px; font-size: 13px; color: var(--muted); }
    .facts { display: flex; flex-wrap: wrap; gap: 8px; margin-bottom: 12px; }
    .fact { flex: 1 1 150px; padding: 8px 10px; border: 1px solid var(--line); border-radius: 10px; background: rgba(255, 255, 255, .03); }
    .fact span { display: block; font-size: 11px; text-transform: uppercase; letter-spacing: .05em; color: var(--faint); }
    .fact b { font-size: 16px; }
    .plan { margin: 0 0 8px; font-size: 13.5px; }
    .verdict { margin: 6px 0 10px; padding-left: 18px; display: flex; flex-direction: column; gap: 6px; font-size: 13.5px; }
    .section { font: 700 14px var(--heading); text-transform: uppercase; letter-spacing: .05em; color: var(--muted); margin: 8px 0 4px; }
    .men-cols { display: grid; grid-template-columns: repeat(auto-fit, minmax(420px, 1fr)); gap: 24px; }
    .men { width: 100%; border-collapse: collapse; font-size: 13px; }
    .men th { text-align: right; font: 600 11px var(--body-font); text-transform: uppercase; letter-spacing: .05em;
      color: var(--faint); padding: 6px 8px; border-bottom: 1px solid var(--line); }
    .men th.name, .men td.name { text-align: left; }
    .men td { text-align: right; padding: 7px 8px; border-bottom: 1px solid var(--row-line); }
    .men td.name { font-weight: 600; }
    .men td.muted { color: var(--muted); }
    .men tr:hover td { background: var(--hover); cursor: pointer; }

    @media (max-width: 1500px) {
      .rep-screen { grid-template-columns: 200px minmax(0, 1fr) 300px; gap: 14px; }
      .rail { padding: 14px 8px; }
      .rail-head .hint { display: none; }
      .list { padding: 14px 12px 8px; }
      .row { grid-template-columns: 38px minmax(0, 1fr) 150px 32px 64px 22px; gap: 10px; }
      .head, .rep { padding: 0 12px; }
      .row > :nth-child(4), .row > :nth-child(7) { display: none; }
      .hc { gap: 4px; } .th { font-size: 9.5px; letter-spacing: .06em; }
      .card { padding: 16px; gap: 12px; }
      .card .name { font-size: 24px; }
      .grade.big { width: 52px; height: 52px; font-size: 28px; }
      .bl b { font-size: 22px; }
      .cfact { padding: 10px 12px; } .cfact b.big { font-size: 22px; }
      .act { height: 44px; font-size: 14px; }
      .foot > span:last-child { display: none; }
      .staff-screen { grid-template-columns: 340px minmax(0, 1fr) 360px; }
    }
  `,
})
export class ScoutingPage extends CareerPage {
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);

  protected readonly REPORTS = REPORTS;
  protected readonly SCOUTS = SCOUTS;
  protected readonly MATCH = MATCH;
  protected override readonly tabs = ['Reports', 'Scouts', 'Next match'];
  protected override readonly hints = 'A Open · X Shortlist · Y Filters · → Send a scout · View Sort';
  protected override readonly hasSecondary = true;
  protected override readonly hasThird = true;
  protected readonly money = money;
  protected readonly day = day;

  protected readonly cols: { keys: { key: SortKey; label: string }[]; cls?: string }[] = [
    { keys: [{ key: 'grade', label: 'Gr' }] }, { keys: [{ key: 'player', label: 'Player' }] },
    { keys: [{ key: 'level', label: 'Level' }, { key: 'potential', label: '→ Could become' }] },
    { keys: [{ key: 'known', label: 'Known' }] }, { keys: [{ key: 'age', label: 'Age' }], cls: 'c' },
    { keys: [{ key: 'value', label: 'Value' }], cls: 'r' }, { keys: [{ key: 'seen', label: 'Seen' }], cls: 'r' },
  ];

  protected readonly f = signal<Filters>(NO_FILTERS);
  protected readonly sort = signal<{ key: SortKey; asc: boolean }>({ key: 'level', asc: false });
  protected readonly focused = signal<number | null>(null);

  protected readonly leagueQuery = signal('');
  protected readonly league = signal<number | null>(null);
  protected readonly leagues = signal<WorldLeagueRow[]>([]);
  protected readonly shortlisted = signal<ReadonlySet<number>>(new Set<number>());
  protected readonly busy = signal(false);
  protected readonly picked = signal<number | null>(null);

  protected readonly scouts = signal<Scout[]>([]);
  protected readonly report = signal<OppositionReport | null>(null);
  protected readonly reports = signal<ScoutReport[]>([]);
  /** The player picked on the Transfers screen, which is what "watch him" means here. */
  protected readonly target = signal<{ id: number; name: string } | null>(null);

  protected readonly awayCount = computed(() => this.scouts().filter(s => s.doing).length);
  /** The first scout at home, who is the one "watch him again" sends. */
  protected readonly free = computed(() => this.scouts().find(s => !s.doing) ?? null);

  constructor() {
    super();
    // the cut and the order survive a trip to a player and back
    try {
      const kept = JSON.parse(sessionStorage.getItem(KEPT) ?? 'null');
      if (kept?.f) this.f.set({ ...NO_FILTERS, ...kept.f });
      if (kept?.sort) this.sort.set(kept.sort);
      if (typeof kept?.focused === 'number') this.focused.set(kept.focused);
    } catch { /* nothing kept */ }
  }

  /** Whether a report passes the filters, all of them or all but one (for that one's counts). */
  private passes(r: ScoutReport, f: Filters, star: ReadonlySet<number>, skip?: keyof Filters) {
    return (skip === 'group' || !f.group || GROUP[r.position] === f.group)
      && (skip === 'age' || !f.age || ageIn(r.age, f.age))
      && (skip === 'grade' || !f.grade || this.grade(r) === f.grade)
      && (skip === 'read' || !f.read || (f.read === 'range') === this.isRange(r.level))
      && (skip === 'free' || !f.free || !r.club)
      && (skip === 'star' || !f.star || star.has(r.playerId));
  }

  /**
   * The rail: each choice with how many reports it would leave, the other filters as they are,
   * so a choice that would empty the list says so before it is pressed.
   */
  protected readonly sections = computed(() => {
    const f = this.f(), star = this.shortlisted(), all = this.reports();
    const section = <K extends 'group' | 'age' | 'grade' | 'read'>(
      k: string, key: K, list: [string, Filters[K]][], test: (r: ScoutReport, v: NonNullable<Filters[K]>) => boolean, grid = false) => {
      const base = all.filter(r => this.passes(r, f, star, key));
      return {
        k, grid,
        options: list.map(([label, v]) => ({
          k: label, on: f[key] === v,
          n: v === null ? base.length : base.filter(r => test(r, v as NonNullable<Filters[K]>)).length,
          pick: () => this.set({ [key]: v } as Partial<Filters>),
        })),
      };
    };
    const toggle = (key: 'free' | 'star', label: string, test: (r: ScoutReport) => boolean) => ({
      k: label, on: f[key], n: all.filter(r => this.passes(r, f, star, key) && test(r)).length,
      pick: () => this.set({ [key]: !f[key] } as Partial<Filters>),
    });
    return [
      section('Position', 'group', [['All', null], ['Goalkeepers', 'GK'], ['Defenders', 'DF'], ['Midfielders', 'MF'], ['Forwards', 'FW']],
        (r, v) => GROUP[r.position] === v),
      section('Age', 'age', [['Any age', null], ['Under 21', 'u21'], ['22–28', 'prime'], ['29 and over', 'old']], (r, v) => ageIn(r.age, v)),
      section('Grade', 'grade', [['Any', null], ['A', 'A'], ['B', 'B'], ['C', 'C']], (r, v) => this.grade(r) === v, true),
      section('How sure', 'read', [['Either', null], ['One number', 'number'], ['Still a range', 'range']],
        (r, v) => (v === 'range') === this.isRange(r.level)),
      { k: 'Show only', grid: false, options: [
        toggle('free', 'Free agents', r => !r.club),
        toggle('star', '★ Shortlisted', r => star.has(r.playerId)),
      ] },
    ];
  });

  /** The filters in force, as chips above the list that take themselves off. */
  protected readonly active = computed(() => {
    const f = this.f();
    const out: { k: string; drop: () => void }[] = [];
    if (f.group) out.push({ k: GROUP_NAME[f.group], drop: () => this.set({ group: null }) });
    if (f.age) out.push({ k: AGE_NAME[f.age], drop: () => this.set({ age: null }) });
    if (f.grade) out.push({ k: 'Grade ' + f.grade, drop: () => this.set({ grade: null }) });
    if (f.read) out.push({ k: f.read === 'range' ? 'Still a range' : 'One number', drop: () => this.set({ read: null }) });
    if (f.free) out.push({ k: 'Free agents', drop: () => this.set({ free: false }) });
    if (f.star) out.push({ k: 'Shortlisted', drop: () => this.set({ star: false }) });
    return out;
  });

  /** The reports the filters leave, in the order the columns ask for. */
  protected readonly shown = computed(() => {
    const f = this.f();
    const star = this.shortlisted();
    const rows = this.reports().filter(r => this.passes(r, f, star));
    const { key, asc } = this.sort();
    const by = (r: ScoutReport): number | string =>
      key === 'player' ? r.player
        : key === 'grade' || key === 'level' ? this.middle(r.level)
          : key === 'potential' ? this.middle(r.potential)
            : key === 'known' ? r.known
              : key === 'age' ? r.age
                : key === 'value' ? r.value
                  : r.seen;
    return [...rows].sort((a, b) => {
      const x = by(a), y = by(b);
      const c = typeof x === 'string' ? x.localeCompare(y as string) : x - (y as number);
      return (asc ? c : -c) || this.middle(b.level) - this.middle(a.level) || a.player.localeCompare(b.player);
    });
  });

  /** The man the card reads: the focused row while it is still in the list, else the first. */
  protected readonly selected = computed(() => {
    const list = this.shown();
    return list.find(r => r.playerId === this.focused()) ?? list[0] ?? null;
  });

  protected readonly sortLabel = computed(() => {
    const s = this.sort();
    const named = SORTS.find(x => x.key === s.key && x.asc === s.asc);
    if (named) return named.label;
    const col = this.cols.flatMap(c => c.keys).find(c => c.key === s.key)?.label.replace('→ ', '') ?? s.key;
    return `${col} ${s.asc ? '↑' : '↓'}`;
  });

  protected readonly sub = computed(() => {
    if (this.tab() === SCOUTS) return `${this.scouts().length} on the staff · ${this.awayCount()} away`;
    if (this.tab() === MATCH) return this.report()?.club ?? 'nothing in the diary';
    const n = this.reports().length;
    return n === 0 ? 'nobody watched yet' : `${n} player${n === 1 ? '' : 's'} watched`;
  });

  /** What your network knows, country by country: the countries your staff know best. */
  protected readonly knowledge = computed(() => {
    const byCountry = new Map<string, { sum: number; n: number }>();
    for (const l of this.leagues()) {
      const had = byCountry.get(l.country) ?? { sum: 0, n: 0 };
      byCountry.set(l.country, { sum: had.sum + l.scouted, n: had.n + 1 });
    }
    return [...byCountry.entries()]
      .map(([k, v]) => ({ k, v: Math.round(v.sum / v.n) }))
      .sort((a, b) => b.v - a.v)
      .slice(0, 14)
      .map(r => ({ ...r, c: r.v >= 60 ? '#3DD9C1' : r.v >= 35 ? '#F5B83D' : r.v >= 15 ? '#FFA27A' : '#FF8C97' }));
  });

  /** The leagues a scout can be swept across: your own first, then whatever the search leaves. */
  protected readonly leagueChoices = computed(() => {
    const q = this.leagueQuery().trim().toLowerCase();
    return this.leagues()
      .filter(l => !q || l.name.toLowerCase().includes(q) || l.country.toLowerCase().includes(q))
      .sort((a, b) => Number(b.yours) - Number(a.yours) || a.tier - b.tier || b.clubs - a.clubs)
      .slice(0, q ? 24 : 12);
  });

  protected readonly chosen = computed(() => this.scouts().find(s => s.id === this.picked()) ?? this.scouts()[0] ?? null);

  // ---- filters and order ----

  protected set(part: Partial<Filters>) {
    this.f.update(f => ({ ...f, ...part }));
    this.keep();
  }

  protected clear() {
    this.f.set(NO_FILTERS);
    this.keep();
  }

  /** A header: its column, the best way round first; again, the other way round. */
  protected sortBy(key: SortKey) {
    const s = this.sort();
    const first = SORTS.find(x => x.key === key)?.asc ?? false;
    this.sort.set({ key, asc: s.key === key ? !s.asc : first });
    this.keep();
  }

  /** View: the next of the named orders. */
  protected nextSort() {
    const s = this.sort();
    const i = SORTS.findIndex(x => x.key === s.key && x.asc === s.asc);
    const next = SORTS[(i + 1) % SORTS.length];
    this.sort.set({ key: next.key, asc: next.asc });
    this.keep();
  }

  private keep() {
    try {
      sessionStorage.setItem(KEPT, JSON.stringify({ f: this.f(), sort: this.sort(), focused: this.focused() }));
    } catch { /* storage full or off */ }
  }

  // ---- reading a report ----

  /** A report's grade: what his level comes to, as a scout would letter it. */
  protected grade(r: ScoutReport) {
    const mid = this.middle(r.level);
    return mid >= 76 ? 'A' : mid >= 68 ? 'B' : 'C';
  }

  protected gradeColour(r: ScoutReport) {
    const g = this.grade(r);
    return g === 'A' ? '#6FE6D3' : g === 'B' ? '#F5B83D' : '#B8C0CF';
  }

  private isRange(level: string) {
    return (level.match(/\d+/g) ?? []).length > 1;
  }

  /** "68" or "61–75" as one number, for sorting and lettering. */
  private middle(level: string) {
    const parts = (level.match(/\d+/g) ?? []).map(Number);
    if (parts.length === 0) return 0;
    return parts.reduce((a, b) => a + b, 0) / parts.length;
  }

  /** Where a level or a range sits on the bar, 40 at the left and 99 at the right. */
  protected band(level: string) {
    const parts = (level.match(/\d+/g) ?? []).map(Number);
    if (parts.length === 0) return { left: 0, width: 0 };
    const at = (v: number) => Math.max(0, Math.min(100, ((v - 40) / 59) * 100));
    const left = at(parts[0]);
    return { left, width: Math.max(3, at(parts[parts.length - 1]) - left) };
  }

  protected seenShort(iso: string) {
    if (!iso) return '—';
    const d = new Date(iso.slice(0, 10) + 'T12:00:00');
    if (Number.isNaN(d.getTime())) return iso;
    return d.toLocaleDateString('en-GB', { day: 'numeric', month: 'short', year: '2-digit' });
  }

  /** Five pips for how well he is known, a pip for every fifth. */
  protected pips(known: number) {
    return [0, 1, 2, 3, 4].map(i => known > i * 20);
  }

  protected contractText(r: ScoutReport) {
    if (!r.club) return 'Free agent';
    if (!r.contractEnds) return 'Not known';
    const d = new Date(r.contractEnds.slice(0, 10) + 'T12:00:00');
    return 'Until ' + d.toLocaleDateString('en-GB', { month: 'long', year: 'numeric' });
  }

  protected canWatch(r: ScoutReport) {
    return this.isRange(r.level) && !!this.free();
  }

  protected watchLabel(r: ScoutReport) {
    if (!this.isRange(r.level)) return 'Known: no need to watch him again';
    const s = this.free();
    if (!s) return 'Every scout is away';
    return `Send ${s.name} to watch him${r.tripDays ? ` · about ${r.tripDays} days` : ''}`;
  }

  /** ▲ ▼ move down the list; → goes across to the picked man's actions. */
  protected rowKey(e: KeyboardEvent) {
    if (e.key === 'ArrowRight') {
      e.preventDefault();
      (document.querySelector<HTMLElement>('.card .act.send:not(:disabled)') ?? document.querySelector<HTMLElement>('.card .act.primary'))?.focus();
      return;
    }
    listKey(e);
  }

  protected readNote(r: ScoutReport) {
    if (!this.isRange(r.level)) return 'Your staff know him: the level is his, not a guess.';
    return r.known >= 45
      ? 'Watched, but not enough to put one number on him. One more trip should settle it.'
      : 'Little more than a name so far. The range is wide; a scout sent to watch him will narrow it.';
  }

  protected rowClick(r: ScoutReport) {
    // the first press picks him; a second on the same man opens him
    if (this.selected()?.playerId === r.playerId && this.focused() === r.playerId) this.open(r);
    else this.focused.set(r.playerId);
    this.keep();
  }

  // ---- scouts ----

  /** How far through his trip a scout is, which is what the bar beside him fills to. */
  protected progressOf(s: Scout) {
    if (!s.doing) return 0;
    return Math.max(8, Math.min(100, Math.round(100 - (s.daysLeft / 14) * 100)));
  }

  protected starText(quality: number) {
    const n = Math.max(1, Math.min(5, Math.round(quality / 20)));
    return '★'.repeat(n) + '☆'.repeat(5 - n);
  }

  protected initials(name: string) {
    const words = name.split(' ').filter(w => w.length > 1);
    return (words.length > 1 ? words[0][0] + words[words.length - 1][0] : name.slice(0, 2)).toUpperCase();
  }

  protected readonly ordinal = (n: number) =>
    n % 100 >= 11 && n % 100 <= 13 ? 'th' : ({ 1: 'st', 2: 'nd', 3: 'rd' } as Record<number, string>)[n % 10] ?? 'th';

  // ---- pad ----

  /** X: the picked man on or off the shortlist. */
  protected override primary() {
    const r = this.selected();
    if (this.tab() === REPORTS && r) void this.toggleStar(r);
  }

  /** Y: over to the filters, onto the choice in force; again, back to the list. */
  protected override secondary() {
    if (this.tab() !== REPORTS) return;
    const inRail = !!(document.activeElement as HTMLElement | null)?.closest('.rail');
    if (inRail) padFocus('.rep.on', { take: true });
    else padFocus(['.rail .opt.on', '.rail .opt'], { take: true });
  }

  /** View: the next order of the reports. */
  protected override third() {
    if (this.tab() === REPORTS) this.nextSort();
  }

  protected override selectTab(i: number) {
    super.selectTab(i);
    if (i === REPORTS) padFocus('.rep.on', { take: true });
  }

  /** The star keeps the man on the shortlist the Transfers screen reads. */
  protected async toggleStar(r: ScoutReport, e?: Event) {
    e?.stopPropagation();
    const on = this.shortlisted().has(r.playerId);
    await this.notify.guard(async () => {
      await this.api.setShortlisted(r.playerId, !on);
      const next = new Set(this.shortlisted());
      if (on) next.delete(r.playerId); else next.add(r.playerId);
      this.shortlisted.set(next);
    });
  }

  protected override async load() {
    // a player picked on Transfers comes through on the route, which is what "watch him" means
    const asked = Number(this.route.snapshot.queryParamMap.get('player'));
    if (asked) {
      const card = await this.api.player(asked);
      this.target.set({ id: card.id, name: card.name });
      if (this.reports().length === 0) this.tab.set(SCOUTS);
    }
    const [v, o] = await Promise.all([this.api.scouting(), this.api.opposition()]);
    this.scouts.set(v.scouts);
    this.reports.set(v.reports);
    this.report.set(o);
    void this.api.worldOverview(1).then(w => this.leagues.set(w.leagues)).catch(() => undefined);
    void this.api.shortlist().then(list => this.shortlisted.set(new Set(list.map(p => p.id)))).catch(() => undefined);
    if (this.picked() === null && v.scouts.length) this.picked.set(v.scouts[0].id);
    if (this.tab() === REPORTS) padFocus('.rep.on');
  }

  protected open(r: ScoutReport) {
    this.focused.set(r.playerId);
    this.keep();
    this.router.navigate(['/transfers'], { queryParams: { player: r.playerId } });
  }

  protected openMan(m: DangerMan) {
    this.router.navigate(['/transfers'], { queryParams: { player: m.playerId } });
  }

  protected async watchAgain(r: ScoutReport) {
    const s = this.free();
    if (!s) { this.notify.info('Every scout is away. Call one back on the Scouts tab.'); return; }
    await this.go(() => this.api.scoutPlayer(s.id, r.playerId));
  }

  protected async sendAtPlayer(s: Scout) {
    const t = this.target();
    if (!t) return;
    await this.go(() => this.api.scoutPlayer(s.id, t.id));
  }

  protected async sendAtLeague(s: Scout) {
    const competition = this.league() ?? this.state.info()?.competitionId;
    if (!competition) return;
    await this.go(() => this.api.scoutCompetition(s.id, competition));
  }

  protected async recall(s: Scout) {
    await this.go(() => this.api.recallScout(s.id));
  }

  private async go(what: () => Promise<{ message: string }>) {
    this.busy.set(true);
    try {
      const r = await what();
      this.notify.info(r.message);
      await this.load();
    } catch (e) {
      this.notify.error(e instanceof Error ? e.message : String(e));
    } finally {
      this.busy.set(false);
    }
  }
}
