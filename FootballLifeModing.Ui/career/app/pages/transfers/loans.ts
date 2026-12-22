import { Component, computed, inject, signal } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { Crest } from '@ui/shared/crest';
import { day } from '../../core/format';
import { AgreedDeal, LoanAskingView, LoanRequest, LoanView, LoansView, SquadRow } from '../../core/models';
import { confirm, firstValue, openCareerDialog } from '../../shared/dialogs';
import { LetGoAnswer, LetGoData, LetGoDialog, LoanAnswer, LoanRequestDialog, OptionAnswer, OptionData, OptionDialog } from '../../shared/loan-dialogs';
import { haggleLoanRequest, loanOut } from '../../shared/price-talks';
import { padFocus } from '../../shared/pad-list';
import { PickPlayerData, PickPlayerDialog } from '../../shared/pick-player-dialog';
import { CARD_STYLES, POSITION_ORDER, TransferStep, TxBar, TX_STYLES, daysLeft } from './common';

/**
 * Loans in and out (docs/mockups, Transfers on a pad), as cards in three groups: clubs asking for
 * one of yours and the men you said can go, then those out on loan, then those in. The share of
 * his wages paid is the ring on each. A deals with a card in a popup; LT / RT jump between groups.
 */
@Component({
  selector: 'fl-transfers-loans',
  imports: [TxBar, Crest],
  template: `
    <div class="tx">
      <fl-tx-bar [crumbs]="['Transfers', 'Loans']" />
      <div class="scroll">
        <div class="sec" data-sec="0"><h3>Asking</h3><small>clubs who want one of yours, and the men you said can go</small></div>
        <div class="cards">
          @for (r of asking().requests; track r.id; let i = $index) {
            <button type="button" class="pc" data-card [attr.data-first]="i === 0 ? '' : null" [attr.data-req]="r.id" [attr.data-player]="r.playerId" (click)="answer(r)">
              <div class="hd">
                <fl-crest kind="clubs" [id]="r.clubId" [name]="r.club" />
                <div class="who"><b>{{ r.player }}</b><small>{{ r.position }} · {{ r.age }} · level {{ r.level }}</small></div>
                <span class="pill hot">request</span>
              </div>
              <div class="hd">
                <span class="ring" [style.background]="ring(r.wageShare, 'var(--good)')"><span>{{ r.wageShare }}%</span></span>
                <div class="who"><b class="small">{{ r.club }} would pay {{ r.wageShare }}%</b><small>of his {{ money(r.wage) }} a week, to the end of the season</small></div>
              </div>
              <div class="ft"><span>answer by {{ day(r.expires) }}{{ left(r.expires) }}</span><span class="sp"></span><kbd>A</kbd>Answer</div>
            </button>
          }
          @for (p of asking().offered; track p.id) {
            <button type="button" class="pc" data-card [attr.data-player]="p.id" (click)="letGo(p, true)">
              <div class="hd">
                <span class="rt">{{ p.level }}</span>
                <div class="who"><b>{{ p.name }}</b><small>{{ p.position }} · {{ p.age }} · {{ p.apps }} games</small></div>
                <span class="pill mute">can go</span>
              </div>
              <p class="wait">You said he can go: waiting for a club to ask.</p>
              <div class="ft"><span class="sp"></span><kbd>A</kbd>Keep him, or agree it now</div>
            </button>
          }
          <button type="button" class="pc add" data-card data-add [attr.data-first]="asking().requests.length ? null : ''" (click)="pick()">
            <span class="plus">+</span><b>Let someone go on loan</b><small>Agree it now, or let the clubs ask</small><kbd>X</kbd>
          </button>
        </div>

        <div class="split">
          <div>
            <div class="sec" data-sec="1"><h3>Out on loan</h3><small>{{ count(loans().out.length, agreedOut().length) }}</small></div>
            <div class="cards two">
              @for (l of loans().out; track l.playerId) {
                <button type="button" class="pc" data-card [attr.data-player]="l.playerId" (click)="recall(l)">
                  <div class="hd">
                    <fl-crest kind="clubs" [id]="null" [name]="l.club" />
                    <div class="who"><b>{{ l.name }}</b><small>{{ l.position }} · {{ l.age }} · level {{ l.level }} · at {{ l.club }}</small></div>
                    <span class="ring" [style.background]="ring(l.wageShare, 'var(--good)')"><span>{{ l.wageShare }}%</span></span>
                  </div>
                  <div class="ft"><span>they pay {{ l.wageShare }}% of his wages · back {{ day(l.until) }}</span><span class="sp"></span><kbd>A</kbd>Call back</div>
                </button>
              }
              @for (a of agreedOut(); track a.playerId) {
                <button type="button" class="pc" data-card [attr.data-player]="a.playerId" (click)="his(a.playerId)">
                  <div class="hd">
                    <fl-crest kind="clubs" [id]="a.toClubId" [name]="a.toClub" />
                    <div class="who"><b>{{ a.player }}</b><small>{{ a.position }} · {{ a.age }} · level {{ a.level }} · to {{ a.toClub }}</small></div>
                    <span class="pill info">agreed</span>
                  </div>
                  <div class="ft"><span>leaves {{ day(a.movesOn) }} · they pay {{ a.wageShare ?? 0 }}%</span><span class="sp"></span><kbd>A</kbd>His page</div>
                </button>
              }
              @if (!loans().out.length && !agreedOut().length) { <p class="muted none">Nobody is out on loan.</p> }
            </div>
          </div>
          <div>
            <div class="sec" data-sec="2"><h3>In on loan</h3><small>{{ count(loans().in.length, agreedIn().length) }}</small></div>
            <div class="cards one">
              @for (l of loans().in; track l.playerId) {
                <button type="button" class="pc" data-card [attr.data-player]="l.playerId" (click)="openIn(l)">
                  <div class="hd">
                    <fl-crest kind="clubs" [id]="null" [name]="l.club" />
                    <div class="who"><b>{{ l.name }}</b><small>{{ l.position }} · {{ l.age }} · level {{ l.level }} · from {{ l.club }}</small></div>
                    <span class="ring" [style.background]="ring(l.wageShare, 'var(--info)')"><span>{{ l.wageShare }}%</span></span>
                  </div>
                  @if (l.optionFee !== null) {
                    <div class="optline">
                      @if (l.obligation) { <span class="pill mute">must buy</span><span>for</span> }
                      @else { <span class="pill purple">option</span><span>to buy for</span> }
                      <b>{{ money(l.optionFee) }}</b><span class="sp"></span>
                      <span>{{ l.obligation ? 'when the loan ends' : l.optionTaken === true ? 'taken up: he stays' : l.optionTaken === false ? 'let go: he goes back' : 'yours to decide from ' + day(decideFrom(l.until)) }}</span>
                    </div>
                  }
                  <div class="ft"><span>you pay {{ l.wageShare }}% of his wages · goes back {{ day(l.until) }}</span><span class="sp"></span>
                    <kbd>A</kbd>{{ undecided(l) ? 'The option' : 'His page' }}</div>
                </button>
              }
              @for (a of agreedIn(); track a.playerId) {
                <button type="button" class="pc" data-card [attr.data-player]="a.playerId" (click)="his(a.playerId)">
                  <div class="hd">
                    <fl-crest kind="clubs" [id]="a.fromClubId" [name]="a.fromClub" />
                    <div class="who"><b>{{ a.player }}</b><small>{{ a.position }} · {{ a.age }} · level {{ a.level }} · from {{ a.fromClub }}</small></div>
                    <span class="pill info">agreed</span>
                  </div>
                  @if (a.optionFee !== null) {
                    <div class="optline">
                      @if (a.obligation) { <span class="pill mute">must buy</span><span>for</span> }
                      @else { <span class="pill purple">option</span><span>to buy for</span> }
                      <b>{{ money(a.optionFee) }}</b><span class="sp"></span><span>when the loan ends</span>
                    </div>
                  }
                  <div class="ft"><span>joins {{ day(a.movesOn) }} · you pay {{ a.wageShare ?? 0 }}%</span><span class="sp"></span><kbd>A</kbd>His page</div>
                </button>
              }
              @if (!loans().in.length && !agreedIn().length) { <p class="muted none">Nobody. Find a young player in Search and choose “Loan him” on his profile.</p> }
            </div>
          </div>
        </div>
      </div>
    </div>
  `,
  styles: [TX_STYLES, CARD_STYLES, `
    .split { display: grid; grid-template-columns: 2fr 1fr; gap: 14px; }
    .split .sec { margin-bottom: 10px; }
    .cards.two { grid-template-columns: repeat(2, minmax(0, 1fr)); }
    .cards.one { grid-template-columns: minmax(0, 1fr); }
    .pc.add { min-height: 160px; }
    .who b.small { font-size: 16px; }
    .wait { margin: 0; color: var(--muted); font-size: 14px; }
    .none { margin: 6px 0; font-size: 14px; }
    .optline { display: flex; align-items: center; gap: 10px; padding: 9px 12px; border-radius: 12px; background: var(--inset); border: 1px solid var(--line);
      font-size: 13px; color: var(--muted); }
    .optline b { font: 800 17px var(--heading); color: var(--accent); }
    .optline .sp { flex: 1; }
  `],
})
export class TransfersLoansPage extends TransferStep {
  protected override readonly hints = 'A Open · X Let someone go · Y His profile · LT / RT Groups · B Back';
  protected override readonly hasSecondary = true;
  private readonly dialog = inject(MatDialog);
  protected readonly day = day;
  protected readonly loans = signal<LoansView>({ out: [], in: [] });
  protected readonly asking = signal<LoanAskingView>({ requests: [], offered: [] });
  protected readonly squad = signal<SquadRow[]>([]);
  /** Your loans agreed out of a window, waiting for the next one. */
  protected readonly agreed = signal<AgreedDeal[]>([]);
  protected readonly agreedIn = computed(() => this.agreed().filter(a => a.kind === 'loan' && a.in));
  protected readonly agreedOut = computed(() => this.agreed().filter(a => a.kind === 'loan' && !a.in));
  private first = true;

