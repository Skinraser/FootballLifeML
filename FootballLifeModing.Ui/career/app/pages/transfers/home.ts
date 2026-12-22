import { Component, computed, input, signal } from '@angular/core';
import { LoanAskingView, LoansView, Listed, OfferView, SentOffer, SquadNeed, TransferTarget } from '../../core/models';
import { BetweenJobs } from '../../shared/between-jobs';
import { TransferStep, TxBar, TX_STYLES, needQuery } from './common';

/**
 * Where every visit to Transfers starts: five tiles for the five things you come here to do, each
 * with its count and whatever wants dealing with now. The squad's gaps sit on the search tile,
 * because that is where you act on them, and each opens the players who would fill it.
 */
@Component({
  selector: 'fl-transfers-home',
  imports: [BetweenJobs, TxBar],
  template: `
    <div class="tx">
      <fl-tx-bar [crumbs]="['Transfers']" />
      @if (state.info()?.managing === false) {
        <fl-between-jobs what="Signing players" />
      } @else {
        <div class="home">
          <div class="hub find">
            <button type="button" class="hub-main" data-first (click)="go('/transfers/search')">
              <span class="k">Find players</span>
              <h2>Search the world</h2>
              <p>Start from a gap in your squad, a saved search, or build your own.</p>
            </button>
            @if (needs().length) {
              <div class="short">
                <span class="k">Where you're short</span>
                @for (n of needs().slice(0, 4); track $index) {
                  <button type="button" (click)="searchFor(n)">
                    <span class="pos">{{ n.position }}</span><b>{{ n.title }}</b><small>{{ n.detail }}</small>
                  </button>
                }
              </div>
            }
          </div>
          <button type="button" class="hub" (click)="go('/transfers/shortlist')">
            <span class="k">Shortlist</span><h2>Your targets</h2><p>Players you are watching</p>
            <span class="big">{{ shortlist().length }}<small>players</small></span>
          </button>
          <button type="button" class="hub" (click)="go('/transfers/bids')">
            @if (toReply()) { <span class="badge hot">{{ toReply() }} to reply to</span> } @else if (bidNote(); as b) { <span class="badge hot">{{ b }}</span> }
            <span class="k">Bids</span><h2>Offers for yours</h2><p>{{ sent().length ? sent().length + ' of your own offer' + (sent().length === 1 ? '' : 's') + ' out' : 'Clubs who want your players' }}</p>
            <span class="big">{{ offers().length }}<small>open</small></span>
          </button>
          <button type="button" class="hub" (click)="go('/transfers/selling')">
            @if (wanted()) { <span class="badge good">{{ wanted() }} with a bid</span> }
            <span class="k">Selling</span><h2>Up for sale</h2><p>Name a price and let the clubs come</p>
            <span class="big">{{ selling().length }}<small>listed</small></span>
          </button>
          <button type="button" class="hub" (click)="go('/transfers/loans')">
            @if (asking().requests.length; as n) { <span class="badge hot">{{ n }} request{{ n === 1 ? '' : 's' }}</span> }
            <span class="k">Loans</span><h2>In and out</h2><p>Requests, players out, players in</p>
            <span class="big">{{ loans().out.length + loans().in.length }}<small>{{ loans().in.length ? 'out and in' : 'out' }}</small></span>
          </button>
        </div>
      }
    </div>
  `,
  styles: [TX_STYLES, `
    .home { flex: 1; min-height: 0; display: grid; grid-template-columns: 1.35fr 1fr 1fr; grid-template-rows: 1fr 1fr; gap: 16px; }
    .hub { position: relative; text-align: left; display: flex; flex-direction: column; gap: 6px; padding: 22px 24px; border-radius: 18px;
      background: linear-gradient(180deg, var(--panel), var(--panel-2)); border: 1px solid var(--line); color: var(--text); cursor: pointer; min-height: 0; }
    button.hub:hover, .hub-main:hover { border-color: var(--accent-line); }
    .hub h2 { margin: 0; font: 800 30px/1 var(--heading); }
    .hub p { margin: 0; color: var(--muted); font-size: 14px; }
    .hub .big { margin-top: auto; font: 800 54px/1 var(--heading); }
    .hub .big small { font: 600 14px var(--body-font); color: var(--faint); margin-left: 8px; }
    .hub .badge { position: absolute; top: 18px; right: 18px; }
    .find { grid-row: span 2; cursor: default; padding: 0; gap: 0; background: linear-gradient(160deg, var(--purple-soft), var(--panel) 55%, var(--panel-2)); }
    .hub-main { text-align: left; display: flex; flex-direction: column; gap: 6px; padding: 22px 24px 16px; background: none; border: 1px solid transparent;
      border-radius: 18px; color: var(--text); cursor: pointer; }
    .hub-main h2 { margin: 0; font: 800 34px/1 var(--heading); }
    .hub-main p { margin: 0; color: var(--muted); font-size: 14px; }
    .short { display: flex; flex-direction: column; gap: 8px; padding: 0 24px 22px; min-height: 0; overflow: auto; }
    .short button { display: grid; grid-template-columns: auto 1fr; gap: 2px 10px; align-items: center; text-align: left; padding: 10px 12px;
      border-radius: 11px; background: rgba(0, 0, 0, .22); border: 1px solid var(--line); color: var(--text); cursor: pointer; }
    .short button b { font-size: 14px; }
    .short button small { grid-column: 2; color: var(--faint); font-size: 12px; }
  `],
})
export class TransfersHomePage extends TransferStep {
  /** ?player=12 opens his profile (from a message); ?tab=offers the bids. */
  readonly player = input<string | undefined>();
  readonly tabName = input<string | undefined>(undefined, { alias: 'tab' });
  protected override readonly hints = 'A Open · X Search · Y Shortlist';
  protected override readonly hasSecondary = true;
  protected override readonly up = null;

