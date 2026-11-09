import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { Crest } from '@ui/shared/crest';
import { day, wentToPens } from '../core/format';
import { CupRound, CupTie } from '../core/models';

/** One side of a tie as the bracket draws it. */
export interface BracketSide {
  name: string;
  clubId: number | null;
  /** The one that went through, drawn plainly while the other fades. */
  through: boolean;
}

/** A tie: two clubs and what it finished, or one club that was given a bye. */
export interface BracketTie {
  key: string | number;
  home: BracketSide;
  away: BracketSide | null;
  /** The aggregate, or "to play" for a tie still to come. */
  score: string;
  /** How it was settled: over two legs, on penalties. */
  note: string;
  played: boolean;
  ours: boolean;
}

export interface BracketRound {
  id: string;
  name: string;
  date: string | null;
  ties: BracketTie[];
}

/** A cup's rounds as the bracket wants them, with your own club's ties picked out. */
export function cupBracket(rounds: CupRound[], clubId: number | null): BracketRound[] {
  return rounds.filter(r => r.ties.length > 0).map(r => ({
    id: r.id,
    name: r.name,
    date: r.date,
    ties: r.ties.map(t => cupTie(t, clubId)),
  }));
}

function cupTie(t: CupTie, clubId: number | null): BracketTie {
  const two = t.secondHomeGoals !== null;
  // extra time is part of the score: a tie that went that far did not finish at ninety minutes,
  // and a bracket reading "0–0, on extra time" says nothing about who scored or how it ended
  const homeTotal = (t.homeGoals ?? 0) + (t.secondAwayGoals ?? 0) + (t.extraHomeGoals ?? 0);
  const awayTotal = (t.awayGoals ?? 0) + (t.secondHomeGoals ?? 0) + (t.extraAwayGoals ?? 0);
  return {
    key: t.slot,
    home: { name: t.home, clubId: t.homeId, through: t.winnerId === t.homeId },
    away: t.bye ? null : { name: t.away ?? '', clubId: t.awayId, through: t.winnerId !== null && t.winnerId === t.awayId },
    score: t.bye ? 'bye' : t.homeGoals === null ? 'to play' : `${homeTotal}–${awayTotal}`,
    // a shoot-out is never added into the score; it is said under it, with its own numbers
    note: wentToPens(t)
      ? `${t.pensHome}–${t.pensAway} on penalties`
      : t.decidedBy === 'extra time' ? 'after extra time'
      : t.decidedBy && t.decidedBy !== 'bye' ? `on ${t.decidedBy}` : two ? 'over two legs' : '',
    played: !t.bye && t.homeGoals !== null,
    ours: clubId !== null && (t.homeId === clubId || t.awayId === clubId),
  };
}

/** A tie as the grid places it: which row it starts on, and how many rows it stands over. */
interface Cell {
  tie: BracketTie;
  row: number;
  span: number;
  /** Whether anything leads into it, and whether its winner has played again: the rules either side. */
  from: boolean;
  onto: boolean;
}

interface Column {
  id: string;
  name: string;
  date: string | null;
  cells: Cell[];
}

/** A tie is two rows tall, so a round can sit halfway between the two it came from. */
const Rows = 2;

/**
 * A cup drawn out round by round, earliest on the left, each round joined to the next by a thin
 * rule so the eye follows the way through. The club that went through is written plainly; the
 * other fades. A round that has not been drawn yet simply isn't there — cups are drawn on the day
 * they are played, so the bracket fills in as the season goes on.
 */
