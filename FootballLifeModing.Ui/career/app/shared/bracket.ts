import { ChangeDetectionStrategy, Component, computed, input, signal } from '@angular/core';
import { Crest } from '@ui/shared/crest';
import { day, drawLine, wentToPens } from '../core/format';
import { CupRound, CupTie } from '../core/models';
import { TeamLink } from './team-link';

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
  /** Each side's own score, when the caller has them apart; the aggregate is split otherwise. */
  homeScore?: string;
  awayScore?: string;
  /** A two-legged tie's first leg, "2–1", read from the home side's end as the tie is. */
  firstLeg?: string;
  /** The shoot-out, when it came to one. */
  homePens?: number | null;
  awayPens?: number | null;
  /** When it is played, for a tie that has not been. */
  date?: string | null;
}

export interface BracketRound {
  id: string;
  name: string;
  date: string | null;
  ties: BracketTie[];
  /** Not drawn yet: when it is expected to be, and the round it waits for (CareerGame.ExpectedCupDraw). */
  drawDate?: string | null;
  drawAfter?: string | null;
  /**
   * Whether this round is the round before it, folded in half: its ties are that round's winners
   * two by two, in its order. Only such rounds belong on one board — where a round is drawn afresh
   * the winner of the first tie can meet the winner of the last, and no line joins them.
   */
  bracketed: boolean;
}

/** A cup's rounds as the bracket wants them, with your own club's ties picked out. */
export function cupBracket(rounds: CupRound[], clubId: number | null): BracketRound[] {
  // a round with nothing drawn in it still belongs to the board: it is where the winners go
  return rounds.map(r => ({
    id: r.id,
    name: r.name,
    date: r.date,
    ties: r.ties.map(t => cupTie(t, clubId)),
    bracketed: r.bracketed,
    drawDate: r.drawDate,
    drawAfter: r.drawAfter,
  }));
}

function cupTie(t: CupTie, clubId: number | null): BracketTie {
  const two = t.secondHomeGoals !== null;
  // extra time is part of the score: a tie that went that far did not finish at ninety minutes,
  // and a bracket reading "0–0, on extra time" says nothing about who scored or how it ended
  const homeTotal = (t.homeGoals ?? 0) + (t.secondAwayGoals ?? 0) + (t.extraHomeGoals ?? 0);
  const awayTotal = (t.awayGoals ?? 0) + (t.secondHomeGoals ?? 0) + (t.extraAwayGoals ?? 0);
  const pens = wentToPens(t);
  return {
    key: t.slot,
    home: { name: t.home, clubId: t.homeId, through: t.winnerId === t.homeId },
    away: t.bye ? null : { name: t.away ?? '', clubId: t.awayId, through: t.winnerId !== null && t.winnerId === t.awayId },
    score: t.bye ? 'bye' : t.homeGoals === null ? 'to play' : `${homeTotal}–${awayTotal}`,
    homeScore: t.homeGoals === null ? '' : String(homeTotal),
    awayScore: t.homeGoals === null ? '' : String(awayTotal),
    homePens: pens ? t.pensHome : null,
    awayPens: pens ? t.pensAway : null,
    date: t.date,
    firstLeg: two && t.homeGoals !== null ? `${t.homeGoals}–${t.awayGoals}` : '',
    // a shoot-out is never added into the score; it is said under it, with its own numbers
    note: pens
      ? `${t.pensHome}–${t.pensAway} on penalties`
      : t.decidedBy === 'extra time' ? 'after extra time'
      : t.decidedBy && t.decidedBy !== 'bye' ? `on ${t.decidedBy}` : two ? 'over two legs' : '',
    played: !t.bye && t.homeGoals !== null,
    ours: clubId !== null && (t.homeId === clubId || t.awayId === clubId),
  };
}

/** A tie as the bracket places it on the board. */
interface Box {
  key: string;
  tie: BracketTie;
  /** Which round of the board it belongs to, counting from the widest. */
  round: number;
  x: number;
  y: number;
  w: number;
  final: boolean;
  ours: boolean;
  home: { name: string; clubId: number | null; score: string; pens: number | null; through: boolean; faded: boolean };
  away: { name: string; clubId: number | null; score: string; pens: number | null; through: boolean; faded: boolean } | null;
  title: string;
}

