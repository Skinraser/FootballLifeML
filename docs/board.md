# The board as somebody you deal with

Status: **design 2026-12-13; all five parts built the same day.** Part 1 (character, weights, new
objectives): `CareerGame.BoardCharacter.cs`, `CareerGame.BoardAsks.cs`, `CareerGame.Objectives.cs`. Part 2 (the
season meeting): `CareerGame.BoardMeeting.cs`. Part 3 (asking mid-season): `CareerGame.BoardAsk.cs`. Part 4
(demands, the halfway review): `CareerGame.BoardDemands.cs`. Part 5 (promises before you sign):
`CareerGame.JobPromises.cs`. Screens: Club → Board (X talks to the board), `shared/board-dialogs.ts`, and a
terms step after "Take the job". No schema version: `career_board`, `career_meeting`, `career_meeting_answer`,
`career_board_ask`, `career_demand`, `career_review`, `career_board_promise` and `career_objective.weight` are
made on open, like the other unversioned additions. Tests: `BoardCharacterTests`, `BoardTwoWayTests`. Mockups: screens 47–51 on the pad design file, beside Board 38
and Letters 39. Companion to [objectives.md](objectives.md) (how an ask is written and judged),
[manager-contracts.md](manager-contracts.md) (your contract: wage, length, clauses, renewals) and
[conversations.md](conversations.md) (what the board asks you between results).

## What was wrong

The board only ever talked at you. It wrote its objectives on the first day, judged them on the last,
and moved its confidence result by result in between. You could not ask it for money, move money
between transfers and wages, or argue an objective down. It never made a demand like "play the youth"
or "sell before you buy". And there was nothing about it when you took a job: no terms, no promises.

Every board was also the same board. A club living on its academy and one whose owner has just put
money in asked for the same four things: the league, the cups, Europe and the books. Each was pressed
the same way, the league and the money "High", everything else "Medium", and every non-league
objective was worth ±2 confidence.

## The rule

**A board has a character, and the character is never shown.** No screen says "careful board" or
"ambitious owner". You learn a board from what it asks for, how much weight it gives each ask, and how
it answers you. The character is worked out from the club's facts, the same facts on the same day
give the same character, and it changes as slowly as the club does.

## Board character

Six leanings, each 0 to 1, kept once a season per club (`career_board`, one row per club and season,
written the day that season's objectives are). A board usually leans two or three ways, which is what
makes boards differ:

| Leaning | Read from | What it does |
|---|---|---|
| **Careful** | the bank against the wage bill: under three months of wages is careful, over a season's income is not | the books become a Must; asks for the wage bill to be kept down; little money to give and conditions on it |
| **Backed** | money in the bank beyond a season's income: somebody has put it there | the books drop to Would like; money for a higher target is easier to find |
| **Develops** | the academy's rating, and whether the club has sold more than it bought over the last two years | asks for minutes for its young players and money from sales |
| **Hungry** | where the squad ranks in its league: the strongest clubs expect trophies | cups and Europe weigh more; less patience |
| **Local** | the share of the squad from the club's own country | asks for a share of minutes for home players; more patience |
| **Patient** | the board's own temperament (the seeded one patience always had), less what Hungry takes off | how long it waits before a sacking |

Hungry and Patient pull against each other. A strong club with a rich owner is hungry and impatient,
and a small local club with an academy is patient. This is deliberately the same information
`ClubNeeds` reads when a job opens ([manager-market.md](manager-market.md)), so the board that hires
you and the board you then work for are the same board.

**Patience.** `BoardPatience` gains `PatienceLean`: −2 for a hungry board, up to +2 for a local or
developing one. The contracts plan's pay-off adds to the same number. When it is built, the two share one cap (the character's lean and the
pay-off together no more than +3) so a careful, poor board with its manager on a long deal cannot
become close to unsackable; the contracts work sets it, being built second. The world's other clubs keep
`ClubPatience` as it is for now: working out a character for every club in the world every day is
not worth what it would cost.

## Weights

Every objective carries a **weight**: Must, Should or Would like. A weight is written with the
objective and, like the rest of it, is never worked out again.

| Weight | Met | Missed |
|---|---|---|
| **Must** | +4 | −4 |
| **Should** | +2 | −2 |
| **Would like** | +1 | −1 |

The league keeps its own, bigger rule (±4 a place, ±20 for going up or down) and is always a Must.
It is the **bonus objective** in the contracts plan. Every other objective moves confidence by its
weight, at the write-up or, for a European run, the day it ends.

Old rows have no weight. They read as Must for the league and Should for everything else, which is
exactly what they were worth before.

## What a board asks for

