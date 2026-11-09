import { Component } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { NationItem } from '../core/models';
import { Column, DataList } from '../shared/data-list';
import { EntityPage } from '../shared/entity-page';
import { RecordEditor } from '../shared/record-editor';

@Component({
  selector: 'app-nations',
  imports: [FormsModule, MatFormFieldModule, MatInputModule, DataList, RecordEditor],
  template: `
    <section class="panel">
      <div class="filters">
        <mat-form-field subscriptSizing="dynamic"><mat-label>Search nations (Y)</mat-label>
          <input matInput data-search [(ngModel)]="text" (ngModelChange)="search()" /></mat-form-field>
        <span class="count">{{ count() }}</span>
      </div>
      <app-data-list [items]="items()" [columns]="columns" [idOf]="idOf" [selectedId]="selectedId()" (select)="select($event)" (open)="edit()" />
    </section>
    <section class="panel editor-panel"><app-record-editor entity="nation" [recordId]="selectedId()" (saved)="refresh()" /></section>
  `,
  styleUrl: './entity-pages.scss',
})
export class NationsPage extends EntityPage<NationItem> {
  protected override readonly limit = Infinity;
  protected readonly columns: Column<NationItem>[] = [
    { label: 'Name', value: n => n.name, kind: 'strong' },
    { label: 'Code', value: n => n.code, width: '60px', kind: 'muted' },
    { label: 'Confed.', value: n => n.confederationName, width: '100px', kind: 'muted' },
    { label: 'Clubs', value: n => n.clubs, width: '70px', align: 'end' },
    { label: 'Players', value: n => n.players, width: '80px', align: 'end' },
  ];

  protected itemId(n: NationItem) { return n.id; }
  protected query() { return this.api.nations(this.text); }
}