/** How big the board's pieces are, as the canvas draws them. */
const BOX_W = 132;
const FINAL_W = 150;
const GAP = 14;
const ROW_H = 28;
const BOX_H = ROW_H * 2;
const STEP = 140;

/**
 * A cup's knockout, drawn as a board: the round of 16 down each side, the quarter-finals and
 * semi-finals folding inwards, and the final in the middle under the trophy. The lines show the
 * way through, and your own club's way through is drawn in gold.
 *
 * The rounds before the last sixteen are not a board — sixty-four ties will not fold into one —
 * so they are read as a round at a time instead, which is how a cup's early rounds are read
 * anywhere else.
 */
@Component({
  selector: 'fl-bracket',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Crest, TeamLink],
  template: `
    @if (rounds().length === 0) {
      <p class="empty">{{ emptyText() }}</p>
    } @else {
      <div class="knockout">
        @if (earlier().length) {
          <div class="segs" role="tablist" aria-label="Round">
            @if (board().length) {
              <button class="seg" role="tab" [class.on]="!shownEarly()" [attr.aria-selected]="!shownEarly()"
                      (click)="early.set('')">{{ boardName() }}</button>
            }
            @for (r of earlier(); track r.id) {
              <button class="seg" role="tab" [class.on]="shownEarly()?.id === r.id" [attr.aria-selected]="shownEarly()?.id === r.id"
                      (click)="early.set(r.id)">{{ r.name }}</button>
            }
          </div>
        }

        @if (shownEarly(); as r) {
          <!-- a round of the early stages: too many ties to fold into a board, so they are read
               as a list, as the canvas reads an FA Cup round -->
          <div class="round-head">
            <span class="k">{{ r.name }}</span>
            <span class="muted">{{ listed(r).length }} of {{ r.ties.length }} ties@if (r.date) { <span> · {{ day(r.date) }}</span> }</span>
          </div>
          <!-- one column, read as the results are: home, score, away, and how it was settled -->
          <div class="ties">
            @if (r.ties.length === 0) { <p class="empty-state">This round has not been drawn yet.@if (drawLine(r.drawDate, r.drawAfter); as when) { {{ when }} }</p> }
            @else if (listed(r).length === 0) { <p class="empty-state">{{ onlyText() }}</p> }
            @for (t of listed(r); track t.key) {
              <div class="tie-row" [class.ours]="t.ours && !only()" [class.waiting]="!t.played && !!t.away">
                <span class="side home" [class.through]="t.home.through" [class.out]="t.played && !t.home.through">
                  <b>{{ t.home.name }}</b>
                  <fl-crest kind="clubs" [id]="t.home.clubId" [flTeam]="t.home.clubId" [name]="t.home.name" style="--crest-size: 22px" />
                </span>
                <span class="n mid" [class.todo]="!t.played">{{ t.played ? t.score : t.away ? 'v' : 'bye' }}</span>
                <span class="side away" [class.through]="!!t.away?.through" [class.out]="t.played && !t.away?.through">
                  @if (t.away; as away) {
                    <fl-crest kind="clubs" [id]="away.clubId" [flTeam]="away.clubId" [name]="away.name" style="--crest-size: 22px" />
                    <b>{{ away.name }}</b>
                  } @else { <b class="bye">no opponent</b> }
                </span>
                <span class="how">{{ t.note ? shortNote(t.note) : '' }}</span>
              </div>
            }
          </div>
        } @else {
          <!-- the board itself -->
          <div class="board-head" [style.width.px]="size().w">
            @for (h of headers(); track h.id) {
              <span class="col-head" [style.left.px]="h.x" [style.width.px]="h.w">
                {{ h.name }}@if (h.date) { <small>{{ day(h.date) }}</small> }
              </span>
            }
          </div>
          <div class="board" [style.width.px]="size().w" [style.height.px]="size().h">
            <svg [attr.width]="size().w" [attr.height]="size().h" aria-hidden="true">
              <path [attr.d]="lines()" fill="none" stroke="rgba(255, 255, 255, .22)" stroke-width="1.5" />
              @if (ourPath()) { <path [attr.d]="ourPath()" fill="none" stroke="#F5B83D" stroke-width="2" /> }
            </svg>
            @for (b of board(); track b.key) {
              <div class="box" [class.final]="b.final" [class.ours]="b.ours" [class.waiting]="!b.tie.played"
                   [style.left.px]="b.x" [style.top.px]="b.y" [style.width.px]="b.w" [title]="b.title">
                <span class="row" [class.out]="b.home.faded" [class.tbd]="tbd(b.home.name)">
                  @if (!tbd(b.home.name)) {
                    <fl-crest kind="clubs" [id]="b.home.clubId" [flTeam]="b.home.clubId" [name]="b.home.name" style="--crest-size: 14px" />
                  } @else { <i class="slot"></i> }
                  <span class="nm">{{ b.home.name }}</span>
                  <span class="n sc">{{ b.home.score }}</span>
                  @if (b.home.pens !== null) { <span class="n pens">{{ b.home.pens }}</span> }
                </span>
                @if (b.away; as away) {
                  <span class="row" [class.out]="away.faded" [class.tbd]="tbd(away.name)">
                    @if (!tbd(away.name)) {
                      <fl-crest kind="clubs" [id]="away.clubId" [flTeam]="away.clubId" [name]="away.name" style="--crest-size: 14px" />
                    } @else { <i class="slot"></i> }
                    <span class="nm">{{ away.name }}</span>
                    <span class="n sc">{{ away.score }}</span>
                    @if (away.pens !== null) { <span class="n pens">{{ away.pens }}</span> }
                  </span>
                } @else {
                  <span class="row out"><span class="nm">bye</span></span>
                }
              </div>
            }
            @if (hasFinal()) {
            <div class="trophy" [style.left.px]="trophy().x" [style.top.px]="trophy().y" [style.width.px]="FINAL_W">
              <svg width="34" height="40" viewBox="0 0 34 40" aria-hidden="true">
                <path d="M8 3h18v9c0 6-4 11-9 11S8 18 8 12z" fill="#F5B83D" />
                <path d="M8 6H3c0 6 3 9 6 9M26 6h5c0 6-3 9-6 9" stroke="#F5B83D" stroke-width="2.5" fill="none" />
                <rect x="14" y="23" width="6" height="8" fill="#EFA42A" />
                <rect x="9" y="31" width="16" height="5" rx="1.5" fill="#F5B83D" />
              </svg>
              <div class="k gold">{{ winner() || 'Final' }}</div>
              @if (finalDate()) { <div class="muted">{{ day(finalDate()) }}</div> }
            </div>
            }
          </div>
          <div class="legend">
            @if (ourPath()) { <span><i class="gold-line"></i>Your way through</span> }
            <span><i class="pens-chip n">4</i>Penalty shoot-out</span>
            <span><i class="waiting-box"></i>Still to play</span>
          </div>
        }
      </div>
    }
  `,
  styles: `
    :host { display: flex; flex-direction: column; flex: 1; min-width: 0; min-height: 0; }
    .empty { padding: 24px; color: var(--muted); }
    .knockout { display: flex; flex-direction: column; gap: 12px; flex: 1; min-height: 0; overflow: auto; }
    .knockout:has(.board) { overflow-x: auto; }
    .k { font: 600 11px var(--body-font); letter-spacing: .16em; text-transform: uppercase; color: var(--muted); }
    .k.gold { color: var(--accent); font-size: 9px; }
    .muted { color: var(--faint); font-size: 11px; }

    .segs { display: flex; gap: 6px; flex-wrap: wrap; flex: none; }
    .seg { font: 600 11px var(--body-font); padding: 6px 11px; border-radius: 9px; border: 1px solid var(--line);
      cursor: pointer; background: rgba(255, 255, 255, .03); color: var(--muted); }
    .seg.on { background: var(--accent); border-color: transparent; color: #1A1205; }

    /* ------------------------------------------------------------------ the board, from the 16 */
    .board-head { position: relative; height: 34px; flex: none; margin: 0 auto; }
    .col-head { position: absolute; top: 0; font: 700 10px var(--body-font); letter-spacing: .12em;
      text-transform: uppercase; color: var(--muted); text-align: center; box-sizing: border-box;
      padding: 0 2px; overflow: hidden; }
    .col-head small { display: block; font: 500 10px var(--body-font); letter-spacing: 0;
      text-transform: none; color: var(--faint); margin-top: 3px; }
    .board { position: relative; flex: none; margin: 0 auto; }
    .board-head, .board { min-width: 0; }
    .board svg { position: absolute; inset: 0; }
    .box { position: absolute; border-radius: 9px; overflow: hidden; box-sizing: border-box;
      background: rgba(19, 26, 42, .95); border: 1px solid var(--line); }
    .box.waiting { border-color: rgba(90, 169, 255, .3); }
    .box.ours { border-color: var(--accent-line); box-shadow: 0 0 0 3px rgba(245, 184, 61, .12); }
    .box.final { background: var(--accent-soft); border-color: rgba(245, 184, 61, .5); box-shadow: 0 0 0 4px rgba(245, 184, 61, .1); }
    .row { display: flex; align-items: center; gap: 6px; height: 28px; padding: 0 8px; font: 600 12px var(--body-font);
      border-bottom: 1px solid rgba(255, 255, 255, .04); }
    .row:last-child { border-bottom: 0; }
    .row.out { color: #7D879A; font-weight: 500; }
    .row.tbd { color: #6B7488; font-weight: 500; }
    .row .slot { width: 14px; height: 14px; border-radius: 50%; background: rgba(255, 255, 255, .07); flex: none; }
    .row .nm { flex: 1; min-width: 0; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .row .sc { min-width: 16px; text-align: center; padding: 0 4px; border-radius: 4px; font-size: 13px;
      background: rgba(255, 255, 255, .07); color: var(--text); }
    .row .pens { padding: 0 4px; border-radius: 4px; font-size: 11px; background: var(--accent-soft); color: var(--accent); }
    .trophy { position: absolute; text-align: center; }
    .legend { display: flex; gap: 18px; font-size: 11px; color: var(--faint); flex: none; flex-wrap: wrap; }
    .legend span { display: flex; align-items: center; gap: 6px; }
    .legend i { font-style: normal; }
    .gold-line { width: 14px; height: 2px; background: var(--accent); }
    .pens-chip { font-size: 10px; padding: 0 4px; border-radius: 4px; background: var(--accent-soft); color: var(--accent); }
    .waiting-box { width: 14px; height: 10px; border-radius: 3px; border: 1px solid rgba(90, 169, 255, .6); }

    /* -------------------------------------------------------------- the rounds before it, listed */
    .round-head { display: flex; align-items: baseline; gap: 10px; flex: none; }
    .round-head .muted { margin-left: auto; }
    .ties { display: flex; flex-direction: column; gap: 2px; border-top: 1px solid var(--line); padding-top: 6px; }
    .tie-row { display: grid; grid-template-columns: minmax(0, 1fr) 64px minmax(0, 1fr) 130px; align-items: center; gap: 12px;
      padding: 6px 10px; border-radius: 9px; font-size: 13.5px; }
    .tie-row:hover { background: var(--hover); }
    .tie-row.ours { background: var(--accent-soft); box-shadow: inset 3px 0 0 var(--accent); }
    .tie-row .side { display: flex; align-items: center; gap: 9px; min-width: 0; }
    .tie-row .side.home { justify-content: flex-end; text-align: right; }
    .tie-row .side b { white-space: nowrap; overflow: hidden; text-overflow: ellipsis; font-weight: 500; color: var(--text-2); }
    .tie-row .side.through b { font-weight: 700; color: var(--text); }
    .tie-row .side.out b { color: var(--muted); }
    .tie-row .side .bye { color: var(--faint); font-style: italic; }
    .tie-row .mid { text-align: center; padding: 4px 0; border-radius: 7px; background: var(--panel-3); font: 700 15px var(--heading);
      font-variant-numeric: tabular-nums; }
    .tie-row .mid.todo { background: transparent; border: 1px solid var(--line-strong); color: var(--faint); font-size: 12px; }
    .tie-row .how { text-align: right; font-size: 11px; color: var(--faint); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
  `,
})
export class Bracket {
  readonly rounds = input<BracketRound[]>([]);
  readonly emptyText = input('Nothing has been drawn yet.');
  /** Kept for the callers that had it; the board is drawn whole either way. */
  readonly scrolls = input(true);
  readonly winner = input<string | null>(null);
  /** The listed rounds show only the picked-out ties (a chosen country's); the board stays whole. */
  readonly only = input(false);
  readonly onlyText = input('None of the picked clubs played in this round.');

