import { Component, HostListener, computed, effect, inject, signal, untracked } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { Router } from '@angular/router';
import { CareerApi } from '../core/career-api';
import { ReviewMatch, ReviewPlayer, SeasonReview } from '../core/models';

/** A season the review can be opened on: which, and at which club. */
export interface ReviewSeason { season: number; clubId: number }

/** What the popup opens on: your seasons, newest first, and which of them. */
export interface SeasonReviewData { seasons: ReviewSeason[]; index: number }

/**
 * A season of yours looked back on (CareerGame.SeasonReview, docs/history.md): the place and the
 * board's words on it, the cups beside it, who did what, who made his debut, the runs, the best and
 * worst matches, the crowds and the club records that fell. Opened from the season-end card and
 * from a league season on Trophies; LT RT (PageUp PageDown) walk the other seasons.
 */
@Component({
  selector: 'fl-season-review',
  imports: [MatButtonModule, MatDialogModule],
  template: `
    <header class="head">
      <div class="grow">
        <small class="caps">Season review</small>
        <h2>{{ r()?.label ?? '…' }} · {{ r()?.club ?? '' }}</h2>
        <small>{{ r()?.league ?? '' }}{{ r() && !r()!.finished ? ' · still being played' : '' }}</small>
      </div>
      @if (data.seasons.length > 1) {
        <div class="pager">
          <button type="button" class="step" [disabled]="!older()" (click)="go(1)" aria-label="Earlier season">LT</button>
          <span>{{ index() + 1 }} <em>of {{ data.seasons.length }}</em></span>
          <button type="button" class="step" [disabled]="!newer()" (click)="go(-1)" aria-label="Later season">RT</button>
        </div>
      }
    </header>

    <mat-dialog-content class="body">
      @if (r(); as r) {
        <div class="cols">
          <!-- the league, and what the board made of it -->
          <section class="col">
            <div class="place-row">
              <div><span class="label">{{ r.league }}</span>
                <div class="place"><b class="h">{{ ordinal(r.position) }}</b><span class="faint">of {{ r.teams }}</span></div></div>
              @if (r.move) { <span class="pill" [class.win]="r.move.startsWith('Promoted')" [class.bad]="r.move.startsWith('Relegated')">{{ r.move }}</span> }
            </div>
            <div class="rec">
              <div><b class="h">{{ r.points }}</b><small>Points</small></div>
              <div><b class="h">{{ r.won }}–{{ r.drawn }}–{{ r.lost }}</b><small>W–D–L</small></div>
              <div><b class="h">{{ r.goalsFor }}:{{ r.goalsAgainst }}</b><small>Goals</small></div>
            </div>
            @if (r.verdict) { <p class="verdict">{{ r.verdict }}</p> }
            @if (r.competitions.length) {
              <span class="label">Beside the league</span>
              @for (c of r.competitions; track c.competition) {
                <div class="comp"><b class="h">{{ c.competition }}</b>
                  @if (c.won) { <span class="pill win">Winners</span> } @else { <span class="res">{{ c.result }}</span> }</div>
              }
            }
          </section>

          <!-- who did what: the one list the pad walks -->
          <section class="col">
            <span class="label">Who did what</span>
            <div class="list">
              @for (p of r.players; track p.award) {
                <button type="button" class="who" (click)="openPlayer(p)">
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

          <!-- the runs, the matches, the crowds, the records -->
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
            @if (r.managerOfTheSeason; as mo) {
              <div class="block"><span class="label">Manager of the season</span>
                <div class="line"><span>{{ mo.name }} · {{ mo.club }}</span><b class="h">{{ ordinal(mo.finished) }}<small class="faint"> exp. {{ ordinal(mo.expected) }}</small></b></div>
              </div>
            }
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
      } @else if (failed()) {
        <p class="faint">No review for that season.</p>
      } @else {
        <p class="faint">Looking back…</p>
      }
    </mat-dialog-content>

    <mat-dialog-actions class="foot">
      <small class="faint">Counted since the career began</small>
      <span class="grow"></span>
      <button matButton="filled" mat-dialog-close cdkFocusInitial>Got it</button>
    </mat-dialog-actions>
  `,
  styles: `
    :host { display: flex; flex-direction: column; max-height: 90vh; }
    .h { font-family: var(--heading); font-weight: 700; }
    .grow { flex: 1; min-width: 0; }
    .faint { color: var(--faint); }
    .label { display: block; font: 600 11px var(--body-font); text-transform: uppercase; letter-spacing: .16em; color: var(--faint); }
    .head { display: flex; align-items: flex-start; gap: 20px; padding: 22px 28px 14px; border-bottom: 1px solid var(--line); }
    .head h2 { margin: 4px 0 2px; font: 700 30px/1.08 var(--heading); }
    .head small { display: block; font-size: 12px; color: var(--faint); }
    .caps { font-weight: 700; letter-spacing: .12em; text-transform: uppercase; }
    .pager { display: flex; align-items: center; gap: 10px; font-size: 14px; color: var(--muted); }
    .pager em { font-style: normal; color: var(--faint); }
    .step { min-width: 32px; height: 28px; border-radius: 8px; background: var(--fill); border: 1px solid var(--line-strong);
      color: var(--text); font: 700 11px var(--body-font); cursor: pointer; }
    .step:disabled { opacity: .35; cursor: default; }
    .body.mat-mdc-dialog-content { max-height: none; padding: 16px 28px; }
    .cols { display: grid; grid-template-columns: minmax(0, 1fr) minmax(0, 1.05fr) minmax(0, .85fr); gap: 18px; }
    .col { display: flex; flex-direction: column; gap: 12px; min-width: 0; }
    .place-row { display: flex; align-items: flex-end; justify-content: space-between; gap: 10px; }
    .place { display: flex; align-items: baseline; gap: 10px; } .place b { font-size: 56px; line-height: 1; }
    .pill { font: 700 11px var(--body-font); padding: 4px 10px; border-radius: 999px; background: rgba(255, 255, 255, .07); color: var(--muted); white-space: nowrap; }
    .pill.win { background: rgba(61, 217, 193, .15); color: #6FE6D3; } .pill.bad { background: rgba(255, 107, 122, .15); color: #FF8C97; }
    .rec { display: grid; grid-template-columns: repeat(3, 1fr); gap: 8px; }
    .rec div, .block, .verdict { padding: 9px 12px; border-radius: 12px; background: rgba(255, 255, 255, .03); border: 1px solid var(--line); }
    .rec b { display: block; font-size: 20px; } .rec small { font-size: 10px; color: var(--faint); }
    .verdict { margin: 0; font-family: var(--serif); font-size: 13px; line-height: 1.65; color: #c9d0dc; }
    .comp { display: flex; align-items: center; gap: 10px; padding: 8px 12px; border-radius: 10px; background: rgba(255, 255, 255, .03); }
    .comp b { font-size: 15px; } .comp .pill, .comp .res { margin-left: auto; } .res { font-size: 12px; color: var(--muted); text-align: right; }
    .list { display: flex; flex-direction: column; gap: 4px; }
    .who { display: grid; grid-template-columns: 140px minmax(0, 1fr) auto; gap: 10px; align-items: center; min-height: 42px; padding: 3px 12px;
      border-radius: 10px; border: 1px solid transparent; background: rgba(255, 255, 255, .02); font: inherit; color: inherit; text-align: left; cursor: pointer; }
    .who:focus { outline: none; border-color: var(--accent); box-shadow: 0 0 0 5px var(--accent-soft); }
    .who small { font: 600 10px var(--body-font); color: var(--faint); text-transform: uppercase; letter-spacing: .1em; }
    .who .nm { font: 700 17px/1.1 var(--heading); min-width: 0; overflow: hidden; text-overflow: ellipsis; }
    .who .nm em { display: block; font: 500 11px var(--body-font); font-style: normal; color: var(--faint); margin-top: 2px; }
    .who .v { font-size: 18px; color: var(--accent); }
    .block .label { margin-bottom: 6px; }
    .line { display: flex; justify-content: space-between; gap: 10px; font-size: 13px; padding: 3px 0; color: var(--text-2); }
    .line b { font-size: 15px; color: var(--text); white-space: nowrap; }
    .set { display: flex; align-items: center; gap: 8px; font-size: 13px; padding: 3px 0; }
    .set i { width: 8px; height: 8px; border-radius: 50%; background: var(--accent); flex: none; }
    .story { display: flex; align-items: baseline; gap: 8px; font-size: 13px; padding: 3px 0; color: var(--text-2); }
    .story i { width: 8px; height: 8px; border-radius: 50%; background: var(--good); flex: none; }
    .story.bad i { background: var(--loss); }
    .story b { color: var(--text); }
    .foot { display: flex; gap: 10px; align-items: center; padding: 12px 28px 18px; border-top: 1px solid var(--line); }
    .foot small { font-size: 12px; }
  `,
})
export class SeasonReviewDialog {
  private readonly api = inject(CareerApi);
  private readonly router = inject(Router);
  private readonly ref = inject(MatDialogRef<SeasonReviewDialog>);
  protected readonly data = inject<SeasonReviewData>(MAT_DIALOG_DATA);
  protected readonly index = signal(this.data.index);
  protected readonly at = computed(() => this.data.seasons[this.index()]);
  /** Seasons are newest first, so the earlier one is the next index along. */
  protected readonly older = computed(() => this.data.seasons[this.index() + 1] ?? null);
  protected readonly newer = computed(() => this.data.seasons[this.index() - 1] ?? null);
  protected readonly r = signal<SeasonReview | null>(null);
  protected readonly failed = signal(false);