  protected async load() {
    const [loans, asking, squad, agreed] = await Promise.all([this.api.loans(), this.api.loanAsking(), this.api.squad().catch(() => []),
      this.api.agreedDeals().catch(() => [])]);
    this.loans.set(loans);
    this.agreed.set(agreed);
    this.asking.set(asking);
    this.squad.set(squad);
    if (this.first) { this.first = false; padFocus('.tx [data-first]'); }
  }

  protected ring(pc: number, col: string) {
    return `conic-gradient(${col} 0 ${pc}%, rgba(255, 255, 255, .08) ${pc}% 100%)`;
  }

  protected left(until: string) {
    const n = daysLeft(this.state.info()?.date, until);
    return n === null ? '' : n <= 0 ? ' · last day' : ` · ${n} day${n === 1 ? '' : 's'} left`;
  }

  /** Back on the card it was about, once the cards are drawn again (else the first). */
  private again(selector: string) {
    requestAnimationFrame(() => padFocus([`.tx ${selector}`, '.tx [data-first]'], { take: true }));
  }

  protected async answer(r: LoanRequest) {
    const ref = openCareerDialog<LoanRequestDialog, LoanRequest, LoanAnswer>(this.dialog, LoanRequestDialog, r, { width: 'min(860px, 92vw)', autoFocus: false });
    const a = await firstValue(ref.afterClosed());
    await this.notify.guard(async () => {
      if (a === 'yes' || a === 'no') {
        const res = a === 'yes' ? await this.api.acceptLoanRequest(r.id) : await this.api.declineLoanRequest(r.id);
        this.notify.info(res.text);
        if (a === 'yes') await this.state.changed(); else await this.load();
      } else if (a === 'more') {
        if (await haggleLoanRequest(this.dialog, r, this.state.info()?.club ?? null)) await this.state.changed();
        else await this.load();
      }
    });
    this.again(`[data-req="${r.id}"]`);
  }