@Component({
  selector: 'fl-bracket',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Crest],
  template: `
    @if (rounds().length === 0) {
      <p class="empty">{{ emptyText() }}</p>
    } @else {
      <div class="bracket" [class.whole]="!scrolls()" [style.grid-template-columns]="'repeat(' + columns().length + ', 248px)'">
        @for (c of columns(); track c.id; let ci = $index; let last = $last) {
          <h3 [style.grid-column]="ci + 1" [style.grid-row]="1">
            {{ c.name }}@if (c.date) { <span class="when">{{ day(c.date) }}</span> }
          </h3>
          @for (cell of c.cells; track cell.tie.key) {
            <div class="tie" [class.ours]="cell.tie.ours" [class.bye]="!cell.tie.away"
                 [class.waiting]="!cell.tie.played && !!cell.tie.away"
                 [class.no-from]="!cell.from" [class.no-onto]="!cell.onto"
                 [class.decider]="last && c.cells.length === 1"
                 [style.grid-column]="ci + 1" [style.grid-row]="(cell.row + 1) + ' / span ' + cell.span">
              <span class="club" [class.through]="cell.tie.home.through">
                <fl-crest kind="clubs" [id]="cell.tie.home.clubId" [name]="cell.tie.home.name" />
                <b>{{ cell.tie.home.name }}</b>
              </span>
              @if (cell.tie.away; as away) {
                <span class="club" [class.through]="away.through">
                  <fl-crest kind="clubs" [id]="away.clubId" [name]="away.name" />
                  <b>{{ away.name }}</b>
                </span>
              }
              <span class="result">
                <span class="score">{{ cell.tie.score }}</span>
                @if (cell.tie.note) { <span class="how">{{ cell.tie.note }}</span> }
              </span>
            </div>
          }
        }
      </div>
    }
  `,
  styles: `
    /* the component fills the panel it sits in, and the bracket inside it is what scrolls.
       min-width: 0 is what lets it: without it a flex item is as wide as its content, so the
       bracket would push the panel out of the screen's grid instead of scrolling inside it. */
    :host { display: flex; flex-direction: column; flex: 1; min-width: 0; min-height: 0; }
    /* drawn whole: the bracket is as tall as it needs to be and the screen is what scrolls */
    :host:has(.bracket.whole) { flex: none; }
    .empty { padding: 24px; opacity: 0.7; }

    /* one grid for the whole cup: a column a round, and rows half a tie tall, so a tie can be
       told to stand exactly beside the ties it came from */
    .bracket {
      display: grid; column-gap: 28px; grid-template-rows: auto; grid-auto-rows: 31px;
      overflow: auto; padding: 4px 12px 12px; align-content: start; flex: 1; min-width: 0; min-height: 0;
    }

    /* a cup of 32 wants about a thousand pixels: squeezing that into a short panel gives a
       cramped window inside a window, so the screen gives it its full height instead and the
       page scrolls. Sideways it still scrolls on its own — a bracket is wider than any screen. */
    .bracket.whole { overflow: visible hidden; flex: none; min-height: 0; }

    h3 {
      display: flex; align-items: baseline; gap: 8px; margin: 0;
      font-size: 11px; text-transform: uppercase; letter-spacing: 0.07em; font-weight: 600;
      /* a round keeps its name in sight while a tall bracket scrolls past — which it does
         while the bracket is the scroller; drawn whole it scrolls with the page, as the
         mockup's round labels do */
      position: sticky; top: 0; z-index: 2; padding: 6px 2px 8px; background: var(--panel);
    }
    .when { font-weight: 400; letter-spacing: 0; text-transform: none; font-size: 11px; opacity: 0.55; }

    .tie {
      position: relative; align-self: center; width: 100%;
      display: grid; grid-template-columns: minmax(0, 1fr) auto; grid-template-areas: "home result" "away result";
      gap: 3px 10px; padding: 9px 11px; border-radius: 10px;
      background: rgba(255, 255, 255, 0.025);
      border: 1px solid var(--line);
      transition: border-color .12s, background .12s;
    }
    .tie:hover { background: rgba(255, 255, 255, 0.05); border-color: rgba(255, 255, 255, 0.16); }

    /* the rule that joins a round to the next, drawn half from each side so it meets in the gap */
    .tie::after, .tie::before { content: ''; position: absolute; top: 50%; width: 14px; height: 1px; background: rgba(255, 255, 255, 0.16); }
    .tie::after { left: 100%; }
    .tie::before { right: 100%; }
    /* a rule points at a real tie or is not drawn: nothing led into the first round, and the
       winner of a tie in the round being played now has nobody to meet yet */
    .tie.no-onto::after, .tie.no-from::before { display: none; }

    .club { grid-area: home; display: flex; align-items: center; gap: 7px; min-width: 0; font-size: 13px; opacity: 0.45; }
    .club + .club { grid-area: away; }
    .club b { font-weight: 500; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .club fl-crest { --crest-size: 19px; flex: none; }
    .club.through { opacity: 1; }
    .club.through b { font-weight: 650; }

    .result { grid-area: result; align-self: center; text-align: right; }
    .score { font-variant-numeric: tabular-nums; font-size: 14px; font-weight: 600; letter-spacing: 0.01em; }
    .how { display: block; margin-top: 1px; font-size: 10px; opacity: 0.5; }

    /* a tie still to come says so quietly; a bye is a club waiting on its own */
    .waiting .club { opacity: 0.8; }
    .waiting .score { font-size: 11px; font-weight: 500; text-transform: uppercase; letter-spacing: 0.06em; opacity: 0.5; }
    .tie.bye { border-style: dashed; background: none; }
    .tie.bye .score { font-size: 11px; font-weight: 500; text-transform: uppercase; letter-spacing: 0.06em; opacity: 0.5; }

    .tie.ours { border-color: var(--accent); background: var(--accent-soft, rgba(52, 211, 153, 0.08)); }
    .tie.ours::after, .tie.ours::before { background: var(--accent); }

    /* the one tie that decides the cup — not whichever round has been drawn so far */
    .tie.decider { border-color: rgba(251, 191, 36, 0.4); background: rgba(251, 191, 36, 0.05); }
    .tie.decider .club.through b { color: #fbbf24; }
  `,
})
export class Bracket {
  readonly rounds = input.required<BracketRound[]>();
  /**
   * Whether the bracket scrolls inside the panel it is given, or is drawn whole and lets the
   * screen scroll. Whole is right where the bracket is the screen's one piece of content.
   */
  readonly scrolls = input(true);
  readonly emptyText = input('This cup has not been drawn yet; its first round comes later in the season.');