  protected readonly shortlist = signal<TransferTarget[]>([]);
  protected readonly offers = signal<OfferView[]>([]);
  protected readonly sent = signal<SentOffer[]>([]);
  protected readonly toReply = computed(() => this.sent().filter(s => s.status === 'answered').length);
  protected readonly selling = signal<Listed[]>([]);
  protected readonly loans = signal<LoansView>({ out: [], in: [] });
  protected readonly asking = signal<LoanAskingView>({ requests: [], offered: [] });
  protected readonly needs = signal<SquadNeed[]>([]);
  protected readonly wanted = computed(() => this.selling().filter(p => p.interest).length);
  protected readonly bidNote = computed(() => {
    const o = this.offers();
    if (!o.length) return null;
    const first = [...o].sort((a, b) => a.expires.localeCompare(b.expires))[0];
    return `first ends ${first.expires}`;
  });

  private redirected = false;

  protected async load() {
    if (!this.redirected) {
      this.redirected = true;
      const p = Number(this.player());
      if (p) { void this.router.navigate(['/transfers/player', p], { replaceUrl: true }); return; }
      if (this.tabName() === 'offers') { void this.router.navigate(['/transfers/bids'], { replaceUrl: true }); return; }
    }
    if (this.state.info()?.managing === false) return;
    const [shortlist, offers, selling, loans, asking, sent] = await Promise.all([
      this.api.shortlist(), this.api.offers(), this.api.selling(), this.api.loans(), this.api.loanAsking(), this.api.sentOffers(),
    ]);
    this.sent.set(sent);
    this.shortlist.set(shortlist);
    this.offers.set(offers);
    this.selling.set(selling.listed);
    this.loans.set(loans);
    this.asking.set(asking);
    await this.flow.loadLists();
    this.needs.set(this.flow.needs());
    this.focus('[data-first]');
  }

  protected go(path: string) { void this.router.navigateByUrl(path); }

  protected override primary() { this.go('/transfers/search'); }
  protected override secondary() { this.go('/transfers/shortlist'); }

  protected searchFor(n: SquadNeed) {
    this.flow.start(n.title, needQuery(n));
    void this.router.navigateByUrl('/transfers/results');
  }
}
