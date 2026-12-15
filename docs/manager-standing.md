# The world's managers, read like you (plan, 2026-12-15)

Draft, nothing built. Agreed with the user on 2026-12-15, decisions in step 0.

## Where it stands (2026-12-15)

| Step | State |
|---|---|
| 1 One past | Built: `ManagerPast` (`CareerGame.Standing.cs`); your step-from and contract reads use `StatureOf` (biggest job, 10 below until a season is seen through). Golden check: identical readings before the stature switch; the switch moved your `StepFrom` 68→77 and board contract lengths +1 on most jobs in the Batumi save. |
| 2 Expected place | Built: `career_league_final.expected`, written with every final table. |
| 3 World readings | Built: `PastOf`, `ManagerCaseFor` (`CareerGame.ManagerPast.cs`); pre-career years count for fame only; former players read by peak; profile shows labels and "where known". |
| 4 Mockups | Not drawn. Screens were changed in place (list column, profile line); draw the artboards before any bigger change. |
| 5 Contest | Built: `CareerGame.Contest.cs` — `CandidatesFor`, `WouldTake`, `FillJob`; shortlist names real men; `HireFor` gone. |
| 6 National contracts | Built for the world's managers and for your end date (`career_job.contract_ends`); the decision runs at a campaign's close once the contract has run out (`NationalContractsDue`). **Not built:** your national contract card, stance messages and asking — `Contract.cs` holds one open contract and would need a kind throughout. |
| 7 Endings | Built: `CareerGame.Endings.cs` — fresh start (4/6/8 years by temper), outgrown, steps away; four-year rule gone; caps respected. |
| 8 Screens | List column *Known*; profile labels and where known; UI rebuilt. News for the new endings uses the vacancy reason only. |
| 9 The number | World managers: field gone from `WorldManager`, no drift, no sacking cost, no bump; column still written by `AddManager`. Yours: no season, idle or sacking moves; `Reputation.cs` and `career.reputation` still exist, unread by any decision, shown on the Jobs view. |
| 10 Calibration | `ManagerCalibrationRunTests` (env-gated) runs a save forward and reports. |
| 11 Batumi save | Not yet. |

## Why

Since 2026-12-10 a club or association hiring you mostly reads three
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

**Your own number is not gone either.** `career.reputation` (59 in the Dinamo Batumi save) is still
moved every season (`CareerGame.Reputation.cs`, `career_reputation`), and it is read by:
- `CaseFor`: `StepFrom`, the size of job a board reads you at, takes the higher of the number and
  the midpoint between the number and your biggest job;
- the contracts code, three times (below).

The plan therefore removes it for you as well as for the world (steps 1 and 9).

**Contracts** ([manager-contracts.md](manager-contracts.md)) were built on 2026-12-15 (commits
15ded84 to 7126509), steps 1–5 without wages, world managers included. Where they meet this plan:

| As built | What it means here |
|---|---|
| Your contract's length and terms read "you are bigger than the club" as `c.Reputation >= standing + 10` (and `+ 20`), three times in `CareerGame.Contract.cs` | Replaced in step 1 by *the biggest job your labels were earned in, against this club's size*. |
| World managers have contracts: `career_manager.contract_ends`. Length from `WorldContractSeasons`: 2 seasons, +1 at a club of standing 70+, +1 for a man 10 above the club (his number), ±1 for a season two places either side of expectation | The "10 above the club" term reads his number. In step 3 it reads his labels' biggest job instead. |
| World club contracts are looked at in each club's season-end work (`WorldContractsDue`): let go at three or more places below expectation, otherwise always renewed | That is where step 7's club endings go. Today a world club manager who doesn't fail is renewed forever: no fresh start, no outgrowing, no stepping away. |
| National managers have no contract (`contract_ends` is null). They end through `RenewNationalManagers` at a campaign's close, and the contracts doc says national jobs need nothing new | Overridden by the user: step 6 gives every national manager, you included, the club contract, with small tweaks. |
| Approaches come to you with no permission step. Your board can hold you to your contract only on a knife-edge (`ReleaseRefused`): the drop fight or a race it wants, after a third of the season, never in the last six months | Step 5 uses the same rule for a world manager in work. His club holds him only on the same knife-edge. There's no compensation, because there are no wages. |
| New spell endings: `expired` for you, "Contract not renewed" for world men, and relegation (a clause, for you) | Step 1's history keeps every ending. An expiry is neutral, not a sacking. |

