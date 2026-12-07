import { Component, computed, signal } from '@angular/core';
import { Column, DataList } from '@ui/shared/data-list';
import { money } from '../../core/format';
import { TransferTarget } from '../../core/models';
import { TransferStep, TxBar, TX_STYLES } from './common';

/** The players you are watching: A opens one, X takes him off the list. */
@Component({
  selector: 'fl-transfers-shortlist',
  imports: [DataList, TxBar],
  template: `
    <div class="tx">
      <fl-tx-bar [crumbs]="['Transfers', 'Shortlist']" />
      <app-data-list class="rows" [items]="list()" [columns]="columns" [idOf]="idOf" [selectedId]="focused()"
                     (select)="focused.set($event.id)" (open)="open($event)"
                     emptyText="Nobody yet. Press Y on a player in the search, or on his profile, to watch him." />
    </div>
  `,
  styles: [TX_STYLES, `
    .rows { flex: 1; min-height: 0; }
    :host ::ng-deep .rows .row { min-height: 48px; font-size: 15px; }
  `],
})
export class TransfersShortlistPage extends TransferStep {
  protected override readonly hints = 'A Profile · X Take off the shortlist · B Back';
  protected readonly list = signal<TransferTarget[]>([]);
  protected readonly focused = signal<number | null>(null);
  protected readonly row = computed(() => this.list().find(t => t.id === this.focused()) ?? null);
  protected readonly idOf = (t: TransferTarget) => t.id;
  protected readonly columns: Column<TransferTarget>[] = [
    { label: 'Pos', value: t => t.position, width: '60px' },
    { label: 'Player', value: t => t.name, kind: 'strong' },
    { label: 'Age', value: t => t.age, width: '50px', align: 'end' },
    { label: 'Level', value: t => t.levelRead || t.level, width: '80px', align: 'center' },
    { label: 'Seen', value: t => t.word, kind: 'muted' },
    { label: 'Club', value: t => t.club ?? 'Free agent', kind: 'muted', crest: t => ({ kind: 'clubs' as const, id: t.clubId ?? null, name: t.club ?? '' }) },
    { label: 'Value', value: t => money(t.value), width: '84px', align: 'end' },
  ];

  protected async load() {
    const list = await this.api.shortlist();
    this.list.set(list);
    const at = Math.max(0, list.findIndex(t => t.id === this.focused()));
    this.focused.set(list[at]?.id ?? null);
    setTimeout(() => document.querySelector<HTMLElement>(`.tx [data-list] [data-index="${at}"]`)?.focus(), 60);
  }

  protected open(t: TransferTarget) {
    this.flow.list.set(this.list().map(x => x.id));
    void this.router.navigate(['/transfers/player', t.id]);
  }

  protected override primary() {
    const t = this.row();
    if (!t) return;
    void this.notify.guard(async () => {
      await this.api.setShortlisted(t.id, false);
      this.notify.info(`${t.name} is off your shortlist`);
      await this.load();
    });
  }
}
