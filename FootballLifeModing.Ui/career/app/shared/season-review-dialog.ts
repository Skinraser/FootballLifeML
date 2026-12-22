import { NgTemplateOutlet } from '@angular/common';
import { Component, HostListener, computed, effect, inject, signal, untracked } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialog, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { Router } from '@angular/router';
import { Crest } from '@ui/shared/crest';
import { CareerApi } from '../core/career-api';
import { day, money } from '../core/format';
import { ReviewAward, ReviewLeague, ReviewMatch, ReviewTableRow, SeasonReview } from '../core/models';
import { firstValue, openCareerDialog } from './dialogs';
import { CONTINENTAL, MOVE_COLOUR } from './standings';

/** A season the review can be opened on: which, and at which club. */
export interface ReviewSeason { season: number; clubId: number }

/** What the popup opens on: your seasons, newest first, which of them, and which page. */
export interface SeasonReviewData { seasons: ReviewSeason[]; index: number; page?: number }

/** The review's pages, in the order ◀ ▶ walk them. */
const PAGES = ['The board', 'Your season', 'The league'];

/** Where a position stands in the team of the season. */
const LINE: Record<string, string> = {
  GK: 'GK', CB: 'DEF', LB: 'DEF', RB: 'DEF', DMF: 'MID', CMF: 'MID', LMF: 'MID', RMF: 'MID', AMF: 'MID',
  SS: 'FWD', LWF: 'FWD', RWF: 'FWD', CF: 'FWD',
};

/** A row of a cut table: a club, or the gap where rows were left out. */
type Cut = { row: ReviewTableRow; colour: string | null } | null;

/** A season's three pages on their way: the first two in one answer, the league's in another. */
interface Loading { review: Promise<SeasonReview>; league: Promise<ReviewLeague> }

/**
 * Every season asked for while the popup is open, so stepping back to one is instant and the
 * league's page — seconds to read — is read before anyone turns to it. Emptied each time the popup
 * opens: the season still being played changes between one opening and the next.
 */
const loads = new Map<string, Loading>();

function load(api: CareerApi, s: ReviewSeason): Loading {
  const key = `${s.season}:${s.clubId}`;
  let l = loads.get(key);
  if (!l) {
    // the league first: it is the slow one, and the server reads the two side by side
    const league = api.seasonReviewLeague(s.season, s.clubId);
    l = { league, review: api.seasonReview(s.season, s.clubId) };
    // a failure is the page's to say; nothing else waits on it
    l.league.catch(() => undefined);
    l.review.catch(() => undefined);
    loads.set(key, l);
  }
  return l;
}

/**
 * Opens the review of one season of yours over whatever is on screen, with every other season of
 * yours a press of LT / RT away. Resolves when it is closed. The season-end stop, the Manager
 * screen and Trophies all open it here.
 */
export async function openSeasonReview(dialog: MatDialog, api: CareerApi, season?: number, clubId?: number) {
  loads.clear();
  // the season asked for starts loading, all three pages of it, while the list of seasons comes
  if (season !== undefined && clubId !== undefined) load(api, { season, clubId });
  const list = (await api.seasonReviews().catch(() => [])).map(s => ({ season: s.season, clubId: s.clubId }));
  let index = season === undefined ? 0 : list.findIndex(s => s.season === season && (clubId === undefined || s.clubId === clubId));
  if (index < 0 && season !== undefined && clubId !== undefined) { list.unshift({ season, clubId }); index = 0; }
  if (list.length === 0) return;
  const ref = openCareerDialog<SeasonReviewDialog, SeasonReviewData, void>(dialog, SeasonReviewDialog, { seasons: list, index: Math.max(0, index) },
    { width: 'min(1240px, 94vw)', maxWidth: '94vw', maxHeight: '92vh', panelClass: ['career-dialog', 'stop-card'] });
  await firstValue(ref.afterClosed());
}

/**
 * A season of yours looked back on (CareerGame.SeasonReview, docs/history.md), in three pages:
 * the board — the place against the target, its confidence, what it asked and what came of it,
 * your promises, and what it asks next; your season — the figures, who did what, the debuts, the
 * runs, the matches, the crowds, the stories and the records; and the league — its table, awards,
 * team of the season, scorers, numbers and the league records that fell. ◀ ▶ walk the pages, A
 * goes on to the next and closes on the last; LT RT (PageUp PageDown) walk the other seasons.
 */