**Rules that stay throughout:**
- a qualified side keeps its manager until its finals are over (`WaitingForFinals`);
- nobody is sacked during a finals tournament (`InATournament`);
- sackings and non-renewals for real failures work as they do now;
- every outcome follows from the club or country and the man, never a dice roll.

---

## Step 0 — Decisions

Decided by the user on 2026-12-15:

1. **The past before the career is 2–3 seasons at most.** A manager in a job on the first day has
   been there for no more than three seasons. This also caps `CreateManagers` and
   `AppointedBeforeTheCareer`, which today go back up to four years. His record covers only those
   seasons:
   - **2025/26 is real.** It's read from the country file's `before` (the final table and cup
     winners) and the club competitions' `past_winners`, the same real past the career's first
     editions already use.
   - **Earlier seasons in his spell**, at most two more, have no real table in the data. They read
     as *as expected*: a line in his record with no credit, no blame and no label.
2. **Coming back is his own decision, from factors.** A good manager may refuse a weak club, but he
   may not. It depends on:
   - **his success:** the bigger the jobs his labels were earned in, the further a job has to be
     below them before he refuses;
   - **his age:** an older man cares less about size;
   - **home:** an older man leans towards jobs in his own country, his country's national team
     most of all, and will take one well below his level there;
   - **how long he's been out:** the longer, the less choosy, at a pace set by his drive.

   There's no rule of "at least as big as his last job". The same answer applies to any man out of
   work, not only one back from a break. It is part of step 5, *his answer*.
3. **No separate break for you.** For you, stepping away and resigning are the same thing: the job
   ends and you're free. Resigning already costs you nothing. If you then switch off *looking for a
   national job* on the Jobs screen, that is a break: no country calls you until you switch it
   back on. *Stepping away* exists only for the world's managers, who have no switch.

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
- How a spell ended takes every value either kind of spell uses: `sacked`, `resigned`, `not renewed`,
  `left`, `retired`, and the contracts' `expired`, `bought out` and `relegation`. Labels read them:
  a run of sackings hurts, an expiry is neutral, being bought out counts in his favour.
- One reading, *the biggest job your labels were earned in*, replaces your number where it is
  still read:
  - `CaseFor`'s `StepFrom` becomes that biggest job, raised by fame where the job is, so a famous
    name is read a little above what he has managed;
  - `CareerGame.Contract.cs`'s three "bigger than the club" tests (`c.Reputation >= standing + 10`,
    and `+ 20`) compare it with the club's size.

  The tests compare contract lengths and job verdicts before and after. They may move a little
  where the number and the record disagreed; each difference is reported, not hidden.
- `HistoryOfYou(c, asOf)` builds it from `career_job`, `career_season`, `career_division_move`,
  your cups and ties, and your country's `career_nation_ask`.
- `FameOf`, `LabelsOf`, `RecordOf` and `CaseFor` take a `ManagerHistory` instead of `Row c`.
- Memoize per game day, as today.

**Tests**
- A golden test: on a fixture career, `WhereKnown`, `LabelsOf`, `RecordOf` and `CaseFor` come out
  identical before and after.
- The same comparison run once against a copy of the Dinamo Batumi save.
- The existing `JobMarketTests` and `NationalJobTests` pass unchanged.

**Done when** the readings are identical, nothing else in the engine reads your tables for
standing, and nothing reads `c.Reputation` for a decision.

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
- Spells from before the career are at most three seasons (step 0, decision 1):
  - 2025/26 is read from the real `before` table, cup winners and `past_winners`;
  - earlier seasons read as *as expected*;
  - they give fame in the club's country for the seasons served.
  - `CreateManagers` and `AppointedBeforeTheCareer` start no spell more than three seasons before
    the career. An existing save's longer spells are read from three seasons back.
- Former players (`player_id` set, no spells): fame where he played, scaled by his peak, and a
  *former international* or *former player* label sized by the level he played at.
