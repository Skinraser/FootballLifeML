import { Component, computed, inject, signal } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { Column, DataList } from '@ui/shared/data-list';
import { money } from '../../core/format';
import { TransferFit, TransferTarget } from '../../core/models';
import { firstValue, openCareerDialog } from '../../shared/dialogs';
import { OfferData, OfferDialog } from '../../shared/offer-dialog';
import { TransferStep, TxBar, TX_STYLES, joinWord } from './common';
import { TxQuickActions } from './quick-actions';

/**
 * The players you are watching: the list, and beside it the man the pad is on as the search
 * results show him. A opens his profile, X makes an offer in its popup, Y takes him off the list;
 * right off the list are the offer, the loan and a scout, without opening him.
 */
@Component({
  selector: 'fl-transfers-shortlist',
  imports: [DataList, TxBar, TxQuickActions],
  template: `
    <div class="tx">
      <fl-tx-bar [crumbs]="['Transfers', 'Shortlist']" />
      <div class="split">
        <app-data-list class="rows" [items]="list()" [columns]="columns" [idOf]="idOf" [selectedId]="focused()"
                       (select)="pick($event)" (open)="open($event)"
                       emptyText="Nobody yet. Press X on a player in the search, or Y on his profile, to watch him." />
        <aside class="card preview">
          @if (row(); as t) {
            <span class="k">{{ t.club ?? 'Free agent' }}</span>
            <h3 class="name">{{ t.name }}</h3>
            <span class="muted">{{ t.position }} · {{ t.age }} · {{ t.nation ?? '' }}</span>
            @if (fit(); as f) {
              <div class="verdict">{{ f.fit }}</div>
              <div class="three">
                <div><span class="k">Fee</span><b>{{ t.clubId ? money(f.fee) : 'Free' }}</b></div>
                <div><span class="k">Wage</span><b>{{ money(f.wage) }}</b></div>
                <div><span class="k">Contract</span><b>{{ f.contractEnds?.slice(0, 4) ?? '—' }}</b></div>
              </div>
            }
            <div class="lines">
              <div><span>Your scouts</span><b>{{ t.word }}</b></div>
              <div><span>Level as they read it</span><b>{{ t.levelRead || '?' }}</b></div>
              @if (fit(); as f) {
                <div><span>Would he come?</span><b><span class="join" [attr.data-join]="f.join">{{ joinWord(f.join) }}</span></b></div>
                @if (f.joinWhy) { <div><span>Why</span><b class="why">{{ f.joinWhy }}</b></div> }
              }
            </div>
            <fl-tx-quick [target]="quick()" [showShortlist]="false" (done)="reload()" />
          } @else if (list().length) {
            <p class="empty">Move down the list to see who a player is.</p>
          }
        </aside>
      </div>
    </div>
  `,
  styles: [TX_STYLES, `
    .split { flex: 1; min-height: 0; display: grid; grid-template-columns: minmax(0, 1fr) 380px; gap: 18px; }
    .rows { min-height: 0; }
    .preview { overflow: auto; }
    .name { font: 800 28px/1 var(--heading) !important; }
    .three { display: grid; grid-template-columns: repeat(3, 1fr); gap: 8px; }
    .three div { padding: 10px 12px; border-radius: 11px; background: var(--inset); }
    .three b { display: block; font: 700 21px var(--heading); }
    .why { font: 500 13px var(--body-font) !important; color: var(--muted); }
    :host ::ng-deep .rows .row { min-height: 48px; font-size: 15px; }
  `],
})
export class TransfersShortlistPage extends TransferStep {
  protected override readonly hints = 'A Profile · X Make an offer · → Loan, scout · Y Take off the list · B Back';
  protected override readonly hasSecondary = true;
  private readonly dialog = inject(MatDialog);
  protected readonly joinWord = joinWord;
  protected readonly fit = signal<TransferFit | null>(null);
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

  protected readonly quick = computed(() => {
    const t = this.row();
    return t ? { id: t.id, name: t.name, clubId: t.clubId, shortlisted: true, known: t.known } : null;
  });

  protected reload() { void this.notify.guard(() => this.load()); }

  protected async load() {
    const list = await this.api.shortlist();
    this.list.set(list);
    const at = Math.max(0, list.findIndex(t => t.id === this.focused()));
    this.focused.set(list[at]?.id ?? null);
    if (list[at]) void this.loadFit(list[at].id);
    setTimeout(() => document.querySelector<HTMLElement>(`.tx [data-list] [data-index="${at}"]`)?.focus(), 60);
  }

  protected open(t: TransferTarget) {
    this.flow.list.set(this.list().map(x => x.id));
    void this.router.navigate(['/transfers/player', t.id]);
  }

  protected pick(t: TransferTarget) {
    this.focused.set(t.id);
    void this.loadFit(t.id);
  }

  private async loadFit(id: number) {
    const f = await this.api.transferFit(id).catch(() => null);
    if (this.focused() === id) this.fit.set(f);
  }

  /** X: an offer for the man the pad is on, in the profile's popup. */
  protected override primary() {
    const t = this.row();
    if (!t) return;
    void this.notify.guard(async () => {
      const [card, home] = await Promise.all([this.api.player(t.id), this.api.home().catch(() => null)]);
      if (card.unavailable) { this.notify.info(card.unavailable); return; }
      const ref = openCareerDialog<OfferDialog, OfferData, boolean>(this.dialog, OfferDialog,
        { card, kind: 'sign', budget: home?.finances?.transferBudget ?? null }, { width: 'min(980px, 94vw)', maxHeight: '92vh', autoFocus: false });
      if (await firstValue(ref.afterClosed())) await this.load();
    });
  }

  /** Y: off the list. */
  protected override secondary() {
    const t = this.row();
    if (!t) return;
    void this.notify.guard(async () => {
      await this.api.setShortlisted(t.id, false);
      this.notify.info(`${t.name} is off your shortlist`);
      await this.load();
    });
  }
}
