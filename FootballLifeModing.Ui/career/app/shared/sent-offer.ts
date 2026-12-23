import { MatDialog } from '@angular/material/dialog';
import { CareerApi } from '../core/career-api';
import { CareerState } from '../core/career-state';
import { firstValue, openCareerDialog } from './dialogs';
import { OfferData, OfferDialog } from './offer-dialog';
import { renewContract } from './price-talks';

/** Opens the popup an offer of yours was made in, where the talk stands now: from its message, or its card in Bids. */
export async function openSentOffer(dialog: MatDialog, api: CareerApi, state: CareerState, playerId: number): Promise<void> {
  const [card, sent, home] = await Promise.all([api.player(playerId), api.sentFor(playerId), api.home().catch(() => null)]);
  if (sent?.kind === 'renew') { await renewContract(dialog, card, state.info()?.club ?? null); return; }
  const ref = openCareerDialog<OfferDialog, OfferData, boolean>(dialog, OfferDialog,
    { card, kind: sent?.kind === 'loan' || sent?.kind === 'free' ? sent.kind : 'sign', budget: home?.finances?.transferBudget ?? null, sent },
    { width: 'min(980px, 94vw)', maxHeight: '92vh', autoFocus: false });
  await firstValue(ref.afterClosed());
}
