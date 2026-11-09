# What the board asks of you

Status: 2026-11-08. Code: `FootballLifeModing.Engine/CareerGame.Objectives.cs`. Schema 27.
Companion to [manager-market.md](manager-market.md), which covers the board's confidence and the
job market the objectives feed.

## The bug this replaced

There was one objective, it was a string, and it was **worked out again every time a screen asked
for it**:

```csharp
var squads = Squads(c.CompetitionId, c.Date);
var rank = StrengthRanks(squads).GetValueOrDefault(c.ClubId, squads.Count);
var (target, text) = Board.Expectation(rank, squads.Count);   // the old BoardOf
```

Three things followed, and all three were wrong:

- **It moved while you were not looking.** The demand was read off the squad as it stands, so
  signing a good player in January made your own objective *harder*, and selling one made it
  easier. A board that re-reads your squad every time you open a screen is not a board.
- **It was not what you were judged against.** At the end of a season `SettleYourSeason`
  recomputed it a third way, re-expressing the rank against the group you ended in. The number on
  the Club screen all season and the number in the write-up were different numbers.
- **It said nothing.** Five strings covered every club in the world — win the league, top N, top
  half, safe mid-table, avoid relegation — and the last of those carried no number at all. "Avoid
  relegation" does not tell you which place is safe, and it was handed to the bottom four clubs of
  every division alike.

## The rule

**An objective is written down once, on the day it becomes known, and read back as it was
written.** One row of `career_objective` per competition you are in. Nothing recomputes it.

A row holds what was asked (`target`, `text`, `detail`), when (`set_on`), and — once the season is
written up — what became of it (`outcome`, `result`, `result_text`).

## When they are asked for

| | |
|---|---|
| **The league, the domestic cups, and the books** | when the season is laid out, on 1 July. `BeginSeason` writes them and the board's opening message lists them in full. |
| **A European campaign** | the day the draw puts you in one, which is not 1 July: a continental edition settles its field when its first stage comes round. `EnsureObjectives` notices the new `career_cont_entry` row and the board writes to you about it that day. |
| **A super cup** | the day it is staged, which is before the league has started. Its two clubs are last season's champions and last season's cup winners, so they are only knowable once that season has been written up (`CareerGame.SuperCups`). |

`EnsureObjectives` is the single way in. It is idempotent and leaves at once when nothing is
missing, so the day loop calls it every day; that is also what gives a career begun before schema
27 its objectives, with no repair pass.

## What is asked

**The league.** The place comes from `Board.Expectation` — the same bands a vacancy is described
with, so a job and an objective read a club the same way — and then the league's own file is read
for the places that go down, so a club told to stay up is told what staying up means in its
division:

> **Stay up — finish 17th or better.** The board reads your squad as the 17th strongest of 20 in
> the Premier League. 18th and below go down, so 17th is the last safe place.

**A cup, or Europe.** The round a club of your standing is expected to reach: the last one whose
field still holds twice your rank among the entrants. The strongest of a field is expected in the
final, the second and third in the semis, and so on down. Cup fields are counted for real — the
winners of the round before, plus whoever the file enters at this one — rather than guessed as a
power of two; continental fields come from each stage's own `Clubs`. A stage the file does not
size is passed over as a target rather than invented.

> **Reach the round of 16.** You are the 6th strongest of the 46 in the UEFA Europa League.

**A super cup.** One match: there is no round to aim for, so the only thing that can be asked is
the trophy, and the only thing worth saying is who you are playing.

> **Win the Community Shield.** One match, against Liverpool, for a trophy the board would like in
> the cabinet. You are the underdog.

**The books.** Every club has one, and what is asked comes from where the club actually stands on
the day the season is laid out — its balance against its wage bill and its income:

| | |
|---|---|
| it could not pay three months' wages out of the bank | **Put €X back in the bank** — 5% of a season's income |
| it has more than a season's income in the bank | **Lose no more than €X over the season** — 10% of income |
| anything in between | **Break even** |

It is judged on the **season's own ledger** — everything in, less everything out — not on the
balance, so a club that began the year in the red is not asked to climb out of it in one go.

The thresholds are written as shares of a season's income rather than as sums of money, so they
move with the club and with the economy. When this ask was first built it could not be failed —
a Premier League season left a club a quarter of a billion up — which turned out to be the
economy's fault rather than the ask's, and was [fixed on 2026-11-09](economy.md).

## The one thing that may change an objective

A league that splits into championship and relegation groups has made its old objective
unanswerable: a place in a table nobody plays any more. So the board **asks again**, and the old
row is kept and marked `superseded` rather than edited. The change arrives as a board message
saying what it was, what it is now, and why:

> *The board has asked again: finish 3rd or better in the championship group.* The league has
> split, and the championship group is where your season is now decided. Your old objective —
> finish 6th or better — was a place in a table that is no longer played…

The Club screen shows the superseded ask under the current ones, so a season reads straight
afterwards.

A club that drops into a group **another division owns** — Moldova's relegation group, which the
division below runs — keeps its whole-league objective, because that is still the table its final
place is read from (`SettleYourSeason`). Only a group of your own league supersedes.

## How they are judged

On the day the season is written up, `JudgeObjectives` marks every open row:

- **a league** is met by finishing at or above its place;
- **the books** by the season's profit reaching the number asked for. That number can be zero or
  below it and so can the answer, which is why "nothing to judge on" is a null rather than the −1
  it used to be: a sentinel inside the range of real answers threw a losing season away unjudged.
- **a cup or a European campaign** by reaching its round. Winning it is **one past** the last
  round, not the last round itself: a club that loses the final has played every round there is,
  so the two cannot be the same number. `career_cup_won` and `career_cont_won` are checked first
  and answer one past the end; otherwise the furthest tie you played says it: the last round, won,
  is the trophy. `career_cup_won` alone is not enough, because it is written when the SEASON is
  recorded, which happens after the season has been judged. (Until 2026-11-09 winning and losing a
  final shared a number, so "Win the cup" was met by a beaten finalist. Schema 28 moves the asks
  already written.)

The league objective is what the write-up quotes and what moves the board's confidence. The cups
and Europe move confidence a little (±2 each) and are listed in the season summary.

Your **reputation** is a separate question and no longer turns on the objectives at all: a season
is worth what a season like it is worth, and beating what was asked is one term of that rather
than the whole of it. The trophies the objectives are about do count, at their own worth.
[reputation.md](reputation.md) is the whole of it.

## On the screen

**Board & club** carries them: the league objective in the headline tile, then *What the board
asked for* — a row per objective with the ask, the reasoning under it, and its outcome once the
season has closed. `BoardView.Objectives` carries all of them, `BoardView.Expectation` and
`TargetPosition` the league one's own words and number.

## What is not modelled yet

Youth objectives (promised in [data-model.md](data-model.md) since the start), objectives you can
negotiate with the board or argue down, and a board that raises its demands after a good start.
They are in [roadmap.md](roadmap.md).
