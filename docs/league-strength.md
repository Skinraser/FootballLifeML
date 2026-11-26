# League and club strength

Status: 2026-11-26, CAF done. Player ratings come from the game data (NewLife), but whole
leagues can sit too high or too low against each other, and inside a thinly covered league the
clubs come out in an order that has nothing to do with their results (a club with one real player
rated 71 gets a squad of 70s). Both are corrected in the world database, player by player, and
every change is in `edit_log` so it can be undone and so `EstimatedRatings.Rerate` leaves the
players alone when additions are accepted.

## A league against the world (origin `league strength`)

The yardstick is **Opta's Power Rankings for leagues** (`data/strength/opta-leagues-2026-11-26.json`,
from `dataviz.theanalyst.com/opta-power-rankings/league-meta.json`): every top league's average
team rating on one worldwide scale, built from real results including continental and world cups.

1. A league's strength in the database is the mean, over its clubs, of each club's best 16 players'
   level (`tools/strength/fit.py`).
2. That is fitted against Opta on the leagues **outside** the confederation being calibrated
   (101 leagues for CAF): `mean16 = 37.42 + 0.467 × opta`, typical miss ±1.6. UEFA, AFC, CONMEBOL
   and CONCACAF each sit within about a point of that line; CAF sat 2.6 below it.
3. The confederation's own cup results move a league's Opta number half way towards the one its
   5-year association ranking implies (`opta ≈ 62.4 + 2.0 × ln(1 + points)` within CAF), only for
   leagues with points: no points says nothing about a league's level. That is what lifts DR Congo
   and Sudan, whose clubs go further in CAF's cups than Opta's number for their league suggests.
4. The target is the fit at that number (`data/strength/caf-league-targets.json`, `t1`). Every player
   of every club of the country's structure leagues, lower divisions included, moves by the rounded
   difference (`tools/strength/shift_leagues.py`): all 25 abilities by the same amount, clamped to
   40–99, the level recomputed as `PlayerLevel` does. A country's divisions keep their gaps.

Leagues Opta doesn't rate were placed by hand: Namibia 62.0, Rwanda 63.0, South Sudan 57.0.

## A club inside its league (origin `club strength`)

For leagues whose squads are mostly generated (the CAF leagues restored in November 2026):

1. Each club's place in the last four seasons (`data/strength/caf-history/`, the latest from the
   country file's `before`) as a fraction of the table, weighted 4-3-2-1 from the latest; a season the
   club wasn't in the top flight counts as last; a table of fewer than 8 clubs (Sudan's 2024
   mini-tournament) is skipped.
2. Target = the league's mean + 2.5 − 5 × that score: about five points from the best club to the
   worst, the spread of well-covered African leagues (Zambia 63–67, Tanzania 61.5–68).
3. Every player of the club moves by the rounded difference (`tools/strength/apply*.py`).
4. A club with 5 or more weighted points in CAF's club ranking is never lowered (Al-Hilal Omdurman,
   Stade Malien, Djoliba, AS Otôho, FC Nouadhibou): its continental record says more than a narrow
   spread would.

Done for Benin, Gabon, South Sudan, Namibia, Malawi, Sierra Leone, Sudan, Mali, Congo, Mauritania
and Gambia. Clubs still waiting in `data/additions/` get their players at the club's level when
they're accepted (`EstimatedRatings`), so they need nothing more.

## Undoing it

Snapshots in `snapshots/` beside the world database, taken just before each step:
`world-20261126-121059-before-caf-six-club-strength`, `world-20261126-121959-before-caf-league-strength`,
and the one named `before-caf-five-club-strength`. Or undo the `edit_log` rows by origin.

## Not done

The other confederations' leagues are only the yardstick here; they haven't been checked against it
the other way round (AFC sits about +1, CONCACAF about −1.2 on average).
