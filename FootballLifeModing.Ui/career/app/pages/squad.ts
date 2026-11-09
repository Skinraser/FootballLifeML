import { Component, computed, signal } from '@angular/core';
import { Column, DataList } from '@ui/shared/data-list';
import { money, status } from '../core/format';
import { SquadRow } from '../core/models';
import { BetweenJobs } from '../shared/between-jobs';
import { CareerPage } from '../shared/career-page';
import { PageHead } from '../shared/page-head';
import { PlayerCardView } from '../shared/player-card';

/** The four lines a player belongs to, in the order a team sheet is written. */
const LINES = ['Goalkeepers', 'Defenders', 'Midfielders', 'Forwards'];

/** What the chips above the list say, in the same order. */
const LINE_CHIPS = ['GK', 'DEF', 'MID', 'ATT'];

/** Your players: who they are, what they cost and what they are doing; the selected one's card beside it. */
@Component({
  selector: 'fl-squad',
  imports: [BetweenJobs, DataList, PageHead, PlayerCardView],
  template: `
    <div class="screen squad">
      <fl-page-head eyebrow="Team" heading="Squad list"
                    text="Your players, their contracts, form and what they are worth. Pick a player to open his card." />

      @if (state.info()?.managing === false) {
        <fl-between-jobs what="A squad" />
      } @else {
        <div class="tiles">
          <div class="tile rule-purple"><span>Squad size</span><b>{{ players().length }}</b></div>
          <div class="tile rule-accent"><span>Squad value</span><b>{{ money(value()) }}</b></div>
          <div class="tile rule-info"><span>Wages / week</span><b>{{ money(wages()) }}</b></div>
          <div class="tile"><span>Average age</span><b>{{ averageAge() }}</b></div>
          <div class="tile rule-good"><span>Average level</span><b>{{ averageLevel() }}</b></div>
          <div class="tile rule-loss" [class.bad]="unavailable().length > 0"><span>Unavailable</span>
            <b>{{ unavailable().length }}</b><small>{{ unavailable().slice(0, 2).join(', ') || 'Everyone fit' }}</small></div>
          <div class="tile rule-warning"><span>Contracts end {{ thisYear() }}</span><b>{{ expiring() }}</b></div>
        </div>

        <div class="filter-bar">
          <input class="search" type="search" placeholder="Search player…" [value]="query()"
                 (input)="query.set($any($event.target).value)" aria-label="Search player" />
          <div class="segments">
            <button [class.on]="line() === ''" (click)="line.set('')">All</button>
            @for (l of lines; track l; let i = $index) { <button [class.on]="line() === l" [title]="l" (click)="line.set(l)">{{ chips[i] }}</button> }
          </div>
          <span class="spacer"></span>
          <div class="segments right">
            @for (t of tabs; track t; let i = $index) {
              <button [class.on]="tab() === i" (click)="selectTab(i)">{{ t }}</button>
            }
          </div>
        </div>

        <div class="split">
          <section class="panel list-panel">
            <app-data-list [items]="shown()" [columns]="[columns, statColumns, contractColumns][tab()]" [idOf]="idOf"
                           [selectedId]="selected()" [flagged]="out" [mark]="lineMark"
                           emptyText="No player matches that." (select)="selected.set($event.id)" (open)="selected.set($event.id)" />
          </section>
          <section class="panel scroll"><fl-player-card [playerId]="selected()" [version]="cardVersion()" (changed)="changed()" /></section>
        </div>
      }
    </div>
  `,
  styles: `
    .squad { grid-template-rows: auto auto auto 1fr; }
    .squad .split { grid-template-columns: minmax(0, 1.85fr) minmax(330px, 1fr); }
    .list-panel { padding: 10px 12px 12px; }
    .spacer { flex: 1; }

    .squad .search { width: 230px; }
  `,
})
export class SquadPage extends CareerPage {
  protected override readonly tabs = ['By position', 'Season stats', 'Contracts'];
  protected override readonly hints = 'A Open · Y Search';
  protected readonly lines = LINES;
  protected readonly chips = LINE_CHIPS;
  protected readonly players = signal<SquadRow[]>([]);
  protected readonly selected = signal<number | null>(null);
  protected readonly cardVersion = signal(0);
  protected readonly query = signal('');
  protected readonly line = signal('');
  protected readonly money = money;
  protected readonly idOf = (p: SquadRow) => p.id;
  /** Injured or banned: drawn red. */
  protected readonly out = (p: SquadRow) => p.unavailable !== null;
  /** The band down a row's left edge says which line he plays in, so the list reads as a team sheet. */
  protected readonly lineMark = (p: SquadRow) => String(LINES.indexOf(p.line) + 1 || '');