  protected listed(r: BracketRound) {
    return this.only() ? r.ties.filter(t => t.ours) : r.ties;
  }

  protected readonly day = day;
  protected readonly drawLine = drawLine;
  protected readonly FINAL_W = FINAL_W;

  /** Which early round is being read; empty is the board. */
  protected readonly early = signal('');

  /**
   * The rounds the board holds: the last sixteen onwards, which is where a cup folds into one
   * picture — eight ties a side at most.
   */
  private readonly boardRounds = computed(() => {
    const rounds = this.rounds();
    if (rounds.length === 0) return [];
    // the board is the run of rounds at the end that really do fold into one another: from the
    // final back, a round is taken while the one after it is that round halved — its ties the
    // round's winners, two by two, in its order. That is what lets a club be followed down one
    // side of the board. A round clubs enter at is drawn among them all, so the sides mean
    // nothing across it and the board stops there; it is read as a round of its own instead.
    // Four columns at most, which is the sixteen, the quarters, the semis and the final.
    const last = rounds.length - 1;
    let first = last;
    while (first > 0 && rounds[first].bracketed && last - first + 1 < 4) first--;
    const board = rounds.slice(first);
    // how wide the board is at its first column. Taken from whichever of its rounds has been
    // drawn, each one standing for twice the next — not from the number of columns, which would
    // make the sixteen eight ties whatever the competition actually plays. A board padded to a
    // size the round does not have puts the empty slots at the end, where the ties they stand in
    // for are not: the winners of the third and fourth ties would then feed a slot on the far
    // side of the board, and a club would cross it on its way through.
    const drawn = Math.max(0, ...board.map((r, i) => r.ties.length * 2 ** i));
    const widest = drawn > 0 ? drawn : 2 ** (board.length - 1);
    const filled = board.map((round, i) => {
      const expected = Math.max(Math.ceil(widest / 2 ** i), round.ties.length);
      return { ...round, ties: this.fillOut(round, expected) };
    });
    // a round of one tie is the end of the board, whatever the competition calls it and whatever
    // stands behind it in the file. Both halves meet in it, so there is nothing left for a column
    // after it to be fed by, and drawing one would put a club on a line it never travelled.
    const one = filled.findIndex(r => r.ties.length === 1);
    return one < 0 ? filled : filled.slice(0, one + 1);
  });

