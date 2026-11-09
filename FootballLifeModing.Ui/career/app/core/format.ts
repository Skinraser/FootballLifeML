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
