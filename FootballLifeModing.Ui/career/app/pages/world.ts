import { Component, computed, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { Router } from '@angular/router';
import { Column, DataList } from '@ui/shared/data-list';
import { day } from '../core/format';
import { CompetitionState, CupPlaces, NationRankingView, NationRankRow, WorldCompetition, WorldStage } from '../core/models';

/** A row of the lists: DataList keys its rows by a number, the API by a competition id. */
type Row<T> = T & { key: number };
import { CareerPage } from '../shared/career-page';
import { PageHead } from '../shared/page-head';
import { TabBar } from '../shared/tab-bar';

/** 2026-11-04 → 4 Nov 2026: the lists carry two dates a row, so they leave the weekday out. */
function shortDay(iso: string | null | undefined): string {
  if (!iso) return '';
  return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { day: 'numeric', month: 'short', year: 'numeric' });
}

/** A coefficient as the bodies print it: three decimals, and nothing at all for a season not played. */
function fixed(v: number | undefined) {
  return v === undefined ? '' : v.toFixed(3);
}

const KINDS: Record<string, string> = {
  league: 'League', cup: 'Cup', playoff: 'Play-off', super_cup: 'Super cup', continental: 'Continental',
  national_team: 'National teams',
};

/**
 * The world on the career's day: every league, cup and continental competition the structure
 * files describe, which of them are being played, how far each one has got, and what comes next.
 * It loads again whenever the career moves on (CareerPage), so Continue shows the new day here too.
 */
