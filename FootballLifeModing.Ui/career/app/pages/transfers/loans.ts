import { Component, inject, signal } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { LoanAskingView, LoanRequest, LoanView, LoansView, SquadRow } from '../../core/models';
import { confirm, firstValue, openCareerDialog } from '../../shared/dialogs';
import { NegotiationDialog, TalkData } from '../../shared/negotiation-dialog';
import { POSITION_ORDER, TransferStep, TxBar, TX_STYLES } from './common';

/**
 * Loans as three lanes side by side, crossed with left and right: the clubs asking for one of
 * yours, your players out on loan, and the ones you have in. Letting somebody go starts from your
 * squad, the same list Selling uses.
 */
@Component({
  selector: 'fl-transfers-loans',
  imports: [TxBar],
  template: `
    <div class="tx">
      <fl-tx-bar [crumbs]="picking() ? ['Transfers', 'Loans', 'Who can go?'] : ['Transfers', 'Loans']" />
      @if (picking()) {
        <div class="pickwrap">
          <p class="muted">Agree a loan now with a club of your choosing, or just tell the clubs he can go and let them come to you.</p>
          <div class="squad">
            @for (p of squad(); track p.id; let i = $index) {
              <div class="pl">
                <span class="pos">{{ p.position }}</span><b>{{ p.name }}</b><span class="muted">{{ p.age }} · {{ p.level }}</span>
                <button type="button" class="small-btn" [attr.data-first]="i === 0 ? '' : null" (click)="loanOut(p.id)">Agree a loan</button>
                @if (offered(p.id)) {
                  <button type="button" class="small-btn" (click)="keep(p.id)">Keep him after all</button>
                } @else {
                  <button type="button" class="small-btn" (click)="canGo(p.id)">Tell clubs he can go</button>
                }
              </div>
            }
          </div>
        </div>
      } @else {
        <div class="lanes">
          <section class="lane">
            <h3>Asking @if (asking().requests.length) { <span class="badge hot">{{ asking().requests.length }}</span> }</h3>
            @for (r of asking().requests; track r.id; let i = $index) {
              <div class="li ask">
                <b>{{ r.player }} · {{ r.position }} · {{ r.age }}</b>
                <small>{{ r.club }}{{ r.where ? ' (' + r.where + ')' : '' }} want him to the end of the season, paying {{ r.wageShare }}% of his
                  {{ money(r.wage) }} a week · answer by {{ r.expires }}</small>
                <div class="btns">
                  <button type="button" class="small-btn primary" [attr.data-first]="i === 0 ? '' : null" (click)="answer(r, true)">Let him go</button>
                  <button type="button" class="small-btn" (click)="haggle(r)">Ask for more</button>
                  <button type="button" class="small-btn danger" (click)="answer(r, false)">Turn down</button>
                </div>
              </div>
            }
            @for (p of asking().offered; track p.id) {
              <div class="li waiting">
                <b>{{ p.name }} · {{ p.position }}</b><small>You said he can go: waiting for a club to ask.</small>
                <div class="btns"><button type="button" class="small-btn" (click)="keep(p.id)">Keep him</button></div>
              </div>
            }
            <button type="button" class="li add" [attr.data-first]="asking().requests.length ? null : ''" (click)="picking.set(true); focusFirst()">+ Let someone go on loan</button>
          </section>
          <section class="lane">
            <h3>Out on loan</h3>
            @for (l of loans().out; track l.playerId) {
              <div class="li">
                <b>{{ l.name }} · {{ l.position }} · {{ l.age }}</b>
                <small>at {{ l.club }} until {{ l.until }} · they pay {{ l.wageShare }}% of his wages</small>
                <div class="btns"><button type="button" class="small-btn" (click)="recall(l)">Call him back</button></div>
              </div>
            } @empty { <p class="muted">Nobody is out on loan.</p> }
          </section>
          <section class="lane">
            <h3>In on loan</h3>
            @for (l of loans().in; track l.playerId) {
              <div class="li">
                <b>{{ l.name }} · {{ l.position }} · {{ l.age }}</b>
                <small>from {{ l.club }} until {{ l.until }} · you pay {{ l.wageShare }}% of his wages</small>
              </div>
            } @empty { <p class="muted">Nobody. Find a young player in Search and choose “Loan him” on his profile.</p> }
          </section>
        </div>
      }
    </div>
  `,
  styles: [TX_STYLES, `
    .lanes { flex: 1; min-height: 0; display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 16px; }
    .lane { min-height: 0; overflow: auto; display: flex; flex-direction: column; gap: 10px; padding: 18px; border-radius: 18px;
      background: linear-gradient(180deg, var(--panel), var(--panel-2)); border: 1px solid var(--line); }
    .lane h3 { margin: 0 0 4px; font: 800 24px var(--heading); display: flex; align-items: center; gap: 10px; }
    .li { display: flex; flex-direction: column; gap: 4px; padding: 12px 14px; border-radius: 12px; background: var(--inset); border: 1px solid var(--line); flex: none; }
    .li b { font: 700 17px var(--heading); }
    .li small { color: var(--faint); font-size: 12.5px; line-height: 1.4; }
    .li.ask { border-color: var(--accent-line); }
    .li.add { border-style: dashed; color: var(--muted); background: none; text-align: left; font: 600 14px var(--body-font); cursor: pointer; }
    .btns { display: flex; gap: 6px; flex-wrap: wrap; margin-top: 6px; }
    .small-btn { height: 38px; padding: 0 14px; border-radius: 10px; border: 1px solid var(--line-strong); background: var(--fill); color: var(--text);
      font: 600 13.5px var(--body-font); cursor: pointer; }
    .small-btn.primary { background: var(--accent); color: var(--accent-ink); border-color: var(--accent); }
    .small-btn.danger { color: var(--danger); }
    .pickwrap { flex: 1; min-height: 0; display: flex; flex-direction: column; gap: 10px; }
    .pickwrap > .muted { margin: 0; font-size: 14px; }
    .squad { flex: 1; min-height: 0; overflow: auto; display: flex; flex-direction: column; gap: 6px; padding: 2px; }
    .pl { display: flex; align-items: center; gap: 12px; min-height: 54px; padding: 0 14px; border-radius: 12px; flex: none;
      background: linear-gradient(180deg, var(--panel), var(--panel-2)); border: 1px solid var(--line); font-size: 15px; }
    .pl b { flex: 1; font-weight: 600; }
  `],
})
export class TransfersLoansPage extends TransferStep {
  protected override readonly hints = 'A Choose · ◀ ▶ Lanes · B Back';
  private readonly dialog = inject(MatDialog);
  protected readonly loans = signal<LoansView>({ out: [], in: [] });
  protected readonly asking = signal<LoanAskingView>({ requests: [], offered: [] });
  protected readonly squad = signal<SquadRow[]>([]);
  protected readonly picking = signal(false);
  private first = true;