  /** A round's ties, with the ones nobody has reached yet standing as empty slots. */
  private fillOut(round: BracketRound, expected: number): BracketTie[] {
    if (round.ties.length >= expected) return round.ties;
    const waiting: BracketTie[] = [];
    for (let i = round.ties.length; i < expected; i++) {
      waiting.push({
        key: `${round.id}-tbd-${i}`,
        home: { name: 'TBD', clubId: null, through: false },
        away: { name: 'TBD', clubId: null, through: false },
        score: '', note: '', played: false, ours: false, homeScore: '', awayScore: '', date: round.date,
      });
    }
    return [...round.ties, ...waiting];
  }

  /** And the ones before them, which are read a round at a time. */
  protected readonly earlier = computed(() => {
    const board = new Set(this.boardRounds().map(r => r.id));
    return this.rounds().filter(r => !board.has(r.id));
  });

  /**
   * Which round is being read: the one picked, and otherwise the board — or, where there is no
   * board yet, the last round that has been drawn.
   */
  protected readonly shownEarly = computed(() => {
    const early = this.earlier();
    const picked = early.find(r => r.id === this.early());
    if (picked) return picked;
    return this.boardRounds().length === 0 ? early[early.length - 1] ?? null : null;
  });

  protected readonly boardName = computed(() => (this.hasFinal() ? 'Bracket' : 'The last rounds'));