@Component({
  selector: 'fl-world',
  imports: [MatButtonModule, DataList, TabBar, PageHead],
  template: `
    <div class="screen world-screen">
      <fl-page-head eyebrow="World" heading="World" tone="info"
                    [text]="'Every league and cup in this save · ' + countries().length + ' countries · ' + running() + ' competitions running'" />
      <fl-tab-bar [tabs]="tabs" [selected]="tab()" (pick)="selectTab($event)" />
      <section class="panel">
        <div class="panel-head">
          <h2 class="title">
            {{ heading() }}
            <span class="sub">{{ day(date()) }}</span>
          </h2>
          <span class="spacer"></span>
          @if (tab() === RANKINGS) {
            @for (r of rankings(); track key(r)) {
              <button matButton [class.on]="shownRanking() === r" (click)="pickRanking(r)">{{ r.bodyName }}{{ r.region ? ' ' + r.region : '' }}</button>
            }
          }
        </div>
        @if (tab() === RANKINGS) {
          <app-data-list [items]="rankRows()" [columns]="rankColumns()" [idOf]="rankId"
                         [selectedId]="pickedRank() ?? yourRank()" (select)="pickedRank.set($event.key)"
                         emptyText="None of the structure files ranks its associations." />
          <p class="note">
            The last column is the season being played; the ones before it are the seasons the ranking still counts.
            The columns after it are the places the rank is worth — pick a country to see where each of them enters.
          </p>
        } @else if (tab() === BODIES) {
          <!-- the competitions a confederation runs itself: its national-team ones, its super cup,
               FIFA's own. They belong to no country, so the country cards never carry them, and
               without this tab there is nowhere in the world screen they can be read. -->
          <div class="filter-bar bodies">
            <div class="segments">
              <button [class.on]="body() === ''" (click)="body.set('')">All<small>{{ nationCount() }}</small></button>
              @for (b of nationBodies(); track b.id) {
                <button [class.on]="body() === b.id" (click)="body.set(b.id)">{{ b.name }}<small>{{ b.count }}</small></button>
              }
            </div>
            <span class="spacer"></span>
            <input class="search wide" type="search" placeholder="Competition" [value]="query()"
                   (input)="query.set($any($event.target).value)" aria-label="Search for a competition" />
          </div>

          <!-- one card a confederation, with every competition it runs under its own name -->
          <div class="countries">
            @for (g of nationGroups(); track g.id) {
              <section class="country-card">
                <span class="flag-strip plain"></span>
                <header>
                  <span class="name">{{ g.name }}</span>
                  <span class="comps">{{ g.comps.length }} comp{{ g.comps.length === 1 ? '' : 's' }}</span>
                </header>
                @for (comp of g.comps; track comp.id) {
                  <button class="comp" (click)="open(comp)">
                    <span class="comp-name">{{ comp.name }}</span>
                    <span class="where">{{ where(comp) }}</span>
                  </button>
                }
              </section>
            } @empty {
              <p class="empty-state">Nothing matches that.</p>
            }
          </div>
        } @else {
          <!-- the continental competitions, which are what a world screen is for -->
          @if (continental().length) {
            <div class="hero-row">
              @for (c of continental(); track c.id) {
                <button class="hero" [class]="'b-' + c.bodyId" (click)="open(c)">
                  <i class="band" aria-hidden="true"></i>
                  <span class="body">{{ c.body }}</span>
                  <b>{{ c.name }}</b>
                  <span class="foot">
                    <i>{{ round(c) || 'Not under way' }}</i>
                    @if (c.playingToday) { <em class="today">playing today</em> }
                  </span>
                </button>
              }
            </div>
          }

          <!-- the confederations, counting countries, and a search across everything -->
          <div class="filter-bar bodies">
            <div class="segments">
              <button [class.on]="body() === ''" (click)="body.set('')">All<small>{{ countries().length }}</small></button>
              @for (b of bodies(); track b.id) {
                <button [class.on]="body() === b.id" (click)="body.set(b.id)">{{ b.name }}<small>{{ b.countries }}</small></button>
              }
            </div>
            <span class="spacer"></span>
            <input class="search wide" type="search" placeholder="Country, league or cup" [value]="query()"
                   (input)="query.set($any($event.target).value)" aria-label="Search for a country, league or cup" />
          </div>

          <!-- one card a country, its competitions and where each of them stands -->
          <div class="countries">
            @for (c of countries(); track c.id) {
              <section class="country-card" [class.yours]="c.yours">
                <!-- the strip down the left is the country's own flag, as colour -->
                @if (c.nationId) {
                  <img class="flag-strip" [src]="'/api/badges/nations/' + c.nationId" alt="" aria-hidden="true" />
                } @else {
                  <span class="flag-strip plain"></span>
                }
                <header>
                  <button class="name" (click)="openCountry(c.id)">{{ c.name }}</button>
                  <span class="comps">{{ c.all.length }} comp{{ c.all.length === 1 ? '' : 's' }}</span>
                </header>
                @for (comp of c.shown; track comp.id) {
                  <button class="comp" (click)="open(comp)">
                    <span class="comp-name">{{ comp.name }}</span>
                    <span class="where">{{ where(comp) }}</span>
                  </button>
                }
                @if (c.all.length > c.shown.length) {
                  <button class="more" (click)="openCountry(c.id)">and {{ c.all.length - c.shown.length }} more ›</button>
                }
                @if (c.yours) { <span class="here">● Your club plays here</span> }
              </section>
            } @empty {
              <p class="empty-state">Nothing matches that.</p>
            }
          </div>
        }
      </section>

      <!-- what a rank buys, which is the only reason the coefficient matters: a panel of its own,
           as the competition detail below is, so it is never clipped by the table's -->
      @if (tab() === RANKINGS && shownPlaces(); as p) {
        <section class="panel detail">
          <div class="panel-head">
            <h2 class="title">{{ p.nation }}<span class="sub">what its rank is worth</span></h2>
          </div>
          @if (p.places.length === 0) {
            <p class="note">No continental place: its confederation's access lists don't reach it.</p>
          } @else {
            <div class="cups">
              @for (c of p.places; track c.competitionId) {
                <section class="cup">
                  <h4>{{ c.competition }}<span class="count">{{ c.count }}</span></h4>
                  @for (e of c.entries; track $index) {
                    <div class="entry"><b>{{ e.label }}</b><span>{{ e.stage }}</span></div>
                  }
                </section>
              }
            </div>
          }
        </section>
      }

      @if (picked(); as c) {
        <section class="panel detail">
          <div class="panel-head">
            <h2 class="title">{{ c.name }}<span class="sub">{{ c.scope }} · {{ kind(c) }}</span></h2>
            <span class="spacer"></span>
            <span class="state" [class]="c.state">{{ status(c) }}</span>
            <button matButton (click)="picked.set(null)">Close</button>
          </div>
          <app-data-list [items]="stages()" [columns]="stageColumns" [idOf]="stageId"
                         emptyText="This competition has no dates in its structure file." />
        </section>
      }
    </div>
  `,
  styles: `
    .bodies { margin-bottom: 12px; }
    .bodies .spacer { flex: 1; }
    .search.wide { min-width: 260px; }

    .countries { display: grid; grid-template-columns: repeat(auto-fill, minmax(290px, 1fr)); gap: 12px;
      /* a scrolling grid stretches its rows to nothing without this: the row takes the card's height */
      grid-auto-rows: min-content; align-content: start; overflow: auto; min-height: 0; padding-bottom: 4px; }
    .country-card { position: relative; display: flex; flex-direction: column; padding: 11px 14px 11px 18px;
      border: 1px solid var(--line); border-radius: 7px; background: var(--panel); overflow: hidden; }
    .country-card.yours { border-color: rgba(53, 208, 127, .4); }
    .flag-strip { position: absolute; inset: 0 auto 0 0; width: 5px; height: 100%; object-fit: cover;
      filter: saturate(1.3) blur(1px); }
    .flag-strip.plain { background: var(--line-strong); }

    .country-card header { display: flex; align-items: baseline; gap: 10px; margin-bottom: 7px; }
    .country-card .name { padding: 0; border: 0; background: none; color: var(--text); cursor: pointer;
      font: italic 700 19px var(--heading); text-transform: uppercase; letter-spacing: .02em; }
    .country-card .name:hover { color: var(--accent); }
    .country-card span.name { cursor: default; }
    .country-card span.name:hover { color: var(--text); }
    .country-card .comps { margin-left: auto; font: 600 9px 'Barlow', sans-serif; text-transform: uppercase;
      letter-spacing: .11em; color: var(--faint); white-space: nowrap; }

    .country-card .comp { display: flex; align-items: baseline; gap: 10px; width: 100%; padding: 5px 0; border: 0;
      border-top: 1px solid var(--line); background: none; color: var(--text); text-align: left; font: inherit; cursor: pointer; }
    .country-card .comp:hover .comp-name { color: var(--accent); }
    .comp-name { font-size: 12.5px; font-weight: 600; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .comp .where { margin-left: auto; font-size: 11.5px; color: var(--muted); white-space: nowrap; }

    .country-card .more { align-self: flex-start; margin-top: 5px; padding: 0; border: 0; background: none;
      color: var(--faint); font: inherit; font-size: 11px; cursor: pointer; }
    .country-card .more:hover { color: var(--accent); }
    .country-card .here { margin-top: 7px; font: 700 9.5px 'Barlow', sans-serif; text-transform: uppercase;
      letter-spacing: .1em; color: var(--good); }

    .hero-row { display: grid; grid-template-columns: repeat(auto-fit, minmax(230px, 1fr)); gap: 12px; margin-bottom: 12px; }
    .hero { position: relative; display: flex; flex-direction: column; gap: 6px; height: 130px; padding: 14px 16px; box-sizing: border-box;
      border: 1px solid var(--line-strong); color: var(--text); text-align: left; font: inherit; cursor: pointer; overflow: hidden;
      background: #0f2257; }
    /* the artboards cut a leaning band across the right of each card */
    .hero .band { position: absolute; right: -20px; top: 0; width: 120px; height: 100%; background: #16307a; transform: skewX(-20deg); }
    .hero > :not(.band) { position: relative; }
    .hero:hover { border-color: var(--accent-line); }
    .hero.b-uefa { background: #0f2257; border-color: #22408a; }
    .hero.b-uefa .band { background: #16307a; }
    .hero.b-conmebol { background: #2a220c; border-color: #6a5616; }
    .hero.b-conmebol .band { background: #3e3210; }
    .hero.b-afc { background: #0f2e20; border-color: #1f6a3f; }
    .hero.b-afc .band { background: #174a30; }
    .hero.b-caf { background: #3a1a10; border-color: #6a3418; }
    .hero.b-caf .band { background: #4e2614; }
    .hero.b-concacaf { background: #2a1030; border-color: #5a2060; }
    .hero.b-concacaf .band { background: #3a1844; }
    .hero.b-fifa { background: #1e1238; border-color: #3a2a5e; }
    .hero.b-fifa .band { background: #2a1a4e; }
    .hero .body { font: 700 11px 'Barlow', sans-serif; text-transform: uppercase; letter-spacing: .14em; color: #fff; }
    .hero b { font: italic 900 22px/1.05 var(--heading); text-transform: uppercase; max-width: 75%; }
    .hero .foot { margin-top: auto; }
    .hero .foot { display: flex; align-items: baseline; gap: 8px; margin-top: 2px; }
    .hero .foot i { font-style: normal; font-size: 11.5px; color: var(--muted); }
    .hero .foot .today { font-style: normal; font-size: 9.5px; text-transform: uppercase; letter-spacing: .1em;
      color: var(--accent-ink); background: var(--accent); padding: 1px 6px; border-radius: 3px; }
    .bodies { margin-bottom: 12px; }

    .world-screen { grid-template-rows: auto auto 1fr; }

    .spacer { flex: 1; }
    /* what a rank is worth, under the table it was read from */
    .cups { display: grid; grid-template-columns: repeat(auto-fill, minmax(240px, 1fr)); gap: 14px; padding: 4px 12px 12px; }
    .cup h4 { margin: 0 0 6px; font-size: 12px; text-transform: uppercase; letter-spacing: .06em; opacity: .75; display: flex; align-items: center; gap: 8px; }
    .cup h4 .count {
      margin-left: auto; font-size: 12px; font-variant-numeric: tabular-nums; color: var(--accent);
      background: var(--accent-soft); border-radius: 999px; padding: 1px 9px; letter-spacing: 0;
    }
    .entry { display: flex; align-items: baseline; gap: 10px; font-size: 13px; padding: 3px 0; border-top: 1px solid var(--line); }
    .entry b { font-weight: 600; white-space: nowrap; }
    .entry span { margin-left: auto; text-align: right; font-size: 12px; opacity: .7; }
    /* the tree of confederations and their countries, beside the competitions themselves */
    .world-split { display: grid; grid-template-columns: minmax(200px, 260px) minmax(0, 1fr); gap: 12px; min-height: 0; height: 100%; }
    .tree { overflow: auto; min-height: 0; padding-right: 4px; display: flex; flex-direction: column; gap: 1px; }
    .node {
      display: flex; align-items: center; gap: 6px; width: 100%; padding: 6px 8px; border: 0; border-radius: 6px;
      background: none; color: inherit; font: inherit; font-size: 13px; text-align: left; cursor: pointer;
    }
    .node:hover { background: rgba(255, 255, 255, 0.05); }
    .node.on { color: var(--accent); background: var(--accent-soft); font-weight: 600; }
    .node.body { font-weight: 600; text-transform: uppercase; letter-spacing: 0.04em; font-size: 12px; margin-top: 6px; }
    .node.own { padding-left: 26px; opacity: 0.85; font-style: italic; }
    .node.country { padding-left: 22px; }
    .node.country fl-crest { --crest-size: 18px; }
    .node .twist { width: 12px; opacity: 0.6; font-size: 10px; }
    .node .count { margin-left: auto; font-variant-numeric: tabular-nums; font-size: 11px; opacity: 0.55; }
    .note { margin: 10px 2px 0; font-size: 12px; opacity: 0.65; }
    .on { color: var(--accent); background: var(--accent-soft); }
    .detail { margin-top: 12px; }
    .state { margin-right: 8px; font-size: 12px; text-transform: uppercase; letter-spacing: 0.06em; }
    .state.underway { color: var(--accent); }
    .state.finished { opacity: 0.6; }
  `,
})
export class WorldPage extends CareerPage {
  private readonly router = inject(Router);

