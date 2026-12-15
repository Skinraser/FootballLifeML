import { Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule } from '@angular/material/dialog';
import { Crest } from '@ui/shared/crest';
import { CareerApi } from '../core/career-api';
import { HonourEntry, HonourRow, SeasonDetailView } from '../core/models';

/** What the window opens on: a competition, and which of its seasons. */
export interface SeasonDetailData { row: HonourRow; index: number }

/**
 * One season of one competition under you (CareerGame.SeasonDetail), opened from a cell of the
 * Trophies grid: the club you had, the record, every match round by round, the players who did
 * it and, for a league, the final table. Previous and Next walk the other seasons of the same
 * competition without closing.
 */
@Component({
  selector: 'fl-season-detail',
  imports: [Crest, MatButtonModule, MatDialogModule],
  template: `
    @let e = entry();
    <header class="head">
      <fl-crest kind="clubs" [id]="e.clubId" [name]="e.club" style="--crest-size: 56px" />
      <div class="grow">
        <small class="caps">{{ where() }}</small>
        <h2>{{ row.competition }} <span class="season">{{ e.season }}</span></h2>
        <small>{{ e.club }}</small>
      </div>
      <span class="result" [class.won]="e.won" [class.live]="e.live">{{ e.result }}@if (e.note) { · {{ e.note }} }</span>
    </header>

    <mat-dialog-content class="body">
      @if (d(); as d) {
        @let r = d.record;
        <div class="tiles">
          <div class="tile"><small>Played</small><b>{{ r.played }}</b></div>
          <div class="tile good"><small>Won</small><b>{{ r.won }}</b></div>
          <div class="tile"><small>Drawn</small><b>{{ r.drawn }}</b></div>
          <div class="tile bad"><small>Lost</small><b>{{ r.lost }}</b></div>
          <div class="tile"><small>Goals</small><b>{{ r.goalsFor }}<span>:</span>{{ r.goalsAgainst }}</b></div>
          <div class="tile"><small>Clean sheets</small><b>{{ r.cleanSheets }}</b></div>
          <div class="tile accent"><small>Win %</small><b>{{ r.played ? round(r.won * 100 / r.played) : '—' }}</b></div>
        </div>
        @if (r.played) {
          <div class="wdl"><i class="w" [style.flex]="r.won"></i><i class="d" [style.flex]="r.drawn"></i><i class="l" [style.flex]="r.lost"></i></div>
        }

        <div class="cols">
          <section class="block">
            <span class="label">Matches</span>
            <div class="matches">
              @for (m of d.matches; track $index) {
                <div class="match">
                  <span class="date">{{ day(m.date) }}</span>
                  <span class="rnd" [title]="m.stage">{{ m.stage }}</span>
                  <span class="side" [class.me]="m.homeId === d.clubId"><span class="nm">{{ m.home }}</span><fl-crest kind="clubs" [id]="m.homeId" [name]="m.home" style="--crest-size: 16px" /></span>
                  <span class="score">@if (m.homeGoals !== null) { {{ m.homeGoals }}–{{ m.awayGoals }}@if (m.pensHome !== null) {<small>{{ m.pensHome }}–{{ m.pensAway }} p</small>} } @else { – }</span>
                  <span class="side away" [class.me]="m.awayId === d.clubId"><fl-crest kind="clubs" [id]="m.awayId" [name]="m.away" style="--crest-size: 16px" /><span class="nm">{{ m.away }}</span></span>
                  <span class="mark" [class]="'mark ' + (m.outcome ?? 'n')">{{ m.outcome ?? '·' }}</span>
                </div>
              } @empty {
                <p class="muted">No matches of yours are kept for this one.</p>
              }
            </div>
          </section>

          <div class="side-col">
            @if (d.players.length) {
              <section class="block">
                <span class="label">Your players</span>
                <table class="list">
                  <thead><tr><th class="l">Player</th><th>Apps</th><th>Goals</th><th>Ast</th><th>Rating</th></tr></thead>
                  <tbody>
                    @for (p of d.players.slice(0, showAll() ? 99 : 10); track p.id) {
                      <tr><td class="l">{{ p.name }}</td><td>{{ p.apps }}</td><td class="g">{{ p.goals || '' }}</td><td>{{ p.assists || '' }}</td>
                        <td>{{ p.rating?.toFixed(2) ?? '' }}</td></tr>
                    }
                  </tbody>
                </table>
                @if (d.players.length > 10) {
                  <button class="more" type="button" (click)="showAll.set(!showAll())">{{ showAll() ? 'Fewer' : 'All ' + d.players.length + ' players' }}</button>
                }
              </section>
            }
            @if (d.table?.length) {
              <section class="block">
                <span class="label">Final table</span>
                <table class="list">
                  <thead><tr><th></th><th class="l">Club</th><th>P</th><th>W</th><th>D</th><th>L</th><th>GD</th><th>Pts</th></tr></thead>
                  <tbody>
                    @for (s of d.table; track s.clubId) {
                      <tr [class.me]="s.clubId === d.clubId"><td>{{ s.position }}</td>
                        <td class="l"><span class="crest-line"><fl-crest kind="clubs" [id]="s.clubId" [name]="s.club" style="--crest-size: 14px" />{{ s.club }}</span></td>
                        <td>{{ s.played }}</td><td>{{ s.won }}</td><td>{{ s.drawn }}</td><td>{{ s.lost }}</td>
                        <td>{{ s.goalsFor - s.goalsAgainst > 0 ? '+' : '' }}{{ s.goalsFor - s.goalsAgainst }}</td><td class="g">{{ s.points }}</td></tr>
                    }
                  </tbody>
                </table>
              </section>
            }
          </div>
        </div>
      } @else {
        <p class="muted">Loading…</p>
      }
    </mat-dialog-content>

    <mat-dialog-actions class="foot">
      <button matButton="outlined" [disabled]="index() >= row.seasons.length - 1" (click)="index.set(index() + 1)">‹ {{ older()?.season ?? 'Earlier' }}</button>
      <button matButton="outlined" [disabled]="index() <= 0" (click)="index.set(index() - 1)">{{ newer()?.season ?? 'Later' }} ›</button>
      <span class="grow"></span>
      @if (row.kind === 'league') { <button matButton="outlined" [mat-dialog-close]="e">Season review</button> }
      <button matButton="filled" mat-dialog-close cdkFocusInitial>Close</button>
    </mat-dialog-actions>
  `,
  styles: `
    :host { display: flex; flex-direction: column; max-height: 90vh; }
    .grow { flex: 1; min-width: 0; }
    .head { display: flex; align-items: center; gap: 18px; padding: 24px 28px 16px; border-bottom: 1px solid var(--line); }
    .head h2 { margin: 4px 0 2px; font: 700 28px/1.1 var(--heading); }
    .head .season { color: var(--accent); margin-left: 6px; }
    .head small { display: block; font-size: 12px; color: var(--faint); }
    .caps { font-weight: 700; letter-spacing: .12em; text-transform: uppercase; }
    .result { padding: 8px 14px; border-radius: 10px; font: 700 16px var(--heading); background: rgba(255, 255, 255, .06); border: 1px solid var(--line); white-space: nowrap; }
    .result.won { color: #1a1205; background: linear-gradient(180deg, #F5B83D, #D9952A); border-color: transparent; }
    .result.live { border-style: dashed; }
    .body.mat-mdc-dialog-content { max-height: none; flex: 1; padding: 18px 28px; display: flex; flex-direction: column; gap: 14px; }
    .tiles { display: grid; grid-template-columns: repeat(auto-fit, minmax(96px, 1fr)); gap: 10px; }
    .tile { padding: 10px 12px; border-radius: 12px; background: rgba(255, 255, 255, .04); border: 1px solid var(--line); }
    .tile small { display: block; font-size: 11px; color: var(--faint); }
    .tile b { font: 700 24px var(--heading); } .tile b span { color: var(--faint); margin: 0 2px; }
    .tile.good b { color: var(--win); } .tile.bad b { color: var(--pink); } .tile.accent b { color: var(--accent); }
    .wdl { display: flex; height: 6px; border-radius: 3px; overflow: hidden; gap: 2px; }
    .wdl .w { background: var(--win); } .wdl .d { background: #5a6478; } .wdl .l { background: var(--pink); }
    .cols { display: grid; grid-template-columns: minmax(0, 1.35fr) minmax(0, 1fr); gap: 22px; align-items: start; }
    @media (max-width: 1100px) { .cols { grid-template-columns: minmax(0, 1fr); } }
    .side-col { display: flex; flex-direction: column; gap: 18px; }
    .block { display: flex; flex-direction: column; gap: 8px; }
    .label { font-size: 11px; font-weight: 700; letter-spacing: .12em; text-transform: uppercase; color: var(--faint); }
    .matches { display: flex; flex-direction: column; }
    .match { display: grid; grid-template-columns: 50px minmax(70px, 120px) minmax(0, 1fr) 54px minmax(0, 1fr) 24px; gap: 8px; align-items: center;
      padding: 7px 0; border-top: 1px solid var(--row-line); font-size: 13px; }
    .match:first-child { border-top: 0; }
    .date { color: var(--faint); font-size: 12px; }
    .rnd { color: var(--muted); font-size: 12px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .side { display: flex; align-items: center; justify-content: flex-end; gap: 6px; min-width: 0; color: var(--muted); }
    .side .nm { min-width: 0; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .side fl-crest { flex: none; }
    .side.away { justify-content: flex-start; }
    .side.me { color: var(--text); font-weight: 600; }
    .score { text-align: center; font: 700 15px var(--heading); }
    .score small { display: block; font: 500 10px var(--body-font, inherit); color: var(--faint); }
    .mark { display: grid; place-items: center; width: 22px; height: 22px; border-radius: 6px; font: 700 11px var(--heading); }
    .mark.W { background: rgba(43, 182, 115, .2); color: #5fd49b; } .mark.D { background: rgba(90, 100, 120, .3); color: var(--muted); }
    .mark.L { background: rgba(255, 92, 108, .18); color: var(--pink); } .mark.n { color: var(--faint); }
    table.list { width: 100%; border-collapse: collapse; font-size: 13px; }
    .list th { font-size: 10px; font-weight: 700; letter-spacing: .08em; color: var(--faint); text-align: right; padding: 4px 6px; }
    .list td { text-align: right; padding: 6px; border-top: 1px solid var(--row-line); color: var(--muted); }
    .list .l { text-align: left; } .list td.l { color: var(--text); }
    .list td.g { color: var(--text); font-weight: 700; }
    .list tr.me td { background: rgba(245, 184, 61, .1); color: var(--text); }
    .crest-line { display: inline-flex; align-items: center; gap: 6px; }
    .more { align-self: flex-start; background: none; border: 0; color: var(--accent); cursor: pointer; font-size: 12px; padding: 2px 0; }
    .foot { display: flex; gap: 10px; padding: 12px 28px 20px; border-top: 1px solid var(--line); }
  `,
})
export class SeasonDetailDialog {
  private readonly api = inject(CareerApi);
  private readonly data = inject<SeasonDetailData>(MAT_DIALOG_DATA);
  protected readonly row = this.data.row;
  protected readonly index = signal(this.data.index);
  protected readonly entry = computed<HonourEntry>(() => this.row.seasons[this.index()]);
  /** Seasons are newest first, so the older one is the next index along. */
  protected readonly older = computed(() => this.row.seasons[this.index() + 1] ?? null);
  protected readonly newer = computed(() => this.row.seasons[this.index() - 1] ?? null);
  protected readonly d = signal<SeasonDetailView | null>(null);
  protected readonly showAll = signal(false);
  protected readonly round = Math.round;
  protected readonly where = computed(() => [this.row.confederation, this.row.area].filter(Boolean).join(' · '));

  constructor() {
    effect(() => {
      const e = this.entry();
      untracked(() => {
        this.d.set(null);
        this.showAll.set(false);
        void this.api.seasonDetail(e.ref, e.clubId).then(d => { if (this.entry() === e) this.d.set(d); }).catch(() => undefined);
      });
    });
  }

  protected day(iso: string) {
    return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { day: 'numeric', month: 'short' });
  }
}
