# The manager market

How a manager leaves one club for another: the jobs that fall open around the world, asking for
one, being asked, resigning, and being sacked. Engine: `CareerGame.Jobs.cs`; screen: `/jobs`.

## There are no other managers

The database holds nations, competitions, clubs and players — nobody else. There is no table of
managers and no real-world manager data behind one, so the market does not model other men losing
and finding jobs. A vacancy here is simply **a club between managers**, which is all the career
needs to know about it, and a job nobody takes is filled by somebody unnamed when its month is up.
Inventing a few thousand fictional managers to stand behind those jobs would be a lot of made-up
people in a database that otherwise holds real ones, so it isn't done.

## How big a job is, and how big you are

Both are read on the same 0–100 scale.

- **A club's standing** is the strength of its best eleven (`career_strength`, the average level
  of its eleven best players) read straight onto that scale: `(strength − 55) / 30 × 100`, clamped.
  It used to be a percentile over every club in the world, which put the Premier League at 97–100
  and the Championship at 84–99 and left the whole ladder in the last three points; the change, and
  what it did not change, is in [reputation.md](reputation.md).
- **Your reputation** is `career.reputation`: it starts at 40 and moves at the end of each season
  by what that season was worth, plus what being sacked, walking out and a year without a job cost
  you. [reputation.md](reputation.md) is the whole of it; [objectives.md](objectives.md) is what
  the board asks of you along the way.

A club will consider you if its standing is within your **reach**, which is 20 above your
reputation and widens by up to 18 more for a manager whose board is delighted with him and whose
reputation is climbing (`ReachFor`). Anything higher is out of reach until you have earned it; the
screen says so, and says what widens it, rather than letting you apply.

## Jobs falling open

On the first of each month every league of the world is looked at. A club that has played at least
six matches and sits **four or more places below** where its own squad says it should be is in
trouble, and the further behind it is the likelier it is to part with its manager — four places
behind is a bad run, ten is a crisis. The expected finishing order comes from the strengths the
season already stored, not from reading every squad again: this runs over hundreds of leagues every
month, and loading those squads would cost a season minutes.

At most 60 jobs are open at once. A vacancy stays open for 28 days, after which the club has
appointed somebody and it is gone.

Your own club is never put on the market under you. It becomes a vacancy the moment you leave it,
whether you resigned, were sacked, or walked out for somebody else.

## Asking, and being asked

- **Applying** (`career_job_offer.kind = 'application'`) puts your name in. The club answers within
  a week. Whether it says yes turns mostly on the gap between you and the job, helped a little by a
  board that is pleased with you and hurt a little by being out of work. A yes turns the row into an
  offer; a no closes it.
- **Being approached** (`kind = 'approach'`) is a club asking you first, up to three quarters of
  your reach above you — so a club bigger than your own number will gamble on a manager on the way
  up. One club at a time: nobody talks to a manager who is already talking. A manager out of work
  is approached far more often than one in a job — being available is most of it.
- An offer sits on the table for 14 days. The career **stops** on the day one arrives, the way it
  stops for a contract running out, so it is never missed in the middle of a long simulation.

Taking a job moves you the same day: the career's club and league change, the board's confidence
starts again at its opening value, the lineup is picked afresh from your new squad, every other
conversation ends, the new board says what it wants of you — read off the table as it stands that
day, not off the season it opened ([objectives.md](objectives.md)) — and the club you left goes on
the market. The new club's league gets the
contracts and the budgets that until then only your own league had.

## Leaving with nowhere to go

Resigning, and being sacked, both leave you **between jobs** — `career.unemployed_since` is set.
There is no separate unemployed mode: `career.club_id` goes on naming the club you were last at, so
the career can still say whose manager you were. It is a name and nothing more. `MyClub(c)` is the
club that is actually yours, and it is null between jobs; `AtWork(c)` is the same club for the work
that cannot be done without one, and it throws instead of returning null. Everything that reads or
runs a club of yours goes through one of the two, never through `ClubId` — that field is the last
club, which is not the same question.

While you are between jobs:

- No match is yours. Your old club's matches are played for it like any other club's, the career
  never stops on one, no fixture is marked `yours`, and no row of a table is either. Its cup ties
  are drawn and played by the world rather than waiting for you.
- No club screen has anything of yours on it. The squad, the XI, training, the staff, the transfers,
  the loans, the bids, the board and the books all answer with nothing (`null`, or an empty list),
  and the shell drops those sections from the top bar rather than offering empty screens. Asking for
  a club **by id** still works — `SquadList(clubId)`, `FinanceHistory(clubId)` — because looking at
  another club was never the same as running one.
- Nothing can be done to a club. Picking a side, training it, hiring and sacking staff, signing,
  releasing, renewing, lending, borrowing, recalling, taking a bid, playing a match in FL26: each
  one asks `AtWork` and refuses.
- The screens that are about watching football are untouched: the calendar, the fixtures of the
  league, its table, the World screen, and the Competition screen, which goes on showing the
  competitions your last club is in and the rest of the country's football beside them. Nothing
  there claims to be yours.