  protected override readonly tabs = ['Competitions', 'Confederations', 'Rankings'];
  /** The competitions a confederation runs itself, rather than a country's own. */
  protected readonly BODIES = 1;
  /** The last tab is the rankings, not a state filter. */
  protected readonly RANKINGS = 2;
  protected override readonly hints = 'A Open';
  protected readonly day = day;

  private readonly all = signal<Row<WorldCompetition>[]>([]);
  protected readonly date = signal('');
  protected readonly scope = signal('');
  protected readonly picked = signal<Row<WorldCompetition> | null>(null);
  protected readonly stages = signal<Row<WorldStage>[]>([]);

  /** Every competition is listed, whatever state it is in; the State column says which. */
  private readonly states: (CompetitionState | null)[] = [null, null, null];

  protected readonly rankings = signal<NationRankingView[]>([]);
  protected readonly ranking = signal('');

  /** The ranking being shown: the one picked, or the first that has a table. */
  protected readonly shownRanking = computed(() => {
    const all = this.rankings();
    return all.find(r => this.key(r) === this.ranking()) ?? all[0] ?? null;
  });

  protected readonly rankRows = computed(() =>
    (this.shownRanking()?.rows ?? []).map((r, key) => ({ ...r, key })));

  /** Rank, how far it has moved, the country, a column a season, and the coefficient. */
  protected readonly rankColumns = computed<Column<Row<NationRankRow>>[]>(() => {
    const columns = this.shownRanking()?.columns ?? [];
    return [
      { label: '#', value: r => r.rank, width: '48px', align: 'end' },
      { label: '', value: r => (r.moved > 0 ? `+${r.moved}` : r.moved < 0 ? `${r.moved}` : ''), width: '48px', align: 'center', kind: 'muted' },
      {
        label: 'Association', value: r => r.nation, width: '2.2fr',
        crest: r => ({ kind: 'nations' as const, id: r.nationId || null, name: r.nation }),
      },
      ...columns.map((label, i) => ({
        label, value: (r: Row<NationRankRow>) => fixed(r.values[i]), width: '1fr', align: 'end' as const,
        // the season being played is the live one, the ones before it are history
        kind: (i === columns.length - 1 ? 'text' : 'muted') as 'text' | 'muted',
      })),
      { label: 'Coefficient', value: r => fixed(r.total), width: '1.2fr', align: 'end', kind: 'strong' },
      // a column a cup: how many clubs of the association it takes, blank where it takes none
      ...(this.shownRanking()?.competitions ?? []).map(cup => ({
        label: cup.short,
        value: (r: Row<NationRankRow>) => (r.places ?? []).find(p => p.competitionId === cup.id)?.count || '',
        width: '80px',
        align: 'end' as const,
      })),
    ];
  });