  /** Whether the board ends in a final, which is the only thing the trophy stands over. */
  protected readonly hasFinal = computed(() => {
    const rounds = this.boardRounds();
    return rounds.length > 0 && rounds[rounds.length - 1].ties.length === 1;
  });

  /** Whether a side of a tie is still to be decided, which is drawn quietly. */
  protected tbd(name: string) {
    return name === 'TBD';
  }

  protected readonly finalDate = computed(() => {
    const rounds = this.boardRounds();
    return rounds[rounds.length - 1]?.date ?? null;
  });

  /**
   * Every tie placed: the widest round down both sides, each later round folding inwards and the
   * final in the middle, with the lines that join them worked out as they are placed.
   */
  private readonly layout = computed(() => {
    const rounds = this.boardRounds();
    const boxes: Box[] = [];
    const segs: string[] = [];
    const ourSegs: string[] = [];
    if (rounds.length === 0) return { boxes, lines: '', ours: '' };

    const last = rounds.length - 1;
    const endsInOne = rounds[last].ties.length === 1;
    const sides = endsInOne ? rounds.slice(0, last) : rounds;
    const widest = rounds[0].ties.length;
    const step = widest <= 2 ? STEP * 1.5 : STEP;
    const width = this.width(rounds.length);
    const mid = (b: Box) => b.y + BOX_H / 2;
    const connect = (from: Box, to: Box) => {
      const leftwards = from.x < to.x;
      const fromX = leftwards ? from.x + from.w : from.x;
      const toX = leftwards ? to.x : to.x + to.w;
      const half = (fromX + toX) / 2;
      return `M${fromX} ${mid(from)}H${half}V${mid(to)}H${toX}`;
    };

    const placeSide = (side: 'left' | 'right') => {
      let previous: Box[] = [];
      for (const [i, round] of sides.entries()) {
        const n = Math.ceil(round.ties.length / 2);
        const ties = side === 'left' ? round.ties.slice(0, n) : round.ties.slice(n);
        const x = side === 'left' ? i * (BOX_W + GAP) : width - BOX_W - i * (BOX_W + GAP);
        const placed = ties.map((tie, k) => {
          const feeders = previous.slice(k * 2, k * 2 + 2);
          const y = feeders.length
            ? feeders.reduce((sum, f) => sum + mid(f), 0) / feeders.length
            : step * k + step / 2;
          const box = this.toBox(tie, x, y, false, i);
          boxes.push(box);
          for (const feeder of feeders) {
            const seg = connect(feeder, box);
            segs.push(seg);
            if (feeder.ours && box.ours) ourSegs.push(seg);
          }
          return box;
        });
        previous = placed;
      }
      return previous;
    };

    const left = placeSide('left');
    const right = placeSide('right');

    // the final is the one tie both halves lead to, so it is placed once, in the middle
    if (endsInOne) {
      const tie = rounds[last].ties[0];
      const feeders = [...left, ...right];
      const y = feeders.length
        ? feeders.reduce((sum, f) => sum + mid(f), 0) / feeders.length
        : Math.max(step, 200);
      const box = this.toBox(tie, (width - FINAL_W) / 2, y, true, last);
      boxes.push(box);
      for (const feeder of feeders) {
        const seg = connect(feeder, box);
        segs.push(seg);
        if (feeder.ours && box.ours) ourSegs.push(seg);
      }
    }
    return { boxes, lines: segs.join(' '), ours: ourSegs.join(' ') };
  });

