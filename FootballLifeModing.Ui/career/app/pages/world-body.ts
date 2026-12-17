import { Component, computed, inject, input, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router } from '@angular/router';
import { Crest } from '@ui/shared/crest';
import { day, drawLine } from '../core/format';
import { ContMatch, ContStage, CupRound, NationRankRow, WorldCompetition } from '../core/models';
import { BracketRound, BracketTie, cupBracket } from '../shared/bracket';
import { CupTable } from '../shared/cup-table';
import { CareerPage } from '../shared/career-page';
import { MatDialog } from '@angular/material/dialog';
import { firstValue, openCareerDialog } from '../shared/dialogs';
import { ListPickData, ListPickDialog } from '../shared/list-pick-dialog';
import { listKey, padFocus } from '../shared/pad-list';
import { TeamLink } from '../shared/team-link';

/** What UEFA calls each way through its qualifying rounds. */
const PATH_NAMES: Record<string, string> = { champions: 'Champions Path', league: 'League Path', main: 'Main Path' };

/** One match of a group stage or a league phase as Results lists it. */
interface ResultLine {
  key: string; tag: string; home: string; homeId: number; away: string; awayId: number;
  score: string; played: boolean; winner: 'home' | 'away' | null; note: string;
}
interface ResultDay { date: string; matches: ResultLine[] }
/** A stage of matches, not ties: a tab of Results that lists its days. */
interface MatchPhase {
  id: string; name: string; kind: 'matches'; days: ResultDay[]; paths: never[];
  total: number; played: number; span: string;
  /** Not drawn yet: when it is expected to be, and the round it waits for. */
  drawDate: string | null; drawAfter: string | null;
}
const PATH_ORDER = ['', 'champions', 'league', 'main'];

/** The competitions a confederation's clubs play: its cups, and the super cup between their winners. */
const CLUB_KINDS = ['continental', 'super_cup'];

/** What is being played first, then by name. */
const byState = (a: WorldCompetition, b: WorldCompetition) =>
  (a.state === 'underway' ? 0 : 1) - (b.state === 'underway' ? 0 : 1) || a.name.localeCompare(b.name);

/**
 * A confederation's football, read the way a country's is: everything it runs down the left —
 * the cups its clubs play for and the competitions its countries play in — whichever one you
 * pick drawn beside them as its own tables, bracket and results, for whichever edition of it
 * the save holds. FIFA's own competitions are read here too; it is a body like any other.
 */