On top of the league, the cups, Europe and the books ([objectives.md](objectives.md)), a board
asks for what its character cares about. These are written on the day the league objective is,
so a career that is mid-season when it is updated gets them from its next season.

| Ask | Who asks | Target | Judged on |
|---|---|---|---|
| **Young players' minutes** | Develops ≥ 0.45, with at least two young players in the squad | a quarter more than last season's, between 4% and 12% of the side's minutes over its league matches, and never more than those players could play | minutes this season, every competition, by players 21 or under when it opened who did not join for a fee |
| **Money from sales** | Develops ≥ 0.5 and Careful ≥ 0.4: a selling club | 10% of a season's income | the season ledger's transfers in (fees received) |
| **Home players' minutes** | Local ≥ 0.6 | last season's share less five points, between 50% and 95% | the share of the season's minutes, every competition, played by players of the club's country |
| **Finish above a rival** | a club with a derby rival (same city) in the same league, within four places of you by strength | a place above them; Would like when they are stronger, Must for a local board | the whole league's final table, groups or not |
| **The wage bill** | Careful ≥ 0.7 and a wage bill above 60% of income | 5% over today's bill | the weekly wage bill on the day the season is written up |

The weights come from the character too. The books are a Must for a careful board, Should
for most, and Would like for a backed one. Young players' minutes are a Must for a board that
develops above all (≥ 0.75). Cups move up to Should and Europe to Must for a hungry board. Every ask's
`detail` is the board's own words, and its wording leans on the same character: a careful board talks
about the bank, a local one about its own people.

What is not here yet: **long-term asks** ("a European group stage within three seasons"),
which need a row that outlives its season, and **style asks** (goals scored, goals conceded).

## The season meeting (part 2) — built

Screens 47–50. The letter the board sends when the season begins (1 July, or 1 January in a
calendar-year country) becomes a sitting, one ask at a time, one decision per screen:

- **Accept** it as it is.
- **Argue it down.** The reasons offered are only true ones, read from the club today: its wage
  bill rank, a sale since the squad was judged, one ask pulling against another. The board answers yes,
  yes at a price ("fourth, then, but the €200k for January stays in the bank"), or no. Arguing always
  costs a little goodwill, and more when the board hears an excuse. Which reasons land depends on
  the character: a developing board hears "the academy and third place pull against each other";
  a hungry one hears an excuse.
- **Offer more for something**: promise a higher target for money now, or for time (the ask counts a
  season later). What the board can find is bounded by the club, never a fixed rate. That means its
  income, the bank kept above two months of wages, and its character (a backed board finds more, a
  careful one less and only from sales). Asking past that is refused with the reason. A target you
  bought becomes your objective, and missing it is your miss, not the squad's.

**As built.** The meeting opens the day the league ask is written (the season's first day, or the day
you take a job) and sits until your first league match, at least a week; X on Club → Board opens it, and
X inside ends it. Each answer is written at once rather than at the end: an ask that changes is superseded,
like a league split, so the old row stays with the reason. What is not talked about stands.

- **Reasons** are offered only when true today. League: the wage bill ranks below the target
  (strength rises with the gap); a player good enough for the eleven sold for a fee since the ask; a
  youth or home-players ask pulling against a top-half place. Cups and Europe: the league comes first.
  The books: the wage bill above the wage budget. The excuse ("the squad isn't good enough") is always
  there, and is heard as one.
- **How a board hears it**: the reason's strength, plus what the board is like (a careful board hears
  the wage bill, a developing one the academy, a hungry one hears excuses), plus its confidence in you,
  less for a Must, more for a Would like. Yes from 0.7, yes at a price from 0.45 (a tenth of the
  transfer budget stays in the bank, or the board remembers it), otherwise no. Arguing costs 1, a no 3.
- **Easier** is a lower place (a tenth of the league), three per cent of income on the books, a quarter
  fewer youth minutes, ten points fewer home minutes, two-fifths less from sales, five per cent more on
  the wage bill; a round to reach or a rival to beat is pressed one weight less instead.
- **Offering more for money** (league only, one or two places): the board names its price first and you
  take it or leave it. The price is half the bank beyond two months of wages at most, and a share of
  income of 3–10% from Backed and Careful, scaled by confidence; a careful board halves it and pays it
  only once you have sold for half of it. Too little to matter, and it says there is nothing to find. A
  bought place is a Must.
- **Offering more for time**: this season's place eased, and next season's league ask at least one
  place better than this one was (`career_board_promise`, applied when that ask is written). Only a
  patient or developing board that is not hungry agrees.

Each answer goes through `BoardBy` into the confidence ledger with its reason. Your assistant reads the
reason and the board's mood, never its character, in words; there are no ± marks
([conversations.md](conversations.md)).

## Asking the board, mid-season (part 3) — built