  /** X: one of yours, picked from the squad, then what to do with him. */
  protected async pick() {
    const order = (pos: string) => { const i = POSITION_ORDER.indexOf(pos); return i < 0 ? 99 : i; };
    const out = new Set([...this.loans().out, ...this.loans().in].map(l => l.playerId));
    const offered = new Set(this.asking().offered.map(p => p.id));
    const players = this.squad().filter(p => !out.has(p.id) && !p.loan)
      .sort((a, b) => order(a.position) - order(b.position) || a.age - b.age);
    const ref = openCareerDialog<PickPlayerDialog, PickPlayerData, number>(this.dialog, PickPlayerDialog,
      { what: 'Let someone go on loan', title: 'Who can go?', players, note: p => offered.has(p.id) ? 'can go' : null },
      { width: 'min(820px, 92vw)', autoFocus: false });
    const id = await firstValue(ref.afterClosed());
    const p = players.find(x => x.id === id);
    if (p) await this.letGo(p, offered.has(p.id));
    else this.again('[data-add]');
  }

  protected async letGo(p: SquadRow, offered: boolean) {
    const ref = openCareerDialog<LetGoDialog, LetGoData, LetGoAnswer>(this.dialog, LetGoDialog, { player: p, offered }, { width: 'min(760px, 92vw)', autoFocus: false });
    const a = await firstValue(ref.afterClosed());
    await this.notify.guard(async () => {
      if (a === 'can-go') { this.notify.info((await this.api.offerOnLoan(p.id)).message); await this.load(); }
      else if (a === 'keep') { this.notify.info((await this.api.keepHim(p.id)).message); await this.load(); }
      else if (a === 'agree') {
        const card = await this.api.player(p.id);
        if (await loanOut(this.dialog, card, this.state.info()?.club ?? null)) await this.state.changed();
      }
    });
    this.again(`[data-player="${p.id}"]`);
  }