  protected readonly board = computed(() => this.layout().boxes);
  protected readonly lines = computed(() => this.layout().lines);
  protected readonly ourPath = computed(() => this.layout().ours);

  /** Where a round's column sits: the outer rounds at the edges, the final in the middle. */
  private columnX(round: number, side: 'left' | 'right', rounds: number, isFinal: boolean) {
    const width = this.width(rounds);
    if (isFinal) return (width - FINAL_W) / 2;
    return side === 'left' ? round * (BOX_W + GAP) : width - BOX_W - round * (BOX_W + GAP);
  }

  /**
   * How wide the board is: the rounds down each side, the gap, and the middle the final stands
   * in. Without counting the sides apart the two halves meet in the middle and overlap.
   */
  private width(rounds: number) {
    const cols = Math.max(1, this.hasFinal() ? rounds - 1 : rounds);
    const side = (cols - 1) * (BOX_W + GAP) + BOX_W;
    return 2 * side + GAP * 2 + (this.hasFinal() ? FINAL_W : 0);
  }

  protected readonly size = computed(() => {
    const boxes = this.board();
    const rounds = this.boardRounds();
    const bottom = boxes.reduce((n, b) => Math.max(n, b.y + BOX_H), 0);
    return { w: this.width(Math.max(rounds.length, 1)), h: Math.max(bottom + 16, 260) };
  });