@Component({
  selector: 'fl-season-review',
  imports: [Crest, MatButtonModule, MatDialogModule, NgTemplateOutlet],
  template: `
    <header class="head">
      <div class="grow">
        <small class="caps">Season review</small>
        <h2>{{ r()?.label ?? '…' }} · {{ r()?.club ?? '' }}</h2>
        <small>{{ r()?.league ?? '' }}{{ r() && !r()!.finished ? ' · still being played' : '' }}</small>
      </div>
      <div class="tab-bar">
        <span class="pad-btn">◀</span>
        @for (p of pages; track p) {
          <button type="button" class="tab" tabindex="-1" [class.active]="$index === page()" (click)="page.set($index)"><em>{{ $index + 1 }}</em>{{ p }}</button>
        }
        <span class="pad-btn">▶</span>
      </div>
      @if (data.seasons.length > 1) {
        <div class="pager">
          <button type="button" class="step" tabindex="-1" [disabled]="!older()" (click)="go(1)" aria-label="Earlier season">LT</button>
          <span>{{ index() + 1 }} <em>of {{ data.seasons.length }}</em></span>
          <button type="button" class="step" tabindex="-1" [disabled]="!newer()" (click)="go(-1)" aria-label="Later season">RT</button>
        </div>
      }
    </header>

    <mat-dialog-content class="body">
      @if (r(); as r) {
        @switch (page()) {
          @case (0) {
            <!-- the board: the season against what it asked -->
            @let b = r.board;
            <div class="cols2">
              <section class="col">
                <div class="place-row">
                  <div><span class="label">{{ r.league }}</span>
                    <div class="place"><b class="h">{{ ordinal(r.position) }}</b><span class="faint">of {{ r.teams }}</span></div>
                    @if (b?.champion) { <span class="champ">Champions: {{ b!.champion }}, {{ b!.championPoints }} pts</span> }</div>
                  @if (r.move) { <span class="pill" [class.win]="r.move.startsWith('Promoted')" [class.bad]="r.move.startsWith('Relegated')">{{ r.move }}</span> }
                  @else if (b?.target) { <span class="pill" [class.win]="r.position <= b!.target!" [class.bad]="r.position > b!.target!">{{ r.position <= b!.target! ? 'Target met' : 'Target missed' }}</span> }
                </div>
                <div class="rec">
                  <div><b class="h">{{ r.points }}</b><small>Points</small></div>
                  <div><b class="h">{{ r.won }}–{{ r.drawn }}–{{ r.lost }}</b><small>W–D–L</small></div>
                  <div><b class="h">{{ r.goalsFor }}:{{ r.goalsAgainst }}</b><small>Goals</small></div>
                  <div><b class="h">{{ b?.target ? ordinal(b!.target!) : '—' }}</b><small>Target</small></div>
                </div>
                @if (b) {
                  <div class="conf">
                    <div class="meter-head"><span>Board confidence · {{ b.confidenceWas !== null ? 'over the season' : 'at the end' }}</span>
                      <span><b>{{ b.confidence }}</b>
                        @if (b.confidenceWas !== null && b.confidenceWas !== b.confidence) {
                          <span [class.up]="b.confidence > b.confidenceWas" [class.down]="b.confidence < b.confidenceWas">
                            {{ b.confidence > b.confidenceWas ? '▲' : '▼' }} {{ abs(b.confidence - b.confidenceWas) }}</span>
                        }</span></div>
                    <div class="track"><i [style.width.%]="b.confidence"></i>@if (b.confidenceWas !== null) { <em [style.left.%]="b.confidenceWas"></em> }</div>
                  </div>
                }
                @if (r.verdict) { <p class="verdict">{{ r.verdict }}</p> }
                @if (b?.around?.length) {
                  <span class="label">Around you in the table</span>
                  <div class="tbl">
                    @for (row of b!.around; track row.clubId) { <ng-container *ngTemplateOutlet="trow; context: { row, colour: null }" /> }
                  </div>
                }
              </section>
              <section class="col">
                <span class="label">What the board asked</span>
                <div class="list">
                  @for (o of asked(); track o.id) {
                    <div class="ask"><div><small>{{ o.name }}</small><b>{{ o.text }}</b>@if (o.resultText) { <span class="out">{{ o.resultText }}</span> }</div>
                      <span class="pill" [class.win]="o.outcome === 'met'" [class.bad]="o.outcome === 'missed'">{{ o.outcome === 'met' ? 'Met' : o.outcome === 'missed' ? 'Missed' : 'Open' }}</span></div>
                  } @empty { <p class="faint">The board asked nothing written down that season.</p> }
                  @for (w of b?.pledges ?? []; track $index) {
                    <div class="ask word"><div><small>Your word · {{ w.to === 'fans' ? 'the supporters' : 'the board' }}</small><b>You said you would {{ w.detail }}.</b></div>
                      <span class="pill" [class.win]="w.kept" [class.bad]="!w.kept">{{ w.kept ? 'Kept' : 'Broken' }}</span></div>
                  }
                </div>
                @for (c of beside(); track c.competition) {
                  <div class="comp"><b class="h">{{ c.competition }}</b>
                    @if (c.won) { <span class="pill win">Winners</span> } @else { <span class="out">{{ c.result }}</span> }</div>
                }
                @if (b?.nextAsk) { <div class="box"><span class="rule gold"></span><div><b>The season after, the board asked</b><span>{{ b!.nextAsk }}</span></div></div> }
                @if (b?.contractEnds) { <div class="box"><span class="rule good"></span><div><b>Your contract</b><span>Runs to {{ day(b!.contractEnds) }}.</span></div></div> }
                @if (b?.transferBudget !== null && b?.transferBudget !== undefined) {
                  <div class="box"><span class="rule"></span><div><b>The money</b><span>Transfer budget now: <strong>{{ money(b!.transferBudget) }}</strong>.</span></div></div>
                }
              </section>
            </div>
          }
          @case (1) {
            <!-- your season: the figures, the men, the runs and the records -->
            @if (r.figures; as f) {
              <div class="figs">
                <div><b>{{ f.matches }}</b><small>Matches</small></div>
                <div><b>{{ f.won }}–{{ f.drawn }}–{{ f.lost }}</b><small>W–D–L</small></div>
                <div><b>{{ f.goalsFor }}:{{ f.goalsAgainst }}</b><small>Goals</small></div>
                <div><b>{{ f.cleanSheets }}</b><small>Clean sheets</small></div>
                <div><b>{{ f.playersUsed }}</b><small>Players used</small></div>
                <div><b>{{ r.averageCrowd !== null ? thousands(r.averageCrowd) : '—' }}</b><small>Average crowd</small></div>
              </div>
            }
            <div class="cols3">
              <section class="col">
                <span class="label">Who did what</span>
                <div class="list">
                  @for (p of r.players; track p.award) {
                    <button type="button" class="who" (click)="openPlayer(p.playerId)">
                      <small>{{ p.award }}</small>
                      <span class="nm">{{ p.name }}@if (p.detail) {<em>{{ p.detail }}</em>}</span>
                      <span class="v h">{{ p.value }}</span>
                    </button>
                  } @empty { <p class="faint">No matches of yours were kept for this season.</p> }
                </div>
                @if (r.debuts.length) {
                  <div class="block">
                    <span class="label">Debuts · {{ r.debuts.length }}</span>
                    @for (d of r.debuts.slice(0, 5); track d.playerId) {
                      <div class="line"><span>{{ d.name }}, {{ d.age }}</span><b class="h">{{ d.apps }} app{{ d.apps === 1 ? '' : 's' }}{{ d.goals ? ' · ' + d.goals + ' goal' + (d.goals === 1 ? '' : 's') : '' }}</b></div>
                    }
                  </div>
                }
              </section>
              <section class="col">
                @if (r.runs.length) {
                  <div class="block"><span class="label">Runs</span>
                    @for (x of r.runs; track x) { <div class="line"><span>{{ x }}</span></div> }</div>
                }
                @if (r.bestWin || r.worstDefeat) {
                  <div class="block"><span class="label">The matches</span>
                    @if (r.bestWin; as m) { <div class="line"><span>Best win</span><b class="h">{{ score(m) }}</b></div> }
                    @if (r.worstDefeat; as m) { <div class="line"><span>Worst defeat</span><b class="h">{{ score(m) }}</b></div> }
                  </div>
                }
                @if (r.averageCrowd !== null) {
                  <div class="block"><span class="label">Crowds</span>
                    <div class="line"><span>Average at home</span><b class="h">{{ thousands(r.averageCrowd) }}</b></div>
                    <div class="line"><span>Highest</span><b class="h">{{ thousands(r.highestCrowd ?? 0) }}</b></div>
                  </div>
                }
              </section>
              <section class="col">
                @if (r.stories?.length) {
                  <div class="block"><span class="label">The season's stories</span>
                    @for (x of r.stories!; track x.id) { <div class="story" [class.bad]="!x.good"><i></i><span><b>{{ x.headline }}</b>@if (x.ending) { · {{ x.ending }} }</span></div> }
                  </div>
                }
                @if (r.seasonEnd?.length) {
                  <div class="block"><span class="label">At the season's end</span>
                    @for (x of r.seasonEnd!; track x.id) { <div class="story"><i></i><span><b>{{ x.headline }}</b>@if (x.text) { · {{ x.text }} }</span></div> }
                  </div>
                }
                @if (r.records.length) {
                  <div class="block"><span class="label">Club records set</span>
                    @for (x of r.records; track x.key) { <div class="set"><i></i>{{ x.title }} · {{ x.value }}{{ x.holder && x.key !== 'win' && x.key !== 'defeat' ? ' · ' + x.holder : '' }}</div> }
                  </div>
                }
              </section>
            </div>
          }
          @case (2) {
            <!-- the league: its table, its awards, its numbers -->
            @if (league(); as l) {
              <div class="cols3 lg">
                <section class="col">
                  <span class="label">The final table</span>
                  <div class="tbl">
                    @for (c of cut(); track $index) {
                      @if (c) { <ng-container *ngTemplateOutlet="trow; context: { row: c.row, colour: c.colour }" /> }
                      @else { <div class="tr gap"><span></span><span></span><span></span><span>…</span><span></span><span></span></div> }
                    }
                  </div>
                  @if (zones().length) {
                    <div class="key">@for (z of zones(); track z.label) { <span><i [style.background]="z.colour"></i>{{ z.label }}</span> }</div>
                  }
                  @if (l.up.length) {
                    <div class="box"><span class="rule good"></span><div class="grow"><b>Came up</b>
                      @for (u of l.up; track u.clubId) {
                        <div class="cr"><fl-crest kind="clubs" [id]="u.clubId" [name]="u.club" style="--crest-size: 20px" /><em>{{ u.club }}</em><small>from {{ u.from }}</small></div>
                      }</div></div>
                  }
                  @if (l.cups.length) {
                    <div class="box"><span class="rule gold"></span><div class="grow"><b>The cups</b>
                      @for (c of l.cups; track c.cup) {
                        <div class="cr"><fl-crest kind="clubs" [id]="c.clubId" [name]="c.club" style="--crest-size: 20px" /><em>{{ c.club }}</em><small>{{ c.cup }}</small></div>
                      }</div></div>
                  }
                </section>
                <section class="col">
                  <span class="label">The league's awards</span>
                  <div class="list">
                    @for (a of l.awards; track a.award) {
                      <button type="button" class="who" (click)="openPlayer(a.playerId)">
                        <small>{{ awardName(a.award) }}</small>
                        <span class="nm" [class.mine]="a.yours">{{ a.player }}<em><span class="club">@if (a.clubId) { <fl-crest kind="clubs" [id]="a.clubId" [name]="a.club ?? ''" style="--crest-size: 14px" /> }{{ a.club }}</span></em></span>
                        <span class="v h">{{ awardValue(a) }}</span>
                      </button>
                    }
                    @if (r.managerOfTheSeason; as mo) {
                      <div class="who">
                        <small>Manager of the season</small>
                        <span class="nm" [class.mine]="mo.yours">{{ mo.yours ? 'You' : mo.name }}<em><span class="club"><fl-crest kind="clubs" [id]="mo.clubId" [name]="mo.club" style="--crest-size: 14px" />{{ mo.club }} · {{ ordinal(mo.finished) }}, expected {{ ordinal(mo.expected) }}</span></em></span>
                        <span class="v h"></span>
                      </div>
                    }
                  </div>
                  @if (team().length) {
                    <div class="block"><span class="label">Team of the season</span>
                      <div class="xi">@for (t of team(); track t.line) { <div><small>{{ t.line }}</small><span>@for (p of t.players; track p.playerId) {<b [class.mine]="p.yours">{{ p.player }}</b>{{ $last ? '' : ', ' }}}</span></div> }</div>
                    </div>
                  }
                  @if (l.assists.length) {
                    <div class="block"><span class="label">Assists</span>
                      @for (x of l.assists.slice(0, 3); track x.playerId) { <div class="line" [class.mine]="x.yours"><span>{{ x.player }} · {{ x.club }}</span><b class="h">{{ x.value }}</b></div> }
                    </div>
                  }
                </section>
                <section class="col">
                  <div class="block"><span class="label">The league in numbers</span>
                    @let n = l.numbers;
                    <div class="line"><span>Goals</span><b class="h">{{ thousands(n.goals) }}{{ n.matches ? ' · ' + (n.goals / n.matches).toFixed(2) + ' a game' : '' }}</b></div>
                    @if (n.matches) {
                      <div class="line"><span>Home wins · draws · away wins</span><b class="h">{{ share(n.homeWins, n.matches) }}% · {{ share(n.draws, n.matches) }}% · {{ share(n.awayWins, n.matches) }}%</b></div>
                    }
                    @if (n.bestAttack) { <div class="line"><span>Best attack</span><b class="h">{{ n.bestAttack }}, {{ n.bestAttackGoals }}</b></div> }
                    @if (n.bestDefence) { <div class="line"><span>Best defence</span><b class="h">{{ n.bestDefence }}, {{ n.bestDefenceConceded }}</b></div> }
                    @if (n.biggestWin; as m) { <div class="line"><span>Biggest win</span><b class="h">{{ m.home }} {{ m.homeGoals }}–{{ m.awayGoals }} {{ m.away }}</b></div> }
                  </div>
                  @if (l.scorers.length) {
                    <div class="block"><span class="label">Scorers</span>
                      @for (x of l.scorers; track x.playerId) { <div class="line" [class.mine]="x.yours"><span>{{ x.player }} · {{ x.club }}</span><b class="h">{{ x.value }}</b></div> }
                    </div>
                  }
                  <div class="block"><span class="label">League records set</span>
                    @for (x of l.records; track x) { <div class="set"><i></i>{{ x }}</div> }
                    @empty { <p class="faint small">None fell this season. Records count from the career's first season.</p> }
                  </div>
                </section>
              </div>
            } @else { <p class="faint">{{ leagueFailed() ? 'The league\'s season is not kept for this one.' : 'Reading the league…' }}</p> }
          }
        }
      } @else if (failed()) {
        <p class="faint">No review for that season.</p>
      } @else {
        <p class="faint">Looking back…</p>
      }
    </mat-dialog-content>

    <ng-template #trow let-row="row" let-colour="colour">
      <div class="tr" [class.you]="row.yours">
        <span class="z" [style.background]="colour ?? 'transparent'"></span><b>{{ row.position }}</b>
        <fl-crest kind="clubs" [id]="row.clubId" [name]="row.club" style="--crest-size: 20px" />
        <span class="cl">{{ row.club }}</span><span class="r">{{ row.goalDifference > 0 ? '+' : '' }}{{ row.goalDifference }}</span><b class="r">{{ row.points }}</b>
      </div>
    </ng-template>

    <mat-dialog-actions class="foot">
      <span class="keys"><span>◀ ▶ Pages</span>@if (data.seasons.length > 1) { <span>LT RT Other seasons</span> }<span>B Close</span></span>
      <span class="grow"></span>
      <button matButton="filled" cdkFocusInitial (click)="next()">{{ page() < pages.length - 1 ? 'Next · ' + pages[page() + 1] : 'Got it' }}</button>
    </mat-dialog-actions>
  `,
  styles: `
    :host { display: flex; flex-direction: column; max-height: 92vh; }
    .h { font-family: var(--heading); font-weight: 700; }
    .grow { flex: 1; min-width: 0; }
    .faint { color: var(--faint); }
    .faint.small { font-size: 12.5px; margin: 2px 0; }
    .label { display: block; font: 600 11px var(--body-font); text-transform: uppercase; letter-spacing: .16em; color: var(--faint); }
    .head { display: flex; align-items: center; gap: 20px; padding: 22px 28px 14px; border-bottom: 1px solid var(--line); }
    .head h2 { margin: 4px 0 2px; font: 700 30px/1.08 var(--heading); }
    .head small { display: block; font-size: 12px; color: var(--faint); }
    .caps { font-weight: 700; letter-spacing: .12em; text-transform: uppercase; }
    .tab-bar .tab em { font-style: normal; opacity: .6; margin-right: 6px; }
    .pager { display: flex; align-items: center; gap: 10px; font-size: 14px; color: var(--muted); }
    .pager em { font-style: normal; color: var(--faint); }
    .step { min-width: 32px; height: 28px; border-radius: 8px; background: var(--fill); border: 1px solid var(--line-strong);
      color: var(--text); font: 700 11px var(--body-font); cursor: pointer; }
    .step:disabled { opacity: .35; cursor: default; }
    /* one height for every page, so the popup does not jump as ◀ ▶ walk them */
    .body.mat-mdc-dialog-content { max-height: none; height: min(612px, calc(92vh - 190px)); padding: 16px 28px; }
    .cols2 { display: grid; grid-template-columns: minmax(0, 1fr) minmax(0, 1fr); gap: 22px; }
    .cols3 { display: grid; grid-template-columns: minmax(0, 1fr) minmax(0, 1fr) minmax(0, 1fr); gap: 18px; }
    .cols3.lg { grid-template-columns: minmax(0, .9fr) minmax(0, 1.1fr) minmax(0, 1fr); }
    .col { display: flex; flex-direction: column; gap: 12px; min-width: 0; }
    .place-row { display: flex; align-items: flex-end; justify-content: space-between; gap: 10px; }
    .place { display: flex; align-items: baseline; gap: 10px; } .place b { font-size: 56px; line-height: 1; }
    .champ { display: block; margin-top: 4px; font-size: 12px; color: var(--faint); }
    .pill { font: 700 11px var(--body-font); padding: 4px 10px; border-radius: 999px; background: rgba(255, 255, 255, .07); color: var(--muted); white-space: nowrap; }
    .pill.win { background: rgba(61, 217, 193, .15); color: #6FE6D3; } .pill.bad { background: rgba(255, 107, 122, .15); color: #FF8C97; }
    .rec { display: grid; grid-template-columns: .8fr 1.3fr 1fr .8fr; gap: 8px; }
    .rec div, .block, .verdict { padding: 9px 12px; border-radius: 12px; background: rgba(255, 255, 255, .03); border: 1px solid var(--line); }
    .rec b { display: block; font-size: 20px; white-space: nowrap; } .rec small { display: block; font-size: 10px; color: var(--faint); white-space: nowrap; }
    .verdict { margin: 0; font-family: var(--serif); font-size: 13px; line-height: 1.65; color: #c9d0dc; }
    .conf { padding: 10px 12px; border-radius: 12px; background: var(--purple-soft); border: 1px solid rgba(139, 124, 255, .3); }
    .meter-head { display: flex; justify-content: space-between; align-items: baseline; gap: 8px; font-size: 12px; color: var(--faint); }
    .meter-head b { font: 700 20px var(--heading); color: var(--text); }
    .up { color: #6fe6d3; } .down { color: var(--pink); }
    .track { position: relative; height: 6px; margin-top: 6px; border-radius: 4px; background: var(--fill); }
    .track i { display: block; height: 100%; border-radius: 4px; background: var(--purple); }
    .track em { position: absolute; top: -4px; width: 2px; height: 14px; margin-left: -1px; background: var(--text); opacity: .55; }
    .list { display: flex; flex-direction: column; gap: 4px; }
    .ask { display: grid; grid-template-columns: minmax(0, 1fr) auto; gap: 10px; align-items: center; padding: 6px 12px; border-radius: 10px;
      background: rgba(255, 255, 255, .03); border: 1px solid var(--line); }
    .ask small { display: block; font: 600 10px var(--body-font); color: var(--faint); text-transform: uppercase; letter-spacing: .1em; }
    .ask b { display: block; font-size: 13.5px; font-weight: 600; color: var(--text); line-height: 1.3; }
    .ask .out, .comp .out { display: block; font-size: 12px; color: var(--muted); }
    .ask.word { background: rgba(90, 169, 255, .06); border-color: rgba(90, 169, 255, .22); }
    .comp { display: flex; align-items: center; gap: 10px; padding: 6px 12px; border-radius: 10px; background: rgba(255, 255, 255, .03); }
    .comp b { font-size: 15px; } .comp .pill, .comp .out { margin-left: auto; }
    .box { display: flex; gap: 12px; padding: 10px 12px; border-radius: 12px; background: rgba(0, 0, 0, .25); border: 1px solid var(--line); }
    .box .rule { width: 4px; border-radius: 2px; flex: none; background: var(--info); }
    .box .rule.good { background: var(--good); } .box .rule.gold { background: var(--accent); }
    .box b { display: block; font: 600 11px var(--body-font); color: var(--faint); letter-spacing: .06em; text-transform: uppercase; }
    .box > div > span { display: block; margin-top: 3px; font-size: 13.5px; color: var(--text-2); line-height: 1.45; }
    /* a club in a box: its crest and name, and what it is there for on the right */
    .box .cr { display: flex; align-items: center; gap: 8px; height: 26px; margin-top: 2px; }
    .box .cr em { font-style: normal; font-size: 13.5px; font-weight: 600; color: var(--text); min-width: 0; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .box .cr small { margin-left: auto; font-size: 11.5px; color: var(--faint); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; max-width: 55%; }
    .box strong { font: 700 17px var(--heading); color: var(--text); }
    .tbl { display: flex; flex-direction: column; }
    .tr { display: grid; grid-template-columns: 4px 26px 22px minmax(0, 1fr) 46px 40px; gap: 9px; align-items: center; height: 29px;
      border-top: 1px solid var(--row-line); font-size: 13px; color: var(--text-2); }
    .tr:first-child { border-top: 0; }
    .tr .z { height: 18px; border-radius: 2px; }
    .tr b { font: 700 15px var(--heading); color: var(--text); }
    .tr .r { text-align: right; } .tr .cl { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .tr.you { background: var(--yours-row); border-radius: 6px; } .tr.you .cl { color: var(--accent); font-weight: 600; }
    .tr.gap { height: 18px; color: var(--faint); font-size: 12px; border-top: 0; }
    .key { display: flex; flex-wrap: wrap; gap: 6px 12px; font-size: 11.5px; color: var(--faint); }
    .key i { display: inline-block; width: 8px; height: 8px; border-radius: 2px; margin-right: 5px; }
    .who { display: grid; grid-template-columns: 140px minmax(0, 1fr) auto; gap: 10px; align-items: center; min-height: 42px; padding: 3px 12px;
      border-radius: 10px; border: 1px solid transparent; background: rgba(255, 255, 255, .02); font: inherit; color: inherit; text-align: left; cursor: pointer; }
    div.who { cursor: default; }
    .who:focus { outline: none; border-color: var(--accent); box-shadow: 0 0 0 5px var(--accent-soft); }
    .who small { font: 600 10px var(--body-font); color: var(--faint); text-transform: uppercase; letter-spacing: .1em; }
    .who .nm { font: 700 17px/1.1 var(--heading); min-width: 0; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .who .nm em { display: block; font: 500 11px var(--body-font); font-style: normal; color: var(--faint); margin-top: 2px; }
    .who .club { display: inline-flex; align-items: center; gap: 5px; }
    .who .v { font-size: 18px; color: var(--accent); }
    .mine { color: var(--accent) !important; }
    .block .label { margin-bottom: 6px; }
    .line { display: flex; justify-content: space-between; gap: 10px; font-size: 13px; padding: 3px 0; color: var(--text-2); }
    .line b { font-size: 15px; color: var(--text); white-space: nowrap; }
    .set { display: flex; align-items: center; gap: 8px; font-size: 13px; padding: 3px 0; }
    .set i { width: 8px; height: 8px; border-radius: 50%; background: var(--accent); flex: none; }
    .story { display: flex; align-items: baseline; gap: 8px; font-size: 13px; padding: 3px 0; color: var(--text-2); }
    .story i { width: 8px; height: 8px; border-radius: 50%; background: var(--good); flex: none; }
    .story.bad i { background: var(--loss); }
    .story b { color: var(--text); }
    .figs { display: grid; grid-template-columns: repeat(6, minmax(0, 1fr)); gap: 8px; margin-bottom: 16px; }
    .figs div { padding: 9px 12px; border-radius: 12px; background: rgba(255, 255, 255, .03); border: 1px solid var(--line); }
    .figs b { display: block; font: 700 22px var(--heading); white-space: nowrap; }
    .figs small { display: block; font-size: 10px; color: var(--faint); text-transform: uppercase; letter-spacing: .08em; white-space: nowrap; }
    .xi { display: flex; flex-direction: column; gap: 4px; }
    .xi div { display: grid; grid-template-columns: 36px minmax(0, 1fr); gap: 8px; align-items: baseline; font-size: 12.5px; color: var(--text-2); line-height: 1.35; }
    .xi small { font: 700 10px var(--body-font); color: var(--faint); letter-spacing: .08em; }
    .xi b { font-weight: 500; } .xi b.mine { font-weight: 700; }
    .foot { display: flex; gap: 10px; align-items: center; padding: 12px 28px 18px; border-top: 1px solid var(--line); }
    .foot .keys { display: flex; gap: 16px; font-size: 12px; color: var(--faint); }
  `,
})
export class SeasonReviewDialog {
  private readonly api = inject(CareerApi);
  private readonly router = inject(Router);
  private readonly ref = inject(MatDialogRef<SeasonReviewDialog>);
  protected readonly data = inject<SeasonReviewData>(MAT_DIALOG_DATA);
  protected readonly pages = PAGES;
  protected readonly page = signal(this.data.page ?? 0);
  protected readonly index = signal(this.data.index);
  protected readonly at = computed(() => this.data.seasons[this.index()]);
  /** Seasons are newest first, so the earlier one is the next index along. */
  protected readonly older = computed(() => this.data.seasons[this.index() + 1] ?? null);
  protected readonly newer = computed(() => this.data.seasons[this.index() - 1] ?? null);
  protected readonly r = signal<SeasonReview | null>(null);
  protected readonly failed = signal(false);
  /** The league's page, read on its own as it takes longer (CareerGame.SeasonReviewLeague). */
  protected readonly league = signal<ReviewLeague | null>(null);
  protected readonly leagueFailed = signal(false);
  protected readonly day = day;
  protected readonly money = money;

