import { Component, computed, signal } from '@angular/core';
import { Column, DataList } from '@ui/shared/data-list';
import { debounce } from '@ui/shared/debounce';
import { money } from '../../core/format';
import { SearchQuery, SearchRow, TransferFit } from '../../core/models';
import { AVAILABILITY } from '../../shared/search-filters';
import { TransferStep, TxBar, TX_STYLES, joinWord, worthLabel } from './common';
import { QuickDone, TxQuickActions } from './quick-actions';

const SORTS = [
  { key: 'fit', label: 'Best fit for us' }, { key: 'level', label: 'Level' }, { key: 'potential', label: 'Potential' },
  { key: 'value', label: 'Fee, lowest first' }, { key: 'wage', label: 'Wage, lowest first' }, { key: 'age', label: 'Youngest first' },
  { key: 'contract', label: 'Contract ends soonest' },
];

/**
 * Who the search found: seven columns, big enough to read from the sofa, and beside them the one
 * thing that decides whether a man is worth opening — where he would play for you, and what he
 * would cost. A opens him, X shortlists him, Y goes back to the filters, LT / RT turn the page;
 * right off the list are the offer, the loan, the shortlist and a scout, without opening him.
 */
@Component({
  selector: 'fl-transfers-results',
  imports: [DataList, TxBar, TxQuickActions],
  template: `
    <div class="tx">
      <fl-tx-bar [crumbs]="['Transfers', flow.title(), found()]" />
      <div class="results">
        <section class="list">
          <div class="filterbar">
            @for (c of chips(); track c.label) {
              <span class="fchip">{{ c.label }}</span>
            }
            <span class="sp"></span>
            <button type="button" class="sort" tabindex="-1" (click)="nextSort()"><kbd>View</kbd>Sort: <b>{{ sortLabel() }}</b></button>
          </div>
          <app-data-list class="rows" [items]="rows()" [columns]="columns" [idOf]="idOf" [selectedId]="flow.focused()"
                         (select)="pick($event)" (open)="openPlayer($event)"
                         [emptyText]="result() ? 'Nobody matches. Press Y to loosen a filter.' : 'Searching…'" />
          <div class="pager">
            <span>{{ pageLabel() }}</span>
            @if (result()?.capped) { <span class="muted">· only the strongest 5,000 were read: narrow it to see more</span> }
          </div>
        </section>
        <aside class="card preview">
          @if (row(); as r) {
            <span class="k">{{ r.club ?? 'Free agent' }}{{ r.league ? ' · ' + r.league : '' }}</span>
            <h3 class="name">{{ r.name }}</h3>
            <span class="muted">{{ r.position }}{{ r.alt ? ' · also ' + r.alt : '' }} · {{ r.age }} · {{ r.nation ?? '' }}</span>
            @if (fit()?.playerId === r.id) { <div class="verdict">{{ fit()!.fit }}</div> }
            <div class="three">
              @if (r.loanShare != null) { <div><span class="k">You pay</span><b>{{ r.loanShare }}%</b></div> }
              @else { <div><span class="k">Fee</span><b>{{ r.clubId ? money(r.fee) : 'Free' }}</b></div> }
              <div><span class="k">Wage</span><b>{{ r.wage ? money(r.wage) : '—' }}</b></div>
              <div><span class="k">Contract</span><b>{{ r.status === 'listed' ? 'Listed' : r.contractEnds?.slice(0, 4) ?? '—' }}</b></div>
            </div>
            <div class="lines">
              <div><span>Your scouts</span><b>{{ r.word }}</b></div>
              <div><span>Would he come?</span><b><span class="join" [attr.data-join]="r.join">{{ joinWord(r.join) }}</span></b></div>
              @if (r.joinWhy) { <div><span>Why</span><b class="why">{{ r.joinWhy }}</b></div> }
            </div>
            <fl-tx-quick [target]="r" (done)="quickDone(r, $event)" />
          } @else {
            <p class="empty">Move down the list to see who a player is.</p>
          }
        </aside>
      </div>
    </div>
  `,
  styles: [TX_STYLES, `
    .results { flex: 1; min-height: 0; display: grid; grid-template-columns: minmax(0, 1fr) 380px; gap: 18px; }
    .list { min-height: 0; display: flex; flex-direction: column; gap: 10px; }
    .filterbar { display: flex; flex-wrap: wrap; gap: 6px; align-items: center; }
    .fchip { height: 30px; padding: 0 12px; border-radius: 999px; border: 0; background: var(--accent-soft); color: var(--accent); font: 600 13px var(--body-font); display: inline-flex; align-items: center; }
    .sp { flex: 1; }
    .sort { height: 34px; padding: 0 14px; border-radius: 10px; border: 1px solid var(--line-strong); background: var(--inset); color: var(--muted);
      font: 500 13px var(--body-font); cursor: pointer; }
    .sort b { color: var(--text); }
    .sort { display: inline-flex; align-items: center; gap: 8px; }
    .sort kbd { font: 800 10px var(--body-font); padding: 3px 6px; border-radius: 6px; background: var(--panel-3); color: var(--muted); }
    .rows { flex: 1; min-height: 0; }
    :host ::ng-deep .rows .row { min-height: 48px; font-size: 15px; }
    .pager { color: var(--muted); font-size: 13px; display: flex; gap: 6px; }
    .preview { overflow: auto; }
    .name { font: 800 28px/1 var(--heading) !important; }
    .three { display: grid; grid-template-columns: repeat(3, 1fr); gap: 8px; }
    .three div { padding: 10px 12px; border-radius: 11px; background: var(--inset); }
    .three b { display: block; font: 700 21px var(--heading); }
    .why { font: 500 13px var(--body-font) !important; color: var(--muted); }
  `],
})
export class TransfersResultsPage extends TransferStep {
  protected override readonly hints = 'A Profile · X Shortlist · → Offer, loan, scout · Y Filters · View Sort · LT / RT Page · B Back';
  protected override readonly hasSecondary = true;
  protected override readonly hasThird = true;
  protected override readonly up = '/transfers/search';
  protected readonly joinWord = joinWord;
  protected readonly result = this.flow.result;
  protected readonly rows = computed(() => this.result()?.rows ?? []);
  protected readonly row = computed(() => this.rows().find(r => r.id === this.flow.focused()) ?? null);
  protected readonly fit = signal<TransferFit | null>(null);
  protected readonly idOf = (r: SearchRow) => r.id;
  protected readonly columns: Column<SearchRow>[] = [
    { label: 'Pos', value: r => r.position, width: '60px' },
    { label: 'Player', value: r => r.injured ? `${r.name} (injured)` : r.name, kind: 'strong' },
    { label: 'Age', value: r => r.age, width: '50px', align: 'end' },
    { label: 'Level', value: r => r.levelRead || r.level, width: '76px', align: 'center' },
    { label: 'Club', value: r => r.club ?? 'Free agent', kind: 'muted', crest: r => ({ kind: 'clubs' as const, id: r.clubId ?? null, name: r.club ?? '' }) },
    // what his club wants, the same figure his profile and an offer start from; your scouts' guess
    // at what he is worth is on his profile, named as a guess
    { label: 'Fee', value: r => r.loanShare != null ? 'Loan' : r.clubId ? money(r.fee) : 'Free', width: '80px', align: 'end' },
    { label: 'Join?', value: r => joinWord(r.join), width: '84px', kind: 'badge' },
    { label: '★', value: r => r.shortlisted, width: '34px', align: 'center', kind: 'check' },
  ];
  private readonly loadFit = debounce(() => void this.fitNow(), 200);

