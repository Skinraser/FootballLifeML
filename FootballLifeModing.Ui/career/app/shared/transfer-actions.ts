import { MatDialog } from '@angular/material/dialog';
import { Notify } from '@ui/core/notify';
import { CareerApi } from '../core/career-api';
import { CareerState } from '../core/career-state';
import { money } from '../core/format';
import { SquadRow } from '../core/models';
import { firstValue, openCareerDialog } from './dialogs';
import { BidAnswer, BidData, BidDialog } from './inbox-dialogs';
import { haggleBid } from './price-talks';
import { SellData, SellDialog, SellResult } from './squad-dialogs';

/** What the popups below need from the screen that opens them. */
export interface TransferContext {
  dialog: MatDialog;
  api: CareerApi;
  notify: Notify;
  state: CareerState;
}

/** What selling him would leave behind: the next man at his position, if he starts. */
export function bidGap(squad: SquadRow[], h: SquadRow | null): string | null {
  if (!h) return null;
  const same = squad.filter(p => p.id !== h.id && p.position === h.position).sort((a, b) => b.level - a.level);
  if (!h.slot) return 'He is not in your XI.';
  return same.length ? `He starts for you. Selling him leaves ${h.position} to ${same[0].name} (${same[0].level}).`
    : `He starts for you, and nobody else plays ${h.position}.`;
}

/**
 * The bids for a man answered the same way wherever they are met (the inbox, Bids): the popup with
 * every club after him and the answers, then the answer given, or the haggle for more. True when the
 * career moved on.
 */
export async function answerBid(c: TransferContext, playerId: number, squad: SquadRow[]): Promise<boolean> {
  let moved = false;
  await c.notify.guard(async () => {
    const [talk, offers] = await Promise.all([c.api.bidTalk(playerId), c.api.offers()]);
    const him = squad.find(p => p.id === playerId) ?? null;
    const ref = openCareerDialog<BidDialog, BidData, BidAnswer>(c.dialog, BidDialog,
      { talk, him, gap: bidGap(squad, him) }, { width: 'min(960px, 92vw)', maxHeight: '94vh', autoFocus: false });
    const r = await firstValue(ref.afterClosed());
    const o = offers.find(x => x.id === r?.offerId);
    if (!r || !o) return;
    if (r.what === 'more') moved = await haggleBid(c.dialog, c.api, c.state, o);
    else {
      if (r.what === 'reject') {
        await c.api.rejectOffer(o.id);
        c.notify.info(`Bid from ${o.buyer} turned down at ${money(o.fee)}`);
      } else {
        const done = await (r.what === 'accept' ? c.api.acceptOffer(o.id) : r.what === 'leak' ? c.api.leakOffer(o.id) : c.api.tellBidders(playerId));
        c.notify.info(done.message);
      }
      moved = true;
    }
    if (moved) await c.state.changed();
  });
  return moved;
}

/** The price popup, the same as on his Squad page: list him, change the price or take him off. True when something changed. */
export async function priceHim(c: TransferContext, playerId: number): Promise<boolean> {
  let changed = false;
  await c.notify.guard(async () => {
    const [card, quote, home] = await Promise.all([c.api.player(playerId), c.api.saleQuote(playerId), c.api.home().catch(() => null)]);
    const ref = openCareerDialog<SellDialog, SellData, SellResult>(c.dialog, SellDialog,
      { card, quote, budget: home?.finances?.transferBudget ?? null }, { width: 'min(720px, 92vw)', autoFocus: false });
    const r = await firstValue(ref.afterClosed());
    if (!r) return;
    const done = 'unlist' in r ? await c.api.unlist(playerId) : await c.api.listForTransfer(playerId, r.list);
    c.notify.info(done.message);
    await c.state.refresh();
    changed = true;
  });
  return changed;
}
