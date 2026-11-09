import { Component } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { PlayerItem } from '../core/models';
import { Column, DataList } from '../shared/data-list';
import { EntityPage } from '../shared/entity-page';
import { RecordEditor } from '../shared/record-editor';

const POSITIONS = ['GK', 'CB', 'LB', 'RB', 'DMF', 'CMF', 'LMF', 'RMF', 'AMF', 'LWF', 'RWF', 'SS', 'CF'];

@Component({
  selector: 'app-players',
  imports: [FormsModule, MatFormFieldModule, MatInputModule, MatSelectModule, DataList, RecordEditor],
  template: `
    <section class="panel">
      <div class="filters">
        <mat-form-field subscriptSizing="dynamic"><mat-label>Search players (Y)</mat-label>
          <input matInput data-search [(ngModel)]="text" (ngModelChange)="search()" /></mat-form-field>
        <span class="count">{{ count() }}</span>
      </div>
      <div class="filters">
        <mat-form-field subscriptSizing="dynamic"><mat-label>Nation</mat-label>
          <mat-select [(ngModel)]="nationId" (ngModelChange)="search()">
            <mat-option [value]="null">All nations</mat-option>
            @for (n of nations(); track n.id) { <mat-option [value]="n.id">{{ n.name }}</mat-option> }
          </mat-select></mat-form-field>
        <mat-form-field subscriptSizing="dynamic"><mat-label>Position</mat-label>
          <mat-select [(ngModel)]="position" (ngModelChange)="search()">
            <mat-option [value]="null">All positions</mat-option>
            @for (p of positions; track $index) { <mat-option [value]="$index">{{ p }}</mat-option> }
          </mat-select></mat-form-field>
        <mat-form-field subscriptSizing="dynamic"><mat-label>Club</mat-label>
          <mat-select [(ngModel)]="freeAgents" (ngModelChange)="search()">
            <mat-option [value]="null">At clubs and free</mat-option>
            <mat-option [value]="false">At clubs</mat-option>
            <mat-option [value]="true">Free agents</mat-option>
          </mat-select></mat-form-field>
      </div>
      <app-data-list [items]="items()" [columns]="columns" [idOf]="idOf" [selectedId]="selectedId()" (select)="select($event)" (open)="edit()" />
    </section>
    <section class="panel editor-panel"><app-record-editor entity="player" [recordId]="selectedId()" (saved)="refresh()" /></section>
  `,
  styleUrl: './entity-pages.scss',
})
export class PlayersPage extends EntityPage<PlayerItem> {
  protected readonly positions = POSITIONS;
  protected position: number | null = null;
  protected freeAgents: boolean | null = null;

  protected readonly columns: Column<PlayerItem>[] = [
    { label: 'Player', value: p => p.name, kind: 'strong' },
    { label: 'Pos', value: p => p.position, width: '50px' },
    { label: 'Age', value: p => p.age, width: '40px', align: 'end' },
    { label: 'Lvl', value: p => p.level, width: '44px', align: 'center', kind: 'rating' },
    { label: 'Club', value: p => p.club, kind: 'muted' },
    { label: 'Nation', value: p => p.nation, width: '110px', kind: 'muted' },
  ];

  constructor() {
    super();
    this.loadNations();
  }

  protected itemId(p: PlayerItem) { return p.id; }

  protected query() {
    return this.api.players({ text: this.text, nationId: this.nationId, position: this.position, freeAgents: this.freeAgents, limit: this.limit });
  }
}