@Component({
  selector: 'fl-world-body',
  imports: [Crest, CupTable, TeamLink],
  template: `
    <div class="body-screen">
      <!-- the confederation, and everything it runs -->
      <div class="col">
        <section class="panel badge">
          <div class="name">
            <button class="back" (click)="back()">‹ World</button>
            <h1 class="h">{{ bodyName() }}</h1>
          </div>
          <div class="rank"><div class="k tiny">Competitions</div><div class="n val">{{ comps().length }}</div></div>
        </section>

        <section class="panel runs" data-pad-list>
          <div class="head-row"><span class="k">Club competitions</span><span class="muted">{{ clubComps().length }}</span></div>
          <div class="tiers">
            @for (c of clubComps(); track c.id) {
              <button class="tier" data-pad-row [attr.data-pick]="c.id" (keydown)="listKey($event)" (focus)="pickOnFocus(c.id)"
                      [class.on]="picked() === c.id" [attr.aria-pressed]="picked() === c.id" (click)="pick(c.id)">
                <fl-crest [kind]="c.badgeKind" [id]="c.badgeId" [name]="c.name" style="--crest-size: 26px" />
                <span class="what"><b>{{ c.name }}</b><small>{{ where(c) }}</small></span>
                <span class="n state" [class]="'n state ' + c.state"></span>
              </button>
            } @empty { <p class="empty-state">It runs no club competition in this save.</p> }
          </div>

          @if (nationComps().length) {
            <div class="head-row gap"><span class="k">National teams</span><span class="muted">{{ nationComps().length }}</span></div>
            <div class="tiers">
              @for (c of nationComps(); track c.id) {
                <button class="tier" data-pad-row [attr.data-pick]="c.id" (keydown)="listKey($event)" (focus)="pickOnFocus(c.id)"
                      [class.on]="picked() === c.id" [attr.aria-pressed]="picked() === c.id" (click)="pick(c.id)">
                  <fl-crest [kind]="c.badgeKind" [id]="c.badgeId" [name]="c.name" style="--crest-size: 26px" />
                  <span class="what"><b>{{ c.name }}</b><small>{{ where(c) }}</small></span>
                  <span class="n state" [class]="'n state ' + c.state"></span>
                </button>
              }
            </div>
          }
        </section>
      </div>

      <!-- whichever of them is picked -->
      <section class="panel middle">
        <div class="head-row">
          @if (current(); as c) {
            <fl-crest [kind]="c.badgeKind" [id]="c.badgeId" [name]="c.name" style="--crest-size: 34px" />
          }
          <div class="who">
            <h2 class="h mid">{{ current()?.name ?? bodyName() }}</h2>
            <div class="muted">{{ headline() }}</div>
          </div>
          <span class="spacer"></span>
          <div class="segs" role="tablist" aria-label="View">
            @for (v of views(); track v) {
              <button class="seg" role="tab" tabindex="-1" [class.on]="viewOf() === v" [attr.aria-selected]="viewOf() === v" (click)="view.set(v)">{{ v }}</button>
            }
          </div>
          <div class="picks">
            @if (editions().length) {
              <label class="pick">Edition (View)
                <select class="filter" tabindex="-1" [value]="year() ?? ''" (change)="pickYear($any($event.target).value)"
                        [disabled]="editions().length === 1" aria-label="Which edition">
                  @for (e of editions(); track e.year) {
                    <option [value]="e.year" [selected]="e.year === year()">{{ e.label }}</option>
                  }
                </select>
              </label>
            }
            @if (countries().length > 1) {
              <label class="pick">Country (Y)
                <select class="filter" tabindex="-1" [value]="country() ?? ''" (change)="pickCountry($any($event.target).value)"
                        aria-label="Clubs from one country">
                  <option value="">every country</option>
                  @for (c of countries(); track c.nationId) {
                    <option [value]="c.nationId" [selected]="c.nationId === country()">{{ c.name }} ({{ c.clubs.length }})</option>
                  }
                </select>
              </label>
            }
          </div>
        </div>

        @switch (viewOf()) {
          @case ('Tables') {
            @if (tableStages().length === 0) {
              <p class="empty-state">Its groups have not been drawn yet.</p>
            } @else {
              <div class="tables">
                @for (s of tableStages(); track s.id) {
                  <fl-cup-table [stage]="s" [mine]="picks()" [nations]="clubNations()" />
                }
              </div>
            }
          }
          @case ('Countries') {
            <!-- how many clubs each country still has in it, the most first; a row opens its results -->
            <div class="ct">
              <div class="ct-row ct-head" [class.ranked]="ranked()">
                @if (ranked()) { <span class="n" title="The confederation's ranking of its associations">Rank</span> }
                <span>Country</span>
                @if (ranked()) { <span class="n" [attr.title]="'Coefficient: ' + rankingSeasons()">Coef.</span> }<span class="n">In</span><span class="n">Out</span><span>Clubs</span>
              </div>
              @for (c of countryRuns(); track c.nationId) {
                <button class="ct-row" [class.ranked]="ranked()" [class.gone]="c.left === 0" (click)="openCountry(c.nationId)"
                        [attr.aria-label]="c.name + ': ' + c.left + ' of ' + c.clubs.length + ' still in'">
                  @if (ranked()) { <span class="n rank">{{ c.rank ?? '–' }}</span> }
                  <span class="ct-name"><fl-crest kind="nations" [id]="c.nationId" [name]="c.name" />{{ c.name }}</span>
                  @if (ranked()) { <span class="n coef" [attr.title]="c.season !== null ? c.lastSeason + ': ' + coef(c.season) : null">{{ c.total !== null ? coef(c.total) : '–' }}</span> }
                  <span class="n in">{{ c.left }}<small>/{{ c.clubs.length }}</small></span>
                  <span class="n out">{{ c.clubs.length - c.left }}</span>
                  <span class="ct-clubs">
                    @for (k of c.clubs; track k.clubId) {
                      <span class="ct-club" [class.out]="k.state === 'out'" [class.won]="k.state === 'won'"
                            [attr.title]="k.name + ' — ' + k.where">
                        <fl-crest kind="clubs" [id]="k.clubId" [flTeam]="k.clubId" [name]="k.name" />
                        <span class="ct-club-name">{{ k.name }}</span>
                        <span class="ct-where">{{ k.where }}</span>
                      </span>
                    }
                  </span>
                </button>
              }
            </div>
          }
          @default {
            <!-- every stage of it, a tab each in the order they are played: a group stage reads as a
                 results page, a knockout round as its ties, each on one line with its aggregate -->
            @if (phases().length) {
              <div class="segs rounds" role="tablist" aria-label="Stage">
                @for (r of phases(); track r.id) {
                  <button class="seg" role="tab" [class.on]="shownPhase()?.id === r.id" [attr.aria-selected]="shownPhase()?.id === r.id"
                          (focus)="phase.set(r.id)" (click)="phase.set(r.id)">{{ r.name }}</button>
                }
              </div>
            }
            <div class="results">
              @if (shownPhase(); as r) {
                @if (r.kind === 'matches') {
                  <section class="rs-stage">
                    <header class="rs-head">
                      <h3>{{ r.name }}</h3>
                      <span>{{ r.played }} of {{ r.total }} played{{ r.span ? ' · ' + r.span : '' }}</span>
                    </header>
                    @for (d of r.days; track d.date) {
                      <div class="rs-day">{{ longDay(d.date) }}</div>
                      @for (m of d.matches; track m.key) {
                        <div class="rs-row" [class.picked]="country() === null && (mine(m.homeId) || mine(m.awayId))" [class.todo]="!m.played">
                          <span class="rs-tag">{{ m.tag }}</span>
                          <span class="rs-club home" [class.won]="m.winner === 'home'" [class.lost]="m.winner === 'away'">
                            @if (flagOf(m.homeId); as f) { <fl-crest class="rs-flag" kind="nations" [id]="f.id" [name]="f.name" [attr.title]="f.name" /> }<span class="rs-name" [flTeam]="m.homeId">{{ m.home }}</span><fl-crest kind="clubs" [id]="m.homeId" [flTeam]="m.homeId" [name]="m.home" />
                          </span>
                          <span class="rs-score" [class.todo]="!m.played">{{ m.score }}</span>
                          <span class="rs-club away" [class.won]="m.winner === 'away'" [class.lost]="m.winner === 'home'">
                            <fl-crest kind="clubs" [id]="m.awayId" [flTeam]="m.awayId" [name]="m.away" /><span class="rs-name" [flTeam]="m.awayId">{{ m.away }}</span>@if (flagOf(m.awayId); as f) { <fl-crest class="rs-flag" kind="nations" [id]="f.id" [name]="f.name" [attr.title]="f.name" /> }
                          </span>
                          <span class="rs-note">{{ m.note }}</span>
                        </div>
                      }
                    } @empty {
                      @if (r.total) { <p class="rs-none">No clubs from {{ countryName() }} in this stage.</p> }
                      @else { <p class="rs-none">This stage has not been drawn yet.@if (drawLine(r.drawDate, r.drawAfter, shortDayOf); as when) { {{ when }} }</p> }
                    }
                  </section>
                } @else {
                @for (p of r.paths; track p.id) {
                <section class="rs-stage">
                  <header class="rs-head" [class.path-head]="p.label">
                    <h3>@if (p.label) { <span class="path-tag" [class]="'path-tag ' + p.path">{{ p.label }}</span> }{{ r.name }}</h3>
                    <span>{{ p.total ? p.played + ' of ' + p.total + ' played' : 'not drawn yet' }}{{ p.date ? ' · ' + shortDay(p.date) : '' }}</span>
                  </header>
                  @for (t of p.ties; track t.key) {
                    <div class="rs-row" [class.picked]="t.ours && country() === null" [class.todo]="!t.played">
                      <span class="rs-tag">{{ t.date ? shortDay(t.date) : '' }}</span>
                      <span class="rs-club home" [class.won]="t.home.through" [class.lost]="t.played && !t.home.through">
                        @if (flagOf(t.home.clubId); as f) { <fl-crest class="rs-flag" kind="nations" [id]="f.id" [name]="f.name" [attr.title]="f.name" /> }<span class="rs-name" [flTeam]="t.home.clubId">{{ t.home.name }}</span><fl-crest kind="clubs" [id]="t.home.clubId" [flTeam]="t.home.clubId" [name]="t.home.name" />
                      </span>
                      <span class="rs-score" [class.todo]="!t.played">{{ t.played ? t.score : t.away ? 'v' : 'bye' }}@if (t.firstLeg) { <small class="rs-leg" title="First leg">({{ t.firstLeg }})</small> }</span>
                      <span class="rs-club away" [class.won]="!!t.away?.through" [class.lost]="t.played && !t.away?.through">
                        @if (t.away; as a) {
                          <fl-crest kind="clubs" [id]="a.clubId" [flTeam]="a.clubId" [name]="a.name" /><span class="rs-name" [flTeam]="a.clubId">{{ a.name }}</span>@if (flagOf(a.clubId); as f) { <fl-crest class="rs-flag" kind="nations" [id]="f.id" [name]="f.name" [attr.title]="f.name" /> }
                        } @else { <span class="rs-name bye">no opponent</span> }
                      </span>
                      <span class="rs-note">{{ t.note }}</span>
                    </div>
                  } @empty {
                    @if (p.total) { <p class="rs-none">No clubs from {{ countryName() }} in this round.</p> }
                    @else { <p class="rs-none">The draw for this round is still to come.@if (drawLine(p.drawDate, p.drawAfter, shortDayOf); as when) { {{ when }} }</p> }
                  }
                </section>
                }
                }
              } @else {
                <p class="empty-state">None of its stages has been drawn yet.</p>
              }
            </div>
          }
        }
      </section>

    </div>
  `,
  styles: `
    .body-screen { display: grid; grid-template-columns: 380px minmax(0, 1fr); gap: 18px; height: 100%; min-height: 0; }
    .col { display: flex; flex-direction: column; gap: 18px; min-height: 0; }
    .k { font: 600 11px var(--body-font); letter-spacing: .16em; text-transform: uppercase; color: var(--muted); }
    .k.tiny { font-size: 9px; } .k.gap { display: block; margin-top: 14px; }
    .h { font: 700 36px/1 var(--heading); margin: 0; }
    .h.mid { font-size: 21px; line-height: 1.1; }
    .spacer { flex: 1; }
    .head-row { display: flex; align-items: center; gap: 10px; }
    .head-row .muted { font-size: 12px; }
    .head-row.gap { margin-top: 14px; }
    .box { padding: 12px 14px; border-radius: 12px; background: rgba(255, 255, 255, .03); border: 1px solid var(--line); }
    .box b { display: block; font: 700 16px var(--heading); margin-top: 4px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .box b.n { font-size: 22px; }

    .badge { flex: none; flex-direction: row; align-items: center; gap: 18px; }
    .badge .name { flex: 1; min-width: 0; }
    .badge .back { padding: 0; border: 0; background: none; color: var(--faint); font: inherit; font-size: 12px; cursor: pointer; }
    .badge .back:hover { color: var(--accent); }
    .badge .rank { text-align: right; }
    .badge .rank .val { font: 700 34px var(--heading); color: var(--accent); }

    .runs { flex: 1; min-height: 0; overflow-y: auto; }
    .tiers { flex: none; display: flex; flex-direction: column; gap: 8px; margin: 12px 0; }
    .tier { flex: none; display: flex; align-items: center; gap: 12px; padding: 10px 14px; border-radius: 12px; cursor: pointer;
      background: rgba(255, 255, 255, .03); border: 1px solid var(--line); color: var(--text); font: inherit; text-align: left; }
    .tier:hover { background: var(--hover); }
    .tier.on { background: var(--accent-soft); border-color: var(--accent-line); }
    .tier .what { flex: 1; min-width: 0; }
    .tier .what b { display: block; font: 600 14px var(--body-font); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .tier .what small { display: block; font-size: 11px; color: var(--faint); margin-top: 2px;
      white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .tier .state { width: 8px; height: 8px; border-radius: 50%; background: var(--line-strong); flex: none; }
    .tier .state.underway { background: #3DD9C1; box-shadow: 0 0 8px rgba(61, 217, 193, .6); }
    .tier .state.upcoming { background: #8CC4FF; }
    .cups { display: grid; grid-template-columns: repeat(auto-fit, minmax(150px, 1fr)); gap: 10px; flex: none; }
    .cup { padding: 12px 14px; border-radius: 12px; cursor: pointer; text-align: left; font: inherit;
      background: rgba(255, 255, 255, .03); border: 1px solid var(--line); color: var(--text); }
    .cup.on { border-color: var(--accent-line); background: var(--accent-soft); }
    .cup b { display: block; font: 600 14px var(--body-font); margin-top: 6px; }
    .cup small { display: block; font-size: 11px; color: var(--faint); margin-top: 3px; }
    .cup .go { display: block; font-size: 11px; color: var(--accent); margin-top: 6px; }

    .middle { min-width: 0; min-height: 0; }
    .middle .who { min-width: 0; flex: 1 1 220px; }
    .middle .head-row { flex-wrap: wrap; row-gap: 8px; }
    .picks { display: flex; align-items: center; gap: 10px; flex: none; }
    .pick { display: inline-flex; align-items: center; gap: 6px; font: 600 9.5px var(--body-font);
      letter-spacing: .13em; text-transform: uppercase; color: var(--faint); }
    .pick select:disabled { opacity: 1; color: var(--muted); }
    .middle .muted { font-size: 12px; margin-top: 3px; }
    .segs { display: flex; gap: 4px; padding: 4px; border-radius: 12px; background: rgba(255, 255, 255, .04); }
    .seg { font: 600 12px var(--body-font); padding: 7px 13px; border: 0; border-radius: 9px; cursor: pointer;
      background: transparent; color: var(--muted); }
    .seg.on { background: var(--accent); color: #1A1205; }
    .filter { font: inherit; font-size: 12px; color: inherit; padding: 6px 8px; border-radius: 8px;
      border: 1px solid var(--line); background: var(--panel-2); }

    .tables { display: flex; flex-direction: column; gap: 22px; overflow: auto; flex: 1; min-height: 0; margin-top: 12px; }
    .tables fl-cup-table { flex: none; }

    /* class names of their own: .stage is the app's frame (career.scss), and a row that borrowed
       it came out with the frame's boxes in it */
    .results { flex: 1; min-height: 0; overflow-y: auto; display: flex; flex-direction: column; gap: 18px; margin-top: 12px; padding-right: 4px; }
    .ct { display: flex; flex-direction: column; overflow-y: auto; overflow-x: hidden; min-height: 0; }
    .ct { container-type: inline-size; }
    /* a narrow panel gives the clubs a line of their own under their country */
    @container (max-width: 720px) {
      .ct-row .ct-clubs { grid-column: 1 / -1; }
      .ct-head > span:last-child { display: none; }
    }
    .ct-row { display: grid; grid-template-columns: minmax(120px, 200px) 52px 36px minmax(0, 1fr); min-width: 0; gap: 12px; align-items: center;
      padding: 8px 10px; border: 0; border-bottom: 1px solid var(--line); background: transparent; color: var(--text-2);
      font: inherit; text-align: left; cursor: pointer; border-radius: 8px; }
    .ct-row.ranked { grid-template-columns: 40px minmax(110px, 180px) 64px 52px 36px minmax(0, 1fr); }
    .ct-row .n.rank { font: 700 13px var(--heading); color: var(--muted); }
    .ct-row .n.coef { font: 600 12.5px var(--body-font); color: var(--text-2); }
    .ct-row:hover { background: var(--hover); }
    .ct-row.gone { color: var(--muted); }
    .ct-head { cursor: default; font: 600 10.5px var(--body-font); letter-spacing: .12em; text-transform: uppercase; color: var(--faint); }
    .ct-head:hover { background: transparent; }
    .ct-row .n { text-align: center; font: 700 15px var(--heading); font-variant-numeric: tabular-nums; }
    .ct-head .n { font: inherit; }
    .ct-row .n.in { color: var(--accent); }
    .ct-row.gone .n.in { color: var(--muted); }
    .ct-row .n small { font: 500 11px var(--body-font); color: var(--faint); }
    .ct-row .n.out { color: var(--muted); }
    .ct-name { display: flex; align-items: center; gap: 9px; font-weight: 700; color: var(--text); --crest-size: 18px; min-width: 0; }
    .ct-row.gone .ct-name { color: var(--muted); }
    .ct-clubs { display: flex; flex-wrap: wrap; gap: 6px; }
    .ct-club { display: inline-flex; align-items: center; gap: 6px; padding: 3px 8px 3px 4px; border-radius: 999px;
      background: var(--panel-3); font-size: 12px; color: var(--text); --crest-size: 18px; max-width: 100%; }
    .ct-club-name { white-space: nowrap; overflow: hidden; text-overflow: ellipsis; max-width: 140px; }
    .ct-where { font-size: 10.5px; color: var(--faint); white-space: nowrap; }
    .ct-club.out { background: transparent; color: var(--muted); opacity: .7; }
    .ct-club.won { background: rgba(245, 184, 61, .16); color: #F5B83D; font-weight: 700; }
    .rs-stage { display: flex; flex-direction: column; }
    .rs-head { display: flex; align-items: baseline; justify-content: space-between; gap: 12px; padding: 0 4px 8px; border-bottom: 1px solid var(--line); }
    .rs-head h3 { margin: 0; font: 700 18px var(--heading); color: var(--text); }
    .rs-head span { font-size: 12px; color: var(--faint); white-space: nowrap; }
    .rs-head h3 { display: flex; align-items: center; gap: 10px; }
    .rs-head .path-tag { font: 700 11px var(--body-font); letter-spacing: .08em; text-transform: uppercase; color: #F5B83D;
      padding: 3px 9px; border-radius: 6px; background: rgba(245, 184, 61, .14); white-space: nowrap; }
    .rs-head .path-tag.league, .rs-head .path-tag.main { color: #8CC4FF; background: rgba(90, 169, 255, .14); }
    .rs-stage + .rs-stage { margin-top: 18px; }
    .rs-day { font: 600 10.5px var(--body-font); letter-spacing: .12em; text-transform: uppercase; color: var(--faint); padding: 12px 10px 4px; }
    .rs-row { display: grid; grid-template-columns: 78px minmax(0, 1fr) 64px minmax(0, 1fr) 96px; gap: 12px; align-items: center;
      padding: 6px 10px; border-radius: 9px; font-size: 13.5px; }
    .rs-row:hover { background: var(--hover); }
    .rs-row.picked { background: var(--accent-soft); box-shadow: inset 3px 0 0 var(--accent); }
    .rs-tag, .rs-note { font-size: 11px; color: var(--faint); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .rs-note { text-align: right; }
    .rs-club { display: flex; align-items: center; gap: 9px; min-width: 0; --crest-size: 22px; color: var(--text-2); }
    .rs-club.home { justify-content: flex-end; text-align: right; }
    .rs-club.won { color: var(--text); font-weight: 700; }
    .rs-club.lost { color: var(--muted); }
    .rs-name { white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .rs-score { text-align: center; padding: 4px 0; border-radius: 7px; background: var(--panel-3); font: 700 15px var(--heading); color: var(--text);
      font-variant-numeric: tabular-nums; }
    .rs-leg { display: block; margin-top: 1px; font: 600 10.5px var(--body-font); color: var(--faint); }
    .rs-score.todo { background: transparent; border: 1px solid var(--line-strong); color: var(--faint); font-size: 12px; }
    .rs-row.todo .rs-club { color: var(--muted); }
    /* the country a club plays for, on the far side of its name from its crest */
    .rs-club .rs-flag { --crest-size: 16px; opacity: .9; }
    .rs-name.bye { color: var(--faint); font-style: italic; }
    .segs.rounds { margin-top: 12px; flex-wrap: wrap; align-self: flex-start; }
    .rs-none { margin: 0; padding: 10px; font-size: 12.5px; color: var(--faint); }


    @media (max-width: 1500px) { .body-screen { grid-template-columns: 330px minmax(0, 1fr); } }
  `,
})
export class WorldBodyPage extends CareerPage {
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);

  constructor() {
    super();
    // the screen stays put when you move from one confederation to another, so the reload is on
    // the query string rather than on the page opening
    this.route.queryParamMap.pipe(takeUntilDestroyed()).subscribe(params => {
      const id = params.get('id') ?? '';
      const wanted = params.get('competition') ?? '';
      if (id === this.shown && wanted && wanted !== this.picked()) {
        void this.notify.guard(() => this.pick(wanted));
        return;
      }
      if (this.shown === '' || id === this.shown) return;
      this.picked.set('');
      void this.notify.guard(() => this.load());
    });
  }

  private shown = '';

  /** ?id=uefa — the confederation, as every competition of it carries it. */
  readonly id = input<string | undefined>();
  /** ?competition=uefa/ucl — which of its competitions to open on. */
  readonly competition = input<string | undefined>();

  protected override readonly hints = 'A Open · ▲ ▼ Competitions · ◀ ▶ Stage · LT / RT View · Y Country · View Edition · B World';
  protected readonly listKey = listKey;
  private readonly dialog = inject(MatDialog);
  protected override readonly hasThird = true;

  /** LT / RT: Tables, Results, Countries. */
  protected override tabStep(step: number) {
    const views = this.views();
    if (views.length < 2) return false;
    const i = Math.max(0, views.indexOf(this.viewOf()));
    this.view.set(views[(i + step + views.length) % views.length]);
    return true;
  }

  /** The list on the left is the pad's: the middle follows the competition the focus is on. */
  protected pickOnFocus(id: string) {
    if (id !== this.picked()) void this.pick(id);
  }

  private async choose<T>(data: ListPickData<T>): Promise<T[] | undefined> {
    const ref = openCareerDialog<ListPickDialog<T>, ListPickData<T>, T[] | undefined>(this.dialog, ListPickDialog, data,
      { width: 'min(760px, 92vw)', autoFocus: false });
    const r = await firstValue(ref.afterClosed());
    padFocus([`.runs [data-pick="${this.picked()}"]`, '.runs [data-pad-row]'], { take: true });
    return r;
  }

  /** View: which edition, from a popup list. */
  protected override async third() {
    const list = this.editions();
    if (list.length < 2) return;
    const r = await this.choose<number>({ title: 'Edition', sub: this.current()?.name, multi: false, anyLabel: 'The latest',
      picked: this.year() !== null ? [this.year()!] : [], options: list.map(e => ({ key: e.year, label: e.label })) });
    if (r === undefined) return;
    const year = r[0] ?? list[0]?.year;
    if (year !== undefined && year !== this.year()) await this.pickYear(String(year));
  }

  protected readonly comps = signal<WorldCompetition[]>([]);
  protected readonly picked = signal('');
  protected readonly view = signal('');
  protected readonly stages = signal<ContStage[]>([]);
  protected readonly countries = signal<{ nationId: number; name: string; clubs: number[] }[]>([]);
  protected readonly country = signal<number | null>(null);
  protected readonly winner = signal<string | null>(null);
  protected readonly edition = signal('');
  /** Every edition this save holds, newest first, and the one being read. */
  protected readonly editions = signal<{ year: number; label: string }[]>([]);
  protected readonly year = signal<number | null>(null);
  private readonly rounds = signal<CupRound[]>([]);

  protected readonly bodyName = computed(() => this.comps()[0]?.body || this.comps()[0]?.scope || 'Confederation');

  /** What its clubs play for: the European nights, the continental cups, its super cup. */
  protected readonly clubComps = computed(() =>
    this.comps().filter(c => CLUB_KINDS.includes(c.kind)).sort(byState));

  /** And what its countries play for, listed and read the same way. */
  protected readonly nationComps = computed(() =>
    this.comps().filter(c => !CLUB_KINDS.includes(c.kind)).sort(byState));

  protected readonly current = computed(() => this.comps().find(c => c.id === this.picked()) ?? null);

  protected readonly headline = computed(() => {
    const c = this.current();
    if (!c) return `${this.comps().length} competitions`;
    const said = [c.body || c.scope];
    if (this.edition()) said.push(this.edition());
    if (c.stage) said.push(c.stage);
    else if (c.nextStage) said.push(`next: ${c.nextStage}`);
    // the competition's state is this season's; an earlier edition is read as what it left behind
    const now = this.editions().length === 0 || this.year() === this.editions()[0].year;
    said.push(this.winner() !== null ? 'finished'
      : !now ? 'an earlier edition'
      : c.state === 'underway' ? 'being played' : c.state === 'upcoming' ? 'to come' : 'finished');
    if (this.played()) said.push(`${this.played()} played`);
    if (this.winner()) said.push(`won by ${this.winner()}`);
    else if (this.left()) said.push(`${this.left()} clubs left`);
    return said.filter(x => x).join(' · ');
  });

  /**
   * A competition with groups or a league phase opens on their tables; everything played, its
   * knockout rounds among it, is under Results, a tab a stage. A pure knockout has only Results.
   */
  protected readonly views = computed(() => [
    ...(this.tableStages().length > 0 ? ['Tables'] : []), 'Results',
    // how each country's clubs are getting on, for a competition clubs of several countries play
    ...(this.countries().length > 1 ? ['Countries'] : []),
  ]);

  protected readonly viewOf = computed(() => {
    const views = this.views();
    return views.includes(this.view()) ? this.view() : views[0];
  });

  /** What a competition's row says under its name: where its edition has got to. */
  protected where(c: WorldCompetition): string {
    if (c.state === 'finished') return 'finished';
    if (c.state === 'upcoming') return `starts ${this.shortDay(c.starts)}`;
    return c.stage ?? c.nextStage ?? 'under way';
  }

  protected readonly drawLine = drawLine;
  protected readonly shortDayOf = (iso: string) => this.shortDay(iso);

  protected shortDay(iso: string | null) {
    if (!iso) return '';
    // the year only when it is not this one: a Nations League written as "starts 5 Sep" in October
    // reads as next month, when it is a year after that
    const today = this.state.info()?.date?.slice(0, 4);
    const year = iso.slice(0, 4) !== today;
    return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { day: 'numeric', month: 'short', ...(year ? { year: 'numeric' } : {}) });
  }

  protected readonly countryName = computed(() => this.countries().find(c => c.nationId === this.country())?.name ?? '');

  /** Each club's country in this edition, for the flag beside its name. */
  protected readonly clubNations = computed(() => {
    const map = new Map<number, { id: number; name: string }>();
    for (const c of this.countries()) for (const club of c.clubs) map.set(club, { id: c.nationId, name: c.name });
    return map;
  });

  protected flagOf(club: number | null | undefined) {
    return club == null ? null : this.clubNations().get(club) ?? null;
  }

  private readonly countryClubs = computed(() => {
    const id = this.country();
    return id === null ? null : new Set(this.countries().find(c => c.nationId === id)?.clubs ?? []);
  });

  /** The clubs a table picks out: the chosen country's, or your own. */
  protected readonly picks = computed(() => {
    const chosen = this.countryClubs();
    if (chosen) return [...chosen];
    const yours = this.state.info()?.clubId ?? null;
    return yours === null ? [] : [yours];
  });

  /** Whether a club is one of the chosen country's, or your own. */
  protected mine(club: number) {
    const chosen = this.countryClubs();
    if (chosen) return chosen.has(club);
    return club === (this.state.info()?.clubId ?? -1);
  }

  protected pickCountry(value: string) {
    this.country.set(value === '' ? null : Number(value));
  }

  /**
   * The confederation's ranking of its associations, by our nation id: UEFA's coefficient, its
   * clubs' points divided by how many it entered, season by season. A body ranked by region (the
   * AFC's west and east) has a rank in its own region's.
   */
  private readonly rankings = signal<{ rows: NationRankRow[]; columns: string[] }[]>([]);
  protected readonly ranking = computed(() => {
    const map = new Map<number, NationRankRow>();
    for (const r of this.rankings()) for (const row of r.rows) if (row.nationId && !map.has(row.nationId)) map.set(row.nationId, row);
    return map;
  });
  protected readonly ranked = computed(() => this.countries().some(c => this.ranking().has(c.nationId)));
  protected readonly rankingSeasons = computed(() => {
    const cols = this.rankings()[0]?.columns ?? [];
    return cols.length ? `${cols[0]} – ${cols[cols.length - 1]}` : '';
  });

  /** A coefficient as the confederation writes it: UEFA's to three places, a whole rating as it is. */
  protected coef(x: number) { return Number.isInteger(x) ? String(x) : x.toFixed(3); }

  /** A country's row of Countries opens its clubs' results. */
  protected openCountry(nationId: number) {
    this.country.set(nationId);
    this.phase.set('');
    this.view.set('Results');
  }

  /**
   * Where each club of the edition stands: still in, out, or the winner, and the stage it is at
   * or went out in. Read off the matches the screen already has: a knockout tie lost is out, a
   * group finished is out unless its place leads on (the stage's zones) or the club is drawn in a
   * later stage. A club that comes in at a later stage not drawn yet is still in.
   */
  private readonly clubRuns = computed(() => {
    const stages = this.stages();
    const runs = new Map<number, { state: 'in' | 'out' | 'won'; where: string }>();
    const inStage = (s: ContStage, club: number) =>
      s.matches.some(m => m.homeId === club || m.awayId === club) || s.table.some(t => t.clubId === club);
    const clubs = new Set(this.countries().flatMap(c => c.clubs));
    for (const club of clubs) {
      const at = stages.map((s, i) => ({ s, i })).filter(x => inStage(x.s, club));
      const last = at[at.length - 1];
      if (!last) { runs.set(club, { state: 'in', where: 'to enter' }); continue; }
      const s = last.s;
      const later = stages.slice(last.i + 1).some(x => x.matches.length > 0 || x.table.length > 0);
      if (s.kind === 'knockout' || s.kind === 'final') {
        const legs = s.matches.filter(m => m.homeId === club || m.awayId === club);
        const decided = legs.find(m => m.winnerId !== null);
        if (!decided) runs.set(club, { state: 'in', where: s.name });
        else if (decided.winnerId !== club) runs.set(club, { state: 'out', where: s.name });
        else if (s.kind === 'final' || last.i === stages.length - 1) runs.set(club, { state: 'won', where: 'winner' });
        // through, waiting for the next draw
        else runs.set(club, { state: 'in', where: `through ${s.name.toLowerCase()}` });
        continue;
      }
      const done = s.matches.length > 0 && s.matches.every(m => m.homeGoals !== null);
      if (!done) { runs.set(club, { state: 'in', where: s.name }); continue; }
      if (later) { runs.set(club, { state: 'out', where: s.name }); continue; }
      const pos = s.table.find(t => t.clubId === club)?.position ?? 0;
      const zone = s.zones.find(z => pos >= z.from && pos <= z.to);
      runs.set(club, zone && zone.kind !== 'drop'
        ? { state: 'in', where: zone.leads }
        : { state: 'out', where: s.name });
    }
    return runs;
  });

  /** Every country of the edition with its clubs, the one with most still in first. */
  protected readonly countryRuns = computed(() => {
    const runs = this.clubRuns();
    const names = new Map<number, string>();
    for (const s of this.stages()) {
      for (const m of s.matches) { names.set(m.homeId, m.home); names.set(m.awayId, m.away); }
      for (const t of s.table) names.set(t.clubId, t.club);
    }
    const order = { won: 0, in: 1, out: 2 };
    const ranks = this.ranking();
    return this.countries().map(c => {
      const r = ranks.get(c.nationId);
      const clubs = c.clubs.map(clubId => ({ clubId, name: names.get(clubId) ?? 'To be drawn', ...(runs.get(clubId) ?? { state: 'in' as const, where: 'to enter' }) }))
        .sort((a, b) => order[a.state] - order[b.state] || a.name.localeCompare(b.name));
      return {
        nationId: c.nationId, name: c.name, clubs, left: clubs.filter(k => k.state !== 'out').length,
        rank: r?.rank ?? null, total: r?.total ?? null,
        season: r?.values.length ? r.values[r.values.length - 1] : null, lastSeason: this.rankingSeasons().split(' – ').pop() ?? '',
      };
    })
      // in the order of the confederation's ranking of its associations, where it has one; a
      // country it does not rank comes after, and without a ranking the most still in come first
      .sort((a, b) => (a.rank ?? 999) - (b.rank ?? 999) || (b.total ?? 0) - (a.total ?? 0)
        || b.left - a.left || b.clubs.length - a.clubs.length || a.name.localeCompare(b.name));
  });

  /** The stages as the screen shows them: with a country chosen, only its clubs' matches. */
  private readonly shownStages = computed(() => {
    const clubs = this.countryClubs();
    if (clubs === null) return this.stages();
    return this.stages().map(s => ({ ...s, matches: s.matches.filter(m => clubs.has(m.homeId) || clubs.has(m.awayId)) }));
  });

  protected readonly tableStages = computed(() => this.stages().filter(s => s.table.length > 0));

  /**
   * Its knockout stages, the ones nobody has reached yet among them: the board is drawn whole
   * from the start, with the ties still to be decided standing empty.
   */
  private readonly knockoutStages = computed(() =>
    // whole, never the country's share of them: a board is a board only if every tie of a round is
    // on it. Take one country's ties out and what is left no longer folds — the club beside yours
    // in the quarters is missing, and the lines lead nowhere. The filter belongs to the results
    // and the tables, which are lists and read as well in part as whole.
    this.stages().filter(s => s.kind === 'knockout' || s.kind === 'final'));

  /** Its knockout as a bracket: a stage's two-legged ties folded into one line each. */
  protected readonly bracket = computed<BracketRound[]>(() => {
    const yours = this.state.info()?.clubId ?? null;
    if (this.rounds().length) return cupBracket(this.rounds(), yours);
    return this.knockoutStages().map(s => ({
      id: s.id,
      name: s.name,
      date: s.from,
      drawDate: s.drawDate,
      drawAfter: s.drawAfter,
      ties: this.tiesOf(s).map(t => ({
        key: t.tie,
        home: { name: t.home, clubId: t.homeId, through: t.homeThrough },
        away: { name: t.away, clubId: t.awayId, through: t.awayThrough },
        score: t.score,
        firstLeg: t.firstLeg,
        note: t.note,
        played: t.score !== 'to play',
        // the chosen country's ties stand out, as its rows do in the tables; with none chosen, yours
        ours: this.mine(t.homeId) || this.mine(t.awayId),
      })),
      bracketed: s.bracketed,
    }));
  });

  /**
   * Every stage as a tab of Results, in the order they are played. A group stage or a league
   * phase is its matches by day; a knockout round is its ties, the knockout's own reading of it
   * (one tab for a round UEFA plays in two paths). With a country chosen, only its clubs.
   */
  protected readonly phases = computed(() => {
    const rounds = this.knockout().map(r => ({ ...r, kind: 'ties' as const, days: [] as ResultDay[], span: '' }));
    if (this.rounds().length) return rounds;
    const chosen = this.countryClubs();
    const out: ((typeof rounds)[number] | MatchPhase)[] = [];
    for (const s of this.stages()) {
      if (s.kind === 'knockout' || s.kind === 'final') {
        const r = rounds.find(x => x.paths.some(p => p.id === s.id));
        if (r && !out.includes(r)) out.push(r);
        continue;
      }
      const matches = chosen ? s.matches.filter(m => chosen.has(m.homeId) || chosen.has(m.awayId)) : s.matches;
      const sorted = [...matches].sort((a, b) => a.date.localeCompare(b.date) || a.group - b.group || a.tie - b.tie);
      const days = [...new Set(sorted.map(m => m.date))].map(date => ({
        date,
        matches: sorted.filter(m => m.date === date).map((m, i) => this.resultRow(s, m, i)),
      }));
      const all = [...s.matches].sort((a, b) => a.date.localeCompare(b.date));
      const first = all[0]?.date, last = all[all.length - 1]?.date;
      out.push({
        id: s.id, name: s.name, kind: 'matches', days, paths: [], drawDate: s.drawDate, drawAfter: s.drawAfter,
        total: s.matches.length, played: s.matches.filter(m => m.homeGoals !== null).length,
        span: first && last ? (first === last ? this.shortDay(first) : `${this.shortDay(first)} – ${this.shortDay(last)}`) : '',
      });
    }
    return out;
  });

  /** Which stage's tab is open: the one picked, else the latest that has been played. */
  protected readonly phase = signal('');
  protected readonly shownPhase = computed(() => {
    const all = this.phases();
    return all.find(r => r.id === this.phase())
      ?? [...all].reverse().find(r => r.played > 0)
      ?? all[0] ?? null;
  });

  /**
   * The knockout's rounds, in the order they are played, each with its ties: with a country
   * chosen, only its clubs' ties. Every round keeps its tab either way.
   */
  protected readonly knockout = computed(() => {
    const chosen = this.countryClubs() !== null;
    const paths = new Map(this.stages().map(s => [s.id, s.path ?? null]));
    // A qualifying round UEFA splits in two — the champions path and the league path — is two
    // stages of the same name. They are one round to read: one tab, a heading for each path.
    const rounds: {
      id: string; name: string;
      paths: { id: string; path: string | null; label: string; date: string | null; ties: BracketTie[]; total: number; played: number;
               drawDate: string | null; drawAfter: string | null }[];
      total: number; played: number;
    }[] = [];
    for (const r of this.bracket()) {
      const path = paths.get(r.id) ?? null;
      const part = {
        id: r.id, path, label: path ? PATH_NAMES[path] ?? `${path[0].toUpperCase()}${path.slice(1)} path` : '', date: r.date,
        ties: chosen ? r.ties.filter(t => t.ours) : r.ties,
        total: r.ties.length, played: r.ties.filter(t => t.played).length,
        drawDate: r.drawDate ?? null, drawAfter: r.drawAfter ?? null,
      };
      const same = path ? rounds.find(x => x.name === r.name && x.paths.every(p => p.path && p.path !== path)) : undefined;
      if (same) {
        same.paths.push(part);
        same.total += part.total;
        same.played += part.played;
      } else rounds.push({ id: r.id, name: r.name, paths: [part], total: part.total, played: part.played });
    }
    // the champions path first, as UEFA lists it
    for (const r of rounds) r.paths.sort((a, b) => PATH_ORDER.indexOf(a.path ?? '') - PATH_ORDER.indexOf(b.path ?? ''));
    return rounds;
  });

  private resultRow(s: ContStage, m: ContMatch, i: number): ResultLine {
    const played = m.homeGoals !== null;
    const group = s.groups > 1 && m.group > 0 ? `Group ${String.fromCharCode(64 + m.group)}` : '';
    const leg = s.legs > 1 ? (m.leg === 1 ? '1st leg' : '2nd leg') : '';
    const matchday = s.kind === 'league_phase' || s.kind === 'column_league' ? `Matchday ${m.matchday}` : '';
    // the leg that settles a tie: a two-legged tie's second, or a match played once
    const settles = s.kind !== 'groups' && s.kind !== 'league_phase' && s.kind !== 'column_league' && (s.legs <= 1 || m.leg === s.legs);
    const first = s.legs > 1 && m.leg === s.legs
      ? s.matches.find(x => x.tie === m.tie && x.leg === 1 && x !== m) : undefined;
    // a draw in a group decides nothing; the match that settles a tie names whoever went through
    const winner = !played ? null
      : settles && m.winnerId === m.homeId ? 'home' : settles && m.winnerId === m.awayId ? 'away'
      : m.homeGoals! > m.awayGoals! ? 'home' : m.awayGoals! > m.homeGoals! ? 'away' : null;
    const notes: string[] = [];
    if (played && first && first.homeGoals !== null) {
      // the sides swap between the legs, so this match's home side was away in the first
      notes.push(`agg ${m.homeGoals! + (first.homeId === m.homeId ? first.homeGoals! : first.awayGoals!)}–${m.awayGoals! + (first.homeId === m.homeId ? first.awayGoals! : first.homeGoals!)}`);
    }
    if (m.pensHome !== null) notes.push(`${m.pensHome}–${m.pensAway} pens`);
    else if (m.decidedBy === 'penalties') notes.push('on penalties');
    else if (m.decidedBy === 'extra time') notes.push('after extra time');
    const note = notes.join(' · ');
    return {
      key: `${m.date}-${m.homeId}-${m.awayId}-${i}`,
      tag: group || matchday || leg,
      home: m.home, homeId: m.homeId, away: m.away, awayId: m.awayId,
      // a continental score is the whole match, extra time already in it; said beside it as a.e.t.
      score: !played ? 'v'
        : `${m.homeGoals}–${m.awayGoals}${(m.extraHome ?? 0) + (m.extraAway ?? 0) > 0 || m.decidedBy === 'extra time' && settles ? ' a.e.t.' : ''}`,
      played, winner, note,
    };
  }

  protected longDay(iso: string) {
    return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { weekday: 'long', day: 'numeric', month: 'long' });
  }

  protected readonly played = computed(() =>
    this.stages().flatMap(s => s.matches).filter(m => m.homeGoals !== null).length);

  /** How many clubs are still in it, read off the stage being played. */
  protected readonly left = computed(() => {
    const live = this.stages().find(s => s.matches.some(m => m.homeGoals === null)) ?? this.stages()[this.stages().length - 1];
    if (!live) return 0;
    return new Set(live.matches.flatMap(m => [m.homeId, m.awayId])).size;
  });

  /** A stage's ties, both legs folded into one line with the aggregate. */
  private tiesOf(stage: ContStage) {
    const ties = [...new Set(stage.matches.map(m => m.tie))].sort((a, b) => a - b);
    return ties.map(tie => {
      const legs = stage.matches.filter(m => m.tie === tie).sort((a, b) => a.leg - b.leg);
      const first = legs[0];
      const forHome = this.aggregate(legs, first.homeId);
      const forAway = this.aggregate(legs, first.awayId);
      const played = legs.every(m => m.homeGoals !== null);
      // the shoot-out is on the leg that settled it, whose home side is the first leg's away side
      // in a two-legged tie: turned round, it reads from the tie's home side like the score
      const last = legs[legs.length - 1];
      const shootout = legs.find(m => m.pensHome !== null);
      const pens = shootout ? (shootout.homeId === first.homeId
        ? `${shootout.pensHome}–${shootout.pensAway}` : `${shootout.pensAway}–${shootout.pensHome}`) : '';
      const how = last.decidedBy ?? first.decidedBy;
      return {
        tie, home: first.home, homeId: first.homeId, away: first.away, awayId: first.awayId,
        score: played ? `${forHome}–${forAway}` : 'to play',
        firstLeg: legs.length > 1 && first.homeGoals !== null ? `${first.homeGoals}–${first.awayGoals}` : '',
        note: pens ? `${pens} on penalties` : how === 'penalties' ? 'on penalties'
          : how === 'extra time' ? 'after extra time' : how ? `on ${how}` : legs.length > 1 && played ? 'over two legs' : '',
        homeThrough: first.winnerId === first.homeId,
        awayThrough: first.winnerId === first.awayId,
      };
    });
  }

  private aggregate(legs: ContMatch[], club: number) {
    // a continental score is the whole match, extra time already in it
    return legs.reduce((n, m) => n + (m.homeId === club ? m.homeGoals ?? 0 : m.awayGoals ?? 0), 0);
  }

  protected override async load() {
    const id = this.id();
    if (!id) return;
    // another confederation starts on each competition's latest edition again
    if (id !== this.shown) this.chosenYear = null;
    this.shown = id;
    const world = await this.api.world();
    // a body's own competitions are the ones whose scope is the body itself
    this.comps.set(world.competitions.filter(c => c.bodyId === id && c.scopeId === c.bodyId));
    // the ranking only orders the Countries tab, so a failure to read it leaves that unranked
    this.api.worldRankings({ body: id }).then(all => this.rankings.set(all.filter(r => r.bodyId === id)), () => this.rankings.set([]));
    const asked = this.competition() || this.picked();
    const open = this.comps().find(c => c.id === asked) ?? this.clubComps()[0] ?? this.comps()[0];
    if (open) await this.pick(open.id);
    padFocus([`.runs [data-pick="${this.picked()}"]`, '.runs [data-pad-row]']);
  }

  /**
   * The year you chose from View, kept while you move from one competition of this body to
   * another; null follows each competition's own latest edition. Another body starts afresh.
   */
  private chosenYear: number | null = null;

  /** Reads whichever competition was picked: its stages, its countries and who won it. */
  protected async pick(id: string, of?: number) {
    // a competition opens on the year you chose, or its own latest edition when you chose none
    const want = of ?? this.chosenYear ?? undefined;
    if (id !== this.picked()) {
      this.editions.set([]);
      this.year.set(null);
    }
    this.picked.set(id);
    this.phase.set('');
    this.stages.set([]);
    this.rounds.set([]);
    this.winner.set(null);
    this.edition.set('');
    const comp = this.comps().find(c => c.id === id);
    const isCup = !!comp && (comp.kind === 'cup' || comp.kind === 'super_cup');
    await this.notify.guard(async () => {
      if (isCup) {
        let cup = await this.api.worldCup(id, want);
        if (this.picked() !== id) return;
        const at = this.closestEdition(cup?.seasons ?? [], want);
        if (at !== want) {
          cup = await this.api.worldCup(id, at);
          if (this.picked() !== id) return;
        }
        this.rounds.set(cup?.rounds ?? []);
        this.winner.set(cup?.winner ?? null);
        this.countries.set([]);
        this.editions.set(cup?.seasons ?? []);
        this.year.set(cup?.year ?? null);
        return;
      }
      let cont = await this.api.worldContinental(id, want);
      if (this.picked() !== id) return;
      const at = this.closestEdition(cont?.editions ?? [], want);
      if (at !== want) {
        cont = await this.api.worldContinental(id, at);
        if (this.picked() !== id) return;
      }
      this.stages.set(cont?.stages ?? []);
      this.countries.set(cont?.countries ?? []);
      if (!this.countries().some(c => c.nationId === this.country())) this.country.set(null);
      this.edition.set(cont?.edition ?? '');
      this.winner.set(cont?.winner ?? null);
      this.editions.set(cont?.editions ?? []);
      this.year.set(cont?.year ?? null);
    });
  }

  /**
   * The edition to show for the year asked: that year where the competition was played then, else
   * its last edition before it (a World Cup asked for in 2027 is the 2026 one), else its latest.
   */
  private closestEdition(editions: { year: number }[], want: number | undefined) {
    if (want === undefined || editions.length === 0 || editions.some(e => e.year === want)) return want;
    return editions.filter(e => e.year < want).sort((a, b) => b.year - a.year)[0]?.year;
  }

  /** An edition of its own: the same competition, read as it was played that year. */
  protected async pickYear(value: string) {
    const year = Number(value);
    if (!Number.isFinite(year) || this.picked() === null) return;
    // the latest edition is not a choice to carry: the next competition opens on its own latest
    this.chosenYear = year === this.editions()[0]?.year ? null : year;
    await this.pick(this.picked()!, year);
  }

  protected override primary() {
    const c = this.current();
    if (c) void this.pick(c.id);
  }

  /** Y: the clubs of one country, from a popup list; with one country only, back to the world. */
  protected override async secondary() {
    const list = this.countries();
    if (list.length < 2) { this.back(); return; }
    const r = await this.choose<number>({ title: 'Clubs from one country', sub: this.current()?.name, multi: false, anyLabel: 'Every country',
      picked: this.country() !== null ? [this.country()!] : [], options: list.map(c => ({ key: c.nationId, label: `${c.name} (${c.clubs.length})` })) });
    if (r !== undefined) this.country.set(r[0] ?? null);
  }

  protected back() {
    void this.router.navigateByUrl('/world');
  }
}