  protected async load() {
    const [loans, asking, squad] = await Promise.all([this.api.loans(), this.api.loanAsking(), this.api.squad().catch(() => [])]);
    const order = (pos: string) => { const i = POSITION_ORDER.indexOf(pos); return i < 0 ? 99 : i; };
    this.loans.set(loans);
    this.asking.set(asking);
    this.squad.set([...squad].sort((a, b) => order(a.position) - order(b.position) || a.age - b.age));
    if (this.first) { this.first = false; this.focusFirst(); }
  }

  protected focusFirst() {
    setTimeout(() => document.querySelector<HTMLElement>('.tx [data-first]')?.focus(), 40);
  }

  protected offered(id: number) { return this.asking().offered.some(p => p.id === id); }

  /** B out of the squad list goes back to the lanes. */
  protected override backInside(): boolean {
    if (!this.picking()) return false;
    this.picking.set(false);
    this.focusFirst();
    return true;
  }

  protected async answer(r: LoanRequest, yes: boolean) {
    await this.notify.guard(async () => {
      const res = yes ? await this.api.acceptLoanRequest(r.id) : await this.api.declineLoanRequest(r.id);
      this.notify.info(res.text);
      if (yes) await this.state.changed(); else await this.load();
      this.focusFirst();
    });
  }

  protected async haggle(r: LoanRequest) {
    await this.notify.guard(async () => {
      const card = await this.api.player(r.playerId);
      const ref = openCareerDialog<NegotiationDialog, TalkData, boolean>(this.dialog, NegotiationDialog, {
        kind: 'loan-ask', card, yourClub: this.state.info()?.club ?? null, request: r,
      });
      if (await firstValue(ref.afterClosed())) await this.state.changed();
      else await this.load();
    });
  }

  protected async loanOut(id: number) {
    await this.notify.guard(async () => {
      const card = await this.api.player(id);
      const ref = openCareerDialog<NegotiationDialog, TalkData, boolean>(this.dialog, NegotiationDialog, {
        kind: 'loan-out', card, yourClub: this.state.info()?.club ?? null,
      });
      if (await firstValue(ref.afterClosed())) { this.picking.set(false); await this.state.changed(); }
    });
  }

  protected async canGo(id: number) {
    await this.notify.guard(async () => {
      this.notify.info((await this.api.offerOnLoan(id)).message);
      await this.load();
    });
  }

  protected async keep(id: number) {
    await this.notify.guard(async () => {
      this.notify.info((await this.api.keepHim(id)).message);
      await this.load();
    });
  }

  protected async recall(l: LoanView) {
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
}
