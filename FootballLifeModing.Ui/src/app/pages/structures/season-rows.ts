import { CountryStructure, CupStructure, LeagueGroupPreview, LeagueStructure, PlayoffStagePreview } from '../../core/models';
import { TimelineDot, TimelineSpan } from './timeline';

/**
 * The parts of a league's season over time, read from the server's preview of it. A part whose
 * start or end the file leaves open runs from the end of the part before it, or to the start of
 * the part after it, as the season itself does.
 */
export function stageSpans(l: LeagueStructure, preview: LeagueGroupPreview[], each: 'stage' | 'group'): TimelineSpan[] {
  const stages = [...new Set(preview.map(p => p.stage))].sort((a, b) => a - b);
  if (!stages.length) return l.dates.first && l.dates.last ? [{ from: l.dates.first, to: l.dates.last, kind: 'league', text: l.name }] : [];
  const bounds = stages.map(n => {
    const rows = preview.filter(p => p.stage === n);
    const firsts = rows.map(r => r.first).filter((d): d is string => !!d).sort();
    const lasts = rows.map(r => r.last).filter((d): d is string => !!d).sort();
    return { n, rows, first: (firsts[0] ?? null) as string | null, last: (lasts[lasts.length - 1] ?? null) as string | null };
  });
  bounds.forEach((b, i) => {
    b.first ??= i === 0 ? l.dates.first || null : bounds[i - 1].last;
    b.last ??= i === bounds.length - 1 ? l.dates.last || null : bounds[i + 1].first;
  });
  // where neither side says when one stage hands over to the next (the Super Liga's file dates only
  // its first and last match day), the time between is shared by how many matches each plays
  for (let i = 0; i + 1 < bounds.length; i++) {
    const [a, b] = [bounds[i], bounds[i + 1]];
    if (a.last || b.first || !a.first || !b.last) continue;
    const wa = Math.max(1, ...a.rows.map(r => r.perClub)), wb = Math.max(1, ...b.rows.map(r => r.perClub));
    const t0 = Date.parse(a.first), t1 = Date.parse(b.last);
    const cut = new Date(t0 + (t1 - t0) * (wa / (wa + wb))).toISOString().slice(0, 10);
    a.last = cut;
    b.first = cut;
  }
  if (each === 'stage')
    return bounds.filter(b => b.first && b.last).map(b => ({
      from: b.first!, to: b.last!, kind: 'league' as const,
      text: [...new Set(b.rows.map(r => r.group).filter(g => g))].join(' · ') || b.rows[0]?.stageName || l.name,
    }));
  return bounds.flatMap(b => b.rows.map(r => ({ from: r.first ?? b.first!, to: r.last ?? b.last!, kind: 'league' as const, text: r.group || r.stageName || l.name })));
}

/** The days a league's play-offs are played on, as one bar from the first round to the final. */
export function playoffSpan(rows: PlayoffStagePreview[], text: string): TimelineSpan[] {
  const days = rows.map(r => r.date).filter((d): d is string => !!d).sort();
  return days.length ? [{ from: days[0], to: days[days.length - 1], kind: 'playoff', text }] : [];
}

/** A cup's rounds as dots, its final the big one. */
export function cupDots(c: CupStructure): TimelineDot[] {
  return c.rounds.flatMap((r, i) => [
    { date: r.date, title: r.name, big: i === c.rounds.length - 1 },
    ...(r.secondDate ? [{ date: r.secondDate, title: `${r.name}, second leg` }] : []),
  ]);
}

/** "1 Aug 2026". */
export function niceDate(d: string | null | undefined) {
  if (!d) return '—';
  const t = new Date(d + 'T00:00:00Z');
  return isNaN(t.getTime()) ? d : t.toLocaleDateString('en-GB', { day: 'numeric', month: 'short', year: 'numeric', timeZone: 'UTC' });
}

/** The levels of a country, top first. */
export function levelsOf(s: CountryStructure) {
  return [...new Set(s.leagues.map(l => l.level))].sort((a, b) => a - b);
}
