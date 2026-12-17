/** €12.5m, €850k, €4,000 (as CareerGame.Money). */
export function money(v: number | null | undefined): string {
  if (v === null || v === undefined) return '';
  const a = Math.abs(v);
  const n = a >= 1_000_000 ? `${trim(v / 1_000_000, 2)}m` : a >= 10_000 ? `${trim(v / 1_000, 1)}k` : v.toLocaleString('en-GB');
  return '€' + n;
}

function trim(v: number, digits: number) {
  return Number(v.toFixed(digits)).toString();
}

/** 2026-08-15 → Sat 15 Aug 2026 */
export function day(iso: string | null | undefined): string {
  if (!iso) return '';
  const d = new Date(iso + 'T12:00:00');
  return d.toLocaleDateString('en-GB', { weekday: 'short', day: 'numeric', month: 'short', year: 'numeric' });
}

/**
 * When a round not drawn yet is expected to be drawn, as a sentence: "Drawn after the second
 * round, around 14 Oct." or "Drawn on 1 Jul." Empty when the engine could not say.
 * An abbreviation leading a round's name (UEL, CAF) keeps its capitals; a name of its own
 * (League A) is said as it is.
 */
export function drawLine(date: string | null | undefined, after: string | null | undefined, when: (iso: string) => string = day): string {
  if (!date) return '';
  if (!after) return `Drawn on ${when(date)}.`;
  // a name of its own ("League A", "Group 3") is said as it is; a round's ("Second round") with "the"
  if (/^(league|group|path|division)\s+\S+$/i.test(after)) return `Drawn after ${after}, around ${when(date)}.`;
  const name = /^[A-Z]{2}/.test(after) ? after : after.charAt(0).toLowerCase() + after.slice(1);
  return `Drawn after the ${name}, around ${when(date)}.`;
}

/**
 * Why a player cannot play, said the way the rest of the screen says things: the engine writes
 * the day he is back as an ISO date, and a reader wants "out until 12 Feb".
 */
export function reason(text: string | null | undefined): string {
  if (!text) return '';
  return text.replace(/\d{4}-\d{2}-\d{2}/g, iso =>
    new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { day: 'numeric', month: 'short' }));
}

/** The short badge of it: INJURED or BANNED, for a chip with no room for more. */
export function reasonTag(text: string | null | undefined): string {
  if (!text) return '';
  return /^banned/i.test(text) ? 'BANNED' : 'INJURED';
}

/** The same in a few characters, for a row that has none to spare: "to 14 Feb", "2 matches". */
export function reasonShort(text: string | null | undefined): string {
  if (!text) return '';
  const ban = /banned for (.+)/i.exec(text);
  if (ban) return ban[1];
  const until = /out until (\d{4}-\d{2}-\d{2})/.exec(text);
  if (until) return `to ${new Date(until[1] + 'T12:00:00').toLocaleDateString('en-GB', { day: 'numeric', month: 'short' })}`;
  return reason(text);
}

export function ordinal(n: number | null | undefined): string {
  if (n === null || n === undefined) return '–';
  const s = n % 100 >= 11 && n % 100 <= 13 ? 'th' : ({ 1: 'st', 2: 'nd', 3: 'rd' } as Record<number, string>)[n % 10] ?? 'th';
  return n + s;
}

/** Anything carrying a score, and a shoot-out if it came to one. */
export interface Scored {
  homeGoals: number | null;
  awayGoals: number | null;
  pensHome?: number | null;
  pensAway?: number | null;
}

/**
 * The shoot-out as it is written beside a score — "(4–2p)" — or nothing when there wasn't one.
 * A shoot-out is not part of the score, so it is always said apart from it, never added in.
 * A tie that never went to penalties is written down as 0–0 rather than as nothing, and a
 * shoot-out always has a winner, so a level pair is how we know there wasn't one.
 */
export function pens(f: Scored): string {
  const { pensHome: home, pensAway: away } = f;
  if (home === null || home === undefined || away === null || away === undefined) return '';
  return home === away ? '' : `(${home}–${away}p)`;
}

/** Whether it came to a shoot-out at all. */
export function wentToPens(f: Scored): boolean {
  return pens(f) !== '';
}

export function score(f: Scored): string {
  if (f.homeGoals === null) return 'v';
  const shootOut = pens(f);
  return shootOut ? `${f.homeGoals}–${f.awayGoals} ${shootOut}` : `${f.homeGoals}–${f.awayGoals}`;
}

/** W, D or L for your club in a played fixture. */
export function outcome(f: { homeGoals: number | null; awayGoals: number | null; homeId: number; awayId: number }, club: number | null): string {
  if (f.homeGoals === null || f.awayGoals === null) return '';
  const mine = f.homeId === club ? f.homeGoals : f.awayGoals;
  const theirs = f.homeId === club ? f.awayGoals : f.homeGoals;
  return mine > theirs ? 'W' : mine === theirs ? 'D' : 'L';
}

export const POSITIONS = ['GK', 'CB', 'LB', 'RB', 'DMF', 'CMF', 'LMF', 'RMF', 'AMF', 'LWF', 'RWF', 'SS', 'CF'];

const STATUSES: Record<string, string> = { key: 'key', regular: 'first-team', rotation: 'rotation', backup: 'backup', youth: 'youth' };

/** A squad status as the screens say it. */
export function status(s: string | null | undefined): string {
  return s ? STATUSES[s] ?? s : '';
}

/** A fee as a headline says it: €1.24bn, €138m, €42.5m, €850k. */
export function bigMoney(v: number): string {
  const a = Math.abs(v);
  if (a >= 1_000_000_000) return `€${(v / 1_000_000_000).toFixed(2)}bn`;
  if (a >= 100_000_000) return `€${Math.round(v / 1_000_000)}m`;
  return money(v) || '€0';
}

/** 2026-08-15 → 15 Aug */
export function shortDay(iso: string): string {
  return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { day: 'numeric', month: 'short' });
}
