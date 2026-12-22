import { money } from '../core/format';
import { DealTerms } from '../core/models';

/** What a fee comes with (CareerGame.DealClauses): the parts it is paid in, add-ons and a share of the next sale. */
export const PLAIN: DealTerms = { seasons: 1, apps: 0, appsAt: 25, goals: 0, goalsAt: 10, trophy: 0, sellOn: 0 };

/** What of a fee is paid on each 1 July after the first part. */
export function laterPart(fee: number, t?: DealTerms | null) {
  return !t || t.seasons <= 1 ? 0 : Math.floor(fee / t.seasons);
}

/** What of a fee changes hands the day he moves. */
export function payNow(fee: number, t?: DealTerms | null) {
  return fee - laterPart(fee, t) * ((t?.seasons ?? 1) - 1);
}

/** "€7.0M now, €4.0M on 1 July", or nothing when it is all paid at once. */
export function inParts(fee: number, t: DealTerms | null | undefined, today: string | null | undefined) {
  if (!t || t.seasons <= 1) return '';
  return `${money(payNow(fee, t))} now, ${money(laterPart(fee, t))} ${everyJuly(t, today)}`;
}

/**
 * When the later parts are paid: "on 1 July", or "every 1 July, 3 times". From June on a deal is next
 * season's, so its next part is a year from this July, and the year is said.
 */
export function everyJuly(t: DealTerms, today: string | null | undefined) {
  const from = today && +today.slice(5, 7) >= 6 ? ` ${+today.slice(0, 4) + 1}` : '';
  return t.seasons === 2 ? `on 1 July${from}` : from ? `every 1 July from${from}, ${t.seasons === 3 ? 'twice' : `${t.seasons - 1} times`}` : `every 1 July, ${t.seasons === 3 ? 'twice' : `${t.seasons - 1} times`}`;
}
