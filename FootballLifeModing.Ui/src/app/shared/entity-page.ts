import { Directive, OnDestroy, OnInit, effect, inject, input, signal, viewChild } from '@angular/core';
import { Router } from '@angular/router';
import { Api } from '../core/api';
import { NationItem } from '../core/models';
import { Notify } from '../core/notify';
import { Page, PageActions } from '../core/page';
import { Pad } from '../core/pad';
import { debounce } from './debounce';
import { RecordEditor } from './record-editor';

/**
 * A searchable list of one kind of record with its editor beside it. `?id=` in the address
 * opens a record directly. A on a row moves into the editor, B comes back.
 */
@Directive()
export abstract class EntityPage<T> implements OnInit, OnDestroy {
  protected readonly api = inject(Api);
  protected readonly notify = inject(Notify);
  protected readonly router = inject(Router);
  private readonly page = inject(Page);
  private readonly pad = inject(Pad);

  /** ?id= */
  readonly id = input<string | undefined>();

  protected readonly items = signal<T[]>([]);
  protected readonly selectedId = signal<number | null>(null);
  protected readonly count = signal('');
  protected readonly nations = signal<NationItem[]>([]);
  protected text = '';
  protected nationId: number | null = null;
  protected readonly editor = viewChild(RecordEditor);

  protected readonly limit: number = 1000;
  protected readonly idOf = (item: T) => this.itemId(item);
  protected readonly search = debounce(() => this.refresh());

  private readonly actions: PageActions = {
    hints: 'A Edit · B Back to list · X Save · Y Search',
    save: () => this.editor()?.save(),
  };

  protected abstract itemId(item: T): number;
  protected abstract query(): Promise<T[]>;

  constructor() {
    effect(() => {
      const id = this.id();
      if (id) this.selectedId.set(Number(id));
    });
  }

  async ngOnInit() {
    this.page.set(this.actions);
    await this.refresh();
  }

  ngOnDestroy() {
    this.page.clear(this.actions);
  }

  protected async loadNations() {
    if (this.nations().length === 0) this.nations.set(await this.api.nations());
  }

  async refresh() {
    await this.notify.guard(async () => {
      const rows = await this.query();
      this.items.set(rows);
      this.count.set(rows.length >= this.limit ? `first ${rows.length.toLocaleString()}, refine the search` : rows.length.toLocaleString());
    });
  }

  protected select(item: T) {
    this.selectedId.set(this.itemId(item));
  }

  /** A / Enter on a row: into the editor. */
  protected edit() {
    this.pad.focus('[data-editor]');
  }

  protected openRecord(path: string, id: number) {
    this.router.navigate([path], { queryParams: { id } });
  }
}
