# Facilities that matter: a plan

Status: **plan, 2026-12-17. Nothing here is built.** Mockup: artboards 93–96 on the
"Squad and Tactics on a pad" canvas. Replaces the two money-moved ratings built on 2026-12-16
(docs/economy.md, "Facilities and the ground"); the ground's stands stay as they are.

Paths are relative to the solution folder. `Engine` = `FootballLifeModing.Engine`,
`UI` = `FootballLifeModing.Ui/career/app`.

## What is wrong today

- Only your club has facilities. The world's clubs are "where their standing puts them", so a
  giant and a village club train alike and nobody's facilities matter but yours.
- A facility is a rating moved by a money slider. The decision is a dial you leave at a number,
  not a choice, and nothing wears out.
- The effects are small and few: growth, training injuries, injury length and recovery, at your
  club only. Ageing, the academy, who wants to sign and who wants to work for you do not care.

## The design

### 1. Every club keeps facilities

Three facilities, each a **level from 1 to 10**, for every club in the world:

| Facility | Stands for |
|---|---|
| Training ground | pitches, gym, analysis, the building the first team works in |
| Medical centre | physios' rooms, scans, rehabilitation, sports science |
| Youth facilities | the academy's own pitches, school and boarding |

The ground is not a level: it is seats, built as now (`career_ground`).

**At career start** each club's levels are read from what it is, not drawn: its standing
(`ClubStandings`), its league's wealth (average income, as takeovers read it) and its balance.
The world's median club sits at level 4; a top-five club of Europe's richest leagues at 8–9;
a part-time club at 1–2. Nothing is random: two clubs alike start alike.

**Each summer, before the budgets** (`SeasonTurn`, beside `Takeovers`), every club in a
turning country is read once:
- *Wear.* Each level costs upkeep, a growing share of running costs (level 1 almost nothing,
  level 10 about 6% of a season's running costs). A club that ends the season in debt, or whose
  owner is an asset-stripper, pays half and a level wears away when it has gone two seasons so.
- *Investment, the world's clubs.* A club whose books are healthy (two seasons of profit, bank
  above a season of wages) raises the facility furthest below what its standing would carry, one
  level, paid from the bank. An investor takeover raises one more the summer it lands.
- *Yours* move only by what you ask for (below) and by wear.

So the world's levels drift with the world's money: a rising club builds, a falling one wears.

### 2. Levels are built, with the board's say

From Club → Facilities, A on a row asks the board for **the next level**, as for the ground:
- **Cost** grows with the level and the club's going rate (level 4→5 at a mid-table Bundesliga
  club about €6m; 8→9 about €25m), paid month by month while it is built.
- **Time**: three months for levels up to 5, six to 6–8, a year for 9–10. One project at a time
  across the three facilities and the ground.
- **Upkeep** rises with the new level, every season after, in running costs.
- **The board answers** from the same facts as the ground: the bank after paying, its confidence
  in you, its character (a careful board, a board that develops its own and wants youth
  facilities first), how far the level would sit above the league's, and the owner's kind.
  A no says why in its own words; a refusal holds for six weeks.

There is no money slider any more. What was put in on the old dial is refunded as nothing was
paid yet; the old rating maps to a level (rating − standing → levels above the start).

### 3. What each level does

Effects are measured against **the world's average level of that facility** (recomputed each
summer), so the world's calibrated growth, injuries and ageing stay where they are; what changes
is the gap between a club that built and one that did not. Ten levels span about the following
(worst to best):

| Facility | Mechanic | Hook | Range |
|---|---|---|---|
| Training ground | growth of players 23 and under | `People.cs` growth factor (`ground`), `WorldGrowth.cs` the same | −8% … +10% |
| | growth of older players | same | −3% … +4% |
| | training injuries at a heavy week | `Training.cs` `InjuryChance` | +15% … −20% (heavy only) |
| | touch and reading age slower | `Ageing.Pace` divisor, Touch/Reading kinds | −5% … +8% slower |
| Medical centre | injury length | `Matches.cs` and `Training.cs` `Treated` | +10% … −20% |
| | another injury soon after coming back | `Matches.cs` injury roll, 30 days after return | +30% … −40% |
| | fitness won back between matches | `Matches.cs` `Recovery` | −3% … +5% |
| | pace and strength age slower after 30 | `Ageing.Pace` divisor, Pace/Strength kinds | −5% … +10% slower |
| Youth facilities | how high the academy can go | `Intake.Move` target capped at `standing + (level − avg) × 3` | caps the academy |
| | the intake's best prospects | `Intake` draws, through the academy rating as now | via the cap |

**Who wants to come.** A club's facilities against the player's current club's count in
`Wishes.MoveScore`: ±0.25 for every two levels of difference in the training ground, more for an
ambitious man under 26, nothing for a veteran. A staff candidate (`CareerGame.Staff` `Hire`)
weighs the facility of his trade: a physio the medical centre, a coach the training ground, the
head of youth the youth facilities; below his level he asks more pay or turns you down.

**The world plays too.** Every effect above holds for every club through the world's own growth
and injuries (`WorldGrowth.cs`, the world's match injuries), so a club with a top training ground
really does develop its young players faster, and the market reads it.

### 4. The screen (mockup 93–96)

Club → Facilities stays, laid out as now:
- **The list:** three facilities and the ground. Each row: the level as ten pips, the league's
  average marked, the works if any.
- **The facility in full (right):** level, league average, world average; what it does to your
  players now in plain words and figures; the next level's cost, time and upkeep.
- **Under the list:** your league's clubs and their levels of the facility in focus, yours
  marked, so you see who you are up against.
- **A:** the popup asking for the next level, with the board's answer on the spot.
- **Other clubs' pages:** their three levels in the club-past popup's Records part.

## Schema

- `career_facility` becomes `(club_id, kind, level, worn INTEGER, building_to INTEGER, starts,
  opens, cost, paid, monthly, refused)`, one row per club and kind, filled at career start.
  `kind`: training, medical, youth. Old saves: filled on open from the start rule; your old
  rating maps to a level.
- `career_ground` unchanged.
- No new column on `player` or `club`.

## Calibration

- A ten-season world run: the world's average growth, average injuries per club-season and
  average retirement age must stay within 2% of today's.
- The world's level spread after ten seasons: the median stays at 4 ± 0.5; the top 50 clubs
  between 7 and 10; nobody below 1.
- A top-level-9 club's under-21s gain about 10% more ability over three seasons than a level-4
  club's with the same coach, minutes and potential.
- Signings: the home share (60–70%) must not move.

## Build order

1. Levels for every club, the start rule, wear and world investment (no effects yet); the page
   reads levels. Check the spread on a ten-season run.
2. The effects on growth, injuries, recovery and ageing, world and yours, against the world
   average. Calibrate.
3. Youth facilities' cap on the academy.
4. Asking the board for a level; the popup.
5. Facilities in `MoveScore` and in staff hiring.
6. Other clubs' levels in the club-past popup.

## Open questions

1. Should a level also be lost when an asset-stripper sells the club, not only by wear?
2. Should you be able to ask for a level *down* (selling the training complex for money)? Not
   proposed: it is the kind of extra decision the game keeps small.
