import { Component, effect, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { ClubItem, PlayerItem } from '../core/models';
import { Column, DataList } from '../shared/data-list';
import { EntityPage } from '../shared/entity-page';
import { RecordEditor } from '../shared/record-editor';

@Component({
  selector: 'app-clubs',
  imports: [FormsModule, MatCheckboxModule, MatFormFieldModule, MatInputModule, MatSelectModule, DataList, RecordEditor],
  template: `
    <section class="panel">
      <div class="filters">
        <mat-form-field subscriptSizing="dynamic"><mat-label>Search clubs (Y)</mat-label>
          <input matInput data-search [(ngModel)]="text" (ngModelChange)="search()" /></mat-form-field>
        <mat-form-field subscriptSizing="dynamic"><mat-label>Nation</mat-label>
          <mat-select [(ngModel)]="nationId" (ngModelChange)="search()">
            <mat-option [value]="null">All nations</mat-option>
            @for (n of nations(); track n.id) { <mat-option [value]="n.id">{{ n.name }}</mat-option> }
          </mat-select></mat-form-field>
        <mat-checkbox [(ngModel)]="onlyMadeUp" (ngModelChange)="search()">Only with made-up players</mat-checkbox>
        <span class="count">{{ count() }}</span>
      </div>
      <app-data-list [items]="items()" [columns]="columns" [idOf]="idOf" [selectedId]="selectedId()" (select)="select($event)" (open)="edit()" />
    </section>
    <div class="side even">
      <section class="panel editor-panel"><app-record-editor entity="club" [recordId]="selectedId()" (saved)="refresh()" /></section>
      <section class="panel">
        <div class="panel-head"><h2 class="title">Squad<span class="sub">A opens a player · move one by changing his Club</span></h2></div>
        <app-data-list [items]="squad()" [columns]="squadColumns" [idOf]="playerId" [selectedId]="selectedPlayer()"
                       emptyText="Choose a club." (select)="selectedPlayer.set($event.id)" (open)="openRecord('/players', $event.id)" />
      </section>
    </div>
  `,
  styleUrl: './entity-pages.scss',
})
export class ClubsPage extends EntityPage<ClubItem> {
  protected override readonly limit = 2000;
  protected readonly squad = signal<PlayerItem[]>([]);
  protected readonly selectedPlayer = signal<number | null>(null);
  protected readonly playerId = (p: PlayerItem) => p.id;
  protected onlyMadeUp = false;

  protected readonly columns: Column<ClubItem>[] = [
    { label: 'Club', value: c => c.name, kind: 'strong' },
    { label: 'Nation', value: c => c.nation, width: '120px', kind: 'muted' },
    { label: 'League', value: c => c.league, kind: 'muted' },
    { label: 'Players', value: c => c.players, width: '70px', align: 'end' },
    { label: 'Made up', value: c => c.madeUp || '', width: '70px', align: 'end' },
  ];
  protected readonly squadColumns: Column<PlayerItem>[] = [
    { label: 'Player', value: p => p.madeUp ? `${p.name} (made up)` : p.name, kind: 'strong' },
    { label: 'Pos', value: p => p.position, width: '50px' },
    { label: 'Age', value: p => p.age, width: '40px', align: 'end' },
    { label: 'Lvl', value: p => p.level, width: '44px', align: 'center', kind: 'rating' },
    { label: 'Nation', value: p => p.nation, width: '120px', kind: 'muted' },
  ];

  constructor() {
    super();
    this.loadNations();
    effect(() => {
      const id = this.selectedId();
      if (id !== null) this.api.players({ clubId: id, limit: 500 }).then(s => this.squad.set(s));
    });
  }

  protected itemId(c: ClubItem) { return c.id; }
  protected async query() {
    // made-up clubs are few, so look through every club for them, not just the first page
    const rows = await this.api.clubs({ text: this.text, nationId: this.nationId, limit: this.onlyMadeUp ? 100000 : this.limit });
    return this.onlyMadeUp ? rows.filter(c => c.madeUp > 0) : rows;
  }
}
