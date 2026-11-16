import { Component, computed, inject, input, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router } from '@angular/router';
import { Crest } from '@ui/shared/crest';
import { day } from '../core/format';
import { ContMatch, ContStage, ContStanding, CupRound, NationRankingView, WorldCompetition } from '../core/models';
import { Bracket, BracketRound, cupBracket } from '../shared/bracket';
import { CareerPage } from '../shared/career-page';

/**
 * A confederation's football, read the way a country's is: everything it runs down the left —
 * the cups its clubs play for and the competitions its countries play in — whichever one you
 * pick in the middle, drawn as its own tables and bracket, and its ranking of associations
 * beside it. FIFA's own competitions are read here too; it is a body like any other.
 */
@Component({
  selector: 'fl-world-body',
  imports: [Crest, Bracket],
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

        <section class="panel runs">
          <div class="head-row"><span class="k">Club competitions</span><span class="muted">{{ clubComps().length }}</span></div>
          <div class="tiers">
            @for (c of clubComps(); track c.id) {
              <button class="tier" [class.on]="picked() === c.id" [attr.aria-pressed]="picked() === c.id" (click)="pick(c.id)">
                <fl-crest [kind]="c.badgeKind" [id]="c.badgeId" [name]="c.name" style="--crest-size: 26px" />
                <span class="what"><b>{{ c.name }}</b><small>{{ where(c) }}</small></span>
                <span class="n state" [class]="'n state ' + c.state"></span>
              </button>
            } @empty { <p class="empty-state">It runs no club competition in this save.</p> }
          </div>

          @if (nationComps().length) {
            <span class="k gap">National teams</span>
            <div class="cups">
              @for (c of nationComps(); track c.id) {
                <button class="cup" [class.on]="picked() === c.id" (click)="pick(c.id)">
                  <span class="k tiny">{{ c.kind === 'national_team' ? 'National teams' : 'Super cup' }}</span>
                  <b>{{ c.name }}</b>
                  <small>{{ where(c) }}</small>
                  <span class="go">View results ›</span>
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
              <button class="seg" role="tab" [class.on]="viewOf() === v" [attr.aria-selected]="viewOf() === v" (click)="view.set(v)">{{ v }}</button>
            }
          </div>
          @if (editions().length > 1) {
            <select class="filter" [value]="year() ?? ''" (change)="pickYear($any($event.target).value)"
                    aria-label="Which edition">
              @for (e of editions(); track e.year) {
                <option [value]="e.year" [selected]="e.year === year()">{{ e.label }}</option>
              }
            </select>
          }
          @if (countries().length > 1) {
            <select class="filter" [value]="country() ?? ''" (change)="pickCountry($any($event.target).value)"
                    aria-label="Clubs from one country">
              <option value="">every country</option>
              @for (c of countries(); track c.nationId) {
                <option [value]="c.nationId" [selected]="c.nationId === country()">{{ c.name }} ({{ c.clubs.length }})</option>
              }
            </select>
          }
        </div>

        @switch (viewOf()) {
          @case ('Tables') {
            @if (tableStages().length === 0) {
              <p class="empty-state">Its groups have not been drawn yet.</p>
            } @else {
              <div class="tables">
                @for (s of tableStages(); track s.id) {
                  @for (g of groupsOf(s); track g.key) {
                    <div class="group">
                      <h3>{{ g.continued ? '' : s.name }}@if (g.group) { <span class="when">Group {{ letter(g.group) }}</span> }</h3>
                      <table>
                        <tr><th></th><th class="club">Club</th><th>P</th><th>W</th><th>D</th><th>L</th><th>GD</th><th>Pts</th></tr>
                        @for (r of g.rows; track r.clubId) {
                          <tr [class.picked]="mine(r.clubId)">
                            <td class="pos">{{ r.position }}</td>
                            <td class="club"><fl-crest kind="clubs" [id]="r.clubId" [name]="r.club" />{{ r.club }}</td>
                            <td>{{ r.played }}</td><td>{{ r.won }}</td><td>{{ r.drawn }}</td><td>{{ r.lost }}</td>
                            <td>{{ r.goalsFor - r.goalsAgainst }}</td><td class="pts">{{ r.points }}</td>
                          </tr>
                        }
                      </table>
                    </div>
                  }
                }
              </div>
            }
          }
          @case ('Knockout') {
            <fl-bracket [rounds]="bracket()" [scrolls]="false"
                        [emptyText]="country() === null ? 'Its knockout rounds have not been reached yet.' : 'No clubs from ' + countryName() + ' in its knockout rounds.'" />
          }
          @default {
            <div class="results">
              @for (m of results(); track m.key) {
                <div class="res" [class.mine]="mine(m.homeId) || mine(m.awayId)">
                  <span class="stage">{{ m.stage }}</span>
                  <span class="when">{{ shortDay(m.date) }}</span>
                  <span class="h-side">{{ m.home }}</span>
                  <span class="n mid-score">{{ m.score }}</span>
                  <span class="a-side">{{ m.away }}</span>
                  <span class="note">{{ m.note }}</span>
                </div>
              } @empty {
                <p class="empty-state">{{ country() === null ? 'None of its stages has been played yet.' : 'No matches for clubs from ' + countryName() + ' yet.' }}</p>
              }
            </div>
          }
        }
      </section>

      <!-- how it stands, and who it ranks -->
      <div class="col">
        <section class="panel season-card">
          <div class="head-row"><span class="k">This edition</span><span class="muted">{{ current()?.state ?? '' }}</span></div>
          <div class="facts">
            <div class="box"><span class="k tiny">Stage</span><b>{{ current()?.stage ?? current()?.nextStage ?? 'not under way' }}</b></div>
            <div class="box"><span class="k tiny">Matches played</span><b class="n">{{ played() }}</b></div>
            <div class="box"><span class="k tiny">{{ winner() ? 'Winner' : 'Clubs left' }}</span><b class="n">{{ winner() ?? left() }}</b></div>
          </div>
          @if (countries().length) {
            <span class="k tiny gap">Countries in it</span>
            <div class="flags">
              @for (c of countries().slice(0, 16); track c.nationId) {
                <span class="flag" [title]="c.name + ' · ' + c.clubs.length + ' clubs'">
                  @if (c.nationId) { <fl-crest kind="nations" [id]="c.nationId" [name]="c.name" style="--crest-size: 18px" /> }
                  <small>{{ c.name }} {{ c.clubs.length }}</small>
                </span>
              }
            </div>
          }
        </section>

        <section class="panel rank-card">
          <div class="head-row"><span class="k">Its ranking of associations</span>
            @if (ranking(); as r) { <span class="muted">{{ r.name }}</span> }</div>
          @if (ranking(); as r) {
            <div class="ranks">
              @for (row of r.rows.slice(0, 12); track row.nation) {
                <div class="rank-row" [class.mine]="row.yours">
                  <span class="n i">{{ row.rank }}</span>
                  @if (row.nationId) { <fl-crest kind="nations" [id]="row.nationId" [name]="row.nation" style="--crest-size: 16px" /> }
                  <span class="nm">{{ row.nation }}</span>
                  <span class="n v">{{ row.total.toFixed(2) }}</span>
                </div>
              }
            </div>
          } @else {
            <p class="empty-state">No ranking of its own in the structure files.</p>
          }
        </section>
      </div>
    </div>
  `,
  styles: `
    .body-screen { display: grid; grid-template-columns: 380px minmax(0, 1fr) 360px; gap: 18px; height: 100%; min-height: 0; }
    .col { display: flex; flex-direction: column; gap: 18px; min-height: 0; }
    .k { font: 600 11px var(--body-font); letter-spacing: .16em; text-transform: uppercase; color: var(--muted); }
    .k.tiny { font-size: 9px; } .k.gap { display: block; margin-top: 14px; }
    .h { font: 700 36px/1 var(--heading); margin: 0; }
    .h.mid { font-size: 21px; line-height: 1.1; }
    .spacer { flex: 1; }
    .head-row { display: flex; align-items: center; gap: 10px; }
    .head-row .muted { font-size: 12px; }
    .box { padding: 12px 14px; border-radius: 12px; background: rgba(255, 255, 255, .03); border: 1px solid var(--line); }
    .box b { display: block; font: 700 16px var(--heading); margin-top: 4px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .box b.n { font-size: 22px; }

    .badge { flex: none; flex-direction: row; align-items: center; gap: 18px; }
    .badge .name { flex: 1; min-width: 0; }
    .badge .back { padding: 0; border: 0; background: none; color: var(--faint); font: inherit; font-size: 12px; cursor: pointer; }
    .badge .back:hover { color: var(--accent); }
    .badge .rank { text-align: right; }
    .badge .rank .val { font: 700 34px var(--heading); color: var(--accent); }

    .runs { flex: 1; min-height: 0; }
    .tiers { flex: 1 1 auto; display: flex; flex-direction: column; gap: 8px; margin: 12px 0; min-height: 0;
      overflow-y: auto; padding-right: 2px; }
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
    .middle .who { min-width: 0; flex: 1; }
    .middle .head-row { flex-wrap: nowrap; }
    .middle .muted { font-size: 12px; margin-top: 3px; }
    .segs { display: flex; gap: 4px; padding: 4px; border-radius: 12px; background: rgba(255, 255, 255, .04); }
    .seg { font: 600 12px var(--body-font); padding: 7px 13px; border: 0; border-radius: 9px; cursor: pointer;
      background: transparent; color: var(--muted); }
    .seg.on { background: var(--accent); color: #1A1205; }
    .filter { font: inherit; font-size: 12px; color: inherit; padding: 6px 8px; border-radius: 8px;
      border: 1px solid var(--line); background: var(--panel-2); }
    .middle fl-bracket { margin-top: 12px; }

    .tables { display: flex; flex-wrap: wrap; gap: 16px; overflow: auto; flex: 1; min-height: 0; align-content: start; margin-top: 12px; }
    .tables .group { min-width: 280px; flex: 1 1 280px; }
    .tables h3 { margin: 0 0 6px; font: 600 11px var(--body-font); text-transform: uppercase; letter-spacing: .06em; color: var(--faint); }
    .tables .when { margin-left: 8px; }
    .tables table { width: 100%; border-collapse: collapse; font-size: 13px; }
    .tables th { text-align: right; font-weight: 500; font-size: 11px; color: var(--faint); padding: 2px 6px; }
    .tables th.club, .tables td.club { text-align: left; }
    .tables td { text-align: right; padding: 4px 6px; font-variant-numeric: tabular-nums; border-top: 1px solid var(--row-line); }
    .tables td.pos { color: var(--faint); width: 24px; }
    .tables td.club { white-space: nowrap; overflow: hidden; text-overflow: ellipsis; max-width: 180px; }
    .tables td.club fl-crest { --crest-size: 18px; margin-right: 6px; vertical-align: -4px; }
    .tables td.pts { font-weight: 600; }
    .tables tr.picked td { background: var(--accent-soft); }
    .tables tr.picked td.club { color: var(--accent); font-weight: 600; }

    .results { flex: 1; min-height: 0; overflow-y: auto; display: flex; flex-direction: column; gap: 3px; margin-top: 12px; }
    .res { display: grid; grid-template-columns: 150px 74px minmax(0, 1fr) 72px minmax(0, 1fr) 100px; gap: 10px;
      align-items: center; padding: 7px 10px; border-radius: 9px; font-size: 13px; }
    .res:nth-child(even) { background: rgba(255, 255, 255, .02); }
    .res.mine { background: var(--accent-soft); }
    .res .stage, .res .when, .res .note { font-size: 11px; color: var(--faint); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .res .h-side { text-align: right; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .res .a-side { white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .res .mid-score { text-align: center; padding: 3px 0; border-radius: 6px; background: rgba(255, 255, 255, .05); }

    .season-card { flex: none; }
    .facts { display: grid; grid-template-columns: repeat(3, 1fr); gap: 10px; margin-top: 12px; }
    .flags { display: flex; flex-wrap: wrap; gap: 8px; margin-top: 8px; }
    .flag { display: inline-flex; align-items: center; gap: 4px; padding: 4px 8px; border-radius: 8px;
      background: rgba(255, 255, 255, .03); border: 1px solid var(--line); }
    .flag small { font-size: 11px; color: var(--muted); white-space: nowrap; }
    .rank-card { flex: 1; min-height: 0; }
    .ranks { flex: 1; min-height: 0; overflow-y: auto; display: flex; flex-direction: column; gap: 6px; margin-top: 10px; }
    .rank-row { display: grid; grid-template-columns: 24px 16px minmax(0, 1fr) 56px; gap: 10px; align-items: center; font-size: 13px; }
    .rank-row .i { color: var(--faint); }
    .rank-row .nm { white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .rank-row .v { text-align: right; }
    .rank-row.mine { color: var(--accent); font-weight: 700; }

    @media (max-width: 1500px) { .body-screen { grid-template-columns: 330px minmax(0, 1fr) 320px; } }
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

  protected override readonly hints = 'A Open · B World';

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
  protected readonly ranking = signal<NationRankingView | null>(null);
  private readonly rounds = signal<CupRound[]>([]);

  protected readonly bodyName = computed(() => this.comps()[0]?.body || this.comps()[0]?.scope || 'Confederation');

  /** What its clubs play for: the European nights, the continental cups, its super cup. */
  protected readonly clubComps = computed(() =>
    this.comps().filter(c => c.kind === 'continental')
      .sort((a, b) => (a.state === 'underway' ? 0 : 1) - (b.state === 'underway' ? 0 : 1) || a.name.localeCompare(b.name)));

  /** And what its countries play for, which is read the same way. */
  protected readonly nationComps = computed(() =>
    this.comps().filter(c => c.kind !== 'continental').sort((a, b) => a.name.localeCompare(b.name)));

  protected readonly current = computed(() => this.comps().find(c => c.id === this.picked()) ?? null);

  protected readonly headline = computed(() => {
    const c = this.current();
    if (!c) return `${this.comps().length} competitions`;
    const said = [c.body || c.scope];
    if (this.edition()) said.push(this.edition());
    if (c.stage) said.push(c.stage);
    else if (c.nextStage) said.push(`next: ${c.nextStage}`);
    said.push(c.state === 'underway' ? 'being played' : c.state === 'upcoming' ? 'to come' : 'finished');
    return said.filter(x => x).join(' · ');
  });

  /** A competition with groups or a league phase opens on them; a pure knockout on its bracket. */
  protected readonly views = computed(() =>
    this.tableStages().length > 0 ? ['Tables', 'Knockout', 'Results'] : ['Knockout', 'Tables', 'Results']);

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

  protected shortDay(iso: string | null) {
    return iso ? new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { day: 'numeric', month: 'short' }) : '';
  }

  protected readonly countryName = computed(() => this.countries().find(c => c.nationId === this.country())?.name ?? '');

  private readonly countryClubs = computed(() => {
    const id = this.country();
    return id === null ? null : new Set(this.countries().find(c => c.nationId === id)?.clubs ?? []);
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
    this.shownStages().filter(s => s.kind === 'knockout' || s.kind === 'final'));

  /** Its knockout as a bracket: a stage's two-legged ties folded into one line each. */
  protected readonly bracket = computed<BracketRound[]>(() => {
    const yours = this.state.info()?.clubId ?? null;
    if (this.rounds().length) return cupBracket(this.rounds(), yours);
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

  /** Every match of every stage, oldest first: the competition as a plain list of results. */
  protected readonly results = computed(() =>
    this.shownStages()
      .flatMap(s => s.matches.map(m => ({ ...m, stage: s.name })))
      .sort((a, b) => a.date.localeCompare(b.date) || a.stage.localeCompare(b.stage))
      .map((m, key) => ({
        key, stage: m.stage, date: m.date, home: m.home, away: m.away, homeId: m.homeId, awayId: m.awayId,
        score: m.homeGoals === null ? 'v' : `${m.homeGoals}–${m.awayGoals}`,
        note: m.decidedBy ?? (m.pensHome !== null ? `${m.pensHome}–${m.pensAway} on pens` : ''),
      })));

  protected readonly played = computed(() =>
    this.stages().flatMap(s => s.matches).filter(m => m.homeGoals !== null).length);

  /** How many clubs are still in it, read off the stage being played. */
  protected readonly left = computed(() => {
    const live = this.stages().find(s => s.matches.some(m => m.homeGoals === null)) ?? this.stages()[this.stages().length - 1];
    if (!live) return 0;
    return new Set(live.matches.flatMap(m => [m.homeId, m.awayId])).size;
  });

  /** A stage's tables, group by group; a league phase of three dozen clubs reads in two halves. */
  protected groupsOf(stage: ContStage) {
    const groups = [...new Set(stage.table.map(r => r.group))].sort((a, b) => a - b);
    const clubs = this.countryClubs();
    const shown = groups
      .map(group => ({ key: `${stage.id}-${group}`, group, rows: stage.table.filter(r => r.group === group) as ContStanding[], continued: false }))
      .filter(g => clubs === null || groups.length === 1 || g.rows.some(r => clubs.has(r.clubId)));
    if (shown.length === 1 && shown[0].rows.length > 24) {
      const rows = shown[0].rows;
      const half = Math.ceil(rows.length / 2);
      return [
        { ...shown[0], rows: rows.slice(0, half) },
        { ...shown[0], key: shown[0].key + '-b', rows: rows.slice(half), continued: true },
      ];
    }
    return shown;
  }

  protected letter(group: number) {
    return group > 0 ? String.fromCharCode(64 + group) : '';
  }

  /** A stage's ties, both legs folded into one line with the aggregate. */
  private tiesOf(stage: ContStage) {
    const ties = [...new Set(stage.matches.map(m => m.tie))].sort((a, b) => a - b);
    return ties.map(tie => {
      const legs = stage.matches.filter(m => m.tie === tie).sort((a, b) => a.leg - b.leg);
      const first = legs[0];
      const forHome = this.aggregate(legs, first.homeId);
      const forAway = this.aggregate(legs, first.awayId);
      const played = legs.every(m => m.homeGoals !== null);
      return {
        tie, home: first.home, homeId: first.homeId, away: first.away, awayId: first.awayId,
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

  protected override async load() {
    const id = this.id();
    if (!id) return;
    this.shown = id;
    const world = await this.api.world();
    // a body's own competitions are the ones whose scope is the body itself
    this.comps.set(world.competitions.filter(c => c.bodyId === id && c.scopeId === c.bodyId));
    void this.api.worldRankings().then(all => this.ranking.set(all.find(r => r.bodyId === id) ?? null)).catch(() => undefined);
    const asked = this.competition() || this.picked();
    const open = this.comps().find(c => c.id === asked) ?? this.clubComps()[0] ?? this.comps()[0];
    if (open) await this.pick(open.id);
  }

  /** Reads whichever competition was picked: its stages, its countries and who won it. */
  protected async pick(id: string, of?: number) {
    // picking another competition starts at its own latest edition; of is set when you ask for one
    if (id !== this.picked()) {
      this.editions.set([]);
      this.year.set(null);
    }
    this.picked.set(id);
    this.stages.set([]);
    this.rounds.set([]);
    this.winner.set(null);
    this.edition.set('');
    const comp = this.comps().find(c => c.id === id);
    await this.notify.guard(async () => {
      if (comp && (comp.kind === 'cup' || comp.kind === 'super_cup')) {
        const cup = await this.api.worldCup(id, of);
        this.rounds.set(cup?.rounds ?? []);
        this.winner.set(cup?.winner ?? null);
        this.countries.set([]);
        this.editions.set(cup?.seasons ?? []);
        this.year.set(cup?.year ?? null);
        return;
      }
      const cont = await this.api.worldContinental(id, of);
      this.stages.set(cont?.stages ?? []);
      this.countries.set(cont?.countries ?? []);
      if (!this.countries().some(c => c.nationId === this.country())) this.country.set(null);
      this.edition.set(cont?.edition ?? '');
      this.winner.set(cont?.winner ?? null);
      this.editions.set(cont?.editions ?? []);
      this.year.set(cont?.year ?? null);
    });
  }

  /** An edition of its own: the same competition, read as it was played that year. */
  protected async pickYear(value: string) {
    const year = Number(value);
    if (!Number.isFinite(year) || this.picked() === null) return;
    await this.pick(this.picked()!, year);
  }

  protected override primary() {
    const c = this.current();
    if (c) void this.pick(c.id);
  }

  protected override secondary() {
    this.back();
  }

  protected back() {
    void this.router.navigateByUrl('/world');
  }
}
