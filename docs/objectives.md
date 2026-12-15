# What the board asks of you

Status: 2026-11-17. Code: `FootballLifeModing.Engine/CareerGame.Objectives.cs`,
`CareerGame.MidSeason.cs`. Schema 27.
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
| **A club you take over** | the day you walk in. `TakeTheClub` asks straight away rather than leaving it to whenever a screen is next opened, because what is asked is read off the table as it stands that day (below). |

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

## Walking into a season somebody else began

`CareerGame.MidSeason.cs`. A board that appoints a manager in January does not hand him the
ambitions it had in August. The season it opened with — a European place, a title — was written
for a club that was somewhere else at the time, and the fixtures that were going to deliver it
have been played. So **the league ask is re-based on the day you take the job**: it starts from
the place the club is actually in, moves towards what the squad deserves, and moves only as far as
the run-in can carry it.

- **Where you are** is the starting point: the table as the matches played up to that day left it
  (`StandingOn` — read straight off the fixtures, no carry and no groups, because its only use is
  to be compared with itself).
- **What the squad deserves** is still `Board.Expectation`, so a strong side that has
  underperformed is asked for more than a weak one that has not.
- **How far it can move** is the run-in: a place is worth about two matches (`MatchesAPlace`),
  which is the generous end of what a long unbeaten run does to a tight table. Arrive in September
  and that reach covers the whole table, so the ask is the squad's own and nothing is re-based in
  practice; arrive in April and it is two or three places either way.
- **Nothing beyond the arithmetic.** A club further ahead than every point still on the table can
  bring back (3 × the matches left) cannot be caught by winning the lot, so its place is not named.
  The clubs above play on too, which makes this a ceiling rather than a promise — but a ceiling is
  what was missing.

It moves **both ways**: a side flattering itself in 3rd with the tenth-best squad and four matches
left is asked for 5th, not asked to hold a place it has no business in.

> **Climb to 5th or better.** You took the job with the club 8th of 8 in the Test League and 6
> matches left, and the board reads your squad as the 1st strongest of them. That is as far up the
> table as the matches left can carry a side of this strength, and it is what you will be judged
> on.

The row also keeps a `reason` — *Asked on the day you took the job, with the club 8th of 8 and 6
matches left* — so a season you read back says why the ask was the one it was.

The ask the board writes on **1 July is untouched**: a season nobody has played has no table to
re-base from, so the squad's own deserts are the whole of it. The test is the spell, not the date
— if the club had played no league match on the day your spell at it began, you were given it
whole and nothing here runs, which is also what leaves a career begun before schema 27 the ask it
would always have had.

The same baseline decides the sacking. `SackCheck` asks `AboveWhereYouFoundThem` before it rolls:
a manager whose club stands higher than it did the day his spell began has done the job he was
given, however low the board's patience has fallen, and is not sacked for a run he inherited. A
manager who was there from the first match day inherited nothing, so there is no baseline and the
question answers itself with a no ([manager-market.md](manager-market.md)).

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

**A cup or European run is judged the day it ends**, not at the write-up: knocked out, or the
trophy lifted, and `JudgeLateObjectives` (every day) closes the objective that day, moves the board
by its weight and sends the board's word on it. `StillInCup` says a domestic run is going while the
club has a tie undecided, has won its last tie short of the final, or has not played yet (it comes in
at a later round). The write-up lists those already closed but does not move the board for them a
second time. (Until 2026-12-14 a cup was only judged at the write-up, so a DFB-Pokal lost in the
second round stayed open until May.)

On the day the season is written up, `JudgeObjectives` marks every row still open:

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

**A European run still going is not judged at the write-up.** A calendar-year league (Georgia,
the Nordics, the Americas) writes its season up in December, with the league phase still being
played and the knockouts in February. `StillInContinental` says a run is going while the club has a
match to play, a stage it has been entered into and not yet drawn, or the next stage has not been
drawn yet; it is over once the edition has a winner or a later stage is drawn without the club. The
write-up says the competition is still being played, and `JudgeLateObjectives` (every day) judges it
the day the run ends, with the same ±2 and a message from the board. A run marked missed early by
an older build is opened again and the 2 it cost given back. (Until 2026-11-28 Dinamo Batumi's
"reach the knockout phase play-offs" was missed on 2 December with two matchdays left.)

The league objective is what the write-up quotes and what moves the board's confidence. The cups
and Europe move confidence a little (±2 each) and are listed in the season summary.

Your **reputation** is a separate question and no longer turns on the objectives at all: a season
is worth what a season like it is worth, and beating what was asked is one term of that rather
than the whole of it. The trophies the objectives are about do count, at their own worth.
[reputation.md](reputation.md) is the whole of it.

## On the screen

**Club → Board** carries them: the league objective in the headline tile, then *What the board
asked for* — a row per objective with the ask, the reasoning under it, and its outcome once the
season has closed. `BoardView.Objectives` carries all of them, `BoardView.Expectation` and
`TargetPosition` the league one's own words and number.

## Weights, and the asks a board's character makes

Since 2026-12-13 ([board.md](board.md)) every row carries a **weight** (Must, Should, Would like)
that decides what meeting or missing it moves confidence by: 4, 2 or 1, in place of the flat ±2
every objective beyond the league used to be worth. A board's hidden character, read from the club,
decides the weights and adds asks of its own: young players' minutes, money from sales, home players'
minutes, finishing above the derby rival, and the wage bill. They are written and judged by the same
rule as everything on this page.

## What is not modelled yet

Asks that run over several seasons, and asks about how the side plays. Arguing an ask down, trading
for it, and the halfway review are built ([board.md](board.md), parts 2 and 4): each changes an ask the
way a league split does, superseding the row with the reason, so "written once, judged as written"
still holds for the row that is judged.
