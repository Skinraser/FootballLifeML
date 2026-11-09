import { Component, computed, effect, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { ClubItem, CompetitionItem } from '../core/models';
import { Column, DataList } from '../shared/data-list';
import { EntityPage } from '../shared/entity-page';
import { RecordEditor } from '../shared/record-editor';

@Component({
  selector: 'app-leagues',
  imports: [FormsModule, MatButtonModule, MatCheckboxModule, MatFormFieldModule, MatInputModule, MatSelectModule, DataList, RecordEditor],
  template: `
    <section class="panel">
      <div class="filters">
        <mat-form-field subscriptSizing="dynamic"><mat-label>Search leagues (Y)</mat-label>
          <input matInput data-search [(ngModel)]="text" (ngModelChange)="search()" /></mat-form-field>
        <mat-form-field subscriptSizing="dynamic"><mat-label>Nation</mat-label>
          <mat-select [(ngModel)]="nationId" (ngModelChange)="search()">
            <mat-option [value]="null">All nations</mat-option>
            @for (n of nations(); track n.id) { <mat-option [value]="n.id">{{ n.name }}</mat-option> }
          </mat-select></mat-form-field>
        <mat-checkbox [(ngModel)]="onlyFlagged" (ngModelChange)="search()">Only red ({{ flaggedCount() }})</mat-checkbox>
        <mat-checkbox [(ngModel)]="onlyMadeUp" (ngModelChange)="search()">Only with made-up players ({{ madeUpCount() }})</mat-checkbox>
        <span class="count">{{ count() }}</span>
      </div>
      @if (tickedLeagues(); as t) {
        @if (t.length > 0) {
          <div class="ticked">
            <span><strong>{{ t.length }} ticked</strong> · {{ sum(t, 'clubs') }} clubs · {{ sum(t, 'players') }} players</span>
            <span class="spacer"></span>
            <button matButton (click)="untickAll()">Untick all</button>
            <button matButton="tonal" class="danger-button" (click)="deleteLeagues(t)">Delete {{ t.length }} league{{ t.length === 1 ? '' : 's' }}</button>
          </div>
        }
      }
      <app-data-list [items]="items()" [columns]="columns" [idOf]="idOf" [selectedId]="selectedId()" [flagged]="flagged"
                     [ticked]="tickedIds()" (tick)="tick($event)" (tickAll)="tickAll($event)"
                     (select)="select($event)" (open)="edit()" />
    </section>
    @if (selectedId() !== null) {
    <div class="side">
      <section class="panel editor-panel"><app-record-editor entity="competition" [recordId]="selectedId()" (saved)="refresh()" /></section>
      <section class="panel">
        <div class="panel-head">
          <h2 class="title">Clubs<span class="sub">A opens one</span></h2>
          <span class="spacer"></span>
          @if (selected(); as l) {
            @for (p of l.problems; track p) { <span class="chip bad">{{ p }}</span> }
            <button matButton class="danger-button" (click)="deleteLeagues([l])">Delete league</button>
          }
        </div>
        <app-data-list [items]="clubs()" [columns]="clubColumns" [idOf]="clubId" [selectedId]="selectedClub()"
                       emptyText="Choose a league." (select)="selectedClub.set($event.id)" (open)="openRecord('/clubs', $event.id)" />
      </section>
    </div>
    }
  `,
  styleUrl: './entity-pages.scss',
  // the list takes the whole width until a league is chosen
  host: { '[class.collapsed]': 'selectedId() === null' },
})
export class LeaguesPage extends EntityPage<CompetitionItem> {
  protected override readonly limit = Infinity;
  protected readonly clubs = signal<ClubItem[]>([]);
  protected readonly selectedClub = signal<number | null>(null);
  protected readonly clubId = (c: ClubItem) => c.id;
  protected readonly flagged = (c: CompetitionItem) => c.problems.length > 0;
  protected readonly flaggedCount = signal(0);
  protected readonly selected = computed(() => this.items().find(c => c.id === this.selectedId()) ?? null);
  protected onlyFlagged = false;
  protected readonly madeUpCount = signal(0);
  protected onlyMadeUp = false;
  /** Ticked leagues stay ticked through other searches, so several searches' leagues can go at once. */
  protected readonly ticked = signal<ReadonlyMap<number, CompetitionItem>>(new Map());
  protected readonly tickedIds = computed(() => new Set(this.ticked().keys()));
  protected readonly tickedLeagues = computed(() => [...this.ticked().values()]);

  protected readonly columns: Column<CompetitionItem>[] = [
    { label: 'League', value: c => c.name, kind: 'strong' },
    { label: 'Nation', value: c => c.nation, width: '140px', kind: 'muted' },
    { label: 'Clubs', value: c => c.clubs, width: '60px', align: 'end' },
    { label: 'Players', value: c => c.players, width: '70px', align: 'end' },
    { label: 'Made up', value: c => c.madeUp || '', width: '70px', align: 'end' },
    { label: 'Structure', value: c => c.structureId ?? '—', width: '90px', kind: 'muted' },
  ];
  protected readonly clubColumns: Column<ClubItem>[] = [
    { label: 'Club', value: c => c.name, kind: 'strong' },
    { label: 'Players', value: c => c.players, width: '70px', align: 'end' },
    { label: 'Made up', value: c => c.madeUp || '', width: '70px', align: 'end' },
  ];

  constructor() {
    super();
    this.loadNations();
    effect(() => {
      const id = this.selectedId();
      if (id !== null) this.api.clubs({ competitionId: id }).then(c => this.clubs.set(c));
    });
  }

  protected itemId(c: CompetitionItem) { return c.id; }
  protected async query() {
    const rows = await this.api.competitions(this.nationId, this.text);
    this.flaggedCount.set(rows.filter(this.flagged).length);
    this.madeUpCount.set(rows.filter(c => c.madeUp > 0).length);
    return rows.filter(c => (!this.onlyFlagged || this.flagged(c)) && (!this.onlyMadeUp || c.madeUp > 0));
  }

  protected tick(c: CompetitionItem) {
    const t = new Map(this.ticked());
    if (!t.delete(c.id)) t.set(c.id, c);
    this.ticked.set(t);
  }

  protected untickAll() {
    this.ticked.set(new Map());
  }

  /** The head's tick box: ticks or unticks the leagues shown, leaving other searches' ticks alone. */
  protected tickAll(on: boolean) {
    const t = new Map(this.ticked());
    for (const c of this.items()) on ? t.set(c.id, c) : t.delete(c.id);
    this.ticked.set(t);
  }

  protected sum(leagues: CompetitionItem[], key: 'clubs' | 'players') {
    return leagues.reduce((n, c) => n + c[key], 0).toLocaleString();
  }

  /** Leagues, their clubs and those clubs' players, gone for good (the first delete since opening the database takes a snapshot). */
  protected async deleteLeagues(leagues: CompetitionItem[]) {
    const what = leagues.length === 1
      ? `${leagues[0].name} (${leagues[0].nation}) with its ${leagues[0].clubs} clubs and ${leagues[0].players} players`
      : `${leagues.length} leagues with their ${this.sum(leagues, 'clubs')} clubs and ${this.sum(leagues, 'players')} players`;
    if (!confirm(`Delete ${what}? This can't be undone; the first delete since the database was opened takes a snapshot to go back to.`)) return;
    await this.notify.guard(async () => {
      const r = await this.api.deleteCompetitions(leagues.map(c => c.id));
      this.notify.info(`Deleted ${r.leagues} league${r.leagues === 1 ? '' : 's'}: ${r.clubs.toLocaleString()} clubs, ${r.players.toLocaleString()} players`);
      const gone = new Set(leagues.map(c => c.id));
      this.ticked.set(new Map([...this.ticked()].filter(([id]) => !gone.has(id))));
      if (gone.has(this.selectedId() ?? -1)) {
        this.selectedId.set(null);
        this.clubs.set([]);
      }
      await this.refresh();
    });
  }
}