  constructor() {
    effect(() => {
      const s = this.at();
      untracked(() => {
        this.r.set(null);
        this.failed.set(false);
        this.league.set(null);
        this.leagueFailed.set(false);
        if (!s) { this.failed.set(true); return; }
        const l = load(this.api, s);
        l.review.then(v => { if (this.at() === s) this.r.set(v); }, () => { if (this.at() === s) this.failed.set(true); });
        l.league.then(v => { if (this.at() === s) this.league.set(v); }, () => { if (this.at() === s) this.leagueFailed.set(true); });
        // once this season is in, the seasons either side load behind it, so LT RT find them ready
        void Promise.allSettled([l.review, l.league]).then(() => {
          if (this.at() !== s) return;
          for (const n of [this.older(), this.newer()]) if (n) load(this.api, n);
        });
      });
    });
  }

  /** LT RT reach a dialog as PageUp PageDown (@ui/core/pad): earlier, later. */
  @HostListener('keydown.pageup', ['$event']) protected earlier(e: Event) { e.preventDefault(); this.go(1); }
  @HostListener('keydown.pagedown', ['$event']) protected later(e: Event) { e.preventDefault(); this.go(-1); }
  /** ◀ ▶ walk the pages. */
  @HostListener('keydown.arrowleft', ['$event']) protected back(e: Event) { e.preventDefault(); this.turn(-1); }
  @HostListener('keydown.arrowright', ['$event']) protected on(e: Event) { e.preventDefault(); this.turn(1); }