  protected async recall(l: LoanView) {
    const yes = await confirm(this.dialog, {
      title: `Call ${l.name} back?`,
      text: `He comes back from ${l.club} today, and his wages are yours again for the rest of the season.`,
      confirm: 'Call him back', cancel: 'Leave him there',
    });
    if (yes) {
      await this.notify.guard(async () => {
        this.notify.info((await this.api.recallLoan(l.playerId)).text);
        await this.state.changed();
      });
    }
    this.again(`[data-player="${l.playerId}"]`);
  }

  protected count(now: number, agreed: number) {
    if (!now && !agreed) return 'nobody';
    return agreed ? `${now} · ${agreed} agreed` : `${now}`;
  }

  /** The day the option is put to you: a month before the loan ends. */
  protected decideFrom(until: string) {
    const d = new Date(until + 'T00:00:00Z');
    d.setUTCDate(d.getUTCDate() - 30);
    return d.toISOString().slice(0, 10);
  }

  protected undecided(l: LoanView) { return l.optionFee !== null && !l.obligation && l.optionTaken === null; }

  /** A man in on loan: the option, while it is yours to answer; else his page. */
  protected async openIn(l: LoanView) {
    if (!this.undecided(l)) { this.his(l.playerId); return; }
    await this.notify.guard(async () => {
      const [quote, card] = await Promise.all([this.api.optionQuote(l.playerId), this.api.player(l.playerId)]);
      const ref = openCareerDialog<OptionDialog, OptionData, OptionAnswer>(this.dialog, OptionDialog, { quote, card },
        { width: 'min(900px, 92vw)', autoFocus: false });
      const a = await firstValue(ref.afterClosed());
      if (!a) return;
      const res = a === 'take' ? await this.api.takeOption(l.playerId) : await this.api.declineOption(l.playerId);
      this.notify.info(res.text);
      await this.state.changed();
    });
    this.again(`[data-player="${l.playerId}"]`);
  }

  protected his(id: number) { void this.router.navigate(['/squad/player', id]); }

  protected override primary() { void this.pick(); }

  protected override secondary() {
    const id = Number((document.activeElement as HTMLElement | null)?.getAttribute('data-player'));
    if (!id) return;
    const ours = this.squad().some(p => p.id === id);
    void this.router.navigate([ours ? '/squad/player' : '/transfers/player', id]);
  }

  /** LT / RT: the first card of the group before or after. */
  protected override tabStep(step: number): boolean {
    const groups = [0, 1, 2].map(i => document.querySelector(`.tx [data-sec="${i}"]`)?.nextElementSibling?.querySelector<HTMLElement>('[data-card]') ?? null);
    const here = groups.findIndex(g => g?.parentElement?.contains(document.activeElement));
    for (let k = 1; k <= 3; k++) {
      const g = groups[((here < 0 ? 0 : here) + step * k + 3) % 3];
      if (g) { g.focus(); g.scrollIntoView({ block: 'nearest' }); break; }
    }
    return true;
  }
}
