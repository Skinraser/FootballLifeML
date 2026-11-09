import { BodyStructure, CompetitionDef, RankingDef, RankingRow, StageDef } from '../../core/models';

// Edits to a confederation's rules that touch more than one place: new ids, and renames that
// carry over to everything that refers to the renamed stage, competition or ranking.

export function allStages(b: BodyStructure) {
  return b.competitions.flatMap(c => c.stages.map(s => ({ competition: c, stage: s })));
}

/** An id with this prefix that nothing in the body uses yet: "ucl-s1", "ucl-s2"… */
export function newId(b: BodyStructure, prefix: string) {
  const taken = new Set([...b.competitions.map(c => c.id), ...allStages(b).map(x => x.stage.id), ...b.rankings.map(r => r.id)]);
  let n = 1;
  while (taken.has(`${prefix}${n}`)) n++;
  return `${prefix}${n}`;
}

export function idTaken(b: BodyStructure, id: string) {
  return b.competitions.some(c => c.id === id) || allStages(b).some(x => x.stage.id === id) || b.rankings.some(r => r.id === id);
}

/** Renames a stage and every flow, place, holder and extra place that sends clubs to it. */
export function renameStage(b: BodyStructure, from: string, to: string) {
  for (const c of b.competitions) {
    for (const s of c.stages) {
      if (s.id === from) s.id = to;
      for (const f of s.out) if (f.to === from) f.to = to;
    }
    for (const r of c.entry.rows) for (const p of r.places) if (p.stage === from) p.stage = to;
    for (const h of c.entry.holders) if (h.stage === from) h.stage = to;
    for (const x of c.entry.extra) if (x.stage === from) x.stage = to;
  }
}

/** Renames a competition and the holder entries that come from it. Other bodies' references ("uefa/ucl") aren't touched. */
export function renameCompetition(b: BodyStructure, from: string, to: string) {
  for (const c of b.competitions) {
    if (c.id === from) c.id = to;
    for (const h of c.entry.holders) if (h.of === from) h.of = to;
  }
}

export function renameRanking(b: BodyStructure, from: string, to: string) {
  for (const r of b.rankings) if (r.id === from) r.id = to;
  for (const c of b.competitions) if (c.entry.ranking === from) c.entry.ranking = to;
}

export function blankStage(id: string): StageDef {
  return {
    id, name: 'New stage', kind: 'knockout', region: null, path: null, clubs: 2, advance: null,
    legs: 2, extraTime: true, awayGoals: false, penalties: true, neutral: false,
    groups: null, meetings: null, matches: null, pots: null, points: {}, tiebreakers: [],
    draw: '', drawRules: [], out: [], dates: [], venue: null, notes: [], verify: [],
  };
}

export function blankCompetition(id: string): CompetitionDef {
  return {
    id, name: 'New competition', short: '', kind: 'club', edition: '',
    entry: { ranking: null, rows: [], holders: [], extra: [], members: [], notes: [] },
    stages: [], verify: [],
  };
}

export function blankRanking(id: string): RankingDef {
  return {
    id, name: 'New ranking', of: 'association', method: '', region: null, seasons: 5, decimals: 3,
    truncate: false, fixed: '', decides: '', points: {}, columns: [{ label: 'Points', weight: 1 }], table: [], verify: [],
  };
}

/** Association codes typed as text: separated by spaces, commas or new lines. */
export function codes(text: string) {
  return text.split(/[\s,;]+/).map(c => c.trim().toUpperCase()).filter(c => c.length > 0);
}

/** A whole number from a field, at least `min`; an empty field is null when `optional`. */
export function num(v: string | number | null, min: number, optional = false): number | null {
  if (optional && (v === null || v === '')) return null;
  const n = Number(v);
  return Number.isFinite(n) ? Math.max(min, Math.round(n)) : optional ? null : min;
}

/** A ranking row with its worked-out total and place. */
export interface RankedRow { rank: number; row: RankingRow; total: number; floored: boolean; }

/**
 * A ranking's rows, best first, with totals: the values times their column's weight, cut or
 * rounded to the ranking's decimals. Ties go to the better latest column, then the one before;
 * rows still level share a rank. The same as RankingTable in the C# model.
 */
export function rankRows(r: RankingDef, floor?: (code: string) => number): RankedRow[] {
  const value = (row: RankingRow, col: number) => row.values[col] ?? 0;
  const rows = r.table.map((row, i) => {
    const sum = rankingTotal(r, row);
    const min = floor?.(row.code) ?? 0;
    return { row, i, total: Math.max(sum, min), floored: min > sum };
  });
  rows.sort((a, b) => {
    let c = b.total - a.total;
    for (let col = r.columns.length - 1; c === 0 && col >= 0; col--) c = value(b.row, col) - value(a.row, col);
    return c !== 0 ? c : a.i - b.i;
  });
  const ranked: RankedRow[] = [];
  rows.forEach((x, i) => {
    const prev = rows[i - 1];
    const level = !!prev && prev.total === x.total && r.columns.every((_, col) => value(prev.row, col) === value(x.row, col));
    ranked.push({ rank: level ? ranked[i - 1].rank : i + 1, row: x.row, total: x.total, floored: x.floored });
  });
  return ranked;
}

export function rankingTotal(r: RankingDef, row: RankingRow) {
  if (row.values.every(v => v === null)) return row.total ?? 0;
  return cut(r, row.values.reduce<number>((t, v, i) => t + (v ?? 0) * (r.columns[i]?.weight ?? 1), 0));
}

/**
 * The least a row can have, by its association's code: a UEFA club coefficient is never below
 * a share (20%) of its association's coefficient. Undefined when the formula has no floor.
 */
export function rankingFloor(b: BodyStructure, r: RankingDef): ((code: string) => number) | undefined {
  const share = r.points['association_floor'];
  const associations = b.rankings.find(x => x.method === 'uefa_association');
  if (r.method !== 'uefa_club' || share === undefined || !associations) return undefined;
  const totals = new Map(associations.table.map(x => [x.code, rankingTotal(associations, x)]));
  return code => cut(r, (totals.get(code) ?? 0) * share);
}

/** A value to the ranking's decimals, cut or rounded. */
function cut(r: RankingDef, value: number) {
  if (r.decimals === null) return value;
  const scale = 10 ** r.decimals;
  // a small nudge so that 2.9999999 from floating point isn't cut to 2.999
  return r.truncate ? Math.floor(value * scale + 1e-6) / scale : Math.round(value * scale) / scale;
}
