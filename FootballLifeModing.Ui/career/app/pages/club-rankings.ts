import { Component, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { Column, DataList } from '@ui/shared/data-list';
import { Crest } from '@ui/shared/crest';
import { ClubRankingView, ClubRankRow } from '../core/models';
import { CareerPage } from '../shared/career-page';
import { WORLD_TABS, WORLD_TAB_NAMES } from '../shared/world-tabs';

type Row = ClubRankRow & { key: number };

/** "2025/26" → "25/26", so a season's head fits on one line. */
const season = (label: string) => label.replace(/\b(19|20)(\d\d)\/(\d\d)\b/, '$2/$3');

/**
 * The confederations' rankings of their clubs. UEFA's club coefficient and CAF's club ranking are
 * kept as the career plays — the published seasons, then one for every edition played — and are
 * what UEFA hands a title holder's vacated place out by; CONCACAF's and CONMEBOL's are shown as
 * their files published them. The panel beside follows the club you point at.
 */
@Component({
  selector: 'fl-club-rankings',
  imports: [DataList, Crest],
  template: `
    <div class="screen cr-screen">
      <div class="cr-main">
        <section class="panel cr-card">
          <div class="card-head">
            <h1 class="h">Club coefficients</h1>
            <span class="muted sub">{{ shown()?.name }}{{ shown() && !shown()!.live ? ' · as published' : '' }}</span>
          </div>
          <div class="list-bar">
            @for (r of rankings(); track r.bodyId + r.rankingId) {
              <button class="seg" tabindex="-1" [class.on]="shown() === r" (click)="pick(r)">{{ r.bodyName }}</button>
            }
          </div>
          @if ((shown()?.seasons?.length ?? 0) > 1) {
            <div class="list-bar">
              <span class="label">As it stood after</span>
              @for (s of shown()!.seasons!; track $index; let i = $index) {
                <button class="seg" tabindex="-1" [class.on]="shown()!.back === i" (click)="pickSeason(i)">{{ s }}{{ i === shown()!.seasons!.length - 1 ? ' · published' : '' }}</button>
              }
            </div>
          }
          <app-data-list [items]="rows()" [columns]="columns()" [idOf]="id" [selectedId]="picked() ?? yours()"
                         (select)="picked.set($event.key)"
                         [emptyText]="loading() ? 'Reading the rankings…' : 'None of the structure files ranks its clubs.'" />
          <p class="note">{{ note() }}</p>
        </section>

        <aside class="panel cr-side">
          @if (current(); as r) {
            <div class="who">
              @if (r.clubId) { <fl-crest kind="clubs" [id]="r.clubId" [name]="r.club" style="--crest-size: 48px" /> }
              <div><b class="h">{{ r.club }}</b>
                <div class="muted crest-line"><fl-crest kind="nations" [id]="r.nationId || null" [name]="r.nation" style="--crest-size: 14px" />{{ r.nation }}</div></div>
            </div>
            <div class="tiles">
              <div class="tile"><span class="k">Rank</span><b class="n gold">{{ r.rank }}</b></div>
              <div class="tile"><span class="k">{{ shown()?.live === false && shown()!.columns.length === 1 ? 'Rating' : 'Coefficient' }}</span><b class="n">{{ num(r.total) }}</b></div>
              <div class="tile"><span class="k">Since last season</span>
                <b class="n" [class.up]="r.moved > 0" [class.down]="r.moved < 0">{{ r.moved > 0 ? '+' + r.moved : r.moved || '—' }}</b></div>
            </div>
            @if (r.floored) { <p class="muted small">Its own points are below a fifth of {{ r.nation }}'s coefficient, so it has that instead.</p> }
            <span class="label">Season by season</span>
            <div class="seasons">
              @for (c of shown()?.columns ?? []; track $index; let i = $index) {
                <div class="sea"><span>{{ c }}</span><i><b [style.width.%]="pct(r.values[i])"></b></i><span class="n">{{ num(r.values[i]) }}</span></div>
              }
            </div>
          } @else {
            <p class="muted">Point at a club to see its seasons.</p>
          }
        </aside>
      </div>
    </div>
  `,
  styles: `
    .cr-screen { grid-template-rows: minmax(0, 1fr) auto; }
    .cr-main { display: grid; grid-template-columns: minmax(0, 1fr) 340px; gap: 18px; min-height: 0; }
    .cr-card { display: flex; flex-direction: column; min-height: 0; background: var(--card-face); }
    .cr-card app-data-list { flex: 1; min-height: 0; }
    .card-head { display: flex; align-items: center; gap: 14px; padding-bottom: 14px; }
    .card-head .h { font: 700 28px/1 var(--heading); margin: 0; }
    .card-head .sub { font-size: 12px; }
    .list-bar { display: flex; align-items: center; gap: 8px; padding-bottom: 12px; flex-wrap: wrap; }
    .seg { font: 600 12px var(--body-font); padding: 8px 14px; border: 0; border-radius: 9px; cursor: pointer;
      background: rgba(255, 255, 255, .04); color: var(--muted); }
    .seg.on { background: var(--accent); color: #1A1205; }
    .note { margin: 10px 2px 0; font-size: 12px; opacity: .65; }
    .cr-side { display: flex; flex-direction: column; gap: 14px; min-height: 0; overflow: auto; }
    .who { display: flex; align-items: center; gap: 12px; }
    .who .h { font: 700 20px/1.1 var(--heading); }
    .crest-line { display: flex; align-items: center; gap: 6px; font-size: 12px; margin-top: 4px; }
    .tiles { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 8px; }
    .tile { padding: 10px; border-radius: 10px; background: rgba(0, 0, 0, .25); display: flex; flex-direction: column; gap: 4px; }
    .tile .k { font-size: 11px; color: var(--faint); }
    .tile .n { font: 700 20px var(--heading); }
    .tile .n.gold { color: var(--accent); } .tile .n.up { color: var(--good); } .tile .n.down { color: var(--danger); }
    .label { font: 600 10px var(--body-font); letter-spacing: .16em; text-transform: uppercase; color: var(--faint); }
    .small { font-size: 12px; margin: 0; }
    .seasons { display: flex; flex-direction: column; gap: 6px; }
    .sea { display: grid; grid-template-columns: 64px minmax(0, 1fr) 60px; align-items: center; gap: 10px; font-size: 12px; }
    .sea i { height: 6px; border-radius: 3px; background: rgba(255, 255, 255, .06); overflow: hidden; }
    .sea b { display: block; height: 100%; background: var(--accent); }
    .sea .n { text-align: right; color: var(--muted); font-variant-numeric: tabular-nums; }
    /* a narrow window puts the panel under the table, which keeps room for its rows and lets the page scroll */
    @media (max-width: 1100px) {
      .cr-screen { overflow: auto; }
      .cr-main { grid-template-columns: minmax(0, 1fr); grid-template-rows: minmax(420px, 1fr) auto; }
      .cr-card app-data-list { min-height: 300px; }
    }
  `,
})
export class ClubRankingsPage extends CareerPage {
  private readonly router = inject(Router);
  protected override readonly tabs = WORLD_TAB_NAMES;
  protected override readonly hints = '▲ ▼ List · LT / RT View';

  protected readonly rankings = signal<ClubRankingView[]>([]);
  private readonly ranking = signal('');
  protected readonly picked = signal<number | null>(null);
  protected readonly loading = signal(true);

  /** The ranking shown: the one picked, else the one your club is in, else UEFA's, else the first. */
  protected readonly shown = computed(() => {
    const all = this.rankings();
    return all.find(r => r.bodyId + r.rankingId === this.ranking())
      ?? all.find(r => r.rows.some(x => x.yours)) ?? all.find(r => r.bodyId === 'uefa') ?? all[0] ?? null;
  });

  protected readonly rows = computed<Row[]>(() => (this.shown()?.rows ?? []).map((r, key) => ({ ...r, key })));
  protected readonly yours = computed(() => this.rows().find(r => r.yours)?.key ?? null);
  protected readonly current = computed(() => {
    const k = this.picked() ?? this.yours();
    return this.rows().find(r => r.key === k) ?? this.rows()[0] ?? null;
  });

  /** Whole numbers where every value is one (CAF's points, CONCACAF's rating), else three decimals. */
  private readonly decimals = computed(() =>
    this.rows().every(r => [...r.values, r.total].every(v => v === null || Math.abs(v - Math.round(v)) < 1e-6)) ? 0 : 3);

  /** The best single season of the ranking: what the panel's bars are measured against. */
  private readonly top = computed(() => Math.max(1, ...this.rows().flatMap(r => r.values.map(v => v ?? 0))));

  protected readonly columns = computed<Column<Row>[]>(() => {
    const cols = this.shown()?.columns ?? [];
    return [
      { label: '#', value: r => r.rank, width: '44px', align: 'end' },
      { label: '', value: r => (r.moved > 0 ? `+${r.moved}` : r.moved < 0 ? `${r.moved}` : ''), width: '40px', align: 'center', kind: 'muted' },
      { label: 'Club', value: r => r.club, width: 'minmax(160px, 1.4fr)', crest: r => ({ kind: 'clubs' as const, id: r.clubId, name: r.club }) },
      { label: 'Association', value: r => r.nation, width: 'minmax(110px, 1fr)', crest: r => ({ kind: 'nations' as const, id: r.nationId || null, name: r.nation }) },
      ...cols.map((label, i) => ({
        label: season(label), value: (r: Row) => this.num(r.values[i]), width: 'minmax(56px, 72px)', align: 'end' as const,
        kind: (i === cols.length - 1 && this.shown()?.live ? 'text' : 'muted') as 'text' | 'muted',
      })),
      { label: cols.length === 1 ? 'Total' : 'Coefficient', value: r => this.num(r.total) + (r.floored ? '*' : ''), width: '104px', align: 'end', kind: 'strong' },
    ];
  });

  protected readonly note = computed(() => {
    const r = this.shown();
    if (!r) return '';
    if (!r.live) return 'As the file published it: the career does not keep this ranking from its own matches.';
    if (r.back && r.seasons) return `The ranking as it stood after ${r.seasons[r.back]}: the seasons it counted then.`;
    return r.bodyId === 'uefa'
      ? "The file's published seasons, then one for every season played; the last column is the one being played. "
        + '* is a club whose own points are below a fifth of its association\'s coefficient. '
        + "A title holder's vacated Champions League place goes by this ranking."
      : "The file's published seasons, then one for every season played; the last column is the one being played.";
  });

  protected readonly id = (r: Row) => r.key;

  /** A number as the ranking prints it; a season not played is a dash. */
  protected num(v: number | null | undefined) {
    return v === undefined ? '' : v === null ? '–' : v.toFixed(this.decimals());
  }

  protected pct(v: number | null | undefined) {
    return Math.max(1, Math.min(100, ((v ?? 0) / this.top()) * 100));
  }

  protected pick(r: ClubRankingView) {
    this.ranking.set(r.bodyId + r.rankingId);
    this.picked.set(null);
  }

  /** The shown ranking as it stood after one of its seasons: 0 the latest, each one more a season further back. */
  protected async pickSeason(back: number) {
    const r = this.shown();
    if (!r || r.back === back) return;
    const [view] = await this.api.clubRankings({ body: r.bodyId, ranking: r.rankingId, back }).catch(() => []);
    if (!view) return;
    const key = view.bodyId + view.rankingId;
    this.rankings.update(all => all.map(x => (x.bodyId + x.rankingId === key ? view : x)));
    this.ranking.set(key);
    this.picked.set(null);
  }

  protected async load() {
    this.tab.set(WORLD_TABS.indexOf('/world/clubs'));
    this.rankings.set(await this.api.clubRankings().catch(() => []));
    this.loading.set(false);
  }

  /** LT / RT move along the World section's tabs, each a page of its own. */
  protected override selectTab(i: number) {
    void this.router.navigateByUrl(WORLD_TABS[i]);
  }
}