  /** The country whose places are spelled out below the table: the one picked, else your own. */
  protected readonly pickedRank = signal<number | null>(null);

  protected readonly shownPlaces = computed<{ nation: string; places: CupPlaces[] } | null>(() => {
    const at = this.pickedRank() ?? this.yourRank();
    if (at === null) return null;
    const row = this.rankRows().find(r => r.key === at);
    return row ? { nation: row.nation, places: row.places ?? [] } : null;
  });

  protected readonly rankId = (r: Row<NationRankRow>) => r.key;
  protected readonly yourRank = computed(() => this.rankRows().find(r => r.yours)?.key ?? null);

  /** A body may rank its regions apart (AFC's west and east), so a ranking needs both ids. */
  protected key(r: NationRankingView) {
    return `${r.bodyId}/${r.rankingId}`;
  }

  protected pickRanking(r: NationRankingView) {
    this.ranking.set(this.key(r));
    this.pickedRank.set(null);
  }

  protected override async load() {
    if (this.tab() === this.RANKINGS) this.rankings.set(await this.api.worldRankings());
    const view = await this.api.world();
    this.date.set(view.date);
    this.all.set(view.competitions.map((c, key) => ({ ...c, key })));
    const still = this.picked();
    if (still) await this.pick(this.all().find(c => c.id === still.id) ?? null);
  }

