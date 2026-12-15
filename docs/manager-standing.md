# The world's managers, read like you (plan, 2026-12-15)

Draft, nothing built. Agreed in principle with the user on 2026-12-15. Step 0's questions are
still to decide.

## Why

Since 2026-12-10 you have had no reputation number. A club or association hiring reads three
things off the career's own history (`CareerGame.Standing.cs`, `CareerGame.JobCase.cs`):

- **what you have done**: your record, season by season, against what was asked;
- **where you are known**: country by country, from *unknown* to *well known*;
- **what you are known for**: labels such as *title winner* or *sacked by a country*.

The world's managers ([managers.md](managers.md), "The men themselves") still carry a 0–100
`career_manager.reputation`:
- hiring (`HireFor`, `MoveManagersUp`) compares those numbers;
- the shortlist you compete against (`CareerGame.Shortlist.cs`) invents its rivals.

On top of that, a spell can only end by the association's choice: a sacking, `NotRenewed`, or the
four-year rule. In the Dinamo Batumi save that rule ended 26 European countries' spells on one
day, 15 Nov 2031.

A country's own size (0–100 from its ranking, `NationReputations`) is not part of this plan. It
measures how big a job is, like a club's size, and stays.

**Rules that stay throughout:**
- a qualified side keeps its manager until its finals are over (`WaitingForFinals`);
- nobody is sacked during a finals tournament (`InATournament`);
- sackings and non-renewals for real failures work as they do now;
- every outcome follows from the club or country and the man, never a dice roll.

---

## Step 0 — Decisions

Answer before the step each question blocks:

1. **A made-up past?** (blocks step 3) Should a manager in a job on the career's first day get a
   short invented record before the career, a title or a promotion in proportion to his club's
   size? Or should he start known in his club's country, but with no labels?
2. **Coming back from a break.** (blocks step 6) Should a man who stepped away return only to jobs
   at least as big as his last one, or to any job that wants him?
3. **Your own break.** (blocks step 6) Should you be able to step away from a national job, or is
   resigning enough?

---

## Step 1 — One history behind the reading of you

**Goal.** The reading of you comes from a *history* object instead of your own tables, so that a
world manager's history can be read the same way later. Nothing you see changes.

**Changes**
- New `ManagerHistory` type in `CareerGame.Standing.cs`, holding:
  - **spells:** club or country, start, end, how it ended;
  - **league seasons:** club, season, league, position, what was expected, and whether he left
    before the end;
  - **cups and continental runs**, and **national campaigns**.
- `HistoryOfYou(c, asOf)` builds it from `career_job`, `career_season`, `career_division_move`,
  your cups and ties, and your country's `career_nation_ask`.
- `FameOf`, `LabelsOf`, `RecordOf` and `CaseFor` take a `ManagerHistory` instead of `Row c`.
- Memoize per game day, as today.

**Tests**
- A golden test: on a fixture career, `WhereKnown`, `LabelsOf`, `RecordOf` and `CaseFor` come out
  identical before and after.
- The same comparison run once against a copy of the Dinamo Batumi save.
- The existing `JobMarketTests` and `NationalJobTests` pass unchanged.

**Done when** the readings are identical and nothing else in the engine reads your tables for
standing.

---

## Step 2 — Keep each season's expected place

**Goal.** A world club's season can be judged against what was expected of it, after the season
is over. Today the expected place exists only for the season under way: `ClubRuns`, from
`career_strength`, which keeps one season per club.

**Changes**
- Add a column `expected INTEGER` to `career_league_final` in `SchemaSql.cs`. It's a migration; old
  rows stay null.
- Where a league's final table is written, also write each club's expected place, ranked from the
  same strengths `ClubRuns` uses.
- A reader treats null as *as expected*: neither credit nor blame.

**Tests**
- A season played to its end writes `expected` for every club.
- `ClubRuns` and the stored `expected` agree for the season just finished.

**Done when** every new final table carries its expected places.

---

## Step 3 — A world manager's history and readings

**Goal.** Every world manager has a record, a fame map and labels, built exactly the way yours are.

**Changes**
- `HistoryOfManager(id, asOf)` builds a `ManagerHistory` from:
  - `career_manager_spell`;
  - his club's `career_league_final` seasons inside each spell, with `expected`;
  - `Titles(club, from, to)` and `RunsOf(club, season)`;
  - his country's `career_nation_ask` closed inside the spell, the same rows `NationVerdicts` reads.
- Spells from before the career: fame in the club's country for the years served. Labels follow
  Step 0's answer to question 1.
- Former players (`player_id` set, no spells): fame where he played, scaled by his peak, and a
  *former international* or *former player* label sized by the level he played at.
- `ManagerCaseFor(id)` produces the `ManagerCase` that `JobCase.Weigh` takes.
- `ManagerProfile` swaps its own `KnownFor` tags for the shared labels and adds a *Where known*
  line.
- Memoize per game day. This is about 5,000 men, so measure: reading them all must fit inside one
  game day's budget.

**Tests**
- A manager who won the league gets *title winner*. A sacked one gets *sacked by …*.
- A former player with a peak of 88 is known where he played, and has no manager labels.
- A manager's readings and yours agree when given the same history.

**Done when** any manager's profile shows a record, where he's known and labels, with nothing read
from `reputation`.

---

## Step 4 — Mockups

**Goal.** Agree the screen changes before building them. They go on the Design canvas *Squad and
Tactics on a pad*, one 1920×1080 artboard per screen, drawn from `career.scss` and `app.scss`.

**Artboards**
1. **The shortlist:** real named rivals, each with his record line, labels and where he's known.
   Selecting one opens his profile.
