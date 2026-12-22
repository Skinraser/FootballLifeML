import { Injectable, inject } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { CareerApi } from '../core/career-api';
import { CareerState } from '../core/career-state';
import { money } from '../core/format';
import { PlayerCard, SquadRow } from '../core/models';
import { Notify } from '@ui/core/notify';
import { POSITION_PLURAL, monthYear } from '../pages/squad-common';
import { firstValue, openCareerDialog } from './dialogs';
import { NegotiationDialog, TalkData, TalkKind } from './negotiation-dialog';
import { ReleaseData, ReleaseDialog, SellData, SellDialog, SellResult, SideMoveDialog } from './squad-dialogs';
import { SideMove } from '../core/models';

/** One thing you can do with one of your players. */
export interface PlayerAct { key: string; label: string; short: string; sub: string; danger?: boolean }

/** What came of an action: nothing, something about him changed, or he has left the club. */
export type ActOutcome = 'none' | 'changed' | 'released';

/**
 * The things you can do with one of your players — a new contract, a sale, a loan, a release —
 * shared by the squad list's card and his own page, so both offer the same and do it the same way.
 */
@Injectable({ providedIn: 'root' })
export class PlayerActions {
  private readonly api = inject(CareerApi);
  private readonly state = inject(CareerState);
  private readonly notify = inject(Notify);
  private readonly dialog = inject(MatDialog);

  /** What you can do with him. A loaned-in man is not yours to sell, renew or release. */
  acts(p: PlayerCard | null, row: SquadRow | null, listedAt: number | null): PlayerAct[] {
    if (!p) return [];
    if (row?.loan?.startsWith('On loan from')) return [];
    const k = p.contract;
    // a club with a B team moves men between the two: no fee, the same contract (docs/b-team-plan.md)
    const b = this.state.info()?.reserveId ?? null;
    const side: PlayerAct[] = b === null || !p.yours ? []
      : p.clubId === b
        ? [{ key: 'side', label: 'Call up to the first team', short: 'Call up', sub: `Into ${this.state.info()?.club ?? 'the first team'}'s squad` }]
        : [{ key: 'side', label: 'Send to the B team', short: 'To the B team', sub: `Games at ${this.state.info()?.reserve ?? 'the B team'}; same contract` }];
    return [
      ...side,
      { key: 'renew', label: 'Offer a new contract', short: 'New contract', sub: k ? `Now ${money(k.wage)}/wk until ${monthYear(k.ends)}` : 'Talk terms with him' },
      listedAt !== null
        ? { key: 'sell', label: 'Change his price', short: 'Change price', sub: `Up for sale at ${money(listedAt)}; or take him off the list` }
        : { key: 'sell', label: 'Put up for sale', short: 'Sell', sub: 'Name a price; clubs that want a player of his kind come to you' },
      { key: 'loan', label: 'Loan him out', short: 'Loan out', sub: 'Find him games somewhere else' },
      { key: 'release', label: 'Release', short: 'Release', sub: 'He leaves today on a free; no fee', danger: true },
    ];
  }

  /** Does one of them; the squad (for how many of his position are left) only matters to a release. */
  async run(key: string, p: PlayerCard, squad: SquadRow[]): Promise<ActOutcome> {
    switch (key) {
      case 'side': return this.moveSide(p);
      case 'renew': return this.talk('renew', p);
      case 'loan': return this.talk('loan-out', p);
      case 'sell': return this.sell(p);
      case 'release': return this.release(p, squad);
      default: return 'none';
    }
  }

  /** The move popup: what it means and what the B team's coach makes of it; A sends him. */
  private async moveSide(p: PlayerCard): Promise<ActOutcome> {
    let out: ActOutcome = 'none';
    await this.notify.guard(async () => {
      const view = await this.api.sideMove(p.id);
      const ref = openCareerDialog<SideMoveDialog, SideMove, boolean>(this.dialog, SideMoveDialog, view,
        { width: 'min(720px, 92vw)', autoFocus: false });
      if (!(await firstValue(ref.afterClosed()))) return;
      await this.api.moveSide(p.id, view.toId);
      this.notify.info(`${p.name} ${view.down ? 'goes down to' : 'comes up to'} ${view.to}`);
      // he has left the list on show for the other side's
      out = 'released';
    });
    return out;
  }

  private async talk(kind: TalkKind, p: PlayerCard): Promise<ActOutcome> {
    const ref = openCareerDialog<NegotiationDialog, TalkData, boolean>(
      this.dialog, NegotiationDialog, { kind, card: p, yourClub: this.state.info()?.club ?? null });
    return (await firstValue(ref.afterClosed())) ? 'changed' : 'none';
  }

  private async sell(p: PlayerCard): Promise<ActOutcome> {
    let out: ActOutcome = 'none';
    await this.notify.guard(async () => {
      const [quote, home] = await Promise.all([this.api.saleQuote(p.id), this.api.home().catch(() => null)]);
      const ref = openCareerDialog<SellDialog, SellData, SellResult>(this.dialog, SellDialog,
        { card: p, quote, budget: home?.finances?.transferBudget ?? null }, { width: 'min(720px, 92vw)', autoFocus: false });
      const r = await firstValue(ref.afterClosed());
      if (!r) return;
      const done = 'unlist' in r ? await this.api.unlist(p.id) : await this.api.listForTransfer(p.id, r.list);
      this.notify.info(done.message);
      out = 'changed';
    });
    return out;
  }

  private async release(p: PlayerCard, squad: SquadRow[]): Promise<ActOutcome> {
    const left = squad.filter(r => r.position === p.position && r.id !== p.id).length;
    const ref = openCareerDialog<ReleaseDialog, ReleaseData, boolean>(this.dialog, ReleaseDialog,
      { card: p, line: POSITION_PLURAL[p.position] ?? 'Players of his position', left }, { width: 'min(640px, 92vw)', autoFocus: false });
    if (!(await firstValue(ref.afterClosed()))) return 'none';
    let out: ActOutcome = 'none';
    await this.notify.guard(async () => {
      await this.api.release(p.id);
      this.notify.info(`${p.name} has left the club`);
      out = 'released';
    });
    return out;
  }
}