  protected readonly found = computed(() => {
    const r = this.result();
    return r ? `${r.total >= 5000 ? '5,000+' : r.total.toLocaleString('en-GB')} players` : 'Searching…';
  });
  protected readonly sortLabel = computed(() => SORTS.find(s => s.key === (this.flow.query().sort ?? 'fit'))?.label ?? 'Best fit');
  protected readonly pageLabel = computed(() => {
    const r = this.result();
    if (!r || r.total === 0) return '';
    return `${r.page * r.pageSize + 1}–${Math.min(r.total, (r.page + 1) * r.pageSize)} of ${r.total.toLocaleString('en-GB')}`;
  });

  protected readonly chips = computed(() => {
    const q = this.flow.query();
    const o = this.flow.options();
    const out: { label: string; clear: Partial<SearchQuery> }[] = [];
    if (q.text) out.push({ label: `“${q.text}”`, clear: { text: null } });
    if (q.positions?.length) out.push({ label: q.positions.join(', '), clear: { positions: null } });
    if (q.minAge || q.maxAge) out.push({ label: q.minAge && q.maxAge ? `age ${q.minAge}–${q.maxAge}` : q.maxAge ? `up to ${q.maxAge}` : `${q.minAge}+`, clear: { minAge: null, maxAge: null } });
    if (q.minLevel) out.push({ label: `level ${q.minLevel}+`, clear: { minLevel: null } });
    if (q.minPotential) out.push({ label: `potential ${q.minPotential}+`, clear: { minPotential: null } });
    if (q.maxFee) out.push({ label: `fee ≤ ${money(q.maxFee)}`, clear: { maxFee: null } });
    if (q.maxWage) out.push({ label: `wage ≤ ${money(q.maxWage)}`, clear: { maxWage: null } });
    if (q.minValue || q.maxValue) out.push({ label: worthLabel(q), clear: { minValue: null, maxValue: null } });
    if (q.affordable) out.push({ label: 'affordable', clear: { affordable: false } });
    if (q.availability) out.push({ label: (AVAILABILITY.find(a => a.key === q.availability)?.label ?? q.availability).toLowerCase(), clear: { availability: null } });
    if (q.willing) out.push({ label: 'would come', clear: { willing: false } });
    if (q.hideInjured) out.push({ label: 'fit', clear: { hideInjured: false } });
    if (q.hideRivals) out.push({ label: 'no rivals', clear: { hideRivals: false } });
    if (q.confederation) out.push({ label: o?.confederations.find(c => c.id === q.confederation)?.name ?? 'confederation', clear: { confederation: null } });
    if (q.countries?.length) out.push({ label: `${q.countries.length} countr${q.countries.length === 1 ? 'y' : 'ies'}`, clear: { countries: null } });
    if (q.league) out.push({ label: o?.leagues.find(l => l.id === q.league)?.name ?? 'league', clear: { league: null, club: null } });
    if (q.club) out.push({ label: this.flow.clubName() ?? 'one club', clear: { club: null } });
    if (q.nationality) out.push({ label: `${o?.countries.find(c => c.id === q.nationality)?.name ?? ''} nationality`, clear: { nationality: null } });
    if (q.clubLevels?.length) out.push({ label: `${q.clubLevels.join('/')} clubs`, clear: { clubLevels: null } });
    if (q.foot != null) out.push({ label: q.foot === 1 ? 'left foot' : 'right foot', clear: { foot: null } });
    if (q.minHeight) out.push({ label: `${q.minHeight}cm+`, clear: { minHeight: null } });
    if (q.skill) out.push({ label: q.skill, clear: { skill: null } });
    if (q.personality) out.push({ label: q.personality, clear: { personality: null } });
    if (q.knowledge) out.push({ label: q.knowledge, clear: { knowledge: null } });
    if (q.shortlistOnly) out.push({ label: 'shortlist', clear: { shortlistOnly: false } });
    return out;
  });

