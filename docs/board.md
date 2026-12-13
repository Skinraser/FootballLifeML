# The board as somebody you deal with

Status: **design 2026-12-13; part 1 built the same day** (board character, weights, new objectives).
Code: `FootballLifeModing.Engine/CareerGame.BoardCharacter.cs`, `CareerGame.BoardAsks.cs`,
`CareerGame.Objectives.cs`. No schema version: `career_board` and `career_objective.weight` are made on open, like the other unversioned additions. Tests: `BoardCharacterTests`. Mockups: screens 47–51 on the pad design file, beside Board 38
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

## The season meeting (part 2)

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

Nothing is written down until the meeting ends; after that the existing rule holds. Each answer goes
through `BoardBy` into the confidence ledger with its reason. Your assistant gives a read in words
before you choose, and there are no ± marks ([conversations.md](conversations.md)).

## Asking the board, mid-season (part 3)

A conversation you start: more transfer budget, more wage budget, or moving money between the two.
It's answered from the same three things as the meeting: what the club has, the board's confidence in
you, and its character. A yes can carry a condition (sell first, or a target raised). Asking again
soon after a no is remembered. Asking for a new contract goes through the same door
([manager-contracts.md](manager-contracts.md), renewals).

## Demands and the January review (part 4)

- **Standing demands**, lighter than objectives, from the character: play the youth, sell before you
  buy (when the club is overdrawn), keep the wage bill under a cap, don't sell a named favourite.
  They are watched through the season and show on the Board screen. Breaking one costs goodwill when
  it happens, not at the end.
- **The January review.** A board well ahead of its ask can raise it, or one well behind can lower
  it. Like a league split, the old row is kept and marked superseded, with the reason. You can push
  back, and a hungry board will push harder.

## Taking a job (part 5)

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

## On the screen

Part 1 changes one thing you can see: each ask on **Club → Board** shows its weight (Must, Should,
Would like) in place of the old High/Medium, and "If it is met / missed" says what that weight is
worth. Nothing about the character is shown. Screens 47–51 are the mockups for parts 2 to 5;
screen 51 shows three Georgian clubs of similar strength asking for different things on the same day.

## Order of building

1. **Character, weights and the new asks.** Built.
2. The season meeting.
3. Asking the board mid-season.
4. Demands and the January review.
5. Taking a job, alongside the contracts plan's terms screens.
