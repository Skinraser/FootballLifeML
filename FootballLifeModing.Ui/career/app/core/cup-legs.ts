import { pens } from './format';
import { CupRound, CupTie } from './models';

/**
 * One match of a cup: a tie settled in ninety minutes is one of these, and a tie over two legs is
 * two. The second leg is played the other way round, so it is written the other way round too —
 * the club that was away is at home — and it carries the tie over both legs with it.
 */
export interface CupLeg {
  key: number;
  round: string;
  /** 0 for a tie settled in one match, else 1 or 2. */
  leg: number;
  date: string;
  homeId: number;
  home: string;
  awayId: number | null;
  away: string | null;
  homeGoals: number | null;
  awayGoals: number | null;
  /** What extra time added to THIS match, its own way round; 0 when it did not go that far. */
  extraHome: number;
  extraAway: number;
  pensHome: number | null;
  pensAway: number | null;
  /** The tie over both legs, written as this match's home and away; empty unless it is a second leg. */
  aggregate: string;
  /** The club that went through, once the tie is over. */
  through: string;
  decidedBy: string | null;
  bye: boolean;
}

/** Every match of a cup, in the rounds' own order, a second leg following its first. */
export function cupLegs(rounds: CupRound[]): CupLeg[] {
  const legs: CupLeg[] = [];
  for (const round of rounds) {
    for (const tie of round.ties) {
      const two = tie.secondDate !== null || tie.secondHomeGoals !== null;
      const through = tie.winnerId === tie.homeId ? tie.home : tie.winnerId === tie.awayId ? tie.away ?? '' : '';
      legs.push({
        key: 0,
        round: round.name,
        leg: two ? 1 : 0,
        date: tie.date,
        homeId: tie.homeId,
        home: tie.home,
        awayId: tie.awayId,
        away: tie.away,
        homeGoals: tie.homeGoals,
        awayGoals: tie.awayGoals,
        // extra time, like the shoot-out, belongs to the match it was played in: the last one
        extraHome: two ? 0 : tie.extraHomeGoals ?? 0,
        extraAway: two ? 0 : tie.extraAwayGoals ?? 0,
        // a shoot-out belongs to the match it was taken after, which is the last one
        pensHome: two ? null : tie.pensHome,
        pensAway: two ? null : tie.pensAway,
        aggregate: '',
        through: two ? '' : through,
        decidedBy: two ? null : tie.decidedBy,
        bye: tie.bye,
      });
      if (!two) continue;

      // the home club of the first leg is the away club of the second
      const homeTotal = (tie.homeGoals ?? 0) + (tie.secondAwayGoals ?? 0) + (tie.extraHomeGoals ?? 0);
      const awayTotal = (tie.awayGoals ?? 0) + (tie.secondHomeGoals ?? 0) + (tie.extraAwayGoals ?? 0);
      legs.push({
        key: 0,
        round: round.name,
        leg: 2,
        date: tie.secondDate ?? tie.date,
        homeId: tie.awayId ?? tie.homeId,
        home: tie.away ?? '',
        awayId: tie.homeId,
        away: tie.home,
        homeGoals: tie.secondHomeGoals,
        awayGoals: tie.secondAwayGoals,
        // the tie keeps extra time and the shoot-out its own way round: turned for this match
        extraHome: tie.extraAwayGoals ?? 0,
        extraAway: tie.extraHomeGoals ?? 0,
        pensHome: tie.pensAway,
        pensAway: tie.pensHome,
        aggregate: tie.secondHomeGoals === null ? '' : `${awayTotal}–${homeTotal}`,
        through,
        decidedBy: tie.decidedBy,
        bye: false,
      });
    }
  }
  return legs.map((l, key) => ({ ...l, key }));
}

/**
 * What a cup match's score column says: the match as it finished — extra time in it, because a
 * match that went to extra time finished at a hundred and twenty minutes, not at ninety — and
 * then in one bracket what settled the tie: the two legs added up, that it took extra time, the
 * shoot-out, or several of them.
 * "3–0", "1–0 (a.e.t.)", "1–1 (6–7p)", "4–2 (6–2)", "2–2 (2–2, a.e.t., 6–5p)".
 */
export function legScore(l: CupLeg): string {
  if (l.bye) return 'bye';
  if (l.homeGoals === null) return '–';
  const shootOut = pens(l).replace(/[()]/g, '');
  const aet = l.extraHome + l.extraAway > 0 ? 'a.e.t.' : '';
  const settled = [l.aggregate, aet, shootOut].filter(Boolean).join(', ');
  const match = `${l.homeGoals + l.extraHome}–${l.awayGoals! + l.extraAway}`;
  return settled ? `${match} (${settled})` : match;
}

/** "Final" or "Final, second leg", so a row says which match of the tie it is. */
export function legRound(l: CupLeg): string {
  return l.leg === 0 ? l.round : `${l.round}, ${l.leg === 1 ? 'first' : 'second'} leg`;
}

/** The tie as a whole, for a list that keeps one row a tie rather than one a match. */
export function tieLegs(t: CupTie): string {
  if (t.bye) return 'bye';
  if (t.homeGoals === null) return 'v';
  const extraHome = t.extraHomeGoals ?? 0;
  const extraAway = t.extraAwayGoals ?? 0;
  const aet = extraHome + extraAway > 0 ? ' a.e.t.' : '';
  const shootOut = pens(t);
  if (t.secondHomeGoals === null) {
    const one = `${t.homeGoals + extraHome}–${t.awayGoals! + extraAway}${aet}`;
    return shootOut ? `${one} ${shootOut}` : one;
  }
  const homeTotal = (t.homeGoals ?? 0) + (t.secondAwayGoals ?? 0) + extraHome;
  const awayTotal = (t.awayGoals ?? 0) + (t.secondHomeGoals ?? 0) + extraAway;
  const legs = `${t.homeGoals}–${t.awayGoals}, ${t.secondHomeGoals}–${t.secondAwayGoals}`;
  return `${legs} (${homeTotal}–${awayTotal}${aet})${shootOut ? ` ${shootOut}` : ''}`;
}