A conversation you start: more transfer budget, more wage budget, or moving money between the two.
It's answered from the same three things as the meeting: what the club has, the board's confidence in
you, and its character. A yes can carry a condition (sell first, or a target raised). Asking again
soon after a no is remembered. Asking for a new contract goes through the same door
([manager-contracts.md](manager-contracts.md), renewals).

**As built** (X on Club → Board when the board is not sitting): three sizes of each ask. What the board
finds without conditions is a share of the bank beyond two months of wages, 0–80% from Backed, Careful and
confidence; a wage rise is weighed at a year of it, and a careful board halves what it gives for wages.
Up to twice that, a careful or developing board says yes once you have sold for half of it (released the
Monday your fees received reach it), and a hungry one says yes for a league place one better. Beyond it,
or with confidence under 25, no; asking the same again within six weeks of a no is refused and costs 1.
Moving money: a year of wages is what moves either way; a careful board with a heavy wage bill refuses to
turn transfer money into wages.

## Demands and the January review (part 4) — built

- **Standing demands**, lighter than objectives, from the character: play the youth, sell before you
  buy (when the club is overdrawn), keep the wage bill under a cap, don't sell a named favourite.
  They are watched through the season and show on the Board screen. Breaking one costs goodwill when
  it happens, not at the end.
- **The January review.** A board well ahead of its ask can raise it, or one well behind can lower
  it. Like a league split, the old row is kept and marked superseded, with the reason. You can push
  back, and a hungry board will push harder.

**As built.** Demands are written with the season's asks: *not a month without our young players on
the pitch* (Develops ≥ 0.6, read on the 1st over the month before's league matches, three or more),
*sell before you buy* (overdrawn, or Careful ≥ 0.85), *nobody on more than* the top wage plus a tenth
(Careful ≥ 0.6), *don't sell* the club's own best senior player (Local or Develops ≥ 0.5). Breaking one
costs 3 the week it happens, once; at the write-up the rest are kept. The review comes the first Monday
with half the league played (eight matches at least), once a season, not in a split league: four places
or a fifth of the league ahead, the board puts a raise to you for a week (half the gap, two-thirds for a
hungry board); as far behind, a board that is not hungry lowers the ask at once. Pushing back works with a
board that is not hungry and has confidence of 55 or more; otherwise the raise stands and costs 1.

## Taking a job (part 5) — built

Shared with [manager-contracts.md](manager-contracts.md), which owns the contract itself (wage,
length, clauses, the haggle). The board's part comes as extra screens after the clauses and before
you sign:

- **What it will ask of you**: its first season's objectives, so you know before you sign.
- **Promises you ask for**: a budget, keeping a named player, time to build, a youth project. How
  much it agrees to depends on how much it wants you (how far you were ahead of the other candidates)
  and on its character.
- **Promises it asks of you** become objectives.
- **A promise the board breaks** lets you walk out without the usual cost to your reputation, and
  holds its confidence in you up for a while.

The character also feeds the contract terms: a careful board offers shorter deals and dear release
clauses, and a club fighting relegation is the one that adds a relegation clause.

**As built**, before the contracts plan's own screens exist: "Take the job" on a club offer opens the
terms step (`JobTerms`): the league ask in the board's words, the other asks it is the kind of board to
make with their weights, what it would insist on, and three promises to ask for — money for the first
window (a quarter of the transfer budget, or 3% of income), a tenth more for wages, and time (no sacking
in the first season). It agrees to 1 + a sixth of your margin over its other names (0–3), one more for a
backed board, one less for a careful one; money it could not find today it refuses; a hungry board never
promises time. Money is paid when the next window opens, or at once in one; if the bank cannot cover it
then, the promise is broken: +5 confidence, no sacking for 90 days, and resigning in that time costs your
name nothing. Promises from another club lapse when you take a job.

## On the screen

Each ask on **Club → Board** shows its weight (Must, Should, Would like), and "If it is met / missed"
says what that weight is worth. While the board sits, a call above the asks says until when, and X opens
the meeting; otherwise X opens *Talk to the board* (money, moving money, and the halfway review when one is
on the table). Under the asks, *The board insists* lists the demands and how each stands, and the promises
between you. Nothing about the character is shown. Screens 47–51 are the mockups for parts 2 to 5;
screen 51 shows three Georgian clubs of similar strength asking for different things on the same day.

## Order of building

1. **Character, weights and the new asks.** Built.
2. **The season meeting.** Built.
3. **Asking the board mid-season.** Built.
4. **Demands and the halfway review.** Built.
5. **Taking a job.** Built as its own step; it moves into the contracts plan's terms flow, after the
   clauses, when that is built.

Not yet: long-term asks, style asks, and a world club's board having a character of its own.