  /** A: the competition's own screen — a league's table, a cup's bracket. */
  protected open(c: Row<WorldCompetition>) {
    void this.router.navigate(['/world/competition'], { queryParams: { id: c.id } });
  }

  /** A country opens its own screen, which reads its whole season rather than one division's. */
  protected openCountry(scope: string) {
    void this.router.navigate(['/world/country'], { queryParams: { scope } });
  }

  protected override primary() {
    const c = this.picked();
    if (c) this.open(c);
  }

  protected override selectTab(i: number) {
    super.selectTab(i);
    this.picked.set(null);
    if (i === this.RANKINGS && this.rankings().length === 0) void this.load();
  }

  protected setScope(id: string) {
    this.scope.set(id);
    this.picked.set(null);
  }

  protected async pick(c: Row<WorldCompetition> | null) {
    this.picked.set(c);
    this.stages.set([]);
    if (!c) return;
    try {
      const view = await this.api.worldCompetition(c.id, this.date());
      this.stages.set(view.stages.map((s, key) => ({ ...s, key })));
    } catch (e) {
      this.notify.error(e);
    }
  }

  /** Which confederations are opened out in the tree. */
  protected readonly expanded = signal<ReadonlySet<string>>(new Set<string>());

  /**
   * Whether a competition belongs where the tree is pointing: nowhere in particular, a whole
   * confederation ("body:uefa"), or one country — or one confederation's own competitions, whose
   * scope is the body itself.
   */
  private in(c: WorldCompetition, scope: string) {
    if (scope === '') return true;
    if (scope.startsWith('body:')) return c.bodyId === scope.slice(5);
    return c.scopeId === scope;
  }

