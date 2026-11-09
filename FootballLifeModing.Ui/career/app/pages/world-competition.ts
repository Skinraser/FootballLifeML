import { Component, ElementRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { ActivatedRoute, Router } from '@angular/router';
import { Crest } from '@ui/shared/crest';
import { Column, DataList } from '@ui/shared/data-list';
import { sameScope } from '../core/competition-order';
import { LeaguePhase } from '../core/models';
import { CupLeg, cupLegs, legRound, legScore } from '../core/cup-legs';
import { day, ordinal, pens, score } from '../core/format';
import {
  ContCountry, ContMatch, ContStage, ContStanding, CupRound, CupTie, Fixture, PlaceMark, StandingRow, WorldCompetition, WorldLeague, WorldStage,
} from '../core/models';
import { Bracket, BracketRound, cupBracket } from '../shared/bracket';
import { CareerPage } from '../shared/career-page';
import { Standings } from '../shared/standings';
import { TabBar } from '../shared/tab-bar';

type Row<T> = T & { key: number };

/**
 * One competition of the world, opened from the World screen. A league opens on its table, with
 * its results and its whole schedule a tab away; a cup opens on its rounds, with the bracket
 * drawn out beside them.
 */
@Component({
  selector: 'fl-world-competition',
  imports: [MatButtonModule, Bracket, Crest, DataList, Standings, TabBar],
  template: `
    <div class="screen world-comp" [class.tall]="bracketView()">
      @if (competition(); as c) {
        <header class="comp-banner">
          <div class="top">
            <fl-crest [kind]="c.badgeKind" [id]="c.badgeId" [name]="c.name" style="--crest-size: 46px" />
            <div class="name">
              <span class="eyebrow">{{ c.scope }}{{ subtitle() }}</span>
              <h1>{{ divisionName() || c.name }}</h1>
            </div>
            <span class="spacer"></span>
            <button matButton="outlined" (click)="back()">{{ fromCompetition ? 'Your competition' : 'World' }}</button>
          </div>
          @if (summary(); as sum) {
            <div class="facts">
              <div><span>Leader</span><b class="words">{{ sum.leader.club }}</b><small>{{ sum.leader.points }} pts from {{ sum.leader.played }}</small></div>
              <div><span>Best attack</span><b class="words">{{ sum.attack.club }}</b><small>{{ sum.attack.goalsFor }} scored</small></div>
              <div><span>Best defence</span><b class="words">{{ sum.defence.club }}</b><small>{{ sum.defence.goalsAgainst }} conceded</small></div>
              <div><span>Goals per game</span><b>{{ sum.perGame }}</b><small>{{ sum.matches }} matches played</small></div>
            </div>
          }
        </header>
      }

      <div class="heading">
        @if (seasons().length > 1) {
          <div class="seasons">
            <span class="label">Season</span>
            @for (y of seasons(); track y) {
              <button class="season" [class.on]="y === season()" (click)="pickSeason(y)">{{ label(y) }}</button>
            }
          </div>
        }
        @if (family().length > 1) {
          <nav class="family" [attr.aria-label]="'Competitions of ' + (competition()?.scope ?? '')">
            @for (f of family(); track f.id) {
              <button class="season" [class.on]="f.id === competition()?.id" [class.yours]="isYours(f)" (click)="switchTo(f.id)">
                <fl-crest [kind]="f.badgeKind" [id]="f.badgeId" [name]="f.name" />{{ f.name }}
                @if (isYours(f)) { <i class="you" title="Your club plays in this">YOU</i> }
              </button>
            }
          </nav>
        }
        <fl-tab-bar [tabs]="tabs" [selected]="tab()" (pick)="selectTab($event)" />
      </div>
      <section class="panel">
        <div class="panel-head">
          @if (competition(); as c) {
            <fl-crest [kind]="c.badgeKind" [id]="c.badgeId" [name]="c.name" style="--crest-size: 34px; margin-right: 10px" />
          }
          <h2 class="title">
            {{ divisionName() || competition()?.name || 'Competition' }}
            <span class="sub">{{ competition()?.scope }}{{ subtitle() }}{{ edition() }}</span>
          </h2>
          <span class="spacer"></span>
          @if (league(); as l) { <span class="note">{{ l.played }} of {{ l.matches }} matches played</span> }
          @if (winner(); as w) { <span class="note won">{{ w }} won it</span> }
          <button matButton (click)="back()">{{ fromCompetition ? 'Back to your competition' : 'Back to the world' }}</button>
        </div>

        @if (countries().length > 1 && view().startsWith('cont-')) {
          <div class="sub-head">
            <label class="filter">Clubs from
              <select [value]="country() ?? ''" (change)="pickCountry($any($event.target).value)">
                <option value="">every country</option>
                @for (c of countries(); track c.nationId) {
                  <option [value]="c.nationId" [selected]="c.nationId === country()">{{ c.name }} ({{ c.clubs.length }})</option>
                }
              </select>
            </label>
            @if (country() !== null) {
              <button matButton (click)="pickCountry('')">Show everybody</button>
              <span class="note">{{ filterNote() }}</span>
            }
          </div>
        }
        @switch (view()) {
          @case ('table') {
            @if (tournaments().length > 0) {
              <div class="sub-head">
                @for (t of tournaments(); track t) {
                  <button matButton [class.on]="tournament() === t" (click)="pickTournament(t)">{{ t }}</button>
                }
                <button matButton [class.on]="tournament() === ''" (click)="pickTournament('')">Season</button>
                @if (champion(); as c) { <span class="note won">{{ c }} are champions</span> }
              </div>
            }
            <!-- a season that splits has a table for each part, and only each part means anything -->
            @if (phases().length > 1) {
              <div class="sub-head">
                @for (p of phases(); track p.name) {
                  <button matButton [class.on]="phase() === p.name" (click)="pickPhase(p)">
                    {{ p.name }}<span class="of">{{ p.clubs }}</span>
                  </button>
                }
              </div>
            }
            <fl-standings [rows]="table()" [marks]="shownMarks()" [grouped]="phases().length <= 1 && hasGroups()" />
          }
          @case ('results') {
            <div class="sub-head">
              <button matButton (click)="stepRound(-1)" [disabled]="round() <= 1">Previous</button>
              <span class="round">Round {{ round() }} of {{ league()?.rounds ?? 1 }}<span class="when">{{ day(roundDate()) }}</span></span>
              <button matButton (click)="stepRound(1)" [disabled]="round() >= (league()?.rounds ?? 1)">Next</button>
            </div>
            <app-data-list [items]="roundFixtures()" [columns]="fixtureColumns" [idOf]="rowKey"
                           emptyText="No matches in this round." />
          }
          @case ('schedule') {
            <app-data-list [items]="allFixtures()" [columns]="scheduleColumns" [idOf]="rowKey"
                           emptyText="This competition has no fixtures in the career." />
          }
          @case ('cup-rounds') {
            <app-data-list [items]="cupTies()" [columns]="tieColumns" [idOf]="rowKey"
                           emptyText="This cup has not been drawn yet; its first round comes later in the season." />
          }
          @case ('bracket') {
            <fl-bracket [rounds]="cupBracket()" [scrolls]="false" />
          }
          @case ('cont-results') {
            <app-data-list [items]="contResults()" [columns]="contColumns" [idOf]="rowKey"
                           [emptyText]="country() === null ? 'None of its stages has been played yet.' : 'No matches for clubs from ' + countryName() + ' yet.'" />
          }
          @case ('cont-tables') {
            @if (tableStages().length === 0) {
              <p class="empty">Its groups have not been drawn yet.</p>
            } @else {
              <div class="tables">
                @for (s of tableStages(); track s.id) {
                  @for (g of groupsOf(s); track g.group) {
                    <div class="group">
                      <h3>{{ s.name }}@if (g.group) {<span class="when">Group {{ letter(g.group) }}</span>}</h3>
                      <table>
                        <tr><th></th><th class="club">Club</th><th>P</th><th>W</th><th>D</th><th>L</th><th>GD</th><th>Pts</th></tr>
                        @for (r of g.rows; track r.clubId) {
                          <tr [class.picked]="picked(r.clubId)"><td class="pos">{{ r.position }}</td><td class="club"><fl-crest kind="clubs" [id]="r.clubId" [name]="r.club" />{{ r.club }}</td>
                            <td>{{ r.played }}</td><td>{{ r.won }}</td><td>{{ r.drawn }}</td><td>{{ r.lost }}</td>
                            <td>{{ r.goalsFor - r.goalsAgainst }}</td><td class="pts">{{ r.points }}</td></tr>
                        }
                      </table>
                    </div>
                  }
                }
              </div>
            }
          }
          @case ('cont-knockout') {
            <fl-bracket [rounds]="contBracket()" [scrolls]="false"
                        [emptyText]="country() === null ? 'Its knockout rounds have not been reached yet.' : 'No clubs from ' + countryName() + ' in its knockout rounds.'" />
          }
          @default {
            <app-data-list [items]="stages()" [columns]="stageColumns" [idOf]="rowKey"
                           emptyText="This competition has no dates in its structure file." />
          }
        }
      </section>
    </div>
  `,
  styles: `

    .world-comp { grid-template-rows: auto auto 1fr; }

    /* a bracket is taller than the screen: it is drawn whole and the page scrolls */
    .world-comp.tall { height: auto; min-height: 100%; grid-template-rows: auto auto auto; }
    .world-comp.tall section.panel { overflow: visible; }

    .comp-banner { padding: 12px 16px 13px; border: 1px solid var(--line); border-radius: var(--radius);
      background: linear-gradient(100deg, #2a1c4e, var(--panel) 62%); }
    .comp-banner .top { display: flex; align-items: center; gap: 14px; }
    .comp-banner .spacer { flex: 1; }
    .comp-banner .eyebrow { font: 600 9.5px 'Barlow', sans-serif; text-transform: uppercase; letter-spacing: .12em; color: var(--muted); }
    .comp-banner h1 { margin: 1px 0 0; font: italic 700 30px/1 var(--heading); text-transform: uppercase; }
    .comp-banner .facts { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 9px; margin-top: 11px; }
    .comp-banner .facts > div { padding: 7px 12px 8px; border: 1px solid var(--line); border-radius: 6px; background: rgba(0, 0, 0, .25); }
    .comp-banner .facts span { display: block; font: 600 9px 'Barlow', sans-serif; text-transform: uppercase;
      letter-spacing: .12em; color: var(--faint); }
    .comp-banner .facts b { display: block; margin-top: 1px; font: italic 700 19px var(--heading); white-space: nowrap;
      overflow: hidden; text-overflow: ellipsis; }
    .comp-banner .facts small { display: block; font-size: 11px; color: var(--muted); white-space: nowrap;
      overflow: hidden; text-overflow: ellipsis; }

    /* a grid item is as wide as its content unless it is told otherwise, so without this a wide
       bracket pushes the panel out of the screen instead of scrolling inside it */
    section.panel { min-width: 0; }
    /* the same for the heading, whose row of competitions would otherwise widen the whole screen */
    .heading { min-width: 0; }
    .seasons { display: flex; flex-wrap: wrap; align-items: center; gap: 8px; padding: 0 12px 6px; }
    /* how many clubs the part has, which is the thing that tells the parts apart at a glance */
    .of { margin-left: 7px; font-size: 11px; font-variant-numeric: tabular-nums; opacity: .55; }
    .seasons .label { font-size: 11px; text-transform: uppercase; letter-spacing: .07em; opacity: .55; }
    .season {
      padding: 4px 10px; border-radius: 999px; border: 1px solid rgba(255, 255, 255, .08); cursor: pointer;
      font: inherit; font-size: 12px; color: inherit; background: var(--panel-2, rgba(255, 255, 255, .04));
    }
    .season.on { color: var(--accent); border-color: var(--accent); background: var(--accent-soft); font-weight: 600; }
    /* one line however many competitions a country has, scrolled sideways rather than wrapped */
    .family { display: flex; align-items: center; gap: 6px; padding: 0 12px 8px; overflow-x: auto; scrollbar-width: thin; }
    .family .season { display: inline-flex; align-items: center; gap: 6px; flex: none; white-space: nowrap; }
    .family fl-crest { --crest-size: 16px; }
    .family .season.yours { border-color: var(--accent-line); }
    .family .you { font-style: normal; font-size: 9px; font-weight: 800; letter-spacing: .08em;
      padding: 1px 4px; border-radius: 3px; background: var(--accent); color: var(--accent-ink); }
    .filter { display: inline-flex; align-items: center; gap: 8px; font-size: 13px; }
    .filter select {
      font: inherit; color: inherit; padding: 4px 8px; border-radius: 6px; border: 1px solid rgba(255, 255, 255, .12);
      background: var(--panel-2, rgba(255, 255, 255, .04));
    }
    .tables tr.picked td { background: var(--accent-soft); }
    .tables tr.picked td.club { color: var(--accent); font-weight: 600; }

    .spacer { flex: 1; }
    .note { margin-right: 12px; font-size: 12px; opacity: 0.7; }
    .note.won { color: var(--accent); opacity: 1; }
    .sub-head { display: flex; align-items: center; gap: 12px; padding: 8px 12px; }
    .sub-head .on { color: var(--accent); background: var(--accent-soft); }
    .round { font-weight: 600; }
    .when { margin-left: 8px; font-weight: 400; font-size: 12px; opacity: 0.65; }
    .empty { padding: 24px; opacity: 0.7; }

    .tables { display: flex; flex-wrap: wrap; gap: 16px; padding: 12px; overflow: auto; flex: 1; min-height: 0; align-content: start; }
    .tables .group { min-width: 300px; flex: 1 1 300px; }
    .tables h3 { margin: 0 0 6px; font-size: 12px; text-transform: uppercase; letter-spacing: 0.06em; opacity: 0.7; font-weight: 600; }
    .tables table { width: 100%; border-collapse: collapse; font-size: 13px; }
    .tables th { text-align: right; font-weight: 500; font-size: 11px; opacity: 0.55; padding: 2px 6px; }
    .tables th.club, .tables td.club { text-align: left; }
    .tables td { text-align: right; padding: 4px 6px; font-variant-numeric: tabular-nums; border-top: 1px solid rgba(255, 255, 255, 0.06); }
    .tables td.pos { opacity: 0.55; width: 24px; }
    .tables td.club { white-space: nowrap; overflow: hidden; text-overflow: ellipsis; max-width: 180px; }
    .tables td.club fl-crest { --crest-size: 18px; margin-right: 6px; vertical-align: -4px; }
    .tables td.pts { font-weight: 600; }
  `,
})
export class WorldCompetitionPage extends CareerPage {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  protected readonly day = day;

  protected readonly competition = signal<WorldCompetition | null>(null);
  protected readonly league = signal<WorldLeague | null>(null);
  protected readonly table = signal<Row<StandingRow>[]>([]);

  /**
   * The four facts a league table is worth summarising by: who leads it, who scores most, who
   * concedes fewest, and how many goals a match of it has. All of it is in the table already.
   */
  /** The views that are taller than the screen, so the screen grows for them. */
  protected readonly bracketView = computed(() => this.view() === 'bracket' || this.view() === 'cont-knockout');

  protected readonly summary = computed(() => {
    const rows = this.table().filter(r => r.played > 0);
    if (rows.length === 0) return null;
    const leader = [...rows].sort((a, b) => b.points - a.points || b.goalDifference - a.goalDifference)[0];
    const attack = [...rows].sort((a, b) => b.goalsFor - a.goalsFor)[0];
    const defence = [...rows].sort((a, b) => a.goalsAgainst - b.goalsAgainst)[0];
    const played = rows.reduce((n, r) => n + r.played, 0) / 2;
    const goals = rows.reduce((n, r) => n + r.goalsFor, 0);
    return { leader, attack, defence, matches: Math.round(played), perGame: played ? (goals / played).toFixed(2) : '–' };
  });

  protected readonly allFixtures = signal<Row<Fixture>[]>([]);
  protected readonly stages = signal<Row<WorldStage>[]>([]);
  protected readonly cupRounds = signal<CupRound[]>([]);
  protected readonly contStages = signal<ContStage[]>([]);
  protected readonly edition = signal('');
  protected readonly winner = signal<string | null>(null);
  protected readonly round = signal(1);
  /** Which tournament's table is shown; '' is the season over all of them. */
  protected readonly tournament = signal('');

  /** What the division is called as a whole: "Moldovan Liga 1", not one of its groups. */
  protected readonly divisionName = signal('');

  /** The parts of the season that have a table of their own, and which one is shown. */
  protected readonly phases = signal<LeaguePhase[]>([]);
  protected readonly phase = signal('');

  /**
   * The places of the table on screen: a group's own marks when one group is shown (Liga 1's
   * Relegation Group sends its 8th down), and the league's when its own table is.
   */
  protected readonly shownMarks = computed(() => {
    // Each mark already names the table that settles it (CareerGame.TablePlaces): Europe on the
    // championship group, the relegation group's own promotion on that group, and the split
    // itself on the phase before them. So the table on screen shows the marks that name it, and
    // nothing here needs to know which group decides what.
    const shown = this.phases().find(p => p.name === this.phase());
    const group = this.phases().length > 1 ? (shown?.phase ?? null) : null;
    return this.places().filter(m => (m.group ?? null) === group);
  });

  protected readonly hasGroups = computed(() => this.table().some(r => r.group));

  /** A split season's parts are read one at a time: the regular phase has no name in a fixture. */
  protected async pickPhase(p: LeaguePhase) {
    this.phase.set(p.name);
    const id = this.id;
    if (!id) return;
    const table = await this.api.worldTable(id, p.phase ?? undefined, this.asked, p.phase === null, p.competitionId);
    this.table.set(table.table.map((r, key) => ({ ...r, key })));
  }

  /** The tabs depend on what kind of competition it is, so they are set when it loads. */
  protected override tabs: string[] = ['Schedule'];
  private readonly views = signal<string[]>(['stages']);

  private get id() {
    return this.route.snapshot.queryParamMap.get('id') ?? '';
  }

  /**
   * The same screen is reached from two places, and it stays where it was reached from: opened
   * from the Competition section it lives at /competition/other and goes back to your own
   * competition, opened from the World at /world/competition and back to the world. Before this
   * every competition of your own country opened on the World screen, which moved the rail out
   * from under you for a league played down the road from your club.
   */
  protected get fromCompetition() {
    return this.router.url.startsWith('/competition');
  }

  private get here() {
    return this.fromCompetition ? '/competition/other' : '/world/competition';
  }

  /** The competition on screen, so a change of the address (another competition, or Back) loads the new one. */
  private shownId = '';

  constructor() {
    super();
    this.route.queryParamMap.pipe(takeUntilDestroyed()).subscribe(params => {
      const id = params.get('id') ?? '';
      if (this.shownId === '' || id === this.shownId) return;
      this.reset();
      void this.notify.guard(() => this.load());
    });
  }

  /** Everything of the last competition cleared, so none of it shows on the next one while it loads. */
  private reset() {
    this.league.set(null);
    this.table.set([]);
    this.allFixtures.set([]);
    this.cupRounds.set([]);
    this.contStages.set([]);
    this.countries.set([]);
    this.places.set([]);
    this.edition.set('');
    this.winner.set(null);
    this.tournament.set('');
    this.round.set(1);
    this.tab.set(0);
  }

  // ---- the competitions of the same country ----

  /** Every competition of the world, read once: where the competitions beside this one come from. */
  private world: WorldCompetition[] | null = null;

  /**
   * The competitions beside this one, to move between without going back to the world: a
   * country's leagues from the top down and then its cups, or a confederation's own competitions.
   */
  protected readonly family = signal<WorldCompetition[]>([]);
  private readonly host = inject(ElementRef<HTMLElement>);

  /** Whether this is the competition your own club plays, which the row marks. */
  protected isYours(c: WorldCompetition) {
    const mine = this.state.info()?.competitionId ?? null;
    return mine !== null && c.competitionId === mine;
  }

  private async loadFamily(c: WorldCompetition) {
    this.world ??= (await this.api.world()).competitions;
    this.family.set(sameScope(this.world, c));
    // the row scrolls sideways, so the competition on screen is brought into it
    // (the row alone: scrollIntoView would move the whole screen sideways with it)
    setTimeout(() => {
      const row = (this.host.nativeElement as HTMLElement).querySelector<HTMLElement>('.family');
      const on = row?.querySelector<HTMLElement>('.on');
      if (!row || !on) return;
      const r = row.getBoundingClientRect();
      const o = on.getBoundingClientRect();
      row.scrollLeft += o.left - r.left - (r.width - o.width) / 2;
    });
  }

  protected switchTo(id: string) {
    if (id === this.shownId) return;
    void this.router.navigate([this.here], { queryParams: { id }, replaceUrl: true });
  }

  // ---- a continental competition seen by one country's clubs ----

  protected readonly countries = signal<ContCountry[]>([]);
  /** The nation whose clubs alone are shown; null for everybody. Kept when moving to another competition. */
  protected readonly country = signal<number | null>(null);

  private readonly countryClubs = computed(() => {
    const id = this.country();
    return id === null ? null : new Set(this.countries().find(c => c.nationId === id)?.clubs ?? []);
  });

  protected readonly countryName = computed(() => this.countries().find(c => c.nationId === this.country())?.name ?? '');

  /** What the filter leaves: their matches, and the groups they are in or their rows picked out of one big table. */
  protected readonly filterNote = computed(() => {
    const stages = this.tableStages();
    if (stages.length === 0) return 'only their matches';
    return stages.some(s => new Set(s.table.map(r => r.group)).size > 1)
      ? 'only their matches, and the groups they are in'
      : 'only their matches; their clubs are picked out in the table';
  });

  protected pickCountry(value: string) {
    this.country.set(value === '' ? null : Number(value));
  }

  /** Whether a club is one of the chosen country's; never when no country is chosen. */
  protected picked(club: number) {
    return this.countryClubs()?.has(club) ?? false;
  }

  /** The stages as the screen shows them: with a country chosen, only the matches its clubs play. */
  private readonly shownStages = computed(() => {
    const clubs = this.countryClubs();
    if (clubs === null) return this.contStages();
    return this.contStages().map(s => ({ ...s, matches: s.matches.filter(m => clubs.has(m.homeId) || clubs.has(m.awayId)) }));
  });

  /** The seasons the career has, newest first; the one being read is `season`. */
  protected readonly seasons = signal<number[]>([]);
  protected readonly season = signal<number | null>(null);

  /** 2026 is the 2026/27 season, as the rest of the career writes it. */
  protected label(year: number) {
    return `${year}/${String((year + 1) % 100).padStart(2, '0')}`;
  }

  /**
   * The season the screen is reading, always said out loud. It used to send nothing for the
   * newest season, letting the server pick "now" — but the newest season on the list is not
   * always the one being played, so the heading said one year and the table showed another.
   */
  private get asked() {
    return this.season() ?? undefined;
  }

  protected async pickSeason(year: number) {
    this.season.set(year);
    this.tab.set(0);
    await this.notify.guard(() => this.load());
  }

  protected override async load() {
    const id = this.id;
    if (!id) return;
    const years = await this.api.seasons();
    this.seasons.set(years);
    if (this.season() === null || !years.includes(this.season()!)) this.season.set(years[0] ?? null);
    const view = await this.api.worldCompetition(id);
    this.shownId = id;
    this.competition.set(view.competition);
    await this.loadFamily(view.competition);
    this.stages.set(view.stages.map((s, key) => ({ ...s, key })));

    if (view.competition.kind === 'league') {
      const [parts, family] = await Promise.all([this.api.worldPhases(id, this.asked), this.api.worldFamily(id)]);
      this.phases.set(parts);
      this.divisionName.set(family.name);
      // a split season opens on the part being played now, which is the last one laid out
      const open = parts.length > 1 ? parts[parts.length - 1] : parts[0];
      this.phase.set(open?.name ?? '');
      const [table, fixtures] = await Promise.all([
        this.api.worldTable(id, open?.phase ?? (this.tournament() || undefined), this.asked,
          parts.length > 1 && open?.phase === null, parts.length > 1 ? open?.competitionId : undefined),
        this.api.worldLeagueFixtures(id, undefined, this.asked),
      ]);
      this.league.set(table.league);
      this.table.set(table.table.map((r, key) => ({ ...r, key })));
      this.allFixtures.set(fixtures.fixtures.map((f, key) => ({ ...f, key })));
      this.places.set(table.places ?? []);
      this.setTabs(['Table', 'Results', 'Schedule'], ['table', 'results', 'schedule']);
      // open on the round being played, not the first of the season
      const next = fixtures.fixtures.find(f => f.homeGoals === null);
      const last = [...fixtures.fixtures].reverse().find(f => f.homeGoals !== null);
      this.round.set(next?.round ?? last?.round ?? 1);
      return;
    }

    // a play-off is a knockout like any other — its rounds and ties are kept the same way — so
    // it is read the same way. Without this it showed its schedule and no football at all.
    if (view.competition.kind === 'cup' || view.competition.kind === 'super_cup'
        || view.competition.kind === 'playoff') {
      const cup = await this.api.worldCup(id, this.asked);
      this.cupRounds.set(cup?.rounds ?? []);
      this.winner.set(cup?.winner ?? null);
      this.setTabs(['Rounds', 'Bracket', 'Schedule'], ['cup-rounds', 'bracket', 'stages']);
      return;
    }

    // a national-team competition is kept exactly as a continental one is — a country is a club
    // row and its matches are the same table — so it is read the same way. Without this the
    // Nations League and the qualifying groups showed a schedule and no football at all.
    if (view.competition.kind === 'continental' || view.competition.kind === 'national_team') {
      const cont = await this.api.worldContinental(id, this.asked);
      this.contStages.set(cont?.stages ?? []);
      this.countries.set(cont?.countries ?? []);
      // a country chosen on another competition stays chosen here if its clubs play in this one too
      if (!this.countries().some(c => c.nationId === this.country())) this.country.set(null);
      this.edition.set(cont ? ` · ${cont.edition}` : '');
      this.winner.set(cont?.winner ?? null);
      // a competition with groups or a league phase opens on them; a pure knockout on its bracket
      const tabs = this.tableStages().length > 0
        ? ['Tables', 'Knockout', 'Results', 'Schedule']
        : ['Knockout', 'Tables', 'Results', 'Schedule'];
      const views = this.tableStages().length > 0
        ? ['cont-tables', 'cont-knockout', 'cont-results', 'stages']
        : ['cont-knockout', 'cont-tables', 'cont-results', 'stages'];
      this.setTabs(tabs, views);
      return;
    }

    // anything else: its schedule, which is all the files describe
    this.setTabs(['Schedule'], ['stages']);
  }

  private setTabs(tabs: string[], views: string[]) {
    this.tabs = tabs;
    this.views.set(views);
    if (this.tab() >= tabs.length) this.tab.set(0);
  }

  protected readonly view = computed(() => {
    const views = this.views();
    return views[Math.min(this.tab(), views.length - 1)];
  });

  protected readonly subtitle = computed(() => {
    const c = this.competition();
    if (!c) return '';
    const l = this.league();
    return l && l.level ? ` · tier ${l.level}` : c.kind === 'league' ? '' : ` · ${c.kind.replace('_', ' ')}`;
  });

  /** The tournaments this league is made of, if it is played in tournaments. */
  protected readonly tournaments = computed(() => this.league()?.tournaments ?? []);

  /**
   * Who won what the table is showing: the tournament's own champion, or, on the season's table,
   * the club a season-long play-off crowned. Blank until its play-off has been played.
   */
  protected readonly champion = computed(() => {
    const wanted = this.tournament();
    const found = (this.league()?.champions ?? []).find(c => (c.tournament ?? '') === wanted);
    return found?.club ?? '';
  });

  protected async pickTournament(name: string) {
    this.tournament.set(name);
    const id = this.id;
    if (!id) return;
    const table = await this.api.worldTable(id, name || undefined, this.asked);
    this.table.set(table.table.map((r, key) => ({ ...r, key })));
  }

  protected back() {
    void this.router.navigateByUrl(this.fromCompetition ? '/competition' : '/world');
  }

  protected stepRound(step: number) {
    this.round.update(r => Math.max(1, Math.min(this.league()?.rounds ?? 1, r + step)));
  }

  protected readonly roundFixtures = computed(() => this.allFixtures().filter(f => f.round === this.round()));
  protected readonly roundDate = computed(() => this.roundFixtures()[0]?.date ?? '');

  /** Every tie of the cup, newest round first, as a flat list. */
  /** Every match of the cup, a tie over two legs written as its two matches. */
  protected readonly cupTies = computed(() => cupLegs(this.cupRounds()));

  /** The cup as the bracket draws it (fl-bracket does the drawing for cups and continents alike). */
  protected readonly cupBracket = computed(() => cupBracket(this.cupRounds(), this.state.info()?.clubId ?? null));

  /** The same for a continental knockout, whose ties come as the matches of a stage. */
  protected readonly contBracket = computed<BracketRound[]>(() => {
    const yours = this.state.info()?.clubId ?? null;
    return this.knockoutStages().map(s => ({
      id: s.id,
      name: s.name,
      date: s.from,
      ties: this.tiesOf(s).map(t => ({
        key: t.tie,
        home: { name: t.home, clubId: t.homeId, through: t.homeThrough },
        away: { name: t.away, clubId: t.awayId, through: t.awayThrough },
        score: t.score,
        note: t.note,
        played: t.score !== 'to play',
        ours: yours !== null && (t.homeId === yours || t.awayId === yours),
      })),
    }));
  });

  /** The stages that make a table: groups, and the Swiss-model league phase. */
  protected readonly tableStages = computed(() =>
    this.contStages().filter(s => s.table.length > 0));

  protected readonly knockoutStages = computed(() =>
    this.shownStages().filter(s => (s.kind === 'knockout' || s.kind === 'final') && s.matches.length > 0));

  /**
   * A stage's tables, group by group. With a country chosen, only the groups its clubs are in; a
   * stage that is one table (a league phase) stays whole, with their rows picked out.
   */
  protected groupsOf(stage: ContStage) {
    const groups = [...new Set(stage.table.map(r => r.group))].sort((a, b) => a - b);
    const clubs = this.countryClubs();
    return groups
      .map(group => ({ group, rows: stage.table.filter(r => r.group === group) as ContStanding[] }))
      .filter(g => clubs === null || groups.length === 1 || g.rows.some(r => clubs.has(r.clubId)));
  }

  /** A, B, C … for a group number; nothing for a stage that is one table. */
  protected letter(group: number) {
    return group > 0 ? String.fromCharCode(64 + group) : '';
  }

  /** A stage's ties, both legs folded into one line with the aggregate. */
  protected tiesOf(stage: ContStage) {
    const ties = [...new Set(stage.matches.map(m => m.tie))].sort((a, b) => a - b);
    return ties.map(tie => {
      const legs = stage.matches.filter(m => m.tie === tie).sort((a, b) => a.leg - b.leg);
      const first = legs[0];
      const forHome = this.aggregate(legs, first.homeId);
      const forAway = this.aggregate(legs, first.awayId);
      const played = legs.every(m => m.homeGoals !== null);
      return {
        tie,
        home: first.home,
        homeId: first.homeId,
        away: first.away,
        awayId: first.awayId,
        score: played ? `${forHome}–${forAway}` : 'to play',
        note: first.decidedBy ? `on ${first.decidedBy}` : legs.length > 1 ? 'over two legs' : '',
        homeThrough: first.winnerId === first.homeId,
        awayThrough: first.winnerId === first.awayId,
      };
    });
  }

  private aggregate(legs: ContMatch[], club: number) {
    return legs.reduce((n, m) => n + (m.homeId === club ? (m.homeGoals ?? 0) : (m.awayGoals ?? 0)), 0);
  }

  protected readonly rowKey = (r: { key: number }) => r.key;

  /** What each place of the table leads to: Europe, promotion, the play-offs, relegation, a group. */
  protected readonly places = signal<PlaceMark[]>([]);

  protected readonly fixtureColumns: Column<Row<Fixture>>[] = [
    { label: 'Home', value: f => f.home, width: '2fr', align: 'end', crest: f => ({ kind: 'clubs', id: f.homeId, name: f.home }) },
    { label: '', value: f => (f.homeGoals === null ? 'v' : `${f.homeGoals}–${f.awayGoals}`), width: '72px', align: 'center', kind: 'strong' },
    { label: 'Away', value: f => f.away, width: '2fr', crest: f => ({ kind: 'clubs', id: f.awayId, name: f.away }) },
    { label: 'Date', value: f => day(f.date), width: '1.6fr', kind: 'muted' },
  ];

  protected readonly scheduleColumns: Column<Row<Fixture>>[] = [
    { label: 'Round', value: f => f.round, width: '72px', align: 'center', kind: 'muted' },
    { label: 'Date', value: f => day(f.date), width: '1.6fr', kind: 'muted' },
    { label: 'Home', value: f => f.home, width: '2fr', align: 'end', crest: f => ({ kind: 'clubs', id: f.homeId, name: f.home }) },
    { label: '', value: f => (f.homeGoals === null ? 'v' : `${f.homeGoals}–${f.awayGoals}`), width: '72px', align: 'center', kind: 'strong' },
    { label: 'Away', value: f => f.away, width: '2fr', crest: f => ({ kind: 'clubs', id: f.awayId, name: f.away }) },
  ];

  /**
   * Every match of every stage, oldest first: the competition as a plain list of results. A second
   * leg carries the tie over both legs with it, written as that match's home and away.
   */
  protected readonly contResults = computed(() =>
    this.shownStages()
      .flatMap(s => s.matches.map(m => ({
        ...m,
        stage: s.name,
        aggregate: m.leg !== 2 ? '' : this.aggregateOf(s, m),
      })))
      .sort((a, b) => a.date.localeCompare(b.date) || a.stage.localeCompare(b.stage))
      .map((m, key) => ({ ...m, key })));

  /** The match as it finished, and then in one bracket the tie so far and any shoot-out. */
  protected contScore(m: ContMatch & { aggregate: string }) {
    if (m.homeGoals === null) return '–';
    const settled = [m.aggregate, pens(m).replace(/[()]/g, '')].filter(Boolean).join(', ');
    return settled ? `${m.homeGoals}–${m.awayGoals} (${settled})` : `${m.homeGoals}–${m.awayGoals}`;
  }

  /** The tie so far, from the second leg's point of view: its home club was away in the first. */
  private aggregateOf(stage: ContStage, second: ContMatch): string {
    const first = stage.matches.find(m => m.leg === 1 && m.tie === second.tie && m.group === second.group);
    if (!first || first.homeGoals === null || second.homeGoals === null) return '';
    return `${(second.homeGoals ?? 0) + (first.awayGoals ?? 0)}–${(second.awayGoals ?? 0) + (first.homeGoals ?? 0)}`;
  }

  protected readonly contColumns: Column<Row<ContMatch & { stage: string; aggregate: string }>>[] = [
    { label: 'Stage', value: m => m.stage, width: '1.8fr', kind: 'muted' },
    { label: 'Date', value: m => day(m.date), width: '1.4fr', kind: 'muted' },
    { label: 'Home', value: m => m.home, width: '2fr', align: 'end', crest: m => ({ kind: 'clubs', id: m.homeId, name: m.home }) },
    {
      label: '', width: '170px', align: 'center', kind: 'strong',
      // the match's own score, then the tie over both legs in brackets
      value: m => this.contScore(m),
    },
    { label: 'Away', value: m => m.away, width: '2fr', crest: m => ({ kind: 'clubs', id: m.awayId, name: m.away }) },
    { label: 'Decided', value: m => m.decidedBy ?? '', width: '1fr', kind: 'muted' },
  ];

  protected readonly tieColumns: Column<CupLeg>[] = [
    { label: 'Round', value: legRound, width: '2fr', kind: 'muted' },
    { label: 'Date', value: t => day(t.date), width: '1.4fr', kind: 'muted' },
    { label: 'Home', value: t => t.home, width: '2fr', align: 'end', crest: t => ({ kind: 'clubs', id: t.homeId, name: t.home }) },
    // the match's own score, then the tie over both legs in brackets
    { label: '', value: legScore, width: '170px', align: 'center', kind: 'strong' },
    { label: 'Away', value: t => t.away ?? '—', width: '2fr', crest: t => ({ kind: 'clubs', id: t.awayId, name: t.away ?? '' }) },
    { label: 'Through', value: t => t.through, width: '1.6fr' },
    { label: 'Decided', value: t => t.decidedBy ?? '', width: '1fr', kind: 'muted' },
  ];

  protected readonly stageColumns: Column<Row<WorldStage>>[] = [
    { label: 'Round', value: s => s.name, width: '2fr' },
    { label: 'Date', value: s => day(s.date), width: '1.6fr' },
    { label: 'Second leg', value: s => day(s.endDate), width: '1.6fr', kind: 'muted' },
    {
      label: 'State', width: '1fr', kind: 'muted',
      value: s => (s.state === 'underway' ? 'playing' : s.state === 'upcoming' ? 'to come' : 'played'),
    },
  ];
}
