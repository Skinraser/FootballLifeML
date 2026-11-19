import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { ActivatedRoute, Router } from '@angular/router';
import { Column, DataList } from '@ui/shared/data-list';
import { money } from '../core/format';
import { DangerMan, OppositionReport, Scout, ScoutReport, WorldLeagueRow } from '../core/models';
import { BetweenJobs } from '../shared/between-jobs';
import { CareerPage } from '../shared/career-page';
import { TabBar } from '../shared/tab-bar';

type Row<T> = T & { key: number };

/**
 * Scouting (FootballLifeModing.Engine/CareerGame.Scouting.cs, docs/scouting.md).
 *
 * The transfer search used to hand you every player alive with his true level on it: there was
 * nothing to find out, so there was nothing to decide. Now what you see of a player is read
 * through how well you know him, and this is the screen where you do something about it.
 *
 * A scout is away for days of the calendar, not a button press, so the decision is which man to
 * spend a fortnight on — and where. A scout works fastest and sees most in his own country, which
 * is why the market offers men from all over the world and why hiring one is a decision about
 * WHERE you want to look.
 */
@Component({
  selector: 'fl-scouting',
  imports: [BetweenJobs, FormsModule, MatButtonModule],
  template: `
    <div class="scout-screen">
      @if (state.info()?.managing === false) {
        <fl-between-jobs what="A scouting network" />
      } @else {
      <div class="scout-col">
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

        <section class="panel grow">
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
      </div>

      <section class="panel reports">
        <div class="rep-head">
          <h1 class="h">{{ view() === 'reports' ? 'Scout reports' : 'The other side' }}</h1>
          <span class="muted">{{ shownReports().length }} of {{ reports().length }}</span>
          <span class="spacer"></span>
          @if (view() === 'reports') {
            <div class="chips" role="group" aria-label="Filter reports">
              @for (f of filters; track f.id) {
                <button class="chip" [class.on]="filter() === f.id" [attr.aria-pressed]="filter() === f.id" (click)="filter.set(f.id)">{{ f.k }}</button>
              }
            </div>
          }
          <div class="chips" role="group" aria-label="What to read">
            <button class="chip" [class.on]="view() === 'reports'" (click)="view.set('reports')">Reports</button>
            <button class="chip" [class.on]="view() === 'match'" (click)="view.set('match')">Next match</button>
          </div>
        </div>
        @if (view() === 'reports') {
        <div class="rep-cols k"><span>Grade</span><span>Player</span><span>Level</span><span>Could become</span><span class="c">Age</span><span class="c">Value</span><span></span></div>
        <div class="rep-rows">
          @for (r of shownReports(); track r.playerId) {
            <div class="rep" (click)="open(r)">
              <span class="grade" [style.--g]="gradeColour(r)">{{ grade(r) }}</span>
              <span class="who">
                <span class="nm">{{ r.player }} <small>{{ r.position }}</small></span>
                <small class="sub">{{ r.club ?? 'Free agent' }} · {{ r.word }} · {{ r.seen }}</small>
              </span>
              <span class="range">
                <span class="line"><b class="n">{{ r.level }}</b><small>{{ r.word }}</small></span>
                <span class="track"><i [style.left.%]="band(r.level).left" [style.width.%]="band(r.level).width" style="background: #5AA9FF"></i></span>
              </span>
              <span class="range">
                <span class="line"><b class="n teal">{{ r.potential || '—' }}</b></span>
                <span class="track"><i [style.left.%]="band(r.potential).left" [style.width.%]="band(r.potential).width"
                                       style="background: linear-gradient(90deg, #3DD9C1, #8B7CFF)"></i></span>
              </span>
              <span class="n c age">{{ r.age }}</span>
              <span class="n c val">{{ money(r.value) }}</span>
              <span class="acts"><button class="star" [class.on]="shortlisted().has(r.playerId)"
                                         (click)="toggleStar(r, $event)" aria-label="Shortlist">★</button></span>
            </div>
          } @empty { <p class="empty-state">Nobody has been watched yet. Send a scout out.</p> }
        </div>
        <div class="rep-foot">
          <span>A level reads as a number once you know a man, and as a range until then. Watching him again narrows it.</span>
          <span class="spacer"></span>
          <button class="link" (click)="openShortlist()">Open shortlist ›</button>
        </div>
        } @else {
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
            <div class="rep-rows">
              @if (o.danger.length) {
                <h3 class="section">Who hurts you</h3>
                <table class="men">
                  <tr><th>Pos</th><th class="name">Player</th><th>Age</th><th>Level</th><th>G</th><th>A</th></tr>
                  @for (m of o.danger; track m.playerId) {
                    <tr (click)="openMan(m)"><td class="muted">{{ m.position }}</td><td class="name">{{ m.name }}</td>
                      <td class="muted">{{ m.age }}</td><td>{{ m.level }}</td><td>{{ m.goals }}</td><td>{{ m.assists }}</td></tr>
                  }
                </table>
              }
              @if (o.likelyXi.length) {
                <h3 class="section">The side they will likely put out</h3>
                <table class="men">
                  <tr><th>Pos</th><th class="name">Player</th><th>Age</th><th>Level</th><th>G</th><th>A</th></tr>
                  @for (m of o.likelyXi; track m.playerId) {
                    <tr (click)="openMan(m)"><td class="muted">{{ m.position }}</td><td class="name">{{ m.name }}</td>
                      <td class="muted">{{ m.age }}</td><td>{{ m.level }}</td><td>{{ m.goals }}</td><td>{{ m.assists }}</td></tr>
                  }
                </table>
              }
            </div>
          } @else {
            <p class="empty-state">No match to look at. There is nothing in the diary, or you are between jobs.</p>
          }
        }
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
                @else { <b class="faint">No player picked</b><small>pick one on Transfers, then come back</small> }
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
      }
    </div>
  `,
  styles: `
    .scout-screen { display: grid; grid-template-columns: 420px minmax(0, 1fr) 420px; gap: 18px; height: 100%; min-height: 0; }
    .k { font: 600 11px var(--body-font); letter-spacing: .16em; text-transform: uppercase; color: var(--muted); }
    .k.gold { color: var(--accent); } .k.small { font-size: 10px; margin-bottom: 8px; display: block; }
    .k.tiny { font-size: 9px; }
    .h { font: 700 28px/1 var(--heading); margin: 0; }
    .spacer { flex: 1; }
    .teal { color: #6FE6D3; } .purple { color: #B3A8FF; } .faint { color: var(--faint); }

    .scout-col { display: flex; flex-direction: column; gap: 18px; min-height: 0; }
    .scouts { gap: 8px; }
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

    .grow { flex: 1; min-height: 0; overflow: auto; }
    .regions { display: flex; flex-direction: column; gap: 9px; margin-top: 12px; }
    .region { display: grid; grid-template-columns: 130px 1fr 44px; gap: 10px; align-items: center; font-size: 12px; }
    .region .bar { height: 6px; border-radius: 3px; }
    .region .n { text-align: right; font-size: 13px; }
    .note.small { font-size: 11.5px; color: var(--faint); margin-top: 10px; }

    .reports { min-height: 0; }
    .rep-head { display: flex; align-items: center; gap: 10px; padding-bottom: 14px; flex-wrap: wrap; }
    .rep-head .h { font-size: 24px; white-space: nowrap; }
    .rep-head .muted { font-size: 12px; }
    .chips { display: flex; gap: 6px; flex-wrap: wrap; }
    .chip { font: 600 12px var(--body-font); padding: 7px 11px; border-radius: 9px; cursor: pointer;
      background: rgba(255, 255, 255, .03); border: 1px solid var(--line); color: var(--muted); }
    .chip.on { background: var(--accent-soft); border-color: var(--accent-line); color: var(--accent); }
    .chip small { display: block; font-size: 10px; color: var(--faint); font-weight: 500; margin-top: 2px; }
    .rep-cols, .rep { display: grid; grid-template-columns: 64px minmax(0, 1fr) 150px 150px 52px 76px 46px; gap: 14px; align-items: center; }
    .rep-cols { padding: 0 14px 8px; font-size: 10px; }
    .rep-cols .c, .rep .c { text-align: center; }
    .rep-rows { flex: 1; min-height: 0; overflow-y: auto; display: flex; flex-direction: column; gap: 6px; }
    .rep { padding: 10px 14px; border-radius: 12px; background: rgba(255, 255, 255, .03); border: 1px solid var(--line); cursor: pointer; }
    .rep:hover { background: var(--hover); }
    .rep .grade { width: 46px; height: 46px; border-radius: 12px; display: grid; place-items: center;
      font: 700 22px var(--heading); background: color-mix(in srgb, var(--g) 18%, transparent); color: var(--g); }
    .rep .who { min-width: 0; }
    .rep .who .nm { display: block; font-weight: 600; font-size: 15px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .rep .who .nm small { font-size: 11px; color: var(--faint); font-weight: 500; }
    .rep .who .sub { display: block; font-size: 11px; color: var(--faint); margin-top: 3px;
      white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .rep .range .line { display: flex; justify-content: space-between; align-items: baseline; font-size: 11px; color: var(--faint); }
    .rep .range .line b { font-size: 14px; color: var(--text); }
    .rep .track { display: block; position: relative; height: 6px; border-radius: 3px; background: rgba(255, 255, 255, .06); margin-top: 5px; }
    .rep .track i { position: absolute; top: 0; bottom: 0; border-radius: 3px; min-width: 4px; }
    .rep .age { font-size: 18px; } .rep .val { font-size: 15px; color: #B3A8FF; }
    .star { border: 0; background: none; cursor: pointer; font-size: 16px; color: var(--line-strong); }
    .star.on { color: var(--accent); }
    .rep-foot { display: flex; gap: 16px; align-items: center; font-size: 11px; color: var(--faint); padding-top: 10px; }
    .link { border: 0; background: none; color: var(--accent); font: 600 12px var(--body-font); cursor: pointer; }

    .them .who { margin: 0; display: flex; align-items: baseline; gap: 10px; flex-wrap: wrap; font: 700 20px/1.2 var(--heading); }
    .them p { margin: 4px 0 10px; font-size: 12.5px; color: var(--muted); }
    .facts { display: flex; flex-wrap: wrap; gap: 8px; margin-bottom: 12px; }
    .fact { flex: 1 1 130px; padding: 8px 10px; border: 1px solid var(--line); border-radius: 10px; background: rgba(255, 255, 255, .03); }
    .fact span { display: block; font-size: 11px; text-transform: uppercase; letter-spacing: .05em; color: var(--faint); }
    .fact b { font-size: 16px; }
    .plan { margin: 0 0 8px; font-size: 13.5px; }
    .verdict { margin: 6px 0 10px; padding-left: 18px; display: flex; flex-direction: column; gap: 6px; font-size: 13.5px; }
    .section { font: 700 14px var(--heading); text-transform: uppercase; letter-spacing: .05em; color: var(--muted); margin: 8px 0 4px; }
    .men { width: 100%; border-collapse: collapse; font-size: 13px; }
    .men th { text-align: right; font: 600 11px var(--body-font); text-transform: uppercase; letter-spacing: .05em;
      color: var(--faint); padding: 6px 8px; border-bottom: 1px solid var(--line); }
    .men th.name, .men td.name { text-align: left; }
    .men td { text-align: right; padding: 7px 8px; border-bottom: 1px solid var(--row-line); }
    .men td.name { font-weight: 600; }
    .men td.muted { color: var(--muted); }
    .men tr:hover td { background: var(--hover); cursor: pointer; }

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
  `,
})
export class ScoutingPage extends CareerPage {
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);

  protected override readonly hints = 'A Open';
  protected readonly money = money;
  protected readonly filters = [
    { id: 'all', k: 'All' }, { id: 'best', k: 'Grade A' }, { id: 'young', k: 'U21' }, { id: 'star', k: 'Shortlisted' },
  ];
  protected readonly filter = signal('all');
  /** Whether the middle column is reading the reports or the next opponent. */
  protected readonly view = signal<'reports' | 'match'>('reports');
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

  protected readonly scoutRows = computed(() => this.scouts().map(s => ({ ...s, key: s.id })));
  protected readonly reportRows = computed(() => this.reports().map(r => ({ ...r, key: r.playerId })));
  protected readonly awayCount = computed(() => this.scouts().filter(s => s.doing).length);

  /** The reports the chips leave: everyone, the best of them, the young, or your shortlist. */
  protected readonly shownReports = computed(() => {
    const which = this.filter();
    return this.reports().filter(r =>
      which === 'all' ? true
        : which === 'best' ? this.grade(r) === 'A'
          : which === 'young' ? r.age <= 21
            : this.shortlisted().has(r.playerId));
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
      .slice(0, 8)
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

  /** A report's grade: what his level comes to, as a scout would letter it. */
  protected grade(r: ScoutReport) {
    const mid = this.middle(r.level);
    return mid >= 76 ? 'A' : mid >= 68 ? 'B' : 'C';
  }

  protected gradeColour(r: ScoutReport) {
    const g = this.grade(r);
    return g === 'A' ? '#6FE6D3' : g === 'B' ? '#F5B83D' : '#B8C0CF';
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

  /** The star keeps the man on the shortlist the Transfers screen reads. */
  protected async toggleStar(r: ScoutReport, e: Event) {
    e.stopPropagation();
    const on = this.shortlisted().has(r.playerId);
    await this.notify.guard(async () => {
      await this.api.setShortlisted(r.playerId, !on);
      const next = new Set(this.shortlisted());
      if (on) next.delete(r.playerId); else next.add(r.playerId);
      this.shortlisted.set(next);
    });
  }

  protected openShortlist() {
    this.router.navigate(['/transfers']);
  }
  protected readonly chosen = computed(() => this.scouts().find(s => s.id === this.picked()) ?? this.scouts()[0] ?? null);

  protected readonly away = computed(() => {
    const out = this.scouts().filter(s => s.doing).length;
    return out === 0 ? `${this.scouts().length} on the staff, none away` : `${out} away`;
  });
  protected readonly seen = computed(() => {
    const n = this.reports().length;
    return n === 0 ? 'nobody watched yet' : `${n} player${n === 1 ? '' : 's'} watched`;
  });

  protected readonly heading = computed(() =>
    this.tab() === 0 ? 'Your scouts' : this.tab() === 1 ? 'What they have seen' : 'The other side');
  protected readonly sub = computed(() =>
    this.tab() === 0 ? this.away() : this.tab() === 1 ? this.seen() : (this.report()?.club ?? 'nothing in the diary'));

  protected readonly ordinal = (n: number) =>
    n % 100 >= 11 && n % 100 <= 13 ? 'th' : ({ 1: 'st', 2: 'nd', 3: 'rd' } as Record<number, string>)[n % 10] ?? 'th';



  protected readonly idOf = (r: Row<unknown>) => r.key;

  protected readonly scoutColumns: Column<Row<Scout>>[] = [
    { label: 'Scout', value: s => s.name, width: '2fr', kind: 'strong' },
    { label: 'Quality', value: s => s.quality, width: '72px', align: 'end', kind: 'rating' },
    // the column that makes hiring a decision about WHERE rather than only how good
    { label: 'Knows', value: s => s.region ?? '—', width: '1.4fr', kind: 'muted' },
    { label: 'Age', value: s => s.age, width: '52px', align: 'end', kind: 'muted' },
    { label: 'Wage', value: s => money(s.wage), width: '90px', align: 'end', kind: 'muted' },
    { label: 'Doing', value: s => s.doing ?? 'At home', width: '2fr' },
    { label: 'Back in', value: s => (s.doing ? `${s.daysLeft}d` : '—'), width: '80px', align: 'end' },
  ];

  protected readonly reportColumns: Column<Row<ScoutReport>>[] = [
    { label: 'Pos', value: r => r.position, width: '56px', kind: 'muted' },
    { label: 'Player', value: r => r.player, width: '2.2fr', kind: 'strong' },
    { label: 'Age', value: r => r.age, width: '52px', align: 'end', kind: 'muted' },
    { label: 'Club', value: r => r.club ?? 'Free agent', width: '2fr', kind: 'muted' },
    // a number for a man you know, a range for one you do not
    { label: 'Level', value: r => r.level, width: '90px', align: 'end' },
    { label: 'How well', value: r => r.word, width: '1.4fr', kind: 'badge' },
    { label: 'Last seen', value: r => r.seen, width: '110px', kind: 'muted' },
  ];

  protected override async load() {
    // a player picked on Transfers comes through on the route, which is what "watch him" means
    const asked = Number(this.route.snapshot.queryParamMap.get('player'));
    if (asked) {
      const card = await this.api.player(asked);
      this.target.set({ id: card.id, name: card.name });
    }
    const [v, o] = await Promise.all([this.api.scouting(), this.api.opposition()]);
    this.scouts.set(v.scouts);
    this.reports.set(v.reports);
    this.report.set(o);
    void this.api.worldOverview(1).then(w => this.leagues.set(w.leagues)).catch(() => undefined);
    void this.api.shortlist().then(list => this.shortlisted.set(new Set(list.map(p => p.id)))).catch(() => undefined);
    if (this.picked() === null && v.scouts.length) this.picked.set(v.scouts[0].id);
  }

  protected open(r: ScoutReport) {
    this.router.navigate(['/transfers'], { queryParams: { player: r.playerId } });
  }

  protected openMan(m: DangerMan) {
    this.router.navigate(['/transfers'], { queryParams: { player: m.playerId } });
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