  /** The round names across the top, one over each column. */
  protected readonly headers = computed(() => {
    const rounds = this.boardRounds();
    const last = rounds.length - 1;
    const out: { id: string; name: string; date: string | null; x: number; w: number }[] = [];
    for (const [i, round] of rounds.entries()) {
      const isFinal = i === last && round.ties.length === 1;
      if (isFinal) {
        out.push({ id: round.id, name: round.name, date: round.date, x: this.columnX(i, 'left', rounds.length, true), w: FINAL_W });
        continue;
      }
      out.push({ id: round.id + '-l', name: round.name, date: round.date, x: this.columnX(i, 'left', rounds.length, false), w: BOX_W });
      out.push({ id: round.id + '-r', name: round.name, date: round.date, x: this.columnX(i, 'right', rounds.length, false), w: BOX_W });
    }
    return out;
  });

  protected readonly trophy = computed(() => {
    const size = this.size();
    const final = this.board().find(b => b.final);
    return { x: (size.w - FINAL_W) / 2, y: Math.max(6, (final ? final.y : size.h / 2) - 104) };
  });

  private toBox(tie: BracketTie, x: number, y: number, final: boolean, round: number): Box {
    const side = (s: BracketSide | null, score: string | undefined, pens: number | null | undefined, other: BracketSide | null) => s && ({
      name: s.name, clubId: s.clubId,
      score: score ?? '',
      pens: pens ?? null,
      through: s.through,
      faded: tie.played && !s.through && !!other?.through,
    });
    const [homeScore, awayScore] = tie.homeScore !== undefined
      ? [tie.homeScore, tie.awayScore ?? '']
      : (tie.played ? tie.score.split('–') : ['', '']);
    return {
      key: `${final ? 'f' : ''}${tie.key}-${x}-${y}`,
      tie, round, x, y: y - BOX_H / 2, w: final ? FINAL_W : BOX_W, final,
      ours: tie.ours,
      home: side(tie.home, homeScore, tie.homePens, tie.away)!,
      away: side(tie.away, awayScore, tie.awayPens, tie.home),
      title: `${tie.home.name} v ${tie.away?.name ?? 'bye'}${tie.played ? ` · ${tie.score}` : tie.date ? ` · ${day(tie.date)}` : ''}${tie.note ? ` · ${tie.note}` : ''}`,
    };
  }

  /** "5–4 on penalties" → "PENS 5–4": a chip's worth of it. */
  protected shortNote(note: string) {
    const pens = /^(\d+–\d+) on penalties$/.exec(note);
    if (pens) return `PENS ${pens[1]}`;
    if (note === 'after extra time') return 'AET';
    return note;
  }
}