  protected readonly day = day;

  /**
   * Where each tie stands. A cup like the FA Cup is drawn again every round, so there is no bracket
   * written down anywhere: who meets whom next is only known once the next round is drawn. What
   * there is, once it has been played, is the way through — so the bracket is built from that.
   *
   * Each tie is joined to the tie its winner played next, and the rounds are then put in order
   * from the final backwards: the two ties leading into one tie are made to stand together. Only
   * then are the rows handed out, left to right, each tie halfway between the two it came from.
   * Ordering forwards instead cannot work — a round would be ordered by where its clubs came from,
   * never by where they are going, and the pairs that meet would end up at opposite ends.
   */
  protected readonly columns = computed<Column[]>(() => {
    const rounds = this.rounds();
    if (rounds.length === 0) return [];

    // the tie of the next round that this tie's winner turned up in
    const onto: (number | null)[][] = rounds.map((round, r) =>
      round.ties.map(tie => {
        const won = Bracket.wonBy(tie);
        if (won === null || r + 1 >= rounds.length) return null;
        const at = rounds[r + 1].ties.findIndex(u => u.home.clubId === won || u.away?.clubId === won);
        return at < 0 ? null : at;
      }));

    // from the back: a round follows the round in front of it, so pairs end up side by side
    const order: number[][] = rounds.map(round => round.ties.map((_, i) => i));
    for (let r = rounds.length - 2; r >= 0; r--) {
      const ahead = new Map(order[r + 1].map((tie, at) => [tie, at]));
      // a tie whose winner has not played again yet — the cup is still going — waits at the end
      const place = (tie: number) => (onto[r][tie] === null ? Number.MAX_SAFE_INTEGER : ahead.get(onto[r][tie]!)!);
      order[r].sort((a, b) => place(a) - place(b) || a - b);
    }

    const columns: Column[] = [];
    let behind = new Map<number, number>();
    for (let r = 0; r < rounds.length; r++) {
      const cells: Cell[] = [];
      const rows = new Map<number, number>();
      let free = 1;
      for (const tie of order[r]) {
        const from = r === 0 ? [] : order[r - 1].filter(p => onto[r - 1][p] === tie);
        const middle = from.length
          ? (Math.min(...from.map(p => behind.get(p)!)) + Math.max(...from.map(p => behind.get(p)! + Rows))) / 2
          : free + Rows / 2;
        const row = Math.max(free, Math.round(middle - Rows / 2));
        rows.set(tie, row);
        free = row + Rows;
        cells.push({ tie: rounds[r].ties[tie], row, span: Rows, from: from.length > 0, onto: onto[r][tie] !== null });
      }
      columns.push({ id: rounds[r].id, name: rounds[r].name, date: rounds[r].date, cells });
      behind = rows;
    }
    return columns;
  });

  /** The club that went through, which is how a tie is joined to the one its winner played next. */
  private static wonBy(t: BracketTie): number | null {
    return t.home.through ? t.home.clubId : t.away?.through ? t.away.clubId : null;
  }
}