  protected readonly value = computed(() => this.players().reduce((s, p) => s + p.value, 0));
  protected readonly wages = computed(() => this.players().reduce((s, p) => s + p.wage, 0));
  protected readonly averageAge = computed(() => this.mean(this.players().map(p => p.age)));
  protected readonly averageLevel = computed(() => this.mean(this.players().map(p => p.level)));
  protected readonly unavailable = computed(() =>
    this.players().filter(p => p.unavailable).map(p => p.name.split(' ').pop() ?? p.name));
  protected readonly thisYear = computed(() => {
    const dates = this.players().map(p => p.contractEnds).filter((d): d is string => !!d).sort();
    return dates.length ? dates[0].slice(0, 4) : '—';
  });
  protected readonly expiring = computed(() =>
    this.players().filter(p => p.contractEnds?.startsWith(this.thisYear())).length);

  private mean(values: number[]): string {
    if (values.length === 0) return '—';
    return (values.reduce((a, b) => a + b, 0) / values.length).toFixed(1);
  }

  protected readonly shown = computed(() => {
    const q = this.query().trim().toLowerCase();
    const line = this.line();
    let list = this.players();
    if (line) list = list.filter(p => p.line === line);
    if (q) list = list.filter(p => p.name.toLowerCase().includes(q) || p.position.toLowerCase().includes(q));
    list = [...list];
    if (this.tab() === 1) return list.sort((a, b) => b.apps - a.apps || (b.rating ?? 0) - (a.rating ?? 0));
    if (this.tab() === 2) return list.sort((a, b) => (a.contractEnds ?? '').localeCompare(b.contractEnds ?? '') || b.wage - a.wage);
    return list;
  });

  protected readonly columns: Column<SquadRow>[] = [
    { label: 'Pos', value: p => p.position, width: '52px' },
    { label: 'Player', value: p => p.name, kind: 'strong' },
    { label: 'Age', value: p => p.age, width: '42px', align: 'end' },
    { label: 'Lvl', value: p => p.level, width: '46px', align: 'center', kind: 'rating' },
    { label: 'Pot', value: p => p.potential ?? '', width: '62px', align: 'center', kind: 'muted' },
    { label: 'Fit', value: p => p.fitness + '%', width: '50px', align: 'end' },
    { label: 'Status', value: p => (p.unavailable ? (p.unavailable.startsWith('Banned') ? 'Banned' : 'Injured') : status(p.status)), width: '86px', kind: 'badge' },
    { label: 'Value', value: p => money(p.value), width: '82px', align: 'end' },
    { label: 'Wage / wk', value: p => money(p.wage), width: '86px', align: 'end', kind: 'muted' },
    { label: 'Contract', value: p => p.contractEnds?.slice(0, 7).split('-').reverse().join('/') ?? '', width: '76px', align: 'end' },
  ];

  protected readonly statColumns: Column<SquadRow>[] = [
    { label: 'Pos', value: p => p.position, width: '52px' },
    { label: 'Player', value: p => p.name, kind: 'strong' },
    { label: 'Apps', value: p => p.apps, width: '50px', align: 'end' },
    { label: 'Min', value: p => p.minutes, width: '58px', align: 'end', kind: 'muted' },
    { label: 'G', value: p => p.goals, width: '38px', align: 'end' },
    { label: 'A', value: p => p.assists, width: '38px', align: 'end' },
    { label: 'YC', value: p => p.yellow, width: '38px', align: 'end', kind: 'muted' },
    { label: 'RC', value: p => p.red, width: '38px', align: 'end', kind: 'muted' },
    { label: 'Avg', value: p => p.rating?.toFixed(2) ?? '', width: '54px', align: 'end', kind: 'strong' },
    { label: 'Form', value: p => p.form.toFixed(1), width: '50px', align: 'end', kind: 'muted' },
  ];

  protected readonly contractColumns: Column<SquadRow>[] = [
    { label: 'Pos', value: p => p.position, width: '52px' },
    { label: 'Player', value: p => p.name, kind: 'strong' },
    { label: 'Age', value: p => p.age, width: '42px', align: 'end' },
    { label: 'Lvl', value: p => p.level, width: '46px', align: 'center', kind: 'rating' },
    { label: 'Pot', value: p => p.potential ?? '', width: '66px', align: 'center', kind: 'muted' },
    { label: 'Status', value: p => status(p.status), width: '90px', kind: 'badge' },
    { label: 'Wage / wk', value: p => money(p.wage), width: '86px', align: 'end' },
    { label: 'Until', value: p => p.contractEnds?.slice(0, 7).split('-').reverse().join('/') ?? '', width: '80px', align: 'end' },
  ];

  protected async load() {
    const list = await this.api.squad();
    this.players.set(list);
    if (this.selected() === null && list.length) this.selected.set(list[0].id);
    this.cardVersion.update(v => v + 1);
  }

  protected async changed() {
    await this.state.changed();
  }
}