  /** The tab's competitions, where the tree is pointing. */
  /**
   * The continental competitions that are running, biggest confederations first: the four
   * cards across the top of the world screen. A club competition, not a national-team one —
   * those have their own rhythm and are not what you check the world for.
   */
  protected readonly continental = computed(() => {
    const order = ['uefa', 'conmebol', 'concacaf', 'afc', 'caf', 'fifa'];
    const all = this.all().filter(c => c.kind === 'continental');
    const live = all.filter(c => c.state === 'underway');
    return (live.length ? live : all)
      .sort((a, b) => {
        const ia = order.indexOf(a.bodyId), ib = order.indexOf(b.bodyId);
        return (ia < 0 ? 99 : ia) - (ib < 0 ? 99 : ib) || (b.level ?? 0) - (a.level ?? 0);
      })
      .slice(0, 4);
  });

  /** Which confederation's countries are shown; '' is all of them. */
  protected readonly body = signal('');
  protected readonly query = signal('');

  /** The confederations, with how many countries each has — what the chips count. */
  /** How many of them are being played right now, which is what the page head counts. */
  protected readonly running = computed(() => this.all().filter(c => c.state === 'underway').length);

  protected readonly bodies = computed(() => {
    const seen = new Map<string, { id: string; name: string; countries: Set<string> }>();
    for (const c of this.ofTab()) {
      if (!c.bodyId || c.scopeId === c.bodyId) continue;
      const found = seen.get(c.bodyId) ?? seen.set(c.bodyId, { id: c.bodyId, name: c.body, countries: new Set() }).get(c.bodyId)!;
      found.countries.add(c.scopeId);
    }
    return [...seen.values()]
      .map(b => ({ id: b.id, name: b.name, countries: b.countries.size }))
      .sort((a, b) => b.countries - a.countries || a.name.localeCompare(b.name));
  });

  /**
   * One card a country: its competitions, the three or four worth naming on the card, and
   * whether your club plays there. Your own country comes first, then the busiest.
   */
  protected readonly countries = computed(() => {
    const q = this.query().trim().toLowerCase();
    const body = this.body();
    const mine = this.state.info()?.nation ?? '';

    const byCountry = new Map<string, { id: string; name: string; nationId: number | null; all: Row<WorldCompetition>[] }>();
    for (const c of this.ofTab()) {
      // a confederation's own competitions belong to the cards at the top, not to a country
      if (!c.scopeId || c.scopeId === c.bodyId) continue;
      if (body && c.bodyId !== body) continue;
      const found = byCountry.get(c.scopeId)
        ?? byCountry.set(c.scopeId, { id: c.scopeId, name: c.scope, nationId: c.nationId, all: [] }).get(c.scopeId)!;
      found.all.push(c);
    }

    return [...byCountry.values()]
      .filter(c => !q || c.name.toLowerCase().includes(q) || c.all.some(x => x.name.toLowerCase().includes(q)))
      .map(c => {
        // a league before a cup, and the higher tier first: what a country is known by
        const all = [...c.all].sort((a, b) =>
          (a.kind === 'league' ? 0 : 1) - (b.kind === 'league' ? 0 : 1) || (a.level ?? 9) - (b.level ?? 9) || a.name.localeCompare(b.name));
        return { ...c, all, shown: all.slice(0, 4), yours: c.name === mine };
      })
      .sort((a, b) => Number(b.yours) - Number(a.yours) || b.all.length - a.all.length || a.name.localeCompare(b.name));
  });