  protected go(step: number) {
    const next = this.index() + step;
    if (next >= 0 && next < this.data.seasons.length) this.index.set(next);
  }

  protected turn(step: number) {
    this.page.set(Math.min(PAGES.length - 1, Math.max(0, this.page() + step)));
  }

  /** A: the next page, and on the last one, done. */
  protected next() {
    if (this.page() < PAGES.length - 1) this.turn(1);
    else this.ref.close();
  }

  /** What the board asked, without the rows a split of the league replaced. */
  protected readonly asked = computed(() => (this.r()?.board?.objectives ?? []).filter(o => o.outcome !== 'superseded'));

  /** The cups and the continent the board did not ask about, so nothing played goes unsaid. */
  protected readonly beside = computed(() => {
    const r = this.r();
    if (!r) return [];
    // an objective names its competition by id and by name; the review's competitions by name
    const named = new Set(this.asked().flatMap(o => [o.competition.toLowerCase(), o.name.toLowerCase()]));
    return r.competitions.filter(c => !named.has(c.competition.toLowerCase()));
  });

  /** Every zone of the league's table, coloured the way the table screens colour them (shared/standings). */
  protected readonly zones = computed(() => {
    const out: { label: string; colour: string }[] = [];
    let continental = 0;
    for (const row of this.league()?.table ?? []) {
      if (!row.zone || out.some(z => z.label === row.zone)) continue;
      const kind = row.zoneKind ?? '';
      out.push({ label: row.zone, colour: MOVE_COLOUR[kind] ?? CONTINENTAL[continental++ % CONTINENTAL.length] });
    }
    return out;
  });