- `ManagerCaseFor(id)` produces the `ManagerCase` that `JobCase.Weigh` takes.
- `WorldContractSeasons` reads his labels' biggest job against the club's size, instead of his
  number "10 above the club".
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
5. **Your national contract:** the contract card for a national job, and the association's offer
   (step 6). Only if it differs from the club card; otherwise no artboard.

**Done when** the user approves the artboards.

---

## Step 5 — One contest per job

**Goal.** Every open job, club or country, is won by the best candidate on one reading, you
included.

**Changes**
- **Candidates** for an open job, read on the day it is decided:
  - men in work a step below whose record says they are doing better than their job, unless their
    club holds them to their contract. It does so on the same knife-edge it would hold you on
    (`ReleaseRefused`: a drop fight or a race it wants, after a third of the season, never in the
    contract's last six months). There's no compensation, because there are no wages;
  - men out of work in countries where the job's country has at least heard of them;
  - you, if you applied or the board is watching you.
- **The board's choice:** each candidate is scored with `JobCase.Weigh`, and the best is offered
  the job.
- **His answer**, from factors (step 0, decision 2), the same for a man in work and one out of it:
  - a job bigger than the biggest job his labels were earned in, he takes;
  - a smaller one, he takes if it isn't too far below. How far is too far shrinks with:
    - **success:** a man with big labels refuses more;
    - **age:** an older man cares less;
    - **home:** an older man takes a job in his own country well below his level, and his own
      national team most readily of all;
    - **months out of work:** at a pace set by his drive;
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
- A 64-year-old with big labels refuses a small foreign club but takes his own country's national
  team, or a club at home, well below his level.
- A job you apply for compares you with the same men the shortlist shows.
- The existing job market tests are updated to read rivals as real men.

**Done when** no hiring decision reads `reputation`, and the shortlist names real men.

---

## Step 6 — National contracts, the same as clubs

Decided by the user on 2026-12-15. This overrides [manager-contracts.md](manager-contracts.md)'s
"a national job already works this way and needs nothing new".

**Goal.** A national contract is the club contract: the same code, the same length reading, the
same stance and the same flows. It differs only where a country isn't a club, and the list of
differences is kept short.

**The same as a club**
- **Length in seasons**, read by the same factors. The world's managers use `WorldContractSeasons`
  (one to four). You get the board-length table and can answer with your own length (one to five).
- **Your contract:** a `career_manager_contract` row, the contract card, the stance (offer, wait,
  let it run) told only when it changes, asking for a new contract, and the job terms when an
  association offers you the job.
- **The world's managers:** `career_manager.contract_ends`. Today it's null for countries. It's
  looked at when it runs out, renewed or not, with step 7's endings.
- **Failure mid-contract** ends a spell only through a sacking, past the association's patience, as
  at a club. Today's "not renewed at half its patience" becomes what it is at a club: the
  association letting the contract run out. It ends at the contract's end, not at the first
  campaign that falls short.

**The small tweaks**
1. **When it ends.** The date is worked out as a club's, in seasons, and then moved to the next day
   an association decides anything: the day after the next campaign (qualifying or finals) closes
   on or after that date. A national manager doesn't leave in the middle of a campaign.
2. **Not before finals.** An end that falls between a side qualifying and its finals moves to after
   the finals (`WaitingForFinals`).
3. **Who decides.** The association, from `NationConfidence`, the same 0–100 scale as a board's
   confidence. So the stance lines carry over unchanged.
4. **Not carried over** from clubs, because a country has nothing to hang them on:
   - **the relegation clause:** there's no drop;
   - **being held on a knife-edge:** a national job is held beside a club one, so a club approach
     doesn't take you from your country;
   - **the crowd and league-form leans in `ContractLean`:** a country's lean reads its last
     campaigns instead.

**Code**
- `NationalContractsDue` replaces `RenewNationalManagers`, and calls the same renew-or-not decision
  as `WorldContractsDue`.
- The contract code takes a kind, `club` or `nation`, where it reads confidence, the season's end
  and the leans.
- **Old saves:** a contract from the spell's start, as world club contracts were given one,
  with tweaks 1 and 2 applied.

**Tests**
- A national contract of two seasons signed in August 2027 is due in summer 2029. It ends the day
  after the next campaign closes after that.
- A side qualified for finals keeps a contract that would have ended before them, until the
  finals are over.
- Your national job shows a contract end on the card, and the association's offer comes as a
  stance message, with the same lines as a club board's.
- A club approach while you hold a country doesn't ask your association anything.

**Done when** no national manager is without a contract, and `RenewNationalManagers` is gone.

---

## Step 7 — How a spell ends

**Goal.** Long spells end for reasons that differ by country and man, not all at once.

All three endings are decided where a spell reaches an end:
- **a country:** `NationalContractsDue` (step 6), when his contract runs out, at the close of a
  campaign.
- **a world club:** `WorldContractsDue`, when his contract runs out at his club's season end.
  Today it lets him go only at three or more places below expectation and otherwise renews him,
  forever. A fresh start becomes the club not renewing. Outgrown and steps away become the man
  not signing again, with "Left at the end of his contract" on his record.

**Changes**
- **Fresh start**, in `NationalContractsDue` and `WorldContractsDue`:
  - the spell has nothing in it: no finals reached, no campaign or season better than expected,
    no title, no promotion;
  - it has lasted longer than the association's or board's temper allows, 4, 6 or 8 years, from
    `Temper`, the value that already sets its patience.
- **Outgrown:** mostly step 5 seen from the other side, since a man doing better than his job is
  the first candidate for bigger ones. At a club, `WorldContractsDue` adds one thing: a man whose
  labels' biggest job is well above the club, at the end of his contract, doesn't sign again. He
  waits, free, for a bigger job.
- **Steps away:** at a campaign's or season's end. His age, the spell's length and his drive (the
  `Personality` reading `Stops` uses) decide it. He becomes free, "taking a break". He comes back
  when a job passes *his answer* in step 5. If none does, `Stops` retires him as today.