  constructor() {
    effect(() => {
      const s = this.at();
      untracked(() => {
        this.r.set(null);
        this.failed.set(false);
        if (!s) { this.failed.set(true); return; }
        void this.api.seasonReview(s.season, s.clubId)
          .then(v => { if (this.at() === s) this.r.set(v); })
          .catch(() => { if (this.at() === s) this.failed.set(true); });
      });
    });
  }

  /** LT RT reach a dialog as PageUp PageDown (@ui/core/pad): earlier, later. */
  @HostListener('keydown.pageup', ['$event']) protected earlier(e: Event) { e.preventDefault(); this.go(1); }
  @HostListener('keydown.pagedown', ['$event']) protected later(e: Event) { e.preventDefault(); this.go(-1); }

  protected go(step: number) {
    const next = this.index() + step;
    if (next >= 0 && next < this.data.seasons.length) this.index.set(next);
  }

  /** A on a man: his page, if he is still yours, else the transfer screens'. */
  protected openPlayer(p: ReviewPlayer) {
    this.ref.close();
    void this.router.navigate(['/transfers/player', p.playerId]);
  }

  protected score(m: ReviewMatch) {
    return `${m.for}–${m.against} ${m.home ? 'v' : 'at'} ${m.opponent}`;
  }

  protected thousands(n: number) {
    return n.toLocaleString('en-GB');
  }

  protected ordinal(n: number) {
    const s = ['th', 'st', 'nd', 'rd'], v = n % 100;
    return n + (s[(v - 20) % 10] ?? s[v] ?? s[0]);
  }
}
