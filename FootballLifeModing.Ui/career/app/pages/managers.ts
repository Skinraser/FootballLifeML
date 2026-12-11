import { Component, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { Column, DataList } from '@ui/shared/data-list';
import { Crest } from '@ui/shared/crest';
import { ManagerProfile, ManagerRow } from '../core/models';
import { ordinal } from '../core/format';
import { CareerPage } from '../shared/career-page';
import { MANAGER_STYLES, initials, monthYear, openManager, wdl } from '../shared/manager-card';
import { WORLD_TABS, WORLD_TAB_NAMES } from '../shared/world-tabs';

const GROUPS: { id: ManagerRow['group']; name: string; note: string }[] = [
  { id: 'work', name: 'In work', note: 'Every dugout in the world but yours. A board that sacks its man looks for the next one among those out of work.' },
  { id: 'free', name: 'Out of work', note: 'Out of work: sacked, not renewed, or left. A board with a job looks here first, for the best man whose record fits it.' },
  { id: 'coming', name: 'Coming through', note: 'Former players who have stopped and want to manage. Their style is how they played; a first job comes to them below where their name would reach.' },
];

/**
 * The World's managers (/world/managers), in the club rankings' layout: one list, split by
 * In work / Out of work / Coming through, and the man you point at opened out beside it. A
 * opens his own page.
 */
@Component({
  selector: 'fl-managers',
  imports: [DataList, Crest],
  template: `
    <div class="screen cr-screen">
      <div class="cr-main">
        <section class="panel cr-card">
          <div class="card-head">
            <h1 class="h">Managers</h1>
            <span class="muted sub">every dugout in the world, and who is waiting for one</span>
          </div>
          <div class="list-bar">
            @for (g of groups; track g.id; let i = $index) {
              <button class="seg" tabindex="-1" [class.on]="group() === i" (click)="setGroup(i)">{{ g.name }} · {{ count(g.id).toLocaleString('en-GB') }}</button>
            }
          </div>
          <app-data-list [items]="rows()" [columns]="columns" [idOf]="id" [selectedId]="current()?.id ?? null"
                         (select)="point($event)" (open)="open($event)"
                         [emptyText]="loading() ? 'Reading the dugouts…' : 'Nobody here.'" />
          <p class="note">{{ groups[group()].note }}</p>
        </section>

        <aside class="panel cr-side">
          @if (current(); as r) {
            <button class="who" (click)="open(r)">
              <span class="face" [class.ex]="r.exPlayer"><span>{{ initials(r.name) }}</span></span>
              <div><b class="h">{{ r.name }}</b>
                <div class="muted crest-line">
                  @if (r.nationId) { <fl-crest kind="nations" [id]="r.nationId" [name]="r.nation ?? ''" style="--crest-size: 14px" /> }
                  {{ r.nation ?? 'No country' }} · {{ r.age }}</div></div>
            </button>
            @if (shownProfile(); as p) {
              <div class="style-tile"><span class="kk">His style</span><b>{{ p.style }} · {{ p.formation }}</b><p>{{ p.styleNote ?? p.how }}</p></div>
              <div class="tiles">
                <div class="tile"><span class="k">Seasons</span><b class="n gold">{{ p.seasons }}</b></div>
                <div class="tile"><span class="k">Trophies</span><b class="n">{{ p.trophies }}</b></div>
                @if (p.status === 'free' && p.outForMonths !== null) {
                  <div class="tile"><span class="k">Out for</span><b class="n">{{ outFor(p.outForMonths) }}</b></div>
                } @else if (p.asPlayer) {
                  <div class="tile"><span class="k">As player</span><b class="n">{{ p.asPlayer.bestLevel }}</b></div>
                } @else {
                  <div class="tile"><span class="k">v you</span><b class="n">{{ wdl(p.against) }}</b></div>
                }
              </div>
              <span class="label">Last five seasons</span>
              <div class="seasons">
                @for (s of lastFive(); track $index) {
                  <div class="sea"><span>{{ s.season.length > 7 ? s.season : s.season.slice(2) }}</span>
                    <span class="crest-line"><fl-crest kind="clubs" [id]="s.clubId" [name]="s.club" style="--crest-size: 16px" />
                      {{ s.beforeCareer ? s.club + ' · before the career' : [s.club, s.finished ? ordinal(s.finished) : null, s.honours, s.verdict === 'Sacked' ? 'sacked' : null].filter(nonEmpty).join(' · ') }}</span></div>
                } @empty { <p class="muted small">No seasons in charge yet.</p> }
              </div>
              @if (p.knownFor.length) {
                <div class="tags">@for (t of p.knownFor; track t.label) { <span class="tag" [class]="'tag ' + t.tone">{{ t.label }}</span> }</div>
              }
            }
          } @else {
            <p class="muted">Point at a manager to see his seasons.</p>
          }
        </aside>
      </div>
    </div>
  `,
  styles: `
    .cr-screen { grid-template-rows: minmax(0, 1fr) auto; }
    .cr-main { display: grid; grid-template-columns: minmax(0, 1fr) 360px; gap: 18px; min-height: 0; }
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
    .who { all: unset; cursor: pointer; display: flex; align-items: center; gap: 12px; }
    .who .h { font: 700 20px/1.1 var(--heading); }
    .crest-line { display: flex; align-items: center; gap: 6px; font-size: 12px; margin-top: 4px; min-width: 0; }
    .tiles { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 8px; }
    .tile { padding: 10px; border-radius: 10px; background: rgba(0, 0, 0, .25); display: flex; flex-direction: column; gap: 4px; }
    .tile .k { font-size: 11px; color: var(--faint); }
    .tile .n { font: 700 20px var(--heading); white-space: nowrap; }
    .tile .n.gold { color: var(--accent); }
    .label { font: 600 10px var(--body-font); letter-spacing: .16em; text-transform: uppercase; color: var(--faint); }
    .small { font-size: 12px; margin: 0; }
    .muted { color: var(--muted); }
    .seasons { display: flex; flex-direction: column; gap: 8px; }
    .sea { display: grid; grid-template-columns: 52px minmax(0, 1fr); align-items: center; gap: 10px; font-size: 12px; }
    .sea .crest-line { margin: 0; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    ${MANAGER_STYLES}
    @media (max-width: 1100px) {
      .cr-screen { overflow: auto; }
      .cr-main { grid-template-columns: minmax(0, 1fr); grid-template-rows: minmax(420px, 1fr) auto; }
      .cr-card app-data-list { min-height: 300px; }
    }
  `,
})
export class ManagersPage extends CareerPage {
  private readonly router = inject(Router);
  protected override readonly tabs = WORLD_TAB_NAMES;
  protected override readonly hints = 'A His page · Y In work / Out of work / Coming through · LT / RT View';
  protected override readonly hasSecondary = true;
  protected readonly groups = GROUPS;
  protected readonly group = signal(0);
  protected readonly all = signal<ManagerRow[]>([]);
  protected readonly loading = signal(true);
  private readonly pointed = signal<number | null>(null);
  protected readonly p = signal<ManagerProfile | null>(null);
  protected readonly initials = initials;
  protected readonly ordinal = ordinal;
  protected readonly wdl = wdl;
  protected readonly monthYear = monthYear;
  protected readonly nonEmpty = (x: unknown) => x !== null && x !== undefined && x !== '';

  protected readonly rows = computed(() => this.all().filter(r => r.group === GROUPS[this.group()].id));
  protected readonly current = computed(() => this.rows().find(r => r.id === this.pointed()) ?? this.rows()[0] ?? null);
  /** The profile beside the list, only once it is the one pointed at: never the last man's under this one's name. */
  protected readonly shownProfile = computed(() => { const p = this.p(); return p && p.id === this.current()?.id ? p : null; });
  protected readonly lastFive = computed(() => (this.shownProfile()?.record ?? []).slice(0, 5));

  protected readonly columns: Column<ManagerRow>[] = [
    { label: 'Manager', value: r => r.name, width: 'minmax(170px, 1.3fr)', kind: 'strong', crest: r => ({ kind: 'nations', id: r.nationId, name: r.nation ?? '' }) },
    { label: 'Club', value: r => r.club ?? '—', width: 'minmax(170px, 1.4fr)', crest: r => ({ kind: 'clubs', id: r.clubId, name: r.club ?? '' }) },
    { label: 'Style', value: r => r.style, width: 'minmax(110px, .8fr)' },
    { label: 'Age', value: r => r.age, width: '52px', align: 'end' },
    { label: 'Name', value: r => r.reputation, width: '60px', align: 'end', kind: 'muted' },
    { label: '', value: r => r.note ?? '', width: 'minmax(140px, 1fr)', kind: 'muted' },
  ];

  protected readonly id = (r: ManagerRow) => r.id;

  protected outFor(months: number) {
    return months < 12 ? `${months} mo` : `${Math.floor(months / 12)} yr`;
  }

  protected count(g: ManagerRow['group']) {
    return this.all().filter(r => r.group === g).length;
  }

  protected setGroup(i: number) {
    this.group.set(i);
    this.pointed.set(null);
    void this.loadProfile();
  }

  protected point(r: ManagerRow) {
    this.pointed.set(r.id);
    void this.loadProfile();
  }

  protected open(r: ManagerRow) {
    openManager(this.router, r.id);
  }

  private async loadProfile() {
    const id = this.current()?.id;
    if (!id) { this.p.set(null); return; }
    const p = await this.api.managerProfile(id).catch(() => null);
    if (this.current()?.id === id) this.p.set(p);
  }

  protected async load() {
    this.tab.set(WORLD_TABS.indexOf('/world/managers'));
    this.all.set((await this.api.managers().catch(() => ({ rows: [] }))).rows);
    this.loading.set(false);
    await this.loadProfile();
  }

  /** Y: the next of In work, Out of work and Coming through. */
  protected override secondary() {
    this.setGroup((this.group() + 1) % GROUPS.length);
  }

  /** LT / RT move along the World section's tabs, each a page of its own. */
  protected override selectTab(i: number) {
    void this.router.navigateByUrl(WORLD_TABS[i]);
  }
}