  /**
   * The competitions a body runs under its own name rather than a country's: the national-team
   * ones (a Nations League, a World Cup qualifying campaign), a confederation's super cup, and
   * FIFA's own. A competition is one of these when its scope is the body itself, which is how
   * the country cards tell them apart and leave them out.
   */
  private readonly ownComps = computed(() =>
    this.ofTab().filter(c => c.scopeId && c.bodyId && c.scopeId === c.bodyId));

  protected readonly nationCount = computed(() => this.ownComps().length);

  /** The confederations that run any, with how many each runs — what the chips count. */
  protected readonly nationBodies = computed(() => {
    const seen = new Map<string, { id: string; name: string; count: number }>();
    for (const c of this.ownComps()) {
      const found = seen.get(c.bodyId) ?? seen.set(c.bodyId, { id: c.bodyId, name: c.body || c.scope, count: 0 }).get(c.bodyId)!;
      found.count++;
    }
    return [...seen.values()].sort((a, b) => b.count - a.count || a.name.localeCompare(b.name));
  });

  /** One card a confederation: everything it runs itself, the national-team ones first. */
  protected readonly nationGroups = computed(() => {
    const q = this.query().trim().toLowerCase();
    const body = this.body();
    const byBody = new Map<string, { id: string; name: string; comps: Row<WorldCompetition>[] }>();
    for (const c of this.ownComps()) {
      if (body && c.bodyId !== body) continue;
      if (q && !c.name.toLowerCase().includes(q) && !(c.body || c.scope).toLowerCase().includes(q)) continue;
      const found = byBody.get(c.bodyId)
        ?? byBody.set(c.bodyId, { id: c.bodyId, name: c.body || c.scope, comps: [] }).get(c.bodyId)!;
      found.comps.push(c);
    }
    const order = ['uefa', 'conmebol', 'concacaf', 'afc', 'caf', 'ofc', 'fifa'];
    return [...byBody.values()]
      .map(g => ({
        ...g,
        comps: [...g.comps].sort((a, b) =>
          (a.kind === 'national_team' ? 0 : 1) - (b.kind === 'national_team' ? 0 : 1) || a.name.localeCompare(b.name)),
      }))
      .sort((a, b) => {
        const ia = order.indexOf(a.id), ib = order.indexOf(b.id);
        return (ia < 0 ? 99 : ia) - (ib < 0 ? 99 : ib) || a.name.localeCompare(b.name);
      });
  });

  /** What a competition's row says on the right: where its season has got to. */
  protected where(c: WorldCompetition): string {
    if (c.state === 'finished') return 'season over';
    if (c.state === 'upcoming') return `starts ${shortDay(c.starts)}`;
    return this.round(c) || 'under way';
  }

  protected readonly shown = computed(() => {
    const want = this.states[this.tab()];
    const scope = this.scope();
    return this.all().filter(c => (want === null || c.state === want) && this.in(c, scope));
  });

  /** The competitions of this tab, whatever the tree is pointing at: what the counts count. */
  private readonly ofTab = computed(() => {
    const want = this.states[this.tab()];
    return this.all().filter(c => want === null || c.state === want);
  });

  protected shownIn(scope: string) {
    return this.ofTab().filter(c => this.in(c, scope)).length;
  }

  /**
   * The world by confederation, then by country: FIFA's own competitions last, since they are
   * nobody's confederation. A confederation's own cups are a node of their own above its
   * countries, so the Champions League is read where its clubs are.
   */
  protected readonly tree = computed(() => {
    const byBody = new Map<string, WorldCompetition[]>();
    for (const c of this.ofTab()) {
      const id = c.bodyId || 'other';
      (byBody.get(id) ?? byBody.set(id, []).get(id)!).push(c);
    }
    return [...byBody].map(([id, list]) => {
      const countries = new Map<string, { id: string; name: string; nationId: number | null; total: number }>();
      for (const c of list) {
        if (c.scopeId === id) continue; // the body's own competitions, not a country's
        const found = countries.get(c.scopeId);
        if (found) found.total++;
        else countries.set(c.scopeId, { id: c.scopeId, name: c.scope, nationId: c.nationId, total: 1 });
      }
      return {
        id,
        ownId: id,
        name: list[0].body || id.toUpperCase(),
        kind: list[0].bodyKind,
        total: list.length,
        own: list.filter(c => c.scopeId === id).length,
        countries: [...countries.values()].sort((a, b) => a.name.localeCompare(b.name)),
      };
    }).sort((a, b) =>
      // FIFA is not a confederation, so it sits at the end rather than among them
      (a.kind === 'world' ? 1 : 0) - (b.kind === 'world' ? 1 : 0) || a.name.localeCompare(b.name));
  });