- **The four-year rule goes:** the `years >= NationTermYears` line in `NotRenewed`, and the
  `NationTermYears` constant.
- **Caps:** renewals respect `MostNationVacancies` and `MostVacancies`. Over the cap, the
  decision waits for the next campaign's end.

**Tests**
- A 7-year spell with nothing in it ends at a hasty association and not at a patient one.
- A world club manager whose contract runs out after a long spell with nothing in it is not
  renewed. One who finished above expectation is renewed.
- A spell with a finals run does not end as a fresh start.
- A 68-year-old with low drive steps away. A 50-year-old with high drive does not.
- Thirty long spells closing on one day open no more than the cap.

**Done when** no contract decision has a tenure rule, and each of the three endings has a test.

---

## Step 8 — Screens and news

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

## Step 9 — The number goes

**Goal.** Nothing reads or writes `career_manager.reputation` or `career.reputation`.

**Changes**
- **Yours:**
  - the season's reputation change (`CareerGame.Reputation.cs`, `career_reputation`,
    `ReputationHistory`, `ReputationSoFar`) stops;
  - its screens show the record and labels instead;
  - "costs no reputation" in the job messages becomes what goes on your record.
- **The Jobs list's sort** (`jobs/common.ts`, `b.reputation - a.reputation`) sorts by the job's
  size, which is what that field already holds for a vacancy.
- `ManagersSummer` loses its summer drift. `ManagerLeaves` loses `SackedCost`. `Appoint` loses
  its standing bump.
- `CreateManagers`, `HireFor`'s new-man path and `PlayersIntoManagement` stop writing it.
- `WorldManager` drops the field. The column stays in the schema, unread, until a later cleanup
  drops it.
- Update [managers.md](managers.md) and [manager-market.md](manager-market.md) to describe the
  built system.

**Done when** a search for `Reputation` in the engine finds only a club's or a country's size.

---

## Step 10 — Calibration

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

## Step 11 — The Dinamo Batumi save

**Goal.** The 18 countries still open since 15 Nov 2031 are re-read under the new rules.

**Changes**
- Back up the save first.
- For each of the 18, run the new ending rules as of 15 Nov 2031:
  - a manager the rules would have kept gets his spell reopened and his vacancy removed, as the 8
    qualified sides did;
  - one the rules would still let go stays out.
- Report which went which way, and why.

**Done when** the save holds only the vacancies the new rules would have opened.
