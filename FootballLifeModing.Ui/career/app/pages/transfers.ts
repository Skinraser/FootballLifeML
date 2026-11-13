import { Component, computed, inject, input, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { FormsModule } from '@angular/forms';
import { Column, DataList } from '@ui/shared/data-list';
import { debounce } from '@ui/shared/debounce';
import { POSITIONS, money } from '../core/format';
import { Finances, Listed, LoanAskingView, LoanRequest, LoanView, LoansView, OfferView, TransferRecord, TransferTarget } from '../core/models';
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
        <div class="money-row">
          <section class="panel budget">
            <div class="row"><span class="label accent">Transfer budget</span><span class="muted">squad worth {{ money(purse()?.squadValue) }}</span></div>
            <div class="n big">{{ money(purse()?.transferBudget) }}</div>
            <div class="spend"><span class="left" [style.width.%]="100 - spent()"></span><span class="used" [style.width.%]="spent()"></span></div>
          </section>

          <section class="panel wide-card">
            <div class="dial" role="img" [attr.aria-label]="'Wage budget ' + wagesUsed() + ' percent used'"
                 [style.background]="'conic-gradient(#5AA9FF 0 ' + wagesUsed() + '%, rgba(255,255,255,.07) ' + wagesUsed() + '% 100%)'">
              <span class="n">{{ wagesUsed() }}%</span>
            </div>
            <div>
              <div class="label">Wage room</div>
              <div class="n mid">{{ money(purse()?.wageBill) }} <span class="muted">/ week</span></div>
              <div class="muted">of {{ money(purse()?.wageBudget) }}</div>
            </div>
          </section>

          <section class="panel wide-card">
            <div class="box purple"><span class="n">{{ shortlist().length }}</span><small>listed</small></div>
            <div>
              <div class="label">Shortlist</div>
              <div class="line">{{ shortlist().length ? shortlist()[0].name : 'Nobody shortlisted yet' }}</div>
              <div class="muted">{{ shortlist().length > 1 ? (shortlist().length - 1) + ' more being watched' : 'star a player to watch him' }}</div>
            </div>
          </section>

          <section class="panel wide-card">
            <div class="box gold"><span class="n">{{ offers().length }}</span><small>bids</small></div>
            <div>
              <div class="label">Window</div>
              <div class="line">{{ state.info()?.window ?? 'Window closed' }}</div>
              <div class="muted">{{ offers().length ? 'clubs are bidding for your players' : 'nobody is bidding today' }}</div>
            </div>
          </section>
        </div>

        <div class="filter-bar">
          <div class="segments plain">
            @for (t of tabs; track t; let i = $index) {
              <button [class.on]="tab() === i" (click)="selectTab(i)">{{ t }}<small>{{ counts()[i] }}</small></button>
            }
          </div>
        </div>


        <div class="split" [class.searching]="tab() === 0">
          @if (tab() === 0) {
            <form class="panel filters" aria-label="Filters" (submit)="$event.preventDefault(); search()">
              <span class="label">Find players</span>
              <label class="fl">Name
                <input class="in" type="search" placeholder="Any player" data-search [(ngModel)]="text" name="text" (ngModelChange)="searchSoon()" />
              </label>
              <div class="fl">Position
                <div class="four">
                  <button type="button" [class.on]="line() === null" (click)="setLine(null)">All</button>
                  @for (l of lines; track l.chip; let i = $index) {
                    <button type="button" [class.on]="line() === i" (click)="setLine(i)">{{ l.chip }}</button>
                  }
                </div>
              </div>
              <label class="fl">Exact position
                <select class="in" [(ngModel)]="position" name="position" (ngModelChange)="search()">
                  <option [ngValue]="null">Any position</option>
                  @for (p of positions; track $index) { <option [ngValue]="$index">{{ p }}</option> }
                </select>
              </label>
              <label class="fl">Oldest
                <input class="in" type="number" placeholder="Any age" [(ngModel)]="maxAge" name="maxAge" (ngModelChange)="searchSoon()" />
              </label>
              <label class="fl">Lowest level
                <input class="in" type="number" placeholder="Any level" [(ngModel)]="minLevel" name="minLevel" (ngModelChange)="searchSoon()" />
              </label>
              <label class="fl">Dearest (€m)
                <input class="in" type="number" placeholder="Any price" [(ngModel)]="maxValue" name="maxValue" (ngModelChange)="searchSoon()" />
              </label>
              <button type="submit" class="btn-p">Search · {{ results().length }} found</button>
            </form>
          }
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
                  <h2 class="title">For sale<span class="sub">what you want for them</span></h2>
                  <span class="spacer"></span>
                  <button matButton="filled" [disabled]="!selected()" (click)="list()">Put him up for sale</button>
                </div>
                @if (selling().length) {
                  <ul class="for-sale">
                    @for (p of selling(); track p.playerId) {
                      <li [class.wanted]="p.interest">
                        <div class="who">
                          <span class="pos">{{ p.position }}</span>
                          <b>{{ p.name }}</b>
                          <em>{{ p.age }} · level {{ p.level }} · worth {{ money(p.value) }} · {{ money(p.wage) }} a week</em>
                        </div>
                        <div class="price">
                          <b>{{ money(p.asking) }}</b>
                          @if (p.asking > p.suggested * 1.35) {
                            <small class="steep">steep — a club would ask {{ money(p.suggested) }}</small>
                          } @else { <small>a club would ask {{ money(p.suggested) }}</small> }
                        </div>
                        <span class="state">{{ p.interest ? 'A bid is in' : 'Listed ' + p.listed }}</span>
                        <div class="acts">
                          <button matButton="outlined" (click)="list(p.playerId)">Change price</button>
                          <button matButton="outlined" (click)="unlist(p.playerId)">Take off</button>
                        </div>
                      </li>
                    }
                  </ul>
                } @else {
                  <p class="empty-state">Nobody is up for sale. Pick a player and name a price, and the clubs that
                    want somebody of his kind will come to you — a listed player is asked about far more often than
                    one who is not.</p>
                }
              }
              @case (5) {
                <div class="panel-head">
                  <h2 class="title">Loans<span class="sub">to the end of the season</span></h2>
                  <span class="spacer"></span>
                  <button matButton="outlined" [disabled]="!selected()" (click)="offerOnLoan()">He can go out</button>
                  <button matButton="filled" [disabled]="!selected()" (click)="loanDeal()">New loan</button>
                </div>

                @if (asking().requests.length) {
                  <h3 class="section">Clubs asking for one of yours</h3>
                  <ul class="asking">
                    @for (r of asking().requests; track r.id) {
                      <li>
                        <div class="who">
                          <span class="pos">{{ r.position }}</span>
                          <b>{{ r.player }}</b>
                          <em>{{ r.age }} · level {{ r.level }} · {{ money(r.wage) }} a week</em>
                        </div>
                        <div class="from">
                          <b>{{ r.club }}</b>
                          <em>{{ r.where || 'your own division' }} · they pay {{ r.wageShare }}% of his wages</em>
                        </div>
                        <span class="by">until {{ r.expires }}</span>
                        <div class="acts">
                          <button matButton="filled" (click)="answerLoan(r.id, true)">Let him go</button>
                          <!-- their offer is not their last word any more: they will go as far as
                               their wage budget lets them (docs/negotiation.md) -->
                          <button matButton="tonal" (click)="haggleLoan(r)">Ask for more</button>
                          <button matButton="outlined" (click)="answerLoan(r.id, false)">Turn down</button>
                        </div>
                      </li>
                    }
                  </ul>
                }

                @if (asking().offered.length) {
                  <h3 class="section">Said they can go out</h3>
                  <ul class="asking offered">
                    @for (p of asking().offered; track p.id) {
                      <li>
                        <div class="who">
                          <span class="pos">{{ p.position }}</span>
                          <b>{{ p.name }}</b>
                          <em>{{ p.age }} · level {{ p.level }}</em>
                        </div>
                        <span class="by">waiting for a club to ask</span>
                        <div class="acts">
                          <button matButton="outlined" (click)="keepHim(p.id)">Keep him</button>
                        </div>
                      </li>
                    }
                  </ul>
                }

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
    /* ---------------------------------------- the four cards across the top */
    .money-row { display: grid; grid-template-columns: 1.5fr 1fr 1fr 1fr; gap: 18px; }
    .money-row > .panel { padding: 16px 20px; }
    .budget { display: flex; flex-direction: column; justify-content: space-between; }
    .budget .row { display: flex; justify-content: space-between; align-items: baseline; }
    .budget .n.big { font: 700 34px var(--heading); color: var(--accent); line-height: 1; }
    .budget .spend { display: flex; height: 6px; border-radius: 3px; overflow: hidden; gap: 2px; }
    .budget .spend .left { background: rgba(255, 255, 255, .14); }
    .budget .spend .used { background: linear-gradient(90deg, var(--accent-lip), var(--accent-2)); }
    .wide-card { display: flex; align-items: center; gap: 16px; }
    .wide-card .dial { width: 62px; height: 62px; border-radius: 50%; display: grid; place-items: center; flex: none; }
    .wide-card .dial .n { width: 50px; height: 50px; border-radius: 50%; background: #10172a; display: grid; place-items: center; font-size: 15px; }
    .wide-card .box { width: 62px; height: 62px; border-radius: 14px; display: flex; flex-direction: column; align-items: center;
      justify-content: center; flex: none; }
    .wide-card .box.purple { background: rgba(139, 124, 255, .12); border: 1px solid rgba(139, 124, 255, .3); color: #b3a8ff; }
    .wide-card .box.gold { background: var(--accent-soft); border: 1px solid var(--accent-line); color: var(--accent); }
    .wide-card .box .n { font-size: 24px; line-height: 1; }
    .wide-card .box small { font-size: 10px; }
    .wide-card .n.mid { font-size: 22px; margin-top: 4px; }
    .wide-card .line { font-weight: 600; font-size: 14px; margin-top: 6px; }
    .wide-card .muted, .budget .muted { color: var(--faint); font-size: 12px; }

    /* ------------------------------------------------- the search's filters */
    .transfers .split.searching { grid-template-columns: 280px minmax(0, 1.1fr) minmax(360px, 1fr); }
    .filters { display: flex; flex-direction: column; gap: 12px; }
    .filters .fl { display: flex; flex-direction: column; gap: 6px; font-size: 12px; color: var(--muted); }
    .filters .in { height: 38px; padding: 0 12px; border-radius: 10px; border: 1px solid var(--line-strong);
      background: var(--fill); color: var(--text); font: inherit; font-size: 13px; }
    .filters .in:focus { outline: none; border-color: var(--accent-line); }
    .filters .four { display: grid; grid-template-columns: repeat(5, minmax(0, 1fr)); gap: 4px; }
    .filters .four button { height: 34px; border-radius: 9px; border: 0; cursor: pointer; font: 600 12px var(--body-font);
      background: var(--fill); color: #9aa4b6; }
    .filters .four button.on { background: rgba(90, 169, 255, .16); color: #8cc4ff; box-shadow: inset 0 0 0 1px rgba(90, 169, 255, .4); }
    .filters .btn-p { margin-top: auto; height: 46px; border: 0; border-radius: 12px; cursor: pointer; font: 700 14px var(--body-font);
      color: var(--accent-ink); background: linear-gradient(180deg, var(--accent-2), var(--accent-lip));
      box-shadow: 0 8px 20px rgba(245, 184, 61, .25), inset 0 1px 0 rgba(255, 255, 255, .45); }

    .asking { list-style: none; margin: 0 0 6px; padding: 0; }
    .asking li { display: grid; grid-template-columns: minmax(0, 1fr) minmax(0, 1fr) 120px auto; gap: 14px;
      align-items: center; padding: 10px 0; border-bottom: 1px solid var(--line); }
    .asking.offered li { grid-template-columns: minmax(0, 1fr) 160px auto; }
    .asking .pos { display: inline-block; min-width: 34px; padding: 1px 6px; border-radius: 3px; background: var(--panel-2);
      font: 600 9.5px var(--body-font); text-transform: uppercase; letter-spacing: .06em; color: var(--muted); }
    .asking .who b, .asking .from b { margin-left: 8px; font-size: 14px; }
    .asking .from b { margin-left: 0; }
    .asking em { display: block; margin-top: 2px; font-size: 11px; color: var(--muted); font-style: normal; }
    .asking .who em { margin-left: 42px; }
    .asking .by { font: 600 11px var(--body-font); color: var(--muted); }
    .asking .acts { display: flex; gap: 6px; }
    @media (max-width: 1100px) { .asking li, .asking.offered li { grid-template-columns: minmax(0, 1fr); } }

    .for-sale { list-style: none; margin: 0; padding: 0; }
    .for-sale li { display: grid; grid-template-columns: minmax(0, 1fr) 150px 120px auto; gap: 14px; align-items: center;
      padding: 10px 0; border-bottom: 1px solid var(--line); }
    .for-sale li.wanted { background: rgba(47, 158, 94, .08); }
    .for-sale .pos { display: inline-block; min-width: 34px; padding: 1px 6px; border-radius: 3px; background: var(--panel-2);
      font: 600 9.5px var(--body-font); text-transform: uppercase; letter-spacing: .06em; color: var(--muted); }
    .for-sale .who b { margin-left: 8px; font-size: 14px; }
    .for-sale .who em { display: block; margin-top: 2px; font-size: 11px; color: var(--muted); font-style: normal; }
    .for-sale .price b { font: 700 18px var(--heading); }
    .for-sale .price small { display: block; font-size: 10.5px; color: var(--muted); }
    .for-sale .price small.steep { color: var(--warning); }
    .for-sale .state { font: 600 11px var(--body-font); color: var(--muted); }
    .for-sale li.wanted .state { color: var(--good); }
    .for-sale .acts { display: flex; gap: 6px; }
    @media (max-width: 1100px) { .for-sale li { grid-template-columns: minmax(0, 1fr); } }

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
    .bid b { font: 700 19px var(--heading); }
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

  protected override readonly tabs = ['Search', 'Shortlist', 'History', 'Bids', 'Selling', 'Loans'];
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
  protected readonly selling = signal<Listed[]>([]);
  protected readonly asking = signal<LoanAskingView>({ requests: [], offered: [] });
  protected readonly purse = signal<Finances | null>(null);
  protected readonly line = signal<number | null>(null);

  protected readonly counts = computed(() => [
    this.results().length, this.shortlist().length, this.history().length, this.offers().length,
    this.selling().length,
    this.loans().out.length + this.loans().in.length + this.asking().requests.length,
  ]);
  /** What is left of the budget, as a share of what the squad is worth — the bar under the figure. */
  protected readonly spent = computed(() => {
    const p = this.purse();
    if (!p || p.squadValue <= 0) return 0;
    return Math.max(2, Math.min(100, Math.round((p.transferBudget / (p.transferBudget + p.squadValue / 10)) * 100)));
  });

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
    // what you RECKON he is, not what he is: a number once you know him, a range until then
    // (docs/scouting.md)
    { label: 'Lvl', value: t => t.levelRead || t.level, width: '74px', align: 'center' },
    { label: 'Seen', value: t => t.word, width: '1.1fr', kind: 'muted' },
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
    await Promise.all([this.search(false), this.loadLists()]);
    this.cardVersion.update(v => v + 1);
  }

  private async loadLists() {
    const [shortlist, history, offers, loans, home, selling, asking] = await Promise.all([
      this.api.shortlist(), this.api.transfers(), this.api.offers(), this.api.loans(), this.api.home(),
      this.api.selling(), this.api.loanAsking(),
    ]);
    this.shortlist.set(shortlist);
    this.history.set(history);
    this.offers.set(offers);
    this.loans.set(loans);
    this.selling.set(selling.listed);
    this.asking.set(asking);
    this.purse.set(home.finances);
    const open = offers.find(o => o.id === this.offer()?.id) ?? offers.find(o => o.playerId === this.selected()) ?? offers[0] ?? null;
    this.offer.set(open);
    if (open && this.tab() === 3) this.selected.set(open.playerId);
  }

  /** Puts a player up for sale, or changes what you are asking for him. */
  protected async list(playerId?: number) {
    const id = playerId ?? this.selected();
    if (!id) return;
    const now = this.selling().find(p => p.playerId === id);
    const asked = prompt(now ? `What do you want for ${now.name}?` : 'What do you want for him? Leave it blank for the price a club would ask.',
      now ? String(now.asking) : '');
    if (asked === null) return;
    const value = asked.trim() === '' ? undefined : Number(asked.replace(/[^0-9]/g, ''));
    await this.notify.guard(async () => {
      const r = await this.api.listForTransfer(id, value);
      this.notify.info(r.message);
      await this.loadLists();
    });
  }

  protected async unlist(playerId: number) {
    await this.notify.guard(async () => {
      const r = await this.api.unlist(playerId);
      this.notify.info(r.message);
      await this.loadLists();
    });
  }

  /** Says a player may go out on loan, which is what brings clubs to ask for him. */
  protected async offerOnLoan() {
    const id = this.selected();
    if (!id) return;
    await this.notify.guard(async () => {
      const r = await this.api.offerOnLoan(id);
      this.notify.info(r.message);
      await this.loadLists();
    });
  }

  protected async keepHim(playerId: number) {
    await this.notify.guard(async () => {
      const r = await this.api.keepHim(playerId);
      this.notify.info(r.message);
      await this.loadLists();
    });
  }

  /** Answers a club that has asked for one of yours. */
  protected async answerLoan(id: number, yes: boolean) {
    await this.notify.guard(async () => {
      const r = yes ? await this.api.acceptLoanRequest(id) : await this.api.declineLoanRequest(id);
      this.notify.info(r.text);
      await this.loadLists();
    });
  }

  /**
   * Opens the talks over a club's request for one of yours. Before this a request was yes or no:
   * a club said 60% of his wages and 61% was not a thing you could say back (docs/negotiation.md).
   */
  protected async haggleLoan(r: LoanRequest) {
    await this.notify.guard(async () => {
      const card = await this.api.player(r.playerId);
      const ref = openCareerDialog<NegotiationDialog, TalkData, boolean>(this.dialog, NegotiationDialog, {
        kind: 'loan-ask', card, yourClub: this.state.info()?.club ?? null, request: r,
      });
      if (await firstValue(ref.afterClosed())) await this.state.changed();
      else await this.loadLists();
    });
  }

  /**
   * Runs the search. A new search the user asked for (fresh) also moves the card off a player it
   * no longer lists, so the card on the right is always one of the results on the left; a reload
   * of the page keeps whoever was open, which may be a player from a message.
   */
  protected async search(fresh = true) {
    await this.notify.guard(async () => {
      const list = await this.api.search({
        text: this.text, position: this.position, maxAge: this.maxAge || null, minLevel: this.minLevel || null,
        maxValue: this.maxValue ? Math.round(this.maxValue * 1_000_000) : null,
      });
      const line = this.line();
      this.results.set(line === null ? list : list.filter(t => LINES[line].of.includes(t.position)));
      const listed = this.results().some(r => r.id === this.selected());
      if (fresh && this.tab() === 0 && !listed) this.selected.set(this.results()[0]?.id ?? null);
      else if (this.selected() === null && this.results().length) this.selected.set(this.results()[0].id);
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