  protected async load() {
    await this.flow.loadLists();
    await this.search();
  }

  /** Runs the search as it stands, keeping the row you were on when it is still in the list. */
  private async search() {
    const asked = this.flow.query();
    if (this.flow.result()?.page !== asked.page) this.flow.result.set(null);
    const r = await this.api.find(asked);
    if (this.flow.query() !== asked) return;
    this.flow.result.set(r);
    const at = r.rows.findIndex(x => x.id === this.flow.focused());
    const focus = at >= 0 ? at : 0;
    this.flow.focused.set(r.rows[focus]?.id ?? null);
    this.loadFit();
    setTimeout(() => document.querySelector<HTMLElement>(`.tx [data-list] [data-index="${focus}"]`)?.focus()
      ?? document.querySelector<HTMLElement>('.tx [data-list]')?.focus(), 60);
  }

  private async fitNow() {
    const id = this.flow.focused();
    if (id === null) { this.fit.set(null); return; }
    const f = await this.api.transferFit(id).catch(() => null);
    if (this.flow.focused() === id) this.fit.set(f);
  }

  protected pick(r: SearchRow) {
    this.flow.focused.set(r.id);
    this.loadFit();
  }

  protected openPlayer(r: SearchRow) {
    this.flow.focused.set(r.id);
    this.flow.list.set(this.rows().map(x => x.id));
    void this.router.navigate(['/transfers/player', r.id]);
  }

  protected clear(patch: Partial<SearchQuery>) {
    this.flow.set(patch);
    void this.notify.guard(() => this.search());
  }

  protected nextSort() {
    const at = SORTS.findIndex(s => s.key === (this.flow.query().sort ?? 'fit'));
    this.flow.set({ sort: SORTS[(at + 1) % SORTS.length].key });
    void this.notify.guard(() => this.search());
  }

  /** A button beside the list did something to him: his row shows it. */
  protected quickDone(r: SearchRow, d: QuickDone) {
    if (d.kind === 'shortlist') this.markShortlisted(r.id, d.on);
    else void this.notify.guard(() => this.search());
  }

  private markShortlisted(id: number, on: boolean) {
    const res = this.flow.result();
    if (res) this.flow.result.set({ ...res, rows: res.rows.map(x => x.id === id ? { ...x, shortlisted: on } : x) });
  }

  /** X: on or off the shortlist, for the row you are on. */
  protected override primary() {
    const r = this.row();
    if (!r) return;
    void this.notify.guard(async () => {
      await this.api.setShortlisted(r.id, !r.shortlisted);
      this.markShortlisted(r.id, !r.shortlisted);
      this.notify.info(r.shortlisted ? `${r.name} is off your shortlist` : `${r.name} is on your shortlist`);
    });
  }

  protected override secondary() { void this.router.navigateByUrl('/transfers/refine'); }

  /** View: the next sort. */
  protected override third() { this.nextSort(); }

  /** LT / RT: the page before or after. */
  protected override tabStep(step: number): boolean {
    const r = this.result();
    if (!r) return true;
    const page = r.page + step;
    if (page < 0 || page * r.pageSize >= r.total) return true;
    this.flow.query.set({ ...this.flow.query(), page });
    this.flow.focused.set(null);
    void this.notify.guard(() => this.search());
    return true;
  }
}
