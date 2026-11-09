import { Component, OnDestroy, OnInit, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { Router } from '@angular/router';
import { RECORD_PAGES } from '../app.routes';
import { Api } from '../core/api';
import { EditLogItem } from '../core/models';
import { Notify } from '../core/notify';
import { Page, PageActions } from '../core/page';
import { Column, DataList } from '../shared/data-list';

/** Every edit, newest first, with undo. */
@Component({
  selector: 'app-changes',
  imports: [MatButtonModule, DataList],
  template: `
    <section class="panel">
      <div class="head panel-head">
        <h2 class="title">Changes<span class="sub">every edit, newest first</span></h2>
        <span class="spacer"></span>
        <button matButton (click)="openSelected()" [disabled]="!selected()">Open record (A)</button>
        <button matButton="filled" (click)="undo()" [disabled]="!selected() || selected()!.undone"><span class="pad-btn x">X</span> Undo</button>
      </div>
      <app-data-list [items]="items()" [columns]="columns" [idOf]="idOf" [selectedId]="selected()?.id ?? null"
                     emptyText="No edits yet." (select)="selected.set($event)" (open)="openSelected()" />
    </section>
  `,
  styles: `
    :host { display: block; height: 100%; }
    .panel { height: 100%; box-sizing: border-box; }
    .head { display: flex; align-items: center; gap: 8px; }
    .spacer { flex: 1; }
  `,
})
export class ChangesPage implements OnInit, OnDestroy {
  private readonly api = inject(Api);
  private readonly notify = inject(Notify);
  private readonly page = inject(Page);
  private readonly router = inject(Router);

  protected readonly items = signal<EditLogItem[]>([]);
  protected readonly selected = signal<EditLogItem | null>(null);
  protected readonly idOf = (e: EditLogItem) => e.id;
  protected readonly columns: Column<EditLogItem>[] = [
    { label: 'When', value: e => e.at, width: '160px' },
    { label: 'By', value: e => e.origin, width: '110px' },
    { label: 'Record', value: e => e.entity, width: '90px' },
    { label: 'Name', value: e => e.entityName },
    { label: 'Field', value: e => e.field, width: '160px' },
    { label: 'Was', value: e => e.oldValue, width: '130px' },
    { label: 'Now', value: e => e.newValue, width: '130px' },
    { label: 'Undone', value: e => e.undone, width: '70px' },
  ];

  private readonly actions: PageActions = { hints: 'A Open record · X Undo', save: () => this.undo() };

  async ngOnInit() {
    this.page.set(this.actions);
    await this.refresh();
  }

  ngOnDestroy() {
    this.page.clear(this.actions);
  }

  private async refresh() {
    await this.notify.guard(async () => this.items.set(await this.api.changes()));
  }

  protected async undo() {
    const e = this.selected();
    if (!e || e.undone) return;
    if (await this.notify.guard(() => this.api.undo(e.id))) {
      this.notify.info(`Undone: ${e.entityName} ${e.field} is '${e.oldValue}' again`);
      await this.refresh();
      this.selected.set(this.items().find(i => i.id === e.id) ?? null);
    }
  }

  protected openSelected() {
    const e = this.selected();
    if (e) this.router.navigate([RECORD_PAGES[e.entity]], { queryParams: { id: e.entityId } });
  }
}
