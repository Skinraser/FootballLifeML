import { Component, computed, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { Router } from '@angular/router';
import { Crest } from '@ui/shared/crest';
import { Column, DataList } from '@ui/shared/data-list';
import { sameScope } from '../core/competition-order';
import { CupLeg, cupLegs, legRound, legScore } from '../core/cup-legs';
import { day, score } from '../core/format';
import {
  Award, CupRound, CupTie, Fixture, LeaderRow, LeaguePhase, MyCompetition, PlaceMark, SeasonOutcomeRow, SeasonOutcomeView,
  StandingRow, WorldCompetition,
} from '../core/models';
import { Bracket, cupBracket } from '../shared/bracket';
import { CareerPage } from '../shared/career-page';
import { Standings } from '../shared/standings';
import { TabBar } from '../shared/tab-bar';

type TieRow = CupLeg;

/**
 * Every competition your club is in: the league with its table, results, players and awards, and
 * each cup drawn out as a bracket. A European campaign is handed to the World screen, which
 * already knows how to show a group stage next to a knockout.
 */
@Component({
  selector: 'fl-competition',
  imports: [MatButtonModule, Bracket, Crest, DataList, Standings, TabBar],
  template: `
    <div class="screen competition" [class.tall]="bracketTab()">
      <!-- which competition this is, and where it stands -->
      <!-- which competition this is, and the four facts it is worth summarising by -->
      <header class="comp-banner" [class.cup]="isCup()">
        <div class="top">
          <fl-crest [kind]="badgeKind()" [id]="badgeId()" [name]="title()" style="--crest-size: 46px" />
          <div class="name">
            <span class="eyebrow">{{ countryName() }}{{ isCup() ? ' · cup' : ' · league' }} · {{ seasonName() }}</span>
            <h1>{{ title() }}</h1>
          </div>
          <span class="spacer"></span>
          @if (cupWinner(); as w) { <span class="won-tag">{{ w }} won it</span> }
          @else if (yourRow(); as mine) {
            <span class="won-tag plain">You · {{ mine.position }}{{ suffix(mine.position) }} of {{ table().length }}</span>
          }
        </div>

        @if (isCup()) {
          @if (cupFacts(); as f) {
            <div class="facts">
              <div><span>Holders</span><b class="words">{{ f.holders }}</b></div>
              <div><span>Clubs left</span><b>{{ f.left }}</b><small>of {{ f.entered }} that entered</small></div>
              <div><span>Your path</span><b class="words">{{ f.path || 'Not in it' }}</b><small>{{ f.wins }} {{ f.wins === 1 ? 'win' : 'wins' }}</small></div>
              <div><span>{{ f.nextLabel }}</span><b class="words">{{ f.nextRound }}</b><small>{{ f.nextDate }}</small></div>
            </div>
          }
        } @else if (summary(); as sum) {
          <div class="facts">
            <div><span>Leader</span><b class="words">{{ sum.leader.club }}</b><small>{{ sum.leader.points }} pts from {{ sum.leader.played }}</small></div>
            <div><span>Best attack</span><b class="words">{{ sum.attack.club }}</b><small>{{ sum.attack.goalsFor }} scored</small></div>
            <div><span>Best defence</span><b class="words">{{ sum.defence.club }}</b><small>{{ sum.defence.goalsAgainst }} conceded</small></div>
            <div><span>Goals per game</span><b>{{ sum.perGame }}</b><small>{{ sum.matches }} matches played</small></div>
          </div>
        }
      </header>

      <!-- the picker and the tabs are one row: .screen is a two-row grid -->
      <div class="heading">
        @if (seasons().length > 1) {
          <div class="picker seasons">
            <span class="label">Season</span>
            @for (y of seasons(); track y) {
              <button class="pick season" [class.on]="y === season()" (click)="pickSeason(y)">{{ label(y) }}</button>
            }
          </div>
        }
        <!-- your own stay first and keep the row to themselves, so which is yours is plain -->
        @if (competitions().length > 1 || elsewhere().length > 0) {
          <div class="picker">
            @for (c of competitions(); track c.id) {
              <button class="pick" [class.on]="c.id === picked()" (click)="pickCompetition(c)">
                <fl-crest [kind]="c.badgeKind" [id]="c.badgeId" [name]="c.name" />{{ c.name }}
              </button>
            }
          </div>
        }
        <!-- the rest of the country's football: a row of its own, scrolled rather than wrapped,
             since a country runs to a dozen competitions and more -->
        @if (elsewhere().length > 0) {
          <nav class="picker others" [attr.aria-label]="'The rest of ' + countryName()">
            <span class="label">{{ countryName() }}</span>
            @for (c of elsewhere(); track c.id) {
              <button class="pick other" (click)="openElsewhere(c)">
                <fl-crest [kind]="c.badgeKind" [id]="c.badgeId" [name]="c.name" />{{ c.name }}
              </button>
            }
          </nav>
        }
        <fl-tab-bar [tabs]="viewTabs()" [selected]="tab()" (pick)="selectTab($event)" />
      </div>
      <section class="panel">
        @if (isCup()) {
          <div class="panel-head">
            <h2 class="title">{{ cupName() }}<span class="sub">{{ seasonName() }}</span></h2>
            <span class="spacer"></span>
            @if (cupWinner(); as w) { <span class="won">{{ w }} won it</span> }
          </div>
          @if (tab() === 0) {
            <fl-bracket [rounds]="bracketRounds()" [scrolls]="false" />
          } @else {
            <app-data-list [items]="cupTies()" [columns]="tieColumns" [idOf]="tieKey"
                           emptyText="This cup has not been drawn yet; its first round comes later in the season." />
          }
        } @else {
        @switch (tab()) {
          @case (0) {
            <div class="panel-head"><h2 class="title">{{ leagueName() }}<span class="sub">{{ seasonName() }}</span></h2></div>
            <!-- a season that splits has a table for each part, and only each part means anything -->
            @if (phases().length > 1) {
              <div class="picker">
                @for (p of phases(); track p.name) {
                  <button class="pick" [class.on]="phase() === p.name" (click)="pickPhase(p)">
                    {{ p.name }}<span class="count">{{ p.clubs }}</span>
                  </button>
                }
              </div>
            }
            <fl-standings [rows]="table()" [marks]="looking() ? [] : shownMarks()" [grouped]="phases().length <= 1 && hasGroups()" />
          }
          @case (1) {
            <div class="panel-head">
              <h2 class="title">Round {{ round() }}<span class="sub">{{ day(roundFixtures()[0]?.date) }}</span></h2>
              <span class="spacer"></span>
              <button matButton (click)="step(-1)" [disabled]="round() <= 1">Previous</button>
              <button matButton (click)="step(1)" [disabled]="round() >= rounds()">Next</button>
            </div>
            <app-data-list [items]="roundFixtures()" [columns]="fixtureColumns" [idOf]="fixtureId" [flagged]="noFlag" />
          }
          @case (2) {
            <div class="panel-head"><h2 class="title">Players</h2><span class="spacer"></span>
              @for (o of orders; track o.key) {
                <button matButton [class.on]="order() === o.key" (click)="order.set(o.key)">{{ o.label }}</button>
              }
            </div>
            <app-data-list [items]="players()" [columns]="playerColumns" [idOf]="scorerId" emptyText="No matches played yet." />
          }
          @case (4) {
            <div class="panel-head"><h2 class="title">How it ended<span class="sub">{{ seasonName() }}</span></h2></div>
            @if (!outcome().finished) {
              <p class="empty">The season isn't settled yet — this fills in once the last match is played.</p>
            } @else {
              <div class="outcome">
                @for (group of outcomeGroups(); track group.kind) {
                  <section class="part" [class]="group.kind">
                    <h3>{{ group.title }}</h3>
                    @for (r of group.rows; track r.clubId + r.label) {
                      <div class="line">
                        @if (r.position !== null) { <span class="pos">{{ r.position }}</span> }
                        <fl-crest kind="clubs" [id]="r.clubId" [name]="r.club" />
                        <b>{{ r.club }}</b>
                        <span class="what">{{ r.label }}@if (r.detail) { <i>{{ r.detail }}</i> }</span>
                      </div>
                    }
                  </section>
                }
              </div>
            }
          }
          @case (3) {
            <div class="panel-head"><h2 class="title">Awards</h2></div>
            <app-data-list [items]="awards()" [columns]="awardColumns" [idOf]="awardId" emptyText="Player of the month comes on the 1st; the season's awards at its end." />
          }
        }
        }
      </section>
    </div>
  `,
  styles: `
    /* a grid item is as wide as its content unless it is told otherwise, so without this a wide
       bracket pushes the panel out of the screen instead of scrolling inside it */
    section.panel { min-width: 0; }

    .competition { grid-template-rows: auto auto 1fr; }

    /* the bracket tab: the screen is as tall as the bracket, and .content is what scrolls */
    .competition.tall { height: auto; min-height: 100%; grid-template-rows: auto auto auto; }
    .competition.tall section.panel { overflow: visible; }

    .comp-banner { padding: 16px 20px; border: 1px solid #3a2a5e; background: #1e1238; }
    .comp-banner.cup { border-color: #5a4a16; background: #221a0c; }
    .comp-banner .top { display: flex; align-items: center; gap: 14px; }
    .comp-banner .spacer { flex: 1; }
    .comp-banner .eyebrow { font: 600 9.5px 'Barlow', sans-serif; text-transform: uppercase; letter-spacing: .12em; color: var(--muted); }
    .comp-banner h1 { margin: 1px 0 0; font: 900 34px/1 var(--heading); font-style: normal; text-transform: uppercase; }
    .comp-banner .won-tag { padding: 4px 11px; background: var(--accent); color: var(--accent-ink);
      font: 700 10.5px 'Barlow', sans-serif; text-transform: uppercase; letter-spacing: .08em; white-space: nowrap; }
    .comp-banner .won-tag.plain { background: rgba(0, 0, 0, .3); color: var(--muted); }

    .comp-banner .facts { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 9px; margin-top: 11px; }
    .comp-banner .facts > div { padding: 12px 16px; border: 1px solid #3a2a5e; background: #1a1238; }
    .comp-banner .facts span { display: block; font: 600 9px 'Barlow', sans-serif; text-transform: uppercase;
      letter-spacing: .12em; color: var(--faint); }
    .comp-banner .facts b { display: block; margin-top: 6px; font: 800 18px 'Barlow', sans-serif; font-style: normal;
      white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .comp-banner .facts small { display: block; margin-top: 2px; font-size: 12px; color: var(--faint);
      white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }

    .spacer { flex: 1; }
    .on { color: var(--accent); background: var(--accent-soft); }
    .won { margin-right: 12px; font-size: 12px; color: var(--accent); }
    .picker { display: flex; flex-wrap: wrap; align-items: center; gap: 8px; padding: 0 12px 8px; }
    .picker.seasons { padding-bottom: 6px; }
    .picker .label { font-size: 11px; text-transform: uppercase; letter-spacing: .07em; opacity: .55; margin-right: 2px; }
    .pick.season { padding: 4px 10px; font-size: 12px; }
    /* how many clubs the part has, which is the thing that tells the parts apart at a glance */
    .pick .count { margin-left: 7px; font-size: 11px; font-variant-numeric: tabular-nums; opacity: .55; }
    .empty { padding: 24px; opacity: .7; }
    .outcome { display: flex; flex-wrap: wrap; gap: 16px; padding: 12px; align-content: start; overflow: auto; }
    .part { flex: 1 1 320px; min-width: 300px; }
    .part h3 {
      margin: 0 0 8px; font-size: 11px; text-transform: uppercase; letter-spacing: .07em; font-weight: 600; opacity: .7;
      padding-bottom: 6px; border-bottom: 1px solid var(--line);
    }
    .part.champion h3 { color: #fbbf24; }
    .part.promotion h3 { color: #34d399; }
    .part.relegation h3 { color: #f87171; }
    .part.continental h3 { color: var(--accent); }
    .line { display: flex; align-items: center; gap: 8px; padding: 5px 2px; font-size: 13px; }
    .line .pos { width: 22px; text-align: right; font-variant-numeric: tabular-nums; opacity: .5; font-size: 12px; }
    .line fl-crest { --crest-size: 20px; }
    .line b { font-weight: 600; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .line .what { margin-left: auto; text-align: right; font-size: 12px; opacity: .75; }
    .line .what i { display: block; font-style: normal; font-size: 11px; opacity: .6; }
    .pick {
      display: flex; align-items: center; gap: 8px; padding: 6px 12px; border-radius: 999px; cursor: pointer;
      font: inherit; font-size: 13px; color: inherit; background: var(--panel-2, rgba(255, 255, 255, 0.04));
      border: 1px solid rgba(255, 255, 255, 0.08);
    }
    .pick fl-crest { --crest-size: 20px; }
    .pick.on { color: var(--accent); border-color: var(--accent); background: var(--accent-soft); font-weight: 600; }
    /* the competitions you are not in: there to be looked at, so they sit back a little */
    .picker.others { flex-wrap: nowrap; overflow-x: auto; scrollbar-width: thin; padding-bottom: 10px; }
    .picker.others .label { position: sticky; left: 0; }
    .pick.other { flex: none; background: none; opacity: .62; }
    .pick.other:hover { opacity: 1; }
  `,
})
export class CompetitionPage extends CareerPage {
  private readonly router = inject(Router);
  private static readonly LeagueTabs = ['Table', 'Results', 'Players', 'Awards', 'Outcome'];
  private static readonly CupTabs = ['Bracket', 'Results'];
  protected override tabs: string[] = CompetitionPage.LeagueTabs;
  /** What the tab bar draws: a cup has a bracket and its rounds, a league its table and the rest. */
  protected readonly viewTabs = computed(() => (this.isCup() ? CompetitionPage.CupTabs : CompetitionPage.LeagueTabs));

  /** The seasons the career has, newest first; the one being read is `season`. */
  protected readonly seasons = signal<number[]>([]);
  protected readonly season = signal<number | null>(null);
  protected readonly competitions = signal<MyCompetition[]>([]);

  /**
   * The rest of the football played in the country you manage in: every other league and cup of
   * it, in the order the World screen lists a country (competition-order). They are here to be
   * looked at rather than played, so picking one opens it on the World screen, which already
   * draws any league's table and any cup's bracket.
   */
  protected readonly elsewhere = signal<WorldCompetition[]>([]);
  protected readonly countryName = signal('');

  /** Every competition in the world, read once: where the country's own are picked out of. */
  private world: WorldCompetition[] | null = null;

  /** 2026 is the 2026/27 season, as the rest of the career writes it. */
  protected label(year: number) {
    return `${year}/${String((year + 1) % 100).padStart(2, '0')}`;
  }

  /** The season on the screen, which is not the one being played once you look back. */
  protected readonly seasonName = computed(() =>
    this.season() === null ? (this.state.info()?.season ?? '') : this.label(this.season()!));

  /** The league of the season being read: your club may have been in another one then. */
  protected readonly leagueName = computed(() =>
    this.competitions().find(c => c.id === this.picked())?.name ?? this.state.info()?.competition ?? '');

  protected readonly outcome = signal<SeasonOutcomeView>({ finished: false, rows: [] });

  /** The parts of the season that have a table of their own, and which one is shown. */
  protected readonly phases = signal<LeaguePhase[]>([]);
  protected readonly phase = signal('');

  protected async pickPhase(p: LeaguePhase) {
    this.phase.set(p.name);
    await this.notify.guard(async () =>
      this.table.set(await this.api.table(this.asked, p.phase ?? undefined, p.phase === null)));
  }

  /** The outcome in the order it reads: who won it, who went up, who went down, who is in Europe. */
  protected readonly outcomeGroups = computed(() => {
    const titles: Record<string, string> = {
      champion: 'Champions', promotion: 'Promoted', relegation: 'Relegated', continental: 'Into the confederation',
    };
    return ['champion', 'promotion', 'relegation', 'continental']
      .map(kind => ({ kind, title: titles[kind], rows: this.outcome().rows.filter((r: SeasonOutcomeRow) => r.kind === kind) }))
      .filter(g => g.rows.length > 0);
  });

  /**
   * The places of the table on screen: a group's own marks when one group is shown, and the
   * league's when its own table is.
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

  /** A season already played keeps its table, but not the marks: those are this season's rules. */
  protected readonly looking = computed(() => this.season() !== null && this.season() !== this.seasons()[0]);

  /** Null for the season being played, so the screen asks for "now" rather than a year. */
  private get asked() {
    return this.season() === this.seasons()[0] ? undefined : (this.season() ?? undefined);
  }

  protected async pickSeason(year: number) {
    this.season.set(year);
    this.tab.set(0);
    await this.notify.guard(() => this.load());
  }
  protected readonly picked = signal('');
  protected readonly isCup = computed(() => this.competitions().find(c => c.id === this.picked())?.kind === 'cup');
  /** The one view that is taller than the screen, so the screen grows for it. */
  protected readonly bracketTab = computed(() => this.isCup() && this.tab() === 0);
  protected readonly cupName = computed(() => this.competitions().find(c => c.id === this.picked())?.name ?? 'Cup');
  protected readonly cupRounds = signal<CupRound[]>([]);

  /** The cup as the bracket draws it, with your own ties picked out. */
  protected readonly bracketRounds = computed(() =>
    cupBracket(this.cupRounds(), this.state.info()?.clubId ?? null));
  protected readonly cupWinner = signal<string | null>(null);
  /** Every tie of the cup as one list, the latest round first. */
  /** Every match of the cup, the latest round first, a two-legged tie as its two matches. */
  protected readonly cupTies = computed<TieRow[]>(() => cupLegs([...this.cupRounds()].reverse()));
  protected readonly tieKey = (t: TieRow) => t.key;

  protected readonly tieColumns: Column<TieRow>[] = [
    { label: 'Round', value: legRound, width: '1.9fr', kind: 'muted' },
    { label: 'Date', value: t => day(t.date), width: '1.4fr', kind: 'muted' },
    { label: 'Home', value: t => t.home, width: '2fr', align: 'end', kind: 'strong', crest: t => ({ kind: 'clubs' as const, id: t.homeId, name: t.home }) },
    // the match's own score, then the tie over both legs in brackets
    { label: 'Score', value: legScore, width: '170px', align: 'center' },
    { label: 'Away', value: t => t.away ?? '', width: '2fr', kind: 'strong', crest: t => ({ kind: 'clubs' as const, id: t.awayId, name: t.away ?? '' }) },
    { label: 'Through', value: t => t.through, width: '1.6fr' },
    { label: 'Decided', value: t => t.decidedBy ?? '', width: '1fr', kind: 'muted' },
  ];

  protected override readonly hints = 'A Open';
  protected readonly table = signal<StandingRow[]>([]);

  /** What the banner says this competition is, and which badge belongs to it. */
  protected readonly title = computed(() => (this.isCup() ? this.cupName() : this.leagueName()));
  private readonly current = computed(() => this.competitions().find(c => c.id === this.picked()) ?? null);
  protected readonly badgeKind = computed(() => this.current()?.badgeKind ?? 'competitions');
  protected readonly badgeId = computed(() => this.current()?.badgeId ?? null);
  protected readonly leaderRow = computed(() => this.table().find(r => r.position === 1) ?? null);

  /**
   * What a league table says about itself: who leads it, who scores most, who concedes fewest,
   * and how many goals a match of it has.
   */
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

  /**
   * The same for a cup: who holds it, how many clubs are still in, who you have beaten to get
   * where you are, and when the next round is played. The rounds arrive oldest first.
   */
  protected readonly cupFacts = computed(() => {
    const rounds = this.cupRounds();
    if (rounds.length === 0) return null;
    const club = this.state.info()?.clubId ?? null;
    const entered = rounds.reduce((n, r) => n + r.entering, 0);
    const undecided = rounds.filter(r => r.ties.some(t => t.winnerId === null));
    const current = undecided[0] ?? rounds[rounds.length - 1];
    const left = undecided.length ? undecided[0].ties.filter(t => t.winnerId === null).length * 2 : 1;

    // who you have knocked out, in the order you played them
    const beaten: string[] = [];
    for (const r of rounds) {
      for (const t of r.ties) {
        if (t.winnerId !== club) continue;
        const other = t.homeId === club ? t.away : t.home;
        if (other) beaten.push(other.split(' ')[0]);
      }
    }
    const yoursLeft = rounds.some(r => r.ties.some(t => t.winnerId === null && (t.homeId === club || t.awayId === club)));

    return {
      holders: this.cupWinner() ?? 'Not won yet',
      left, entered,
      path: beaten.slice(-2).join(', '),
      wins: beaten.length,
      nextLabel: yoursLeft ? 'Your next round' : 'Next round',
      nextRound: current.name,
      nextDate: current.date ? day(current.date) : 'to be drawn',
    };
  });
  protected readonly yourRow = computed(() => this.table().find(r => r.yours) ?? null);
  protected suffix(n: number) {
    return n % 100 >= 11 && n % 100 <= 13 ? 'th' : ({ 1: 'st', 2: 'nd', 3: 'rd' } as Record<number, string>)[n % 10] ?? 'th';
  }
  protected readonly all = signal<Fixture[]>([]);
  protected readonly leaders = signal<LeaderRow[]>([]);
  protected readonly awardList = signal<Award[]>([]);
  protected readonly orders = [
    { key: 'rating', label: 'Rating' }, { key: 'goals', label: 'Goals' }, { key: 'assists', label: 'Assists' }, { key: 'cards', label: 'Cards' },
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
  protected readonly awards = computed(() => this.awardList().map((a, i) => ({ ...a, id: i })));
  protected readonly awardId = (a: { id: number }) => a.id;
  protected readonly round = signal(1);
  protected readonly day = day;
  protected readonly clubId = (r: StandingRow) => r.clubId;
  protected readonly fixtureId = (f: Fixture) => f.id;
  protected readonly scorerId = (s: LeaderRow) => s.playerId;
  protected readonly noFlag = () => false;
  protected readonly rounds = computed(() => Math.max(1, ...this.all().map(f => f.round)));
  protected readonly roundFixtures = computed(() => this.all().filter(f => f.round === this.round()));

  /** What the places of your league lead to: Europe, promotion, the play-offs, relegation, a group. */
  protected readonly places = signal<PlaceMark[]>([]);

  protected readonly fixtureColumns: Column<Fixture>[] = [
    { label: 'Home', value: f => f.home, align: 'end', kind: 'strong' },
    { label: 'Score', value: f => score(f), width: '70px', align: 'center' },
    { label: 'Away', value: f => f.away, kind: 'strong' },
    { label: '', value: f => (f.playedBy === 'fl26' ? 'FL26' : ''), width: '50px', kind: 'muted' },
  ];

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

  protected readonly awardColumns: Column<Award & { id: number }>[] = [
    { label: 'Season', value: a => a.season, width: '80px', kind: 'muted' },
    { label: 'Award', value: a => a.award, kind: 'strong' },
    { label: 'Player', value: a => a.player },
    { label: 'Club', value: a => a.club, kind: 'muted' },
    { label: '', value: a => a.value, width: '70px', align: 'end', kind: 'muted' },
  ];

  protected async load() {
    const years = await this.api.seasons();
    this.seasons.set(years);
    // the season being played until you pick another, and back to it if the one you had has gone
    if (this.season() === null || !years.includes(this.season()!)) this.season.set(years[0] ?? null);

    const mine = await this.api.myCompetitions(this.asked);
    this.competitions.set(mine);
    void this.loadCountry();
    // a competition that has gone (a cup you were knocked out of last season) falls back to the league
    if (!mine.some(c => c.id === this.picked())) this.picked.set(mine.find(c => c.kind === 'league')?.id ?? mine[0]?.id ?? '');
    if (this.isCup()) {
      await this.loadCup(this.picked());
      return;
    }
    this.setTabs(CompetitionPage.LeagueTabs);

    // the league being looked at, which is not always your own: a club can be playing a group
    // another league owns, and picking that league here reads its stages, not your own league's
    const league = Number(this.picked()) || undefined;
    const parts = await this.api.tablePhases(this.asked, league);
    this.phases.set(parts);
    // a split season opens on the part being played now, which is the last one laid out
    const open = parts.length > 1 ? parts[parts.length - 1] : parts[0];
    this.phase.set(open?.name ?? '');
    const [table, all, leaders, awards, places, outcome] = await Promise.all([
      this.api.table(this.asked, open?.phase ?? undefined, parts.length > 1 && open?.phase === null, league),
      this.api.fixtures({ all: true, season: this.asked }), this.api.leaders(),
      this.api.awards(), this.api.tablePlaces(), this.api.seasonOutcome(this.asked, league),
    ]);
    this.table.set(table);
    this.outcome.set(outcome);
    this.places.set(places);
    this.all.set(all);
    this.leaders.set(leaders);
    this.awardList.set(awards);
    // the latest round played, or the first
    const played = all.filter(f => f.homeGoals !== null);
    this.round.set(played.length ? played[played.length - 1].round : 1);
  }

  /**
   * The country's other competitions, picked out of the world by the league you are in. A league
   * the structure files don't describe has no country here, and the picker simply shows your own.
   */
  private async loadCountry() {
    const mine = this.state.info()?.competitionId ?? null;
    if (mine === null) return this.clearCountry();
    this.world ??= (await this.api.world()).competitions;
    const yours = this.world.find(w => w.competitionId === mine);
    if (!yours) return this.clearCountry();
    this.countryName.set(yours.scope);
    // the ones your club is in are already on the row, so they are not repeated
    const played = new Set(this.competitions().map(c => c.id));
    this.elsewhere.set(sameScope(this.world, yours)
      .filter(w => w.kind !== 'national_team')
      .filter(w => !played.has(w.competitionId === null ? w.id : String(w.competitionId))));
  }

  private clearCountry() {
    this.countryName.set('');
    this.elsewhere.set([]);
  }

  private async loadCup(id: string) {
    this.setTabs(CompetitionPage.CupTabs);
    const cup = await this.api.myCup(id, this.asked);
    this.cupRounds.set(cup?.rounds ?? []);
    this.cupWinner.set(cup?.winner ?? null);
  }

  /** A European campaign is drawn properly by the world's screen, which opens here in this section. */
  protected async pickCompetition(c: MyCompetition) {
    if (c.kind === 'continental') {
      await this.router.navigate(['/competition/other'], { queryParams: { id: c.id } });
      return;
    }
    this.picked.set(c.id);
    this.tab.set(0);
    await this.notify.guard(() => this.load());
  }

  /**
   * The rest of your country's football, drawn by the same screen the World uses and with the
   * same queries behind it — but inside this section, so the rail stays on Competition.
   */
  protected async openElsewhere(c: WorldCompetition) {
    await this.router.navigate(['/competition/other'], { queryParams: { id: c.id } });
  }

  /** The base class steps through these with LT / RT, so they follow what is drawn. */
  private setTabs(tabs: string[]) {
    this.tabs = tabs;
    if (this.tab() >= tabs.length) this.tab.set(0);
  }

  protected step(d: number) {
    this.round.set(Math.min(this.rounds(), Math.max(1, this.round() + d)));
  }
}
