import { Component, computed, inject, input, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { ActivatedRoute, Router } from '@angular/router';
import { Crest } from '@ui/shared/crest';
import { Column, DataList } from '@ui/shared/data-list';
import { byCompetition } from '../core/competition-order';
import { CountryDivision, CountrySeason, SeasonOutcomeRow, WorldCompetition } from '../core/models';

/** A row of the competitions list: DataList keys its rows by a number, the API by a string id. */
type Row<T> = T & { key: number };
import { CareerPage } from '../shared/career-page';
import { TabBar } from '../shared/tab-bar';

/** The parts of a division's season, in the order they read. */
const PARTS: { kind: SeasonOutcomeRow['kind']; title: string }[] = [
  { kind: 'champion', title: 'Champions' },
  { kind: 'promotion', title: 'Promoted' },
  { kind: 'relegation', title: 'Relegated' },
  { kind: 'continental', title: 'Into the confederation' },
];

/**
 * One country's season, top division to bottom: who won each one, who goes up out of it and who
 * goes down into the next. A division's own screen says this for itself, but promotion and
 * relegation are a country's business — a club dropping out of one division is the club coming
 * up into the next — so they are read together here (CareerGame.CountrySeason).
 */
@Component({
  selector: 'fl-world-country',
  imports: [MatButtonModule, Crest, DataList, TabBar],
  template: `
    <div class="screen world-country">
      <header class="nation-banner">
        <fl-crest kind="nations" [id]="country()?.nationId ?? null" [name]="name()" style="--crest-size: 56px" />
        <div>
          <span class="eyebrow">Country · season {{ label(season()) }}</span>
          <h1>{{ name() }}</h1>
        </div>
        <span class="spacer"></span>
        <div class="facts">
          <div><span>Divisions</span><b>{{ divisions().length }}</b></div>
          <div><span>Top tier</span><b class="words">{{ topTier() }}</b></div>
          <div><span>Settled</span><b>{{ settled() }}<i>/{{ divisions().length }}</i></b></div>
        </div>
        <button matButton="outlined" (click)="back()">World</button>
      </header>
      <div class="heading">
        @if (seasons().length > 1) {
          <div class="picker seasons">
            <span class="label">Season</span>
            @for (y of seasons(); track y) {
              <button class="pick season" [class.on]="y === season()" (click)="pickSeason(y)">{{ label(y) }}</button>
            }
          </div>
        }
        <fl-tab-bar [tabs]="tabs" [selected]="tab()" (pick)="selectTab($event)" />
      </div>

      <section class="panel">
        <div class="panel-head">
          <fl-crest kind="nations" [id]="country()?.nationId ?? null" [name]="name()" style="--crest-size: 26px; margin-right: 8px" />
          <h2 class="title">{{ name() }}<span class="sub">{{ label(season()) }}</span></h2>
          <span class="spacer"></span>
          <button matButton (click)="back()">World</button>
        </div>

        @if (tab() === 0) {
          <!-- one scroller for the whole tab: the pyramid is part of what you scroll past -->
          <div class="tab-body">
          @if (pyramid().length) {
            <div class="pyramid">
              <h3 class="section">League pyramid</h3>
              @for (d of pyramid(); track d.competitionId) {
                <div class="step" [style.margin-left.%]="(d.level - 1) * 3.5">
                  <span class="tier" [style.--tier]="tierColour(d.level)">Tier {{ d.level }}@if (d.up) { <span> · {{ d.up }} up</span> }@if (d.down) { <span> · {{ d.down }} down</span> }</span>
                  <b>{{ d.name }}</b>
                  <span class="top">{{ championOf(d) || (d.finished ? 'settled' : 'under way') }}</span>
                </div>
              }
            </div>
          }
          @if (divisions().length === 0) {
            <p class="empty">No structure file describes this country's divisions.</p>
          }
          <div class="divisions">
            @for (d of divisions(); track d.competitionId) {
              <section class="division">
                <header>
                  <h3>{{ d.name }}</h3>
                  <span class="level">Level {{ d.level }}</span>
                  <span class="spacer"></span>
                  @if (d.up > 0) { <span class="moved up">▲ {{ d.up }}</span> }
                  @if (d.down > 0) { <span class="moved down">▼ {{ d.down }}</span> }
                  <button matButton (click)="open(d)">Table</button>
                </header>
                @if (!d.finished) {
                  <p class="pending">
                    Still being played. What the tables say now will be here once the season is settled.
                  </p>
                } @else {
                  @for (part of parts(d); track part.title) {
                    <div class="part" [class]="part.kind">
                      <h4>{{ part.title }}</h4>
                      @for (r of part.rows; track r.clubId + r.label) {
                        <div class="line">
                          @if (r.position !== null) { <span class="pos">{{ r.position }}</span> }
                          <fl-crest kind="clubs" [id]="r.clubId" [name]="r.club" />
                          <b>{{ r.club }}</b>
                          <span class="what">{{ r.label }}@if (r.detail) { <i>{{ r.detail }}</i> }</span>
                        </div>
                      }
                    </div>
                  }
                }
              </section>
            }
          </div>
          </div>
        } @else {
          <app-data-list [items]="competitions()" [columns]="columns" [idOf]="idOf" [openOnClick]="true"
                         (open)="openCompetition($event)"
                         emptyText="Nothing of this country is in the structure files." />
        }
      </section>
    </div>
  `,
  styles: `
    .nation-banner .facts { display: flex; gap: 9px; }
    .nation-banner .facts b i { font-style: normal; font-size: 12px; color: var(--muted); }
    .nation-banner .facts b.words { font-size: 15px; max-width: 160px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .pyramid { margin: 0 12px 16px; }
    .pyramid .step { position: relative; display: flex; align-items: baseline; gap: 12px; margin-bottom: 6px; padding: 11px 16px;
      border-radius: 6px; background: var(--panel-2); border-left: 4px solid var(--tier, var(--accent)); }
    .pyramid .tier { font: 600 9px 'Barlow', sans-serif; text-transform: uppercase; letter-spacing: .12em; color: var(--faint); }
    .pyramid b { font: italic 700 21px var(--heading); text-transform: uppercase; }
    .pyramid .top { margin-left: auto; font-size: 12px; color: var(--muted); }

    .world-country { grid-template-rows: auto auto 1fr; }
    .nation-banner { display: flex; align-items: center; gap: 15px; padding: 12px 18px; border: 1px solid var(--line);
      border-radius: var(--radius); background: linear-gradient(100deg, #16305a, var(--panel) 62%); }
    .nation-banner .eyebrow { font: 600 9.5px 'Barlow', sans-serif; text-transform: uppercase; letter-spacing: .12em; color: var(--muted); }
    .nation-banner h1 { margin: 2px 0 0; font: italic 700 34px/1 var(--heading); text-transform: uppercase; }
    .nation-banner .spacer { flex: 1; }
    .nation-banner .facts > div { min-width: 96px; padding: 6px 12px; border: 1px solid var(--line); border-radius: 7px;
      background: rgba(0, 0, 0, .25); }
    .nation-banner .facts span { display: block; font: 600 9px 'Barlow', sans-serif; text-transform: uppercase;
      letter-spacing: .12em; color: var(--faint); }
    .nation-banner .facts b { display: block; margin-top: 2px; font: italic 700 19px var(--heading); }

    .spacer { flex: 1; }
    .empty { padding: 24px; opacity: .7; }
    .picker { display: flex; flex-wrap: wrap; align-items: center; gap: 8px; padding: 0 12px 8px; }
    .picker .label { font-size: 11px; text-transform: uppercase; letter-spacing: .07em; opacity: .55; margin-right: 2px; }
    .pick {
      padding: 4px 10px; border-radius: 999px; cursor: pointer; font: inherit; font-size: 12px; color: inherit;
      background: var(--panel-2, rgba(255, 255, 255, 0.04)); border: 1px solid rgba(255, 255, 255, 0.08);
    }
    .pick.on { color: var(--accent); border-color: var(--accent); background: var(--accent-soft); font-weight: 600; }
    /* the divisions run down the screen in level order, and widen into columns when there is room */
    /* the tab's own scroller; the grid inside it is as tall as its tables */
    .tab-body { flex: 1; min-height: 0; overflow: auto; }
    .divisions { display: grid; grid-template-columns: repeat(auto-fill, minmax(340px, 1fr)); gap: 16px; padding: 12px; align-content: start; }
    .division { min-width: 0; }
    .division header { display: flex; align-items: center; gap: 10px; padding-bottom: 6px; border-bottom: 1px solid var(--line); }
    .division h3 { margin: 0; font-size: 14px; font-weight: 600; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .level { font-size: 11px; text-transform: uppercase; letter-spacing: .06em; opacity: .5; white-space: nowrap; }
    .moved { font-size: 12px; font-variant-numeric: tabular-nums; }
    .moved.up { color: var(--win); }
    .moved.down { color: var(--loss); }
    .pending { margin: 10px 0 0; font-size: 12px; opacity: .6; }
    .part { margin-top: 10px; }
    .part h4 {
      margin: 0 0 4px; font-size: 11px; text-transform: uppercase; letter-spacing: .07em; font-weight: 600; opacity: .7;
    }
    .part.champion h4 { color: #fbbf24; }
    .part.promotion h4 { color: #34d399; }
    .part.relegation h4 { color: #f87171; }
    .part.continental h4 { color: var(--accent); }
    .line { display: flex; align-items: center; gap: 8px; padding: 4px 2px; font-size: 13px; }
    .line .pos { width: 22px; text-align: right; font-variant-numeric: tabular-nums; opacity: .5; font-size: 12px; }
    .line fl-crest { --crest-size: 20px; }
    .line b { font-weight: 600; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .line .what { margin-left: auto; text-align: right; font-size: 12px; opacity: .75; }
    .line .what i { display: block; font-style: normal; font-size: 11px; opacity: .6; }
  `,
})
export class WorldCountryPage extends CareerPage {
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);

  constructor() {
    super();
    // the router keeps this screen when you go from one country to another, so the reload is on
    // the query string rather than on the page opening (as the competition screen does)
    this.route.queryParamMap.pipe(takeUntilDestroyed()).subscribe(params => {
      const scope = params.get('scope') ?? '';
      if (this.shown === '' || scope === this.shown) return;
      this.season.set(null);
      this.country.set(null);
      this.competitions.set([]);
      void this.notify.guard(() => this.load());
    });
  }

  /** The country on the screen, so a change of query string is told from the first load. */
  private shown = '';

  /** ?scope=england — the country's id, as the World screen's tree and every competition carry it. */
  readonly scope = input<string | undefined>();

  protected override readonly tabs = ['Up & down', 'Competitions'];
  protected override readonly hints = 'A Open · B World';

  protected readonly country = signal<CountrySeason | null>(null);
  protected readonly competitions = signal<Row<WorldCompetition>[]>([]);
  protected readonly season = signal<number | null>(null);

  protected readonly seasons = computed(() => this.country()?.seasons ?? []);
  protected readonly divisions = computed(() => this.country()?.divisions ?? []);

  /** The divisions as a pyramid: top tier first, each step set in a little further. */
  protected readonly pyramid = computed(() => [...this.divisions()].sort((a, b) => a.level - b.level));
  protected readonly topTier = computed(() => this.pyramid()[0]?.name ?? '—');
  protected readonly settled = computed(() => this.divisions().filter(d => d.finished).length);

  /** Who won a division, once its season is settled; the rows are outcomes, not a table. */
  protected championOf(d: CountryDivision): string {
    return d.rows.find(r => r.kind === 'champion')?.club ?? '';
  }

  /** A colour per tier, so the pyramid reads as a ladder rather than a list. */
  protected tierColour(level: number): string {
    return ['var(--good)', 'var(--info)', 'var(--accent)', 'var(--warning)', 'var(--loss)'][Math.min(level, 5) - 1] ?? 'var(--purple)';
  }
  protected readonly name = computed(() => this.country()?.name || this.competitions()[0]?.scope || 'Country');

  /** 2026 is the 2026/27 season, as the rest of the career writes it. */
  protected label(year: number | null) {
    return year === null ? '' : `${year}/${String((year + 1) % 100).padStart(2, '0')}`;
  }

  /** A division's rows grouped the way its season reads, leaving out the parts it has none of. */
  protected parts(d: CountryDivision) {
    return PARTS.map(p => ({ ...p, rows: d.rows.filter(r => r.kind === p.kind) })).filter(p => p.rows.length > 0);
  }

  protected readonly idOf = (c: Row<WorldCompetition>) => c.key;

  protected readonly columns: Column<Row<WorldCompetition>>[] = [
    { label: 'Competition', value: c => c.name, kind: 'strong', crest: c => ({ kind: c.badgeKind, id: c.badgeId, name: c.name }) },
    { label: 'Kind', value: c => c.kind.replace('_', ' '), width: '1fr', kind: 'muted' },
    { label: 'Level', value: c => (c.level === null ? '' : String(c.level)), width: '70px', align: 'end', kind: 'muted' },
    { label: 'State', value: c => c.state, width: '110px', kind: 'muted' },
  ];

  protected async load() {
    const scope = this.scope();
    if (!scope) return;
    this.shown = scope;
    const country = await this.api.worldCountry(scope, this.season() ?? undefined);
    this.country.set(country);
    if (this.season() === null) this.season.set(country.season);
    const world = await this.api.world({ scope });
    this.competitions.set([...world.competitions].sort(byCompetition).map((c, key) => ({ ...c, key })));
  }

  protected async pickSeason(year: number) {
    this.season.set(year);
    await this.notify.guard(() => this.load());
  }

  /** The World screen already draws any league's table and any cup's bracket. */
  protected async open(d: CountryDivision) {
    await this.router.navigate(['/world/competition'], { queryParams: { id: d.leagueId } });
  }

  protected async openCompetition(c: WorldCompetition) {
    await this.router.navigate(['/world/competition'], { queryParams: { id: c.id } });
  }

  protected back() {
    void this.router.navigateByUrl('/world');
  }
}
