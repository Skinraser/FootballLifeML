import { Component, OnDestroy, OnInit, computed, inject, signal, viewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { Api } from '../../core/api';
import { BodyRow, CountryData, CountryRow, CountryStructure, CupStructure, LeagueStructure, StructureCatalog, StructureProblem } from '../../core/models';
import { Notify } from '../../core/notify';
import { Page, PageActions } from '../../core/page';
import { debounce } from '../../shared/debounce';
import { BodyView } from './body-view';
import { ContinentalEditor } from './continental-editor';
import { PastSeasonEditor } from './past-season-editor';
import { CountryOverview } from './country-overview';
import { CupEditor } from './cup-editor';
import { LeagueEditor } from './league-editor';
import { PyramidView } from './pyramid-view';
import { relationsOf } from './relations';
import { newLeagueId } from './rules';
import { niceDate } from './season-rows';

const CONFEDERATIONS = ['UEFA', 'CONMEBOL', 'CONCACAF', 'CAF', 'AFC', 'OFC'];

/**
 * League structures (docs/league-structures.md): every country with clubs, the chosen
 * country's pyramid, and the chosen league's editor. Edits stay in this page until saved to
 * the country's file; each one is checked by the API, which also keeps the groups in step.
 */
@Component({
  selector: 'app-structures',
  imports: [FormsModule, MatButtonModule, MatFormFieldModule, MatInputModule, MatSelectModule, LeagueEditor, CupEditor, BodyView, PyramidView, CountryOverview, ContinentalEditor, PastSeasonEditor],
  templateUrl: './structures.html',
  styleUrl: './structures.scss',
})
export class StructuresPage implements OnInit, OnDestroy {
  private readonly api = inject(Api);
  private readonly notify = inject(Notify);
  private readonly page = inject(Page);

  protected readonly confederations = CONFEDERATIONS;
  protected readonly countries = signal<CountryRow[]>([]);
  /** The confederations and FIFA; while one is chosen, its view replaces the country's. */
  protected readonly bodies = signal<BodyRow[]>([]);
  protected readonly bodyId = signal<string | null>(null);
  private readonly bodyView = viewChild(BodyView);
  protected readonly catalog = signal<StructureCatalog | null>(null);
  protected search = '';
  protected confederation: string | null = null;
  protected stateFilter: string | null = null;
  protected readonly filterVersion = signal(0);

  protected readonly country = signal<CountryRow | null>(null);
  protected readonly data = signal<CountryData | null>(null);
  protected readonly structure = signal<CountryStructure | null>(null);
  protected readonly problems = signal<StructureProblem[]>([]);
  protected readonly leagueId = signal<string | null>(null);
  /**
   * What the right-hand side shows: the country's overview, its pyramid (how its leagues are tied
   * together), or the league or cup chosen in the outline.
   */
  protected readonly view = signal<'overview' | 'pyramid' | 'continental' | 'before' | 'item'>('overview');
  protected readonly nice = niceDate;
  /** How many problems each league has, for the pyramid's cards. */
  protected readonly problemsByLeague = computed(() => {
    const by: Record<string, number> = {};
    for (const p of this.problems()) if (p.leagueId) by[p.leagueId] = (by[p.leagueId] ?? 0) + 1;
    return by;
  });
  protected readonly dirty = signal(false);
  protected readonly version = signal(0);
  protected readonly tab = signal(0);

  protected readonly shownCountries = computed(() => {
    this.filterVersion();
    const text = this.search.toLowerCase();
    return this.countries().filter(c =>
      (!text || c.name.toLowerCase().includes(text)) &&
      (!this.confederation || c.confederation === this.confederation) &&
      (!this.stateFilter || c.state === this.stateFilter));
  });

  protected readonly pyramid = computed(() => {
    this.version();
    const s = this.structure();
    if (!s) return [];
    const levels = [...new Set(s.leagues.map(l => l.level))].sort((a, b) => a - b);
    return levels.map(level => ({
      level,
      leagues: s.leagues.filter(l => l.level === level).sort((a, b) => a.name.localeCompare(b.name)).map(l => ({
        league: l,
        detail: this.detail(l),
        problems: this.problems().filter(p => p.leagueId === l.id).length,
      })),
    }));
  });

  protected readonly league = computed(() => (this.version(), this.structure()?.leagues.find(l => l.id === this.leagueId()) ?? null));
  /** Leagues and cups share one selection: their ids are unique across both. */
  protected readonly cup = computed(() => (this.version(), this.structure()?.cups.find(c => c.id === this.leagueId()) ?? null));
  protected readonly cupPreviews = signal<CountryData['cupPreviews']>({});
  protected readonly leaguePreviews = signal<CountryData['leaguePreviews']>({});
  protected readonly playoffPreviews = signal<CountryData['playoffPreviews']>({});



  protected readonly cupCards = computed(() => {
    this.version();
    return (this.structure()?.cups ?? []).map(c => ({
      cup: c,
      detail: c.kind === 'single_match' ? `super cup · ${c.rounds[0]?.date ?? 'no date'}` : `${c.rounds.length} rounds · final ${c.rounds[c.rounds.length - 1]?.date ?? '?'}`,
      problems: this.problems().filter(p => p.leagueId === c.id).length,
    }));
  });

  private readonly actions: PageActions = {
    hints: 'A Choose · LT / RT Editor tabs · X Save · Y Search',
    save: () => (this.bodyId() ? void this.bodyView()?.save() : this.save()),
    tab: step => {
      if (this.bodyId()) return this.bodyView()?.tabStep(step) ?? false;
      if (this.view() !== 'item') return false;
      const tabs = this.league() ? 6 : this.cup() ? (this.cup()!.kind === 'single_match' ? 2 : 3) : 0;
      if (!tabs) return false;
      this.tab.update(t => (t + step + tabs) % tabs);
      return true;
    },
  };

  private readonly check = debounce(() => this.runCheck(), 250);

  async ngOnInit() {
    this.page.set(this.actions);
    void this.notify.guard(async () => this.bodies.set(await this.api.bodies()));
    await this.notify.guard(async () => {
      const [countries, catalog] = await Promise.all([this.api.countries(), this.api.catalog()]);
      this.countries.set(countries);
      this.catalog.set(catalog);
      // unless a confederation was chosen while the countries loaded
      if (!this.bodyId()) await this.choose(countries.find(c => c.state !== 'not-started') ?? countries[0] ?? null);
    });
  }

  ngOnDestroy() {
    this.page.clear(this.actions);
  }

  protected refilter() {
    this.filterVersion.update(v => v + 1);
  }

  protected async choose(c: CountryRow | null) {
    if (this.dirty() && !confirm(`Discard the unsaved changes to ${this.country()?.name}?`)) return;
    if (!this.leaveBody()) return;
    this.bodyId.set(null);
    this.country.set(c);
    this.data.set(null);
    this.structure.set(null);
    this.leagueId.set(null);
    this.dirty.set(false);
    if (!c) return;
    await this.notify.guard(async () => this.show(await this.api.country(c.gameId)));
  }

  protected async chooseBody(id: string) {
    if (id === this.bodyId() || !this.leaveBody()) return;
    if (this.dirty() && !confirm(`Discard the unsaved changes to ${this.country()?.name}?`)) return;
    this.dirty.set(false);
    await this.choose(null);
    this.bodyId.set(id);
  }

  /** Whether the open confederation can be left: it has no unsaved changes, or they may go. */
  private leaveBody() {
    const view = this.bodyView();
    if (!view?.dirty()) return true;
    if (!confirm('Discard the unsaved changes to this confederation?')) return false;
    view.dirty.set(false);
    return true;
  }

  protected async refreshBodies() {
    await this.notify.guard(async () => this.bodies.set(await this.api.bodies()));
  }

  private show(d: CountryData) {
    this.data.set(d);
    if (d.structure) d.structure.cups ??= [];
    this.structure.set(d.structure);
    this.problems.set(d.problems);
    this.cupPreviews.set(d.cupPreviews ?? {});
    this.leaguePreviews.set(d.leaguePreviews ?? {});
    this.playoffPreviews.set(d.playoffPreviews ?? {});
    const first = [...(d.structure?.leagues ?? [])].sort((a, b) => a.level - b.level)[0];
    const keep = d.structure?.leagues.some(l => l.id === this.leagueId()) || d.structure?.cups.some(c => c.id === this.leagueId());
    if (!keep) {
      this.leagueId.set(first?.id ?? null);
      // a country opens on its overview: its year, its competitions and what leads where
      this.view.set('overview');
    }
    this.version.update(v => v + 1);
    this.rate();
  }

  private rate() {
    const c = this.country();
    if (!c || !this.structure()) return;
    const n = this.problems().length;
    const state = n === 0 ? 'complete' : 'in-progress';
    this.countries.update(list => list.map(x => (x.gameId === c.gameId ? { ...x, state, problems: n } : x)));
  }

  /**
   * A league's card line: its size, how its season is played, and what moves each season — read
   * from every rule that ties it to another league, its group rows and the play-offs against it too.
   */
  private detail(l: LeagueStructure) {
    const s = this.structure()!;
    const all = relationsOf(s);
    const mine = all.filter(r => r.owner === l.id);
    const up = mine.filter(r => r.kind === 'up').reduce((n, r) => n + r.up, 0);
    const down = mine.filter(r => r.kind === 'down').reduce((n, r) => n + r.down, 0);
    const playoffs = all.filter(r => r.kind === 'playoff' && r.leagues.includes(l.id)).length;
    const parts = [`${l.clubs} clubs`];
    if (l.phases) parts.push(l.phases.kind === 'split' ? 'split'
      : l.phases.kind === 'stages' ? `${l.phases.stages.length} stages` : 'two tournaments');
    if (up) parts.push(`▲${up}`);
    if (playoffs) parts.push(`⇅${playoffs > 1 ? playoffs : ''}`);
    if (down) parts.push(`▼${down}`);
    if (l.bottom) parts.push('bottom level');
    return parts.join(' · ');
  }

  /** After any edit: redraw, mark unsaved, and have the API check it. */
  protected changed() {
    this.dirty.set(true);
    this.version.update(v => v + 1);
    this.check();
  }

  private async runCheck() {
    const c = this.country();
    const s = this.structure();
    if (!c || !s) return;
    try {
      const d = await this.api.checkCountry(c.gameId, s);
      if (this.structure() !== s) return;
      s.groups = d.structure?.groups ?? s.groups;
      this.problems.set(d.problems);
      this.cupPreviews.set(d.cupPreviews ?? {});
      this.leaguePreviews.set(d.leaguePreviews ?? {});
      this.playoffPreviews.set(d.playoffPreviews ?? {});
      this.version.update(v => v + 1);
      this.rate();
    } catch (e) {
      this.notify.error(e);
    }
  }


  /** A league or cup opens in the editor, from the list or from the pyramid. */
  protected openLeague(id: string, tab?: number) {
    if (id !== this.leagueId()) this.tab.set(0);
    this.leagueId.set(id);
    this.view.set('item');
    if (tab != null) this.tab.set(tab);
  }

  /** The problems the check finds in the country's continental places and play-offs. */
  protected readonly continentalProblems = computed(() =>
    this.problems().filter(p => p.message.startsWith('Continental places') || p.message.includes('continental play-off')).length);

  protected showView(v: 'overview' | 'pyramid' | 'continental' | 'before') {
    this.view.set(v);
  }


  // leagues

  protected addLeague(level?: number) {
    const s = this.structure();
    if (!s) return;
    const lowest = Math.max(0, ...s.leagues.map(l => l.level));
    const at = level ?? lowest + 1;
    const l: LeagueStructure = {
      id: newLeagueId(s, at), name: 'New league', source: [], level: at, clubs: 20, rounds: 2,
      dates: { first: s.season.starts, last: s.season.ends }, points: { win: 3, draw: 1, loss: 0 },
      tiebreakers: [...(this.catalog()?.presets[0].keys ?? ['points'])], promotion: [], playoffs: [], relegation: [],
      bottom: at > lowest, verify: [],
    };
    s.leagues.push(l);
    this.openLeague(l.id, 0);
    this.changed();
  }

  protected removeLeague() {
    const s = this.structure();
    const l = this.league();
    if (!s || !l || !confirm(`Remove ${l.name}?`)) return;
    s.leagues = s.leagues.filter(x => x !== l);
    for (const x of s.leagues) {
      x.promotion = x.promotion.filter(m => m.to !== l.id);
      x.relegation = x.relegation.filter(m => m.to !== l.id);
      x.playoffs = x.playoffs.filter(p => p.to !== l.id);
    }
    this.leagueId.set(s.leagues[0]?.id ?? null);
    this.view.set('overview');
    this.changed();
  }

  // cups

  protected addCup(kind: CupStructure['kind']) {
    const s = this.structure();
    if (!s) return;
    const prefix = s.leagues[0]?.id.split('-')[0] || s.name.toLowerCase().replace(/[^a-z]/g, '').slice(0, 3);
    let n = s.cups.length + 1;
    const taken = new Set([...s.leagues.map(l => l.id), ...s.cups.map(c => c.id)]);
    while (taken.has(`${prefix}-cup${n}`)) n++;
    const cup: CupStructure = kind === 'knockout'
      ? { id: `${prefix}-cup${n}`, name: 'New cup', kind, rounds: [{ id: 'f', name: 'Final', date: s.season.ends, legs: 1, ifLevel: 'extra_time', venue: 'neutral', draw: 'open' }], entries: [], participants: [], verify: [] }
      : { id: `${prefix}-cup${n}`, name: 'New super cup', kind, rounds: [{ id: 'f', name: 'Super cup', date: s.season.starts, legs: 1, ifLevel: 'penalties', venue: 'neutral', draw: 'open' }], entries: [], participants: [], fallback: null, verify: [] };
    s.cups.push(cup);
    this.openLeague(cup.id, 0);
    this.changed();
  }

  protected removeCup() {
    const s = this.structure();
    const c = this.cup();
    if (!s || !c || !confirm(`Remove ${c.name}?`)) return;
    s.cups = s.cups.filter(x => x !== c);
    for (const x of s.cups) {
      x.participants = x.participants.filter(p => p.cup !== c.id);
      if (x.fallback?.cup === c.id) x.fallback = null;
    }
    this.leagueId.set(s.leagues[0]?.id ?? null);
    this.view.set('overview');
    this.changed();
  }

  // saving and starting

  async save() {
    const c = this.country();
    const s = this.structure();
    if (!c || !s || !this.dirty()) return;
    await this.notify.guard(async () => {
      this.show(await this.api.saveCountry(c.gameId, s));
      this.dirty.set(false);
      this.notify.info(`Saved ${c.name}`);
    });
  }

  protected async revert() {
    const c = this.country();
    if (!c) return;
    this.dirty.set(false);
    await this.notify.guard(async () => this.show(await this.api.country(c.gameId)));
  }

  protected async start(draft: boolean) {
    const c = this.country();
    if (!c) return;
    await this.notify.guard(async () => {
      this.show(await this.api.startCountry(c.gameId, draft));
      this.notify.info(draft ? `Drafted ${this.structure()?.leagues.length} leagues from the data: check every one` : `Started ${c.name}`);
    });
  }
}
