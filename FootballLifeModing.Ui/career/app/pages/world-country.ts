import { Component, computed, inject, input, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { ActivatedRoute, Router } from '@angular/router';
import { Crest } from '@ui/shared/crest';
import { day } from '../core/format';
import {
  Award, CountryDivision, ManagerAward, CountrySeason, CupPlaces, Fixture, LeaderRow, NationRankRow, PlaceMark, SeasonOutcomeRow,
  StandingRow, WorldCompetition,
} from '../core/models';
import { Column, DataList } from '@ui/shared/data-list';
import { Bracket, cupBracket } from '../shared/bracket';
import { CareerPage } from '../shared/career-page';
import { Standings } from '../shared/standings';
import { AwardBoard } from '../shared/award-board';
import { TeamLink } from '../shared/team-link';
import { firstValue, openCareerDialog } from '../shared/dialogs';
import { ListPickData, ListPickDialog } from '../shared/list-pick-dialog';
import { listKey, padFocus } from '../shared/pad-list';
import { TabBar } from '../shared/tab-bar';

/** The parts of a division's season, in the order they read. */
const PARTS: { kind: SeasonOutcomeRow['kind']; title: string }[] = [
  { kind: 'champion', title: 'Champions' },
  { kind: 'promotion', title: 'Promoted' },
  { kind: 'relegation', title: 'Relegated' },
  { kind: 'continental', title: 'Into the confederation' },
];

/**
 * One country's football, top division to bottom: the pyramid and its cups on the left, whichever
 * competition you pick in the middle — a league's table, a cup's bracket — and what the season
 * has settled beside it. Promotion and relegation are a country's business rather than one
 * division's, which is why they are read together here (CareerGame.CountrySeason).
 */
@Component({
  selector: 'fl-world-country',
  imports: [MatButtonModule, Crest, Standings, Bracket, DataList, AwardBoard, TeamLink, TabBar],
  template: `
    <div class="wcountry">
      <!-- the country, its pyramid and its cups: one list the pad walks, the middle following it -->
      <section class="panel side" data-pad-list>
        <div class="country">
          <fl-crest kind="nations" [id]="country()?.nationId ?? null" [name]="name()" style="--crest-size: 46px" />
          <div class="name">
            <h1 class="h">{{ name() }}</h1>
            <small class="muted">@if (rank(); as r) { {{ r.body }} rank #{{ r.rank }} · }{{ label(season()) }}</small>
          </div>
          <button class="back" tabindex="-1" (click)="back()">‹ World</button>
        </div>

        <div class="scroll-list">
          <div class="grp">League pyramid</div>
          @for (d of pyramid(); track d.competitionId) {
            <button class="it" data-pad-row [attr.data-pick]="d.leagueId" (keydown)="listKey($event)" (focus)="pickOnFocus(d.leagueId)"
                    [class.on]="picked() === d.leagueId" [attr.aria-pressed]="picked() === d.leagueId" (click)="pick(d.leagueId)">
              <span class="lv" [style.color]="tierColour(d.level)">{{ d.level }}</span>
              <span class="t"><b>{{ d.name }}</b><small>@if (clubsOf(d); as n) { {{ n }} clubs · }{{ subOf(d) }}</small></span>
            </button>
          } @empty { <p class="empty-state">No structure file describes this country's divisions.</p> }
          @if (cups().length) {
            <div class="grp">Cups</div>
            @for (c of cups(); track c.id) {
              <button class="it" data-pad-row [attr.data-pick]="c.id" (keydown)="listKey($event)" (focus)="pickOnFocus(c.id)"
                      [class.on]="picked() === c.id" (click)="pick(c.id)">
                <span class="lv cup">🏆</span>
                <span class="t"><b>{{ c.name }}</b>
                  <small>{{ c.kind === 'super_cup' ? 'Super cup' : c.kind === 'playoff' ? 'Play-off' : 'Cup' }} · {{ c.stage ?? c.nextStage ?? 'not under way' }}@if (c.nextDate) { · {{ shortDay(c.nextDate) }} }</small></span>
              </button>
            }
          }
        </div>
      </section>

      <!-- whichever competition is picked -->
      <section class="panel middle">
        <div class="head-row">
          <h2 class="h mid">{{ pickedName() }}</h2>
          <span class="muted">{{ label(season()) }} · {{ pickedSub() }}</span>
          <span class="spacer"></span>
          @if (seasons().length > 1) {
            <button class="season-pill" tabindex="-1" (click)="third()"><span class="pad-key">View</span>{{ label(season()) }}</button>
          }
        </div>
        @if (views().length > 1) {
          <div class="view-tabs"><fl-tab-bar [tabs]="views()" [selected]="views().indexOf(viewOf())" (pick)="pickView($event)" /></div>
        }

        @switch (viewOf()) {
          @case ('Table') {
            <!-- a league played in halves (Apertura, Clausura) has each half's own table as well
                 as the season's, which is the one that settles everything -->
            @if (tournaments().length > 1) {
              <div class="sub-head" role="tablist" aria-label="Table">
                <button class="pick" role="tab" [class.on]="tournament() === null" [attr.aria-selected]="tournament() === null"
                        (click)="pickTournament(null)">Season</button>
                @for (t of tournaments(); track t) {
                  <button class="pick" role="tab" [class.on]="tournament() === t" [attr.aria-selected]="tournament() === t"
                          (click)="pickTournament(t)">{{ t }}</button>
                }
              </div>
            }
            <!-- a league that split into groups (a championship and a relegation round) keeps the
                 table of its main season too, the one the split was made from -->
            @if (regular().length) {
              <div class="sub-head" role="tablist" aria-label="Table">
                <button class="pick" role="tab" [class.on]="!mainSeason()" [attr.aria-selected]="!mainSeason()"
                        (click)="mainSeason.set(false)">After the split</button>
                <button class="pick" role="tab" [class.on]="mainSeason()" [attr.aria-selected]="mainSeason()"
                        (click)="mainSeason.set(true)">Main season</button>
              </div>
            }
            @if (mainSeason() && regular().length) {
              <fl-standings [rows]="regular()" [marks]="marks()" [grouped]="true" [pad]="true" />
              <p class="note">The main season as it ended, the table the split was made from.</p>
            } @else if (table().length) {
              <fl-standings [rows]="table()" [marks]="marks()" [grouped]="true" [pad]="true" />
              @if (tournament()) {
                <p class="note">{{ tournament() }} on its own. Promotion, relegation and the continental places
                  are read from the season's table, which adds both.</p>
              }
            } @else {
              <p class="empty-state">{{ tournament() ? tournament() + ' has not been played yet.'
                : 'This division has not played a match this season.' }}</p>
            }
          }
          @case ('Results') {
            @if (rounds().length) {
              <div class="rounds">
                @for (r of rounds(); track r.key) {
                  <section class="round" [class.now]="r.key === thisRound()">
                    <header><b>{{ r.name }}</b><span>{{ r.when }}</span>
                      @if (r.key === thisRound()) { <em>now</em> }
                    </header>
                    @for (f of r.games; track f.id) {
                      <div class="game" [class.yours]="f.yours" [class.later]="f.homeGoals === null">
                        <span class="side home"><span class="nm" [flTeam]="f.homeId">{{ f.home }}</span><fl-crest kind="clubs" [id]="f.homeId" [flTeam]="f.homeId" [name]="f.home" /></span>
                        @if (f.homeGoals !== null) {
                          <span class="n score">{{ f.homeGoals }}–{{ f.awayGoals }}</span>
                        } @else {
                          <span class="score to-come">v</span>
                        }
                        <span class="side away"><fl-crest kind="clubs" [id]="f.awayId" [flTeam]="f.awayId" [name]="f.away" /><span class="nm" [flTeam]="f.awayId">{{ f.away }}</span></span>
                      </div>
                    }
                  </section>
                }
              </div>
            } @else {
              <p class="empty-state">This division has no fixtures for this season yet.</p>
            }
          }
          @case ('Statistics') {
            <div class="sub-head">
              @for (o of orders; track o.key) {
                <button class="pick" [class.on]="order() === o.key" (click)="order.set(o.key)">{{ o.label }}</button>
              }
              @if (statsNote(); as note) { <span class="stats-note">{{ note }}</span> }
            </div>
            <app-data-list [items]="players()" [columns]="playerColumns" [idOf]="scorerId"
                           emptyText="No league matches played in this season." />
          }
          @case ('Awards') {
            <div class="awards-wrap"><fl-award-board [awards]="awardList()" [managers]="managerList()" [yourClub]="state.info()?.clubId ?? null" /></div>
          }
          @case ('Bracket') {
            <fl-bracket [rounds]="bracket()" [scrolls]="false"
                        emptyText="This cup has not been drawn yet; its first round comes later in the season." />
          }
          @default {
            <!-- what the season settled, division by division: the country's own business -->
            <div class="outcome">
              @for (d of divisions(); track d.competitionId) {
                <section class="division">
                  <header>
                    <b>{{ d.name }}</b>
                    <span class="level">Level {{ d.level }}</span>
                    <span class="spacer"></span>
                    @if (d.up > 0) { <span class="moved up">▲ {{ d.up }}</span> }
                    @if (d.down > 0) { <span class="moved down">▼ {{ d.down }}</span> }
                    <button class="ghost" (click)="open(d)">Open</button>
                  </header>
                  @if (!d.finished) {
                    <p class="pending">Still being played. What the tables say now will be here once the season is settled.</p>
                  } @else {
                    @for (part of parts(d); track part.title) {
                      <div class="part" [class]="part.kind">
                        <h4>{{ part.title }}</h4>
                        @for (r of part.rows; track r.clubId + r.label) {
                          <div class="line">
                            @if (r.position !== null) { <span class="pos">{{ r.position }}</span> }
                            <fl-crest kind="clubs" [id]="r.clubId" [flTeam]="r.clubId" [name]="r.club" />
                            <b [flTeam]="r.clubId">{{ r.club }}</b>
                            <span class="what">{{ r.label }}@if (r.detail) { <i>{{ r.detail }}</i> }</span>
                          </div>
                        }
                      </div>
                    }
                  }
                </section>
              } @empty { <p class="empty-state">Nothing of this country is in the structure files.</p> }
            </div>
          }
        }
      </section>

    </div>
  `,
  styles: `
    .wcountry { display: grid; grid-template-columns: 360px minmax(0, 1fr); gap: 16px; height: 100%; min-height: 0; }
    .k { font: 600 11px var(--body-font); letter-spacing: .16em; text-transform: uppercase; color: var(--muted); }
    .k.tiny { font-size: 9px; }
    .h { font: 800 24px/1.1 var(--heading); margin: 0; }
    .h.mid { font-size: 24px; }
    .spacer { flex: 1; }
    .muted { color: var(--faint); }
    .head-row { display: flex; align-items: baseline; gap: 10px; flex-wrap: wrap; row-gap: 8px; }
    .head-row .muted { font-size: 12.5px; }

    .side { display: flex; flex-direction: column; gap: 8px; min-height: 0; padding: 16px 14px; }
    .country { display: flex; align-items: center; gap: 12px; padding: 0 4px 4px; }
    .country fl-crest { flex: none; }
    .country .name { flex: 1; min-width: 0; display: flex; flex-direction: column; gap: 2px; }
    .country .name small { font-size: 12.5px; }
    .country .back { align-self: flex-start; padding: 0; border: 0; background: none; color: var(--faint); font: inherit; font-size: 12px; cursor: pointer; }
    .country .back:hover { color: var(--accent); }
    .scroll-list { flex: 1; min-height: 0; overflow-y: auto; display: flex; flex-direction: column; gap: 6px; padding: 2px; }
    .grp { font: 600 10.5px var(--body-font); letter-spacing: .14em; text-transform: uppercase; color: var(--faint); margin: 6px 4px 0; }
    .it { display: flex; align-items: center; gap: 12px; padding: 10px 13px; border-radius: 12px; flex: none; cursor: pointer;
      background: rgba(0, 0, 0, .22); border: 1px solid var(--line); color: var(--text); font: inherit; text-align: left; }
    .it:hover { border-color: var(--line-strong); }
    .it.on { border-color: rgba(245, 184, 61, .45); }
    .it:focus { outline: none; border-color: var(--accent); background: rgba(245, 184, 61, .1); box-shadow: 0 0 0 1px var(--accent) inset; }
    .it .lv { width: 30px; height: 30px; border-radius: 9px; flex: none; display: grid; place-items: center;
      font: 800 15px var(--heading); background: rgba(255, 255, 255, .06); }
    .it .lv.cup { background: var(--good-soft); font-size: 12px; }
    .it .t { flex: 1; min-width: 0; display: flex; flex-direction: column; }
    .it .t b { font: 700 16px var(--heading); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .it .t small { font-size: 12px; color: var(--faint); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }

    .season-pill { display: inline-flex; align-items: center; gap: 6px; padding: 3px 10px 3px 4px; border-radius: 999px; border: 0; cursor: pointer;
      background: var(--fill); color: var(--muted); font: 700 12px var(--body-font); }
    .season-pill .pad-key { padding: 2px 6px; border-radius: 999px; background: rgba(255, 255, 255, .1); font-size: 10px; color: var(--text); }
    .view-tabs { padding-top: 12px; }
    .middle { min-width: 0; min-height: 0; }
    .segs { display: flex; gap: 4px; padding: 4px; border-radius: 12px; background: rgba(255, 255, 255, .04); }
    /* a long career has many seasons behind it; they run along and wrap rather than being cut off */
    .segs.seasons { flex-wrap: wrap; max-height: 76px; overflow-y: auto; }
    .seg { font: 600 12px var(--body-font); padding: 7px 13px; border: 0; border-radius: 9px; cursor: pointer;
      background: transparent; color: var(--muted); }
    .seg.on { background: var(--accent); color: #1A1205; }
    .middle fl-standings, .middle fl-bracket, .middle app-data-list { margin-top: 12px; }
    .sub-head { display: flex; align-items: center; gap: 8px; padding: 12px 0 0; flex-wrap: wrap; }
    .stats-note { margin-left: auto; font-size: 12px; color: var(--faint); }
    .awards-wrap { padding-top: 12px; overflow-y: auto; min-height: 0; }
    .note { margin: 10px 2px 0; font-size: 12px; color: var(--muted); line-height: 1.5; }
    .pick { padding: 4px 10px; border-radius: 999px; border: 1px solid var(--line); cursor: pointer;
      font: 600 12px var(--body-font); color: var(--muted); background: rgba(255, 255, 255, .03); }
    .pick.on { color: var(--accent); border-color: var(--accent-line); background: var(--accent-soft); }

    .rounds { flex: 1; min-height: 0; overflow: auto; margin-top: 12px; display: grid;
      grid-template-columns: repeat(auto-fill, minmax(300px, 1fr)); gap: 12px; align-content: start; }
    .round { padding: 10px 12px; border-radius: 12px; border: 1px solid var(--line); background: rgba(255, 255, 255, .025); }
    .round.now { border-color: var(--accent-line); background: var(--accent-soft); }
    .round header { display: flex; align-items: baseline; gap: 8px; margin-bottom: 8px; }
    .round header b { font: 700 13px var(--heading); }
    .round header span { font-size: 11px; color: var(--faint); }
    .round header em { font-style: normal; margin-left: auto; font: 700 9px var(--body-font);
      letter-spacing: .12em; text-transform: uppercase; color: var(--accent); }
    .game { display: grid; grid-template-columns: minmax(0, 1fr) auto minmax(0, 1fr); align-items: center;
      gap: 8px; padding: 4px 0; font-size: 12px; }
    .game .side { display: flex; align-items: center; gap: 7px; min-width: 0; }
    .game .side .nm { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .game .side > fl-crest { --crest-size: 20px; flex: none; }
    .game .home { justify-content: flex-end; }
    .game .away { justify-content: flex-start; }
    .game .score { font: 700 12px var(--heading); min-width: 34px; text-align: center; }
    .game .to-come { color: var(--faint); font-weight: 500; }
    .game.later .side { color: var(--muted); }
    .game.yours { font-weight: 700; }

    .outcome { flex: 1; min-height: 0; overflow: auto; display: grid; grid-template-columns: repeat(auto-fill, minmax(320px, 1fr));
      gap: 14px; align-content: start; margin-top: 12px; }
    .division { padding: 12px 14px; border-radius: 12px; background: rgba(255, 255, 255, .025); border: 1px solid var(--line); }
    .division header { display: flex; align-items: baseline; gap: 10px; margin-bottom: 8px; }
    .division header b { font: 700 16px var(--heading); }
    .division .level { font: 600 9px var(--body-font); letter-spacing: .12em; text-transform: uppercase; color: var(--faint); }
    .moved { font-size: 12px; } .moved.up { color: var(--win); } .moved.down { color: var(--loss); }
    .ghost { font: 600 11px var(--body-font); padding: 4px 10px; border-radius: 8px; border: 1px solid var(--line);
      background: rgba(255, 255, 255, .04); color: var(--text); cursor: pointer; }
    .pending { margin: 0; font-size: 12px; color: var(--faint); }
    .part h4 { margin: 10px 0 4px; font: 600 9px var(--body-font); letter-spacing: .14em; text-transform: uppercase; color: var(--faint); }
    .part .line { display: flex; align-items: center; gap: 8px; padding: 3px 0; font-size: 13px; }
    .part .line .pos { width: 18px; text-align: right; color: var(--faint); font-variant-numeric: tabular-nums; }
    .part .line fl-crest { --crest-size: 18px; }
    .part .line .what { margin-left: auto; font-size: 11px; color: var(--faint); }
    .part .line .what i { font-style: normal; margin-left: 6px; }
    .part.champion .line b { color: var(--accent); }

    .list { display: flex; flex-direction: column; gap: 8px; margin-top: 8px; overflow-y: auto; min-height: 0; }
  `,
})
export class WorldCountryPage extends CareerPage {
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);

  constructor() {
    super();
    void this.api.awardLeagues().then(ids => this.awardLeagues.set(ids)).catch(() => undefined);
    // the router keeps this screen when you go from one country to another, so the reload is on
    // the query string rather than on the page opening (as the competition screen does)
    this.route.queryParamMap.pipe(takeUntilDestroyed()).subscribe(params => {
      const scope = params.get('scope') ?? '';
      const wanted = params.get('competition') ?? '';
      // the same country with another of its competitions asked for: open that one, without
      // reading the country again
      if (scope === this.shown && wanted && wanted !== this.picked()) {
        void this.notify.guard(() => this.pick(wanted));
        return;
      }
      if (this.shown === '' || scope === this.shown) return;
      this.season.set(null);
      this.country.set(null);
      this.competitions.set([]);
      this.picked.set('');
      void this.notify.guard(() => this.load());
    });
  }

  /** The country on the screen, so a change of query string is told from the first load. */
  private shown = '';

  /** ?scope=england — the country's id, as the World screen's tree and every competition carry it. */
  readonly scope = input<string | undefined>();

  /** ?competition=ukr-1 — which of its competitions to open on; its top division otherwise. */
  readonly competition = input<string | undefined>();

  protected override readonly hints = 'A Open · ▲ ▼ Competitions or clubs · ◀ ▶ Pyramid or table · LT / RT Views · View Season · B World';
  protected readonly listKey = listKey;
  private readonly dialog = inject(MatDialog);
  protected override readonly hasThird = true;

  /** LT / RT: the picked competition's views (Table, Results, Statistics, Awards or Bracket). */
  protected override tabStep(step: number) {
    const views = this.views();
    if (views.length < 2) return false;
    const i = Math.max(0, views.indexOf(this.viewOf()));
    this.view.set(views[(i + step + views.length) % views.length]);
    if (this.view() === 'Results') requestAnimationFrame(() => document.querySelector('.rounds .round.now')?.scrollIntoView({ block: 'start' }));
    return true;
  }

  /** A view's tab clicked. */
  protected pickView(i: number) {
    const v = this.views()[i];
    if (v) this.view.set(v);
  }

  /** View: which season, from a popup list. */
  protected override async third() {
    const years = this.seasons();
    if (years.length < 2) return;
    const ref = openCareerDialog<ListPickDialog<number>, ListPickData<number>, number[] | undefined>(this.dialog, ListPickDialog, {
      title: 'Season', sub: this.name(), multi: false, picked: this.season() !== null ? [this.season()!] : [],
      options: years.map(y => ({ key: y.year, label: y.label })), anyLabel: 'This season',
    }, { width: 'min(640px, 92vw)', autoFocus: false });
    const r = await firstValue(ref.afterClosed());
    if (r === undefined) return;
    const year = r[0] ?? this.country()?.season ?? null;
    if (year !== null && year !== this.season()) await this.pickSeason(year);
    padFocus([`.side [data-pick="${this.picked()}"]`, '.side [data-pad-row]'], { take: true });
  }

  /** The pyramid and the cups are the pad's list: the middle follows the one the focus is on. */
  protected pickOnFocus(id: string) {
    if (id !== this.picked()) void this.pick(id);
  }
  protected readonly day = day;

  protected readonly country = signal<CountrySeason | null>(null);
  protected readonly competitions = signal<WorldCompetition[]>([]);
  protected readonly season = signal<number | null>(null);
  /** The competition the middle shows: a division's league id, or a cup's. */
  protected readonly picked = signal('');
  protected readonly view = signal('');
  protected readonly table = signal<StandingRow[]>([]);
  /** Every fixture of the picked league's season, played and still to come. */
  protected readonly fixtures = signal<Fixture[]>([]);
  /** The halves the league is played in (Apertura, Clausura); empty for one season-long table. */
  protected readonly tournaments = signal<string[]>([]);
  /** The half whose own table is being read, or null for the season's, which is the default. */
  protected readonly tournament = signal<string | null>(null);
  protected readonly marks = signal<PlaceMark[]>([]);
  /**
   * The main season's own table, for a league that has split into groups since; empty for a
   * league that is still one table, or never splits.
   */
  protected readonly regular = signal<StandingRow[]>([]);
  /** Whether the main season's table is the one on show rather than the groups after the split. */
  protected readonly mainSeason = signal(false);
  protected readonly bracketRounds = signal<ReturnType<typeof cupBracket>>([]);
  /** The clubs each league has, which the pyramid counts. */
  private readonly ranking = signal<{ body: string; row: NationRankRow } | null>(null);

  protected readonly seasons = computed(() => this.country()?.seasons ?? []);
  protected readonly divisions = computed(() => this.country()?.divisions ?? []);
  protected readonly pyramid = computed(() => [...this.divisions()].sort((a, b) => a.level - b.level));
  protected readonly settled = computed(() => this.divisions().filter(d => d.finished).length);
  protected readonly name = computed(() => this.country()?.name || this.competitions()[0]?.scope || 'Country');

  /** The country's own cups, super cups and play-offs: everything that is not a division. */
  protected readonly cups = computed(() =>
    this.competitions().filter(c => c.kind === 'cup' || c.kind === 'super_cup' || c.kind === 'playoff').slice(0, 4));

  /** Where the country stands in its confederation's ranking, and what that rank buys it. */
  protected readonly rank = computed(() => {
    const found = this.ranking();
    return found ? { body: found.body, rank: found.row.rank, points: Math.round(found.row.total * 100) / 100 } : null;
  });

  protected readonly places = computed<CupPlaces[]>(() => this.ranking()?.row.places ?? []);

  /** The clubs that went on into the confederation, which is what a season is read for. */
  protected readonly europe = computed(() =>
    this.divisions().flatMap(d => d.rows.filter(r => r.kind === 'continental')).slice(0, 8));

  protected readonly clubCount = computed(() =>
    this.pyramid().reduce((n, d) => n + (this.clubsOf(d) ?? 0), 0));

  /** Whether what is picked is a knockout rather than a division: it decides how it is drawn. */
  private readonly pickedIsCup = computed(() => {
    const id = this.picked();
    if (!id || this.divisions().some(d => d.leagueId === id)) return false;
    const found = this.competitions().find(c => c.id === id);
    return !found || found.kind !== 'league';
  });

  /** Whether what is picked is the competition your own club plays in. */
  protected readonly pickedIsYours = computed(() => {
    const mine = this.state.info()?.competitionId ?? null;
    const id = this.picked();
    return mine !== null && this.competitions().some(c => c.id === id && c.competitionId === mine);
  });

  /** The league id of what is picked, where it is a league of the database. */
  private readonly pickedCompetition = computed(() => {
    const id = this.picked();
    return this.divisions().find(d => d.leagueId === id)?.competitionId
      ?? this.competitions().find(c => c.id === id)?.competitionId ?? null;
  });

  /** The leagues that have awards: yours, and the top divisions you would have heard of. */
  private readonly awardLeagues = signal<number[]>([]);

  /**
   * Which views the picked competition has: a league is a table, a cup a bracket, and the one you
   * are in also has its players — kept for your own division only (docs/match-detail.md). Awards
   * are offered for every league that has them (docs/news-and-stories-plan.md, item 10).
   */
  protected readonly views = computed(() => {
    if (!this.picked()) return ['Season'];
    const competition = this.pickedCompetition();
    const own = this.pickedIsYours() ? ['Statistics', 'Awards']
      : competition !== null && this.awardLeagues().includes(competition) ? ['Awards'] : [];
    // a cup's ties are its bracket, which already shows both the played and the still to come;
    // a league's are a list of its rounds
    return this.pickedIsCup() ? ['Bracket', ...own] : ['Table', 'Results', ...own];
  });

  protected readonly viewOf = computed(() => {
    const views = this.views();
    const want = this.view();
    return views.includes(want) ? want : views[0];
  });

  protected readonly pickedName = computed(() => {
    // the season view is the country's own, whichever competition is picked in the pyramid
    if (this.viewOf() === 'Season') return `${this.name()} · the season`;
    const id = this.picked();
    if (!id) return `${this.name()} · the season`;
    return this.divisions().find(d => d.leagueId === id)?.name
      ?? this.competitions().find(c => c.id === id)?.name ?? this.name();
  });

  protected readonly pickedSub = computed(() => {
    if (this.viewOf() === 'Season') return `${this.divisions().length} divisions · ${this.settled()} settled`;
    const id = this.picked();
    const division = this.divisions().find(d => d.leagueId === id);
    if (division) return division.finished ? 'season settled' : 'being played';
    const cup = this.competitions().find(c => c.id === id);
    if (cup) return cup.stage ?? cup.nextStage ?? 'not under way';
    return `${this.divisions().length} divisions · ${this.settled()} settled`;
  });

  protected readonly bracket = computed(() => this.bracketRounds());

  protected clubsOf(d: CountryDivision | undefined): number | null {
    if (!d) return null;
    return d.clubs || null;
  }

  /** What a tier says under its name: who won it, or how far its season has got. */
  protected subOf(d: CountryDivision): string {
    const champion = this.championOf(d);
    if (champion) return `${champion} won it`;
    return d.finished ? 'settled' : 'under way';
  }

  protected championOf(d: CountryDivision | undefined): string {
    return d?.rows.find(r => r.kind === 'champion')?.club ?? '';
  }

  protected tierColour(level: number): string {
    return ['var(--good)', 'var(--info)', 'var(--accent)', 'var(--warning)', 'var(--loss)'][Math.min(level, 5) - 1] ?? 'var(--purple)';
  }

  /**
   * What this country calls a season. A country that plays January to December calls it "2026";
   * one that plays across the turn of the year calls the same season "2026/27", and the name is
   * the country's to give, not ours — so it is read off the list the engine sends.
   */
  protected label(year: number | null) {
    if (year === null) return '';
    const known = this.seasons().find(s => s.year === year);
    return known ? known.label : `${year}/${String((year + 1) % 100).padStart(2, '0')}`;
  }

  protected shortDay(iso: string | null) {
    if (!iso) return '';
    // the year only when it is not this one, as on the world pages (World.shortDay)
    const year = iso.slice(0, 4) !== this.state.info()?.date?.slice(0, 4);
    return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { day: 'numeric', month: 'short', ...(year ? { year: 'numeric' } : {}) });
  }

  protected parts(d: CountryDivision) {
    return PARTS.map(p => ({ ...p, rows: d.rows.filter(r => r.kind === p.kind) })).filter(p => p.rows.length > 0);
  }

  protected async load() {
    // the country you manage on show: the bar opens its first competition instead (app.ts)
    if (!this.scope() && this.state.side() === 'nation') return;
    const scope = this.scope() || await this.yourCountry();
    if (!scope) return;
    this.shown = scope;
    const country = await this.api.worldCountry(scope, this.season() ?? undefined);
    this.country.set(country);
    if (this.season() === null) this.season.set(country.season);
    const world = await this.api.world({ scope });
    this.competitions.set(world.competitions);
    // the ranking card says what the country's rank is worth: its own row, not every country's
    if (country.nationId == null) this.ranking.set(null);
    else void this.api.worldRankings({ nation: country.nationId }).then(all => {
      for (const r of all) {
        const row = r.rows.find(x => x.nation === country.name || x.nationId === country.nationId);
        if (row) { this.ranking.set({ body: r.bodyName, row }); return; }
      }
      this.ranking.set(null);
    }).catch(() => undefined);
    // the screen opens on the competition it was asked for, else on the top division's table,
    // which is what a country is read by
    const asked = this.competition();
    if (asked) await this.pick(asked);
    else if (!this.picked()) {
      const top = [...country.divisions].sort((a, b) => a.level - b.level)[0];
      if (top) await this.pick(top.leagueId);
    } else {
      await this.pick(this.picked());
    }
    padFocus([`.side [data-pick="${this.picked()}"]`, '.side [data-pad-row]']);
  }

  /**
   * The country this career works in, and the competition it plays: what the screen opens on when
   * it is reached from the Season tab rather than from the World, where no country is named.
   */
  private async yourCountry(): Promise<string> {
    const mine = this.state.info()?.competitionId ?? null;
    const world = await this.api.world();
    const ours = world.competitions.find(c => c.competitionId !== null && c.competitionId === mine);
    if (ours) {
      if (!this.picked()) this.picked.set(ours.id);
      return ours.scopeId;
    }
    // no league of the career in the files: the country the club is in, by name
    const nation = this.state.info()?.nation ?? '';
    return world.competitions.find(c => c.scope === nation)?.scopeId ?? '';
  }

  /** Reads whichever competition was picked: a league's table, or a cup's rounds. */
  protected async pick(id: string) {
    this.picked.set(id);
    this.table.set([]);
    this.marks.set([]);
    this.regular.set([]);
    this.mainSeason.set(false);
    this.bracketRounds.set([]);
    // another competition is another league: whichever half was open on the last one means
    // nothing here, so the table opens on the season's again
    this.tournaments.set([]);
    this.tournament.set(null);
    this.fixtures.set([]);
    const division = this.divisions().find(d => d.leagueId === id);
    const isLeague = division || this.competitions().find(c => c.id === id)?.kind === 'league';
    await this.notify.guard(async () => {
      if (isLeague) {
        const view = await this.api.worldTable(id, undefined, this.season() ?? undefined);
        // the focus walked on while this was on its way: the later pick draws the middle
        if (this.picked() !== id) return;
        this.table.set(view.table);
        this.marks.set(view.places ?? []);
        this.tournaments.set(view.league?.tournaments ?? []);
        void this.readMainSeason(id, view.table, view.league?.tournaments ?? []);
        // the rounds are read beside the table rather than only when the tab is opened: it is one
        // call, and the tab is then there to be switched to without a wait
        void this.api.worldLeagueFixtures(id, undefined, this.season() ?? undefined)
          .then(f => { if (this.picked() === id) this.fixtures.set(f.fixtures); }).catch(() => undefined);
        return;
      }
      const cup = await this.api.worldCup(id, this.season() ?? undefined);
      if (this.picked() !== id) return;
      this.bracketRounds.set(cupBracket(cup?.rounds ?? [], this.state.info()?.clubId ?? null));
    });
    void this.readYours();
  }

  /**
   * The season as rounds: each matchday, when it is played, and its matches. A round is named for
   * the phase its matches belong to where the league has them, so an Apertura round and a
   * Clausura round of the same number are not run together.
   */
  protected readonly rounds = computed(() => {
    const by = new Map<string, { key: string; name: string; when: string; games: Fixture[] }>();
    for (const f of this.fixtures()) {
      const key = roundKey(f);
      const at = by.get(key);
      if (at) { at.games.push(f); continue; }
      by.set(key, {
        key,
        name: f.stage ? `${f.stage} · round ${f.round}` : `Matchday ${f.round}`,
        when: day(f.date),
        games: [f],
      });
    }
    return [...by.values()];
  });

  /**
   * The round the league is on: the last one with a match played, which is where the season is
   * now. It is the one the list marks, so the eye lands on today rather than on August. It is
   * named by its key, because an Apertura's round 12 and a Clausura's are both round 12.
   */
  protected readonly thisRound = computed(() => {
    const played = this.fixtures().filter(f => f.homeGoals !== null);
    return played.length ? roundKey(played[played.length - 1]) : '';
  });

  /**
   * The main season's table, where the league has split since: its rows then stand in groups the
   * main season did not have. A league played in halves has no split, and one that opens in groups
   * and has not gone on into others yet reads the same both ways, so neither gets the second table.
   */
  private async readMainSeason(id: string, now: StandingRow[], halves: string[]) {
    if (halves.length > 1 || !now.some(r => r.group)) return;
    const season = this.season();
    const main = await this.api.worldTable(id, undefined, season ?? undefined, true).catch(() => null);
    if (!main || this.picked() !== id || this.season() !== season) return;
    const groups = (rows: StandingRow[]) => [...new Set(rows.map(r => r.group ?? ''))].sort().join('|');
    this.regular.set(main.table.length && groups(main.table) !== groups(now) ? main.table : []);
  }

  /**
   * One half of the season, or the season itself. Only the table changes: the places down its
   * side are the season's, because that is what they are decided on, so a half's table is read
   * without them rather than marked up with places it does not settle.
   */
  protected async pickTournament(name: string | null) {
    this.tournament.set(name);
    await this.notify.guard(async () => {
      const view = await this.api.worldTable(this.picked(), name ?? undefined, this.season() ?? undefined);
      this.table.set(view.table);
      this.marks.set(name ? [] : view.places ?? []);
    });
  }

  // ---- the players of the competition you are in, and what it has handed out ----

  protected readonly leaders = signal<LeaderRow[]>([]);
  protected readonly awardList = signal<Award[]>([]);
  protected readonly managerList = signal<ManagerAward[]>([]);
  /** Which league and season the statistics were read for, so another one picked later reads its own. */
  private statsFor: string | undefined = undefined;
  /** Said when the season on show is not the one asked for: the new one has no matches yet. */
  protected readonly statsNote = signal<string | null>(null);
  protected readonly orders = [
    { key: 'rating', label: 'Rating' }, { key: 'goals', label: 'Goals' },
    { key: 'assists', label: 'Assists' }, { key: 'cards', label: 'Cards' },
  ] as const;
  protected readonly order = signal<'rating' | 'goals' | 'assists' | 'cards'>('rating');

  /** By the chosen figure; ratings only for players who played half their club's matches. */
  protected readonly players = computed(() => {
    const list = [...this.leaders()];
    const most = Math.max(1, ...list.map(l => l.apps));
    switch (this.order()) {
      case 'goals': return list.filter(l => l.goals > 0).sort((a, b) => b.goals - a.goals || b.assists - a.assists);
      case 'assists': return list.filter(l => l.assists > 0).sort((a, b) => b.assists - a.assists || b.goals - a.goals);
      case 'cards': return list.filter(l => l.yellow + l.red > 0).sort((a, b) => b.red * 3 + b.yellow - (a.red * 3 + a.yellow));
      default: return list.filter(l => l.apps * 2 >= most).sort((a, b) => (b.rating ?? 0) - (a.rating ?? 0));
    }
  });

  protected readonly scorerId = (s: LeaderRow) => s.playerId;

  protected readonly playerColumns: Column<LeaderRow>[] = [
    { label: 'Pos', value: s => s.position, width: '50px', kind: 'muted' },
    { label: 'Player', value: s => s.player, kind: 'strong' },
    { label: 'Club', value: s => s.club, kind: 'muted', crest: s => ({ kind: 'clubs' as const, id: s.clubId, name: s.club }) },
    { label: 'Apps', value: s => s.apps, width: '48px', align: 'end' },
    { label: 'G', value: s => s.goals, width: '40px', align: 'end' },
    { label: 'A', value: s => s.assists, width: '40px', align: 'end' },
    { label: 'YC', value: s => s.yellow, width: '40px', align: 'end', kind: 'muted' },
    { label: 'RC', value: s => s.red, width: '40px', align: 'end', kind: 'muted' },
    { label: 'Avg', value: s => s.rating?.toFixed(2) ?? '', width: '56px', align: 'end', kind: 'strong' },
  ];

  /**
   * Read when the competition you are in is the one on screen, for the season picked. The season
   * just begun has no matches until its first matchday, so with no season picked an empty one
   * shows the last season played instead, and says so — a tab that went blank the day the awards
   * were handed out was no use to anyone.
   */
  private async readYours() {
    const competition = this.pickedCompetition();
    const yours = this.pickedIsYours();
    if (!yours && (competition === null || !this.awardLeagues().includes(competition))) return;
    const season = this.season();
    const key = `${competition}:${season}`;
    if (this.statsFor === key) return;
    this.statsFor = key;
    const [awards, managers] = await Promise.all([
      this.api.awards(competition ?? undefined), this.api.managerAwards(competition ?? undefined)]);
    this.awardList.set(awards);
    this.managerList.set(managers);
    if (!yours) return;
    const leaders = await this.api.leaders(season ?? undefined);
    this.statsNote.set(null);
    const now = this.country()?.season;
    if (leaders.length === 0 && (season === null || season === now)) {
      const last = this.seasons().find(y => now != null && y.year < now);
      if (last) {
        const before = await this.api.leaders(last.year);
        if (before.length) {
          this.leaders.set(before);
          this.statsNote.set(`${last.label} · this season has no league matches yet`);
          return;
        }
      }
    }
    this.leaders.set(leaders);
  }

  protected async pickSeason(year: number) {
    this.season.set(year);
    await this.notify.guard(() => this.load());
    void this.readYours();
  }

  /** Opening a division from the season view reads it here, in the middle. */
  protected async open(d: CountryDivision) {
    this.view.set('Table');
    await this.pick(d.leagueId);
  }

  protected back() {
    void this.router.navigateByUrl('/world');
  }
}

/**
 * What tells one round from another: its number, and the part of the season it belongs to. A
 * league played in halves has a round 12 in each of them, and they are not the same matchday.
 */
function roundKey(f: Fixture) {
  return `${f.stage ?? ''}#${f.round}`;
}