2. **World › Managers:** the reputation column replaced by *Known* ("Well known in Spain").
3. **Manager profile:** shared labels and a *Where known* line.
4. **News:** "steps down", "takes a break", "has gone for a fresh start".

**Done when** the user approves the artboards.

---

## Step 5 — One contest per job

**Goal.** Every open job, club or country, is won by the best candidate on one reading, you
included.

**Changes**
- **Candidates** for an open job, read on the day it is decided:
  - men in work a step below whose record says they are doing better than their job;
  - men out of work in countries where the job's country has at least heard of them;
  - you, if you applied or the board is watching you.
- **The board's choice:** each candidate is scored with `JobCase.Weigh`, and the best is offered
  the job.
- **His answer:**
  - he accepts if the job is bigger than the biggest job his labels were earned in;
  - or if he has been out of work long enough to settle, which depends on his drive;
  - a man in a job a qualified side is waiting on (`WaitingForFinals`) is free to go, because
    leaving is his choice.
- **Nobody fits:** a man new to the game, as today.
- `Shortlist.cs` stops inventing rivals and shows the top three real candidates.
- `HireFor`, the standing half of `MoveManagersUp`, `HirePride`, `HireReachBelow` and
  `FirstJobPride` go.

**Tests**
- A man whose record is better than his club takes a bigger job when it opens. His own club opens
  in turn.
- A man out of work turns down a much smaller job at first, and takes it after months out.
- A job you apply for compares you with the same men the shortlist shows.
- The existing job market tests are updated to read rivals as real men.

**Done when** no hiring decision reads `reputation`, and the shortlist names real men.

---

## Step 6 — How a spell ends

**Goal.** Long spells end for reasons that differ by country and man, not all at once.

**Changes**
- **Fresh start**, in `RenewNationalManagers`, and at season end for clubs:
  - the spell has nothing in it: no finals reached, no campaign or season better than expected,
    no title, no promotion;
  - it has lasted longer than the association's or board's temper allows, 4, 6 or 8 years, from
    `Temper`, the value that already sets its patience.
- **Outgrown:** no new rule. It is step 5 seen from the other side, since a man doing better than
  his job is the first candidate for bigger ones. He moves only at a campaign's or season's end.
- **Steps away:** at a campaign's or season's end. His age, the spell's length and his drive (the
  `Personality` reading `Stops` uses) decide it. He becomes free, "taking a break", and comes back
  as Step 0's question 2 decides. If he never comes back, `Stops` retires him as today.
- **The four-year rule goes:** the `years >= NationTermYears` line in `NotRenewed`, and the
  `NationTermYears` constant.
- **Caps:** renewals respect `MostNationVacancies` and `MostVacancies`. Over the cap, the
  decision waits for the next campaign's end.
- **Your own break**, if Step 0 says yes: a "step away" choice beside *resign* on your national
  job.

**Tests**
- A 7-year spell with nothing in it ends at a hasty association and not at a patient one.
- A spell with a finals run does not end as a fresh start.
- A 68-year-old with low drive steps away. A 50-year-old with high drive does not.
- Thirty long spells closing on one day open no more than the cap.

**Done when** `NotRenewed` has no tenure rule, and each of the three endings has a test.

---

## Step 7 — Screens and news

**Goal.** Build the artboards approved in step 4.

**Changes**
- `managers.ts`: the *Name* column becomes *Known*. The API row carries the known words, not
  `reputation`.
- `manager-profile.ts`: shared labels and *Where known*.
- The shortlist on the Jobs screen: real rivals that open the profile.
- `ManagerNews`: new endings "steps down", "takes a break" and "fresh start". *A famous name
  retiring* means well known somewhere, not reputation ≥ 75.
- Rebuild the UI before restarting the app, since the app serves the prebuilt dist.

**Done when** the screens match the artboards in the running app.

---

## Step 8 — The number goes

**Goal.** Nothing reads or writes `career_manager.reputation`.

**Changes**
- `ManagersSummer` loses its summer drift. `ManagerLeaves` loses `SackedCost`. `Appoint` loses
  its standing bump.
- `CreateManagers`, `HireFor`'s new-man path and `PlayersIntoManagement` stop writing it.
- `WorldManager` drops the field. The column stays in the schema, unread, until a later cleanup
  drops it.
- Update [managers.md](managers.md) and [manager-market.md](manager-market.md) to describe the
  built system.

**Done when** a search for `Reputation` in the manager code finds only the country's size and
your own history.

---

## Step 9 — Calibration

**Goal.** The world's dugouts change at a realistic pace.

**Run** ten seasons from a fresh career, as a test like `TopLeaguesRunTests`, and check:

| Measure | Target |
|---|---|
| Average national spell | about 3–4 years |
| Average club spell | about 1.5–2.5 years |
| Endings | a spread across sacked, not renewed, fresh start, moved up, stepped away and retired; no one reason over half |
| National jobs opened on one day | never more than the cap, usually a handful |
| World average manager age | steady from season 2 on |

Tune temper years, drive thresholds and the settling time. Don't add size repairs.

**Done when** every target holds over the ten seasons.

---

## Step 10 — The Dinamo Batumi save

**Goal.** The 18 countries still open since 15 Nov 2031 are re-read under the new rules.

**Changes**
- Back up the save first.
- For each of the 18, run the new ending rules as of 15 Nov 2031:
  - a manager the rules would have kept gets his spell reopened and his vacancy removed, as the 8
    qualified sides did;
  - one the rules would still let go stays out.
- Report which went which way, and why.

**Done when** the save holds only the vacancies the new rules would have opened.
