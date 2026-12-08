import { Injectable, signal } from '@angular/core';

// What the squad list and a player's page share: the lines a squad is drawn in, their colours,
// and the list you came from, so ◀ ▶ on a player's page walks it and B lands on the row you left.

/** The four lines of a squad, the positions each gathers, and the colour it is drawn in. */
export const LINES: { key: string; name: string; colour: string; of: string[] }[] = [
  { key: 'GK', name: 'Goalkeepers', colour: '#F5B83D', of: ['GK'] },
  { key: 'DEF', name: 'Defenders', colour: '#5AA9FF', of: ['CB', 'LB', 'RB'] },
  { key: 'MID', name: 'Midfielders', colour: '#3DD9C1', of: ['DMF', 'CMF', 'LMF', 'RMF', 'AMF'] },
  { key: 'ATT', name: 'Forwards', colour: '#FF8C97', of: ['LWF', 'RWF', 'SS', 'CF'] },
];

/** What a man of each position is called when the squad counts how many it has left. */
export const POSITION_PLURAL: Record<string, string> = {
  GK: 'Keepers', CB: 'Centre-backs', LB: 'Left-backs', RB: 'Right-backs', DMF: 'Holding midfielders', CMF: 'Central midfielders',
  LMF: 'Left midfielders', RMF: 'Right midfielders', AMF: 'Attacking midfielders', LWF: 'Left wingers', RWF: 'Right wingers',
  SS: 'Second strikers', CF: 'Strikers',
};

export const lineOf = (position: string) => LINES.find(l => l.of.includes(position)) ?? null;
export const lineColour = (position: string) => lineOf(position)?.colour ?? '#8A94A8';
export const tier = (level: number) => level >= 85 ? 't90' : level >= 75 ? 't80' : level >= 65 ? 't70' : level >= 55 ? 't60' : 't50';
export const barColour = (value: number) => value >= 80 ? '#3DD9C1' : value >= 65 ? '#F5B83D' : value >= 50 ? '#FFA27A' : '#FF8C97';
export const fitColour = (value: number) => value >= 85 ? '#3DD9C1' : value >= 70 ? '#F5B83D' : '#FF8C97';

export function initials(name: string): string {
  const parts = name.split(' ').filter(Boolean);
  return ((parts[0]?.[0] ?? '') + (parts[parts.length - 1]?.[0] ?? '')).toUpperCase();
}

export function shortName(name: string): string {
  const parts = name.split(' ').filter(Boolean);
  return parts.length > 1 ? `${parts[0][0]}. ${parts.slice(1).join(' ')}` : name;
}

export function firstName(name: string): string {
  const parts = name.split(' ').filter(Boolean);
  return parts.length > 1 ? parts.slice(0, -1).join(' ') : '';
}

export function lastName(name: string): string {
  const parts = name.split(' ').filter(Boolean);
  return parts[parts.length - 1] ?? name;
}

/** 2028-06-30 → Jun 2028 */
export function monthYear(iso: string | null): string {
  if (!iso) return '—';
  return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { month: 'short', year: 'numeric' });
}

/** The year this season's contracts end in: "2026/27" ends on 30 June 2027, a calendar-year league's "2027" in 2027. */
export function endingSoon(contractEnds: string | null, season: string): boolean {
  const by = season.includes('/') ? Number(season.slice(0, 4)) + 1 : Number(season);
  return !!contractEnds && Number(contractEnds.slice(0, 4)) <= by;
}

/** The squad list as you left it: its group, its order and the row you were on, and the players in that order. */
@Injectable({ providedIn: 'root' })
export class SquadFlow {
  readonly tab = signal(1);
  readonly sort = signal<{ key: string; desc: boolean }>({ key: 'pos', desc: false });
  readonly focused = signal<number | null>(null);
  /** The players a player's page walks with ◀ ▶: the list it was opened from. */
  readonly list = signal<number[]>([]);
}