- Your season is not written up — there is no season of yours to write.
- The world plays on, and clubs with jobs open come to you. Your old club takes part in the world's
  transfer market like any other, and nobody bids for "your" players, because you have none.

The board sacks you when its confidence has fallen below the warning mark, your season has had at
least eight matches to say something, and the dice fall against you — the lower the confidence, the
likelier each Monday is.

**Unless you have lifted them.** A manager who took the club over part-way through a season is
judged against the season he walked into, not against the number the board named in August for a
club that was somewhere else at the time. If it stands higher in the table than it did on the day
his spell began (`AboveWhereYouFoundThem`), the run the board has been grumbling about has still
carried the club forward, and nobody is sacked for that. A manager who was there from the first
match day inherited nothing, so nothing here protects him. What the board asks of a mid-season
appointment in the first place is re-based the same way, on the same day
([objectives.md](objectives.md)).

Being sacked costs you six reputation the day it happens, walking out of a job whose board had
already lost patience costs three, and a season with no club of yours in it at all costs three
more ([reputation.md](reputation.md)).

## A record is a spell's, not a club's

`career_job` keeps every spell: the club, the day it started, the day it ended and how it ended.
A manager's played/won/drawn/lost is the sum over his spells, so the matches a club played before he
arrived or after he left are not his. A spell counts matches **after** the day it started: the day's
football is played before you walk in, which is also what stops the two spells of a same-day move
from both claiming that day's match.

## Managing a country

A national job is held **beside** a club one, not instead of it. That is the one liberty the
model takes — most managers do one or the other — and it is taken because it keeps a country out
of the club season's way entirely: `career.nation_club_id` names the country, `career.club_id`
goes on naming the club, and nothing in the league engine has to learn that a career might have no
league. A manager with no club and a country simply manages the country.

A country is a job on the same market, with the same reach rule. Its standing is where its ranking
points place it among the countries of the world. One falls open when it has lost two or more of
its last five to sides the ranking had it beating — which is also what the association judges you
on, after five matches of your own.

What you do with a country counts toward your reputation, at half the weight of a club season:
each campaign is written up the day it ends, and an association sacking costs 3 where a club's
costs 6 ([reputation.md](reputation.md), "A country's campaigns").

### Its matches are yours

A country's football lives in two places, and both are the country's:

- **Friendlies** are arranged per window in `career_international`. The world leaves yours alone
  and the career stops on them; you play them with `SimulateInternational` or by entering the score.
- **Qualifiers and tournaments** are continental competitions like the Champions League, kept in
  `career_cont_match`. Yours are mirrored into `fixture` by the same `ScheduleYourNights` that
  gives you your club's European nights, so they arrive as ordinary matches of yours and everything
  — the calendar, simulating, entering an FL26 score, the report — works on them unchanged.

Anything that reads a country's history reads both tables (`CountryMatches`). Reading only the
friendlies, which an early version did, leaves a national manager with an empty record, an empty
fixture list, and no country ever falling open — every one of those was real until both were read.

The squad is yours to name while a window is open, up to 23 of the eligible players, and it is
fixed once the country has played in that window. Name nobody and the selectors pick for you.

### On the screens, the way the club is (2026-11-28)

The country is shown the way the club is, not on a page of its own under the World tab. Holding
both jobs, the row under the top bar carries a **club / country switch** on the Team and Season
tabs (`CareerState.side`, remembered between sessions); holding only the country, the screens show
it without asking. With the country on show:

- the top bar names it, with its flag, and its next match;
- **Team** mirrors the club's where a country has the same thing: **Squad** (the call-ups as a
  list — club, caps, goals and ratings for the country, fitness and form; no wages, contracts or
  selling) and **Tactics** (its own shape, XI and instructions, kept in `career_nation_tactics` and
  `career_nation_lineup`, which its matches — simulated or watched — are played with), plus
  **Call-ups**, where the squad is named. Staff, the academy, development and the dressing room
  stay the club's. Between windows the squad is the side the selectors would pick today, so the XI
  can be set before the squad is named; a player who is not called up is replaced by the best left;
- **Fixtures** and **Calendar** read its qualifiers, tournament games and friendlies
  (`CareerGame.NationFixtures`), July to June whatever your league's season is;
- **Competition** opens on its first competition, and lists all of them in the row.

The Competition row lists **every competition of the team on show** — the club's league, its
domestic cups and its continental ones — and opens a continental one at `/competition/continental`,
the confederation screen kept inside the Season tab. The European nights used to be reachable only
from the World tab. A calendar-year league's season meets two continental editions (the one ending
in its spring, the one starting in its summer), and both are listed.

A country taken after a stage was drawn has that stage's remaining matches put on your list when
the job is taken (and, for older saves, when the career is opened) — before, the world played them
for you. Leaving a country hands its unplayed matches back to the world.

Every match of yours — club or country — keeps both team sheets in full (`player_match`), whatever
league it belongs to: the world's other matches keep only the lines where something happened
(docs/match-detail.md), which left a national match's report with seven of your starters and one
of the opponent's. Played through in a save (March 2029, South Africa): simulated and watched
matches both start the XI set on the country's Tactics screen, and an instruction changed during a
watched national match changes the country's instructions, not the club's.
