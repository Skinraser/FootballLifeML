import { WorldCompetition } from './models';

// The order a country's football reads in, and how to pick out everything played in one place.
// Both the World screen's competition page and your own Competition screen list a country this
// way, so the two agree on what belongs together and in what order.

/** Leagues from the top down, the play-offs that settle them, then the cups. */
const KIND_ORDER = ['league', 'playoff', 'cup', 'super_cup', 'continental', 'national_team'];

function order(kind: string) {
  const at = KIND_ORDER.indexOf(kind);
  return at < 0 ? 99 : at;
}

/** Leagues before cups, each level before the one under it, and the rest by name. */
export function byCompetition(a: WorldCompetition, b: WorldCompetition): number {
  return order(a.kind) - order(b.kind) || (a.level ?? 99) - (b.level ?? 99) || a.name.localeCompare(b.name);
}

/**
 * Everything played in the same place as the competition given: one country's leagues and cups,
 * or one confederation's own competitions, in the order above.
 */
export function sameScope(all: WorldCompetition[], of: { scopeId: string; bodyId: string }): WorldCompetition[] {
  return all.filter(w => w.scopeId === of.scopeId && w.bodyId === of.bodyId).sort(byCompetition);
}