  /** A confederation opens out, and the list shows everything played under it. */
  protected pickBody(b: { id: string }) {
    this.expanded.update(set => {
      const next = new Set(set);
      if (!next.delete(b.id)) next.add(b.id);
      return next;
    });
    this.setScope(`body:${b.id}`);
  }

  protected readonly heading = computed(() => {
    const n = this.shown().length;
    const today = this.shown().filter(c => c.playingToday).length;
    switch (this.tab()) {
      case 0: return `${n} competitions${today ? `, ${today} playing today` : ''}`;
      case this.BODIES: {
        const shown = this.nationGroups().reduce((sum, g) => sum + g.comps.length, 0);
        return `${shown} competition${shown === 1 ? '' : 's'} the confederations run themselves`;
      }
      case this.RANKINGS: {
        const r = this.shownRanking();
        return r ? `${r.name} · ${r.rows.length} associations` : 'No confederation ranks its associations in these files';
      }
      default: return `${n} competitions`;
    }
  });

  protected readonly emptyText = computed(() => 'Nothing here.');

  protected readonly idOf = (c: Row<WorldCompetition>) => c.key;
  protected readonly stageId = (s: Row<WorldStage>) => s.key;

  protected kind(c: WorldCompetition) {
    return KINDS[c.kind] ?? c.kind;
  }

  protected status(c: WorldCompetition) {
    return c.state === 'underway' ? (c.playingToday ? 'Playing today' : 'Underway') : c.state === 'upcoming' ? 'Not started' : 'Finished';
  }

  protected readonly columns: Column<Row<WorldCompetition>>[] = [
    {
      // a league wears its own logo; a cup has none of its own, so it wears its country's flag
      label: 'Competition', value: c => c.name, width: '3.4fr',
      crest: c => ({ kind: c.badgeKind, id: c.badgeId, name: c.name }),
    },
    { label: 'Where', value: c => c.scope, width: '1.4fr', kind: 'muted', crest: c => ({ kind: 'nations', id: c.nationId, name: c.scope }) },
    { label: 'Kind', value: c => this.kind(c), width: '1fr', kind: 'muted' },
    // the tabs used to sort these apart; the badge says it a row at a time instead
    // wide enough for the longest badge, since a clipped pill reads as a mistake
    { label: 'State', value: c => this.status(c), width: '112px', kind: 'badge' },
    { label: 'Tier', value: c => c.level ?? '', width: '56px', align: 'center', kind: 'muted' },
    { label: 'Round', value: c => this.round(c), width: '2fr' },
    { label: 'Next', value: c => this.next(c), width: '1.6fr', kind: 'muted' },
    { label: 'Ends', value: c => shortDay(c.ends), width: '1.2fr', kind: 'muted' },
  ];

  /** Where a competition has got to: the round, and how many there are. */
  protected round(c: WorldCompetition) {
    if (c.state === 'upcoming') return `starts ${shortDay(c.starts)}`;
    if (c.state === 'finished') return 'decided';
    if (!c.stage) return '';
    return c.stageNumber ? `${c.stage} (${c.stageNumber}/${c.stages})` : c.stage;
  }

  private next(c: WorldCompetition) {
    // a competition that hasn't started says so under Round already
    if (c.state !== 'underway') return '';
    if (c.playingToday) return 'playing today';
    return c.nextStage ? `${c.nextStage} · ${shortDay(c.nextDate)}` : 'nothing left to play';
  }

  protected readonly stageColumns: Column<Row<WorldStage>>[] = [
    { label: 'Round', value: s => s.name, width: '2fr' },
    { label: 'Date', value: s => day(s.date), width: '1.6fr' },
    { label: 'Second leg', value: s => day(s.endDate), width: '1.6fr', kind: 'muted' },
    {
      label: 'State', width: '1fr',
      value: s => (s.state === 'underway' ? 'playing' : s.state === 'upcoming' ? 'to come' : 'played'),
      kind: 'muted',
    },
  ];
}
