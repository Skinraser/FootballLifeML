import { Component, computed, inject, input, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { FormsModule } from '@angular/forms';
import { Column, DataList } from '@ui/shared/data-list';
import { debounce } from '@ui/shared/debounce';
import { POSITIONS, money } from '../core/format';
import { Finances, LoanView, LoansView, OfferView, TransferRecord, TransferTarget } from '../core/models';
import { BetweenJobs } from '../shared/between-jobs';
import { CareerPage } from '../shared/career-page';
import { PageHead } from '../shared/page-head';
import { PlayerCardView } from '../shared/player-card';
import { confirm, firstValue, openCareerDialog } from '../shared/dialogs';
import { NegotiationDialog, TalkData } from '../shared/negotiation-dialog';

/** The four lines a search can be narrowed to, and the positions each covers. */
const LINES: { chip: string; of: string[] }[] = [
  { chip: 'GK', of: ['GK'] },
  { chip: 'DEF', of: ['CB', 'LB', 'RB'] },
  { chip: 'MID', of: ['DMF', 'CMF', 'LMF', 'RMF', 'AMF'] },
  { chip: 'ATT', of: ['LWF', 'RWF', 'SS', 'CF'] },
];

/** Finding players anywhere in the world, the shortlist, and the club's transfers; offers are made from the player's card. */
@Component({
  selector: 'fl-transfers',
  imports: [BetweenJobs, FormsModule, MatButtonModule, DataList, PageHead, PlayerCardView],
  template: `
    <div class="screen transfers">
      <fl-page-head eyebrow="Club" heading="Transfers"
                    text="Search for players anywhere in the world, negotiate deals and strengthen your squad.">
        <span class="chip" [class.good]="state.info()?.window" [class.warn]="!state.info()?.window">
          {{ state.info()?.window ?? 'Window closed' }}</span>
      </fl-page-head>

      @if (state.info()?.managing === false) {
        <fl-between-jobs what="Signing players" />
      } @else {
        <div class="tiles kpi head-tiles">
          <div class="tile rule-accent wide"><span>Transfer budget</span><b class="accent big">{{ money(purse()?.transferBudget) }}</b></div>
          <div class="tile rule-info"><span>Wages / week</span><b>{{ money(purse()?.wageBill) }}</b>
            <small>of {{ money(purse()?.wageBudget) }}</small>
            <div class="bar" [class.low]="(purse()?.wageBill ?? 0) > (purse()?.wageBudget ?? 0)">
              <i [style.width.%]="wagesUsed()"></i></div>
          </div>
          <div class="tile rule-good"><span>Squad value</span><b>{{ money(purse()?.squadValue) }}</b></div>
          <div class="tile rule-purple"><span>Open bids</span><b>{{ offers().length }}</b>
            <small>{{ offers().length ? 'for your players' : 'nobody is bidding' }}</small></div>
        </div>

        <div class="filter-bar">
          <div class="segments plain">
            @for (t of tabs; track t; let i = $index) {
              <button [class.on]="tab() === i" (click)="selectTab(i)">{{ t }}<small>{{ counts()[i] }}</small></button>
            }
          </div>
        </div>

        @if (tab() === 0) {
          <div class="filter-bar">
            <input class="search" type="search" placeholder="Search player…" data-search [(ngModel)]="text" (ngModelChange)="searchSoon()" />
            <div class="segments">
              <button [class.on]="line() === null" (click)="setLine(null)">All</button>
              @for (l of lines; track l.chip; let i = $index) { <button [class.on]="line() === i" (click)="setLine(i)">{{ l.chip }}</button> }
            </div>
            <select class="search" [(ngModel)]="position" (ngModelChange)="search()" aria-label="Position">
              <option [ngValue]="null">Any position</option>
              @for (p of positions; track $index) { <option [ngValue]="$index">{{ p }}</option> }
            </select>
            <input class="search num" type="number" placeholder="Max age" [(ngModel)]="maxAge" (ngModelChange)="searchSoon()" aria-label="Max age" />
            <input class="search num" type="number" placeholder="Min level" [(ngModel)]="minLevel" (ngModelChange)="searchSoon()" aria-label="Min level" />
            <input class="search num" type="number" placeholder="Max €m" [(ngModel)]="maxValue" (ngModelChange)="searchSoon()" aria-label="Max value in millions" />
            <span class="spacer"></span>
            <span class="count">{{ results().length }} found</span>
          </div>
        }

        <div class="split">
          <section class="panel list-panel">
            @switch (tab()) {
              @case (0) {
                <app-data-list [items]="results()" [columns]="columns" [idOf]="idOf" [selectedId]="selected()"
                               (select)="selected.set($event.id)" (open)="selected.set($event.id)" emptyText="Nobody matches." />
              }
              @case (1) {
                <app-data-list [items]="shortlist()" [columns]="columns" [idOf]="idOf" [selectedId]="selected()"
                               (select)="selected.set($event.id)" (open)="selected.set($event.id)" emptyText="Shortlist players from their card." />
              }
              @case (2) {
                <app-data-list [items]="history()" [columns]="historyColumns" [idOf]="recordId" [selectedId]="null"
                               (select)="selected.set($event.playerId)" (open)="selected.set($event.playerId)" emptyText="No transfers yet." />
              }
              @case (3) {
                <app-data-list [items]="offers()" [columns]="offerColumns" [idOf]="offerId" [selectedId]="offer()?.id ?? null"
                               (select)="pickOffer($event)" (open)="pickOffer($event)" emptyText="No open bids. Other clubs bid during the transfer windows." />
              }
              @case (4) {
                <div class="panel-head">
                  <h2 class="title">Loans<span class="sub">to the end of the season</span></h2>
                  <span class="spacer"></span>
                  <button matButton="filled" [disabled]="!selected()" (click)="loanDeal()">New loan</button>
                </div>
                <h3 class="section">Out on loan</h3>
                <app-data-list [items]="loans().out" [columns]="loanColumns" [idOf]="loanId" [selectedId]="selected()"
                               (select)="selected.set($event.playerId)" (open)="recall($event)"
                               emptyText="Nobody is out on loan. Pick one of your players and agree a loan." />
                <h3 class="section">In on loan</h3>
                <app-data-list [items]="loans().in" [columns]="loanColumns" [idOf]="loanId" [selectedId]="selected()"
                               (select)="selected.set($event.playerId)" (open)="selected.set($event.playerId)"
                               emptyText="Nobody is in on loan. Find a young player on Search and agree a loan." />
              }
            }
          </section>

          <section class="panel scroll">
            @if (tab() === 3 && offer(); as o) {
              <div class="bid">
                <span class="label">Bid received</span>
                <b>{{ o.buyer }} offer {{ money(o.fee) }} for {{ o.player }}</b>
                <div class="numbers">
                  <span><i>Valued at</i>{{ money(o.value) }}</span>
                  <span [class.over]="o.fee < o.value"><i>{{ o.fee >= o.value ? 'Over value by' : 'Under value by' }}</i>{{ money(abs(o.fee - o.value)) }}</span>
                  <span><i>Open until</i>{{ o.expires }}</span>
                </div>
                <div class="actions">
                  <button matButton="filled" (click)="accept(o)">Accept {{ money(o.fee) }}</button>
                  <button matButton="tonal" (click)="askMore(o)">Ask for more…</button>
                  <button matButton class="danger-button" (click)="reject(o)">Reject the bid</button>
                </div>
              </div>
            }
            <fl-player-card [playerId]="selected()" [version]="cardVersion()" (changed)="changed()" />
          </section>
        </div>
      }
    </div>
  `,
  styles: `
    .transfers { grid-template-rows: auto auto auto auto 1fr; }
    .transfers .split { grid-template-columns: minmax(0, 1.65fr) minmax(350px, 1fr); }
    .list-panel { padding: 10px 12px 12px; }
    .spacer { flex: 1; }

    .head-tiles { grid-template-columns: 1.4fr 1fr 1fr 1fr; }
    .head-tiles .tile b.big { font-size: 34px; color: var(--accent); }
    .head-tiles .bar { margin-top: 7px; }

    .search.num { min-width: 92px; width: 92px; }
    .count { font-size: 12px; color: var(--faint); }


    .bid { display: flex; flex-direction: column; gap: 4px; padding: 13px 15px; margin-bottom: 14px; border-radius: 8px;
      border: 1px solid var(--accent-line); background: var(--accent-soft); }
    .bid b { font: italic 700 19px var(--heading); text-transform: uppercase; }
    .bid .numbers { display: flex; flex-wrap: wrap; gap: 6px 18px; margin: 8px 0 4px; }
    .bid .numbers span { display: flex; flex-direction: column; font-size: 14px; font-weight: 600; }
    .bid .numbers i { font-style: normal; font-size: 11px; text-transform: uppercase; letter-spacing: .05em; color: var(--faint); }
    .bid .numbers .over { color: var(--danger); }
    .bid .actions { display: flex; gap: 8px; margin-top: 10px; }
  `,
})
export class TransfersPage extends CareerPage {
  /** ?player=12 opens that player's card (from a message). */
  readonly player = input<string | undefined>();
  /** ?tab=offers opens the bids. */
  readonly tabName = input<string | undefined>(undefined, { alias: 'tab' });

  protected override readonly tabs = ['Search', 'Shortlist', 'History', 'Bids', 'Loans'];
  protected override readonly hints = 'A Open · Y Search · X Accept a bid or agree a loan';
  protected readonly money = money;
  protected readonly lines = LINES;
  protected readonly offers = signal<OfferView[]>([]);
  protected readonly offer = signal<OfferView | null>(null);
  protected readonly offerId = (o: OfferView) => o.id;
  protected readonly positions = POSITIONS;
  protected readonly results = signal<TransferTarget[]>([]);
  protected readonly shortlist = signal<TransferTarget[]>([]);
  protected readonly history = signal<TransferRecord[]>([]);
  protected readonly selected = signal<number | null>(null);
  protected readonly loans = signal<LoansView>({ out: [], in: [] });
  protected readonly purse = signal<Finances | null>(null);
  protected readonly line = signal<number | null>(null);

  protected readonly counts = computed(() => [
    this.results().length, this.shortlist().length, this.history().length, this.offers().length,
    this.loans().out.length + this.loans().in.length,
  ]);
  protected readonly wagesUsed = computed(() => {
    const p = this.purse();
    return p && p.wageBudget > 0 ? Math.min(100, Math.round((p.wageBill / p.wageBudget) * 100)) : 0;
  });

  protected readonly loanId = (l: LoanView) => l.playerId;
  protected readonly loanColumns: Column<LoanView>[] = [
    { label: 'Pos', value: (l: LoanView) => l.position, width: '50px' },
    { label: 'Player', value: (l: LoanView) => l.name, kind: 'strong' },
    { label: 'Age', value: (l: LoanView) => l.age, width: '40px', align: 'end' },
    { label: 'Lvl', value: (l: LoanView) => l.level, width: '44px', align: 'center', kind: 'rating' },
    { label: 'Club', value: (l: LoanView) => l.club, kind: 'muted' },
    { label: 'Until', value: (l: LoanView) => l.until, width: '100px' },
    { label: 'Wages', value: (l: LoanView) => `${l.wageShare}%`, width: '70px', align: 'end' },
  ];

  protected readonly cardVersion = signal(0);
  protected text = '';
  protected position: number | null = null;
  protected maxAge: number | null = null;
  protected minLevel: number | null = 65;
  protected maxValue: number | null = null;
  protected readonly idOf = (t: TransferTarget) => t.id;
  protected readonly recordId = (t: TransferRecord) => t.id;
  protected readonly searchSoon = debounce(() => void this.search(), 300);

  protected readonly columns: Column<TransferTarget>[] = [
    { label: 'Pos', value: t => t.position, width: '52px' },
    { label: 'Player', value: t => t.name, kind: 'strong' },
    { label: 'Age', value: t => t.age, width: '42px', align: 'end' },
    { label: 'Lvl', value: t => t.level, width: '46px', align: 'center', kind: 'rating' },
    { label: 'Club', value: t => t.club ?? 'Free agent', kind: 'muted', crest: t => ({ kind: 'clubs' as const, id: t.clubId ?? null, name: t.club ?? '' }) },
    { label: 'Nation', value: t => t.nation ?? '', width: '110px', kind: 'muted' },
    { label: 'Value', value: t => money(t.value), width: '82px', align: 'end' },
    { label: '★', value: t => t.shortlisted, width: '34px', align: 'center', kind: 'check' },
  ];

  protected readonly historyColumns: Column<TransferRecord>[] = [
    { label: 'Date', value: t => t.date, width: '110px', kind: 'muted' },
    { label: 'Player', value: t => t.player, kind: 'strong' },
    { label: 'From', value: t => t.from ?? 'Free', kind: 'muted' },
    { label: 'To', value: t => t.to ?? 'Released', kind: 'muted' },
    { label: 'Fee', value: t => money(t.fee), width: '82px', align: 'end' },
  ];

  protected readonly offerColumns: Column<OfferView>[] = [
    { label: 'Player', value: o => o.player, kind: 'strong' },
    { label: 'Bidder', value: o => o.buyer, kind: 'muted' },
    { label: 'Fee', value: o => money(o.fee), width: '82px', align: 'end' },
    { label: 'Value', value: o => money(o.value), width: '82px', align: 'end', kind: 'muted' },
    { label: 'Until', value: o => o.expires, width: '100px', kind: 'muted' },
  ];

  private opened = false;

  /** The line chips are a shorthand for the position list: picking one clears the exact position. */
  protected setLine(i: number | null) {
    this.line.set(i);
    this.position = null;
    void this.search();
  }

  protected async load() {
    const p = Number(this.player());
    if (!this.opened) {
      this.opened = true;
      if (p) this.selected.set(p);
      if (this.tabName() === 'offers') this.tab.set(3);
    }
    await Promise.all([this.search(), this.loadLists()]);
    this.cardVersion.update(v => v + 1);
  }

  private async loadLists() {
    const [shortlist, history, offers, loans, home] = await Promise.all([
      this.api.shortlist(), this.api.transfers(), this.api.offers(), this.api.loans(), this.api.home(),
    ]);
    this.shortlist.set(shortlist);
    this.history.set(history);
    this.offers.set(offers);
    this.loans.set(loans);
    this.purse.set(home.finances);
    const open = offers.find(o => o.id === this.offer()?.id) ?? offers.find(o => o.playerId === this.selected()) ?? offers[0] ?? null;
    this.offer.set(open);
    if (open && this.tab() === 3) this.selected.set(open.playerId);
  }

  protected async search() {
    await this.notify.guard(async () => {
      const list = await this.api.search({
        text: this.text, position: this.position, maxAge: this.maxAge || null, minLevel: this.minLevel || null,
        maxValue: this.maxValue ? Math.round(this.maxValue * 1_000_000) : null,
      });
      const line = this.line();
      this.results.set(line === null ? list : list.filter(t => LINES[line].of.includes(t.position)));
      if (this.selected() === null && this.results().length) this.selected.set(this.results()[0].id);
    });
  }

  protected pickOffer(o: OfferView) {
    this.offer.set(o);
    this.selected.set(o.playerId);
  }

  protected readonly abs = Math.abs;
  private readonly dialog = inject(MatDialog);

  /** Selling one of your own is worth a question: he is gone the moment you say yes. */
  protected async accept(o: OfferView) {
    const yes = await confirm(this.dialog, {
      title: `Sell ${o.player} to ${o.buyer}?`,
      text: `${o.buyer} pay ${money(o.fee)} for him, against a value of ${money(o.value)}. He leaves your squad today `
        + 'and the fee goes into your transfer budget.',
      confirm: `Accept ${money(o.fee)}`, cancel: 'Think about it',
    });
    if (!yes) return;
    await this.notify.guard(async () => {
      this.notify.info((await this.api.acceptOffer(o.id)).message);
      await this.state.changed();
    });
  }

  /**
   * Haggles over a bid: the club pays what you ask, puts more on the table, or walks away and
   * takes the bid with it (CareerGame.CounterOffer). A first bid used to be a club's last word.
   */
  protected async askMore(o: OfferView) {
    await this.notify.guard(async () => {
      const card = await this.api.player(o.playerId);
      const ref = openCareerDialog<NegotiationDialog, TalkData, boolean>(this.dialog, NegotiationDialog, {
        kind: 'sell', card, yourClub: this.state.info()?.club ?? null, offer: o,
      });
      if (await firstValue(ref.afterClosed())) await this.state.changed();
    });
  }

  protected async reject(o: OfferView) {
    const yes = await confirm(this.dialog, {
      title: `Reject the bid for ${o.player}?`,
      text: `${o.buyer} are offering ${money(o.fee)}. Turning it down ends these talks; they may come back with more, `
        + 'or they may not come back at all.',
      confirm: 'Reject the bid', cancel: 'Keep it open', danger: true,
    });
    if (!yes) return;
    await this.notify.guard(async () => {
      await this.api.rejectOffer(o.id);
      this.notify.info(`Bid from ${o.buyer} rejected`);
      await this.loadLists();
    });
  }

  /**
   * Agrees a loan for whoever is selected: one of yours goes out, anyone else's comes in. Which
   * way round it is comes from whether he is your player, so there is one button, not two.
   */
  protected async loanDeal() {
    const id = this.selected();
    if (id === null) return;
    await this.notify.guard(async () => {
      const card = await this.api.player(id);
      const out = this.loans().out.some(l => l.playerId === id);
      const ref = openCareerDialog<NegotiationDialog, TalkData, boolean>(this.dialog, NegotiationDialog, {
        kind: card.yours && !out ? 'loan-out' : 'loan-in', card, yourClub: this.state.info()?.club ?? null,
      });
      if (await firstValue(ref.afterClosed())) await this.state.changed();
    });
  }

  protected async recall(l: LoanView) {
    if (!this.loans().out.some(x => x.playerId === l.playerId)) return;
    const yes = await confirm(this.dialog, {
      title: `Call ${l.name} back?`,
      text: `He comes back from ${l.club} today, and his wages are yours again for the rest of the season.`,
      confirm: 'Call him back', cancel: 'Leave him there',
    });
    if (!yes) return;
    await this.notify.guard(async () => {
      this.notify.info((await this.api.recallLoan(l.playerId)).text);
      await this.state.changed();
    });
  }

  protected override primary() {
    const o = this.offer();
    if (this.tab() === 3 && o) void this.accept(o);
    if (this.tab() === 4) void this.loanDeal();
  }

  protected override selectTab(i: number) {
    super.selectTab(i);
    if (i === 3 && this.offer()) this.selected.set(this.offer()!.playerId);
  }

  protected async changed() {
    await this.loadLists();
    await this.state.refresh();
  }
}