  /**
   * The final table cut to what a season is read for: every place that led somewhere, the top
   * four and the bottom three, and the rows either side of yours; the rest is a gap.
   */
  protected readonly cut = computed<Cut[]>(() => {
    const rows = this.league()?.table ?? [];
    const colour = new Map(this.zones().map(z => [z.label, z.colour]));
    const you = rows.findIndex(r => r.yours);
    const out: Cut[] = [];
    rows.forEach((row, i) => {
      const keep = !!row.zone || i < 4 || i >= rows.length - 3 || (you >= 0 && Math.abs(i - you) <= 1);
      if (keep) out.push({ row, colour: row.zone ? colour.get(row.zone) ?? null : null });
      else if (out[out.length - 1] !== null) out.push(null);
    });
    return out;
  });

  /** The team of the season by its lines, goalkeeper first. */
  protected readonly team = computed(() => {
    const team = this.league()?.team ?? [];
    return ['GK', 'DEF', 'MID', 'FWD']
      .map(line => ({ line, players: team.filter(p => (LINE[p.value ?? ''] ?? 'MID') === line) }))
      .filter(l => l.players.length > 0);
  });

  protected awardName(award: string) {
    return award === 'Young player of the season' ? 'Young player' : award;
  }

  protected awardValue(a: ReviewAward) {
    if (a.award === 'Top scorer') return `${a.value} goals`;
    if (a.award === 'Top assists') return `${a.value} assists`;
    return a.value ?? '';
  }

  /** A on a man: his page, if he is still yours, else the transfer screens'. */
  protected openPlayer(id: number) {
    this.ref.close();
    void this.router.navigate(['/transfers/player', id]);
  }

  protected score(m: ReviewMatch) {
    return `${m.for}–${m.against} ${m.home ? 'v' : 'at'} ${m.opponent}`;
  }

  protected thousands(n: number) {
    return n.toLocaleString('en-GB');
  }

  protected share(n: number, of: number) {
    return of ? Math.round(n * 100 / of) : 0;
  }

  protected abs(n: number) {
    return Math.abs(n);
  }

  protected ordinal(n: number) {
    const s = ['th', 'st', 'nd', 'rd'], v = n % 100;
    return n + (s[(v - 20) % 10] ?? s[v] ?? s[0]);
  }
}
