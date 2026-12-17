# Continental competitions: plan

Status: draft, 2026-10-26. Companion to [career-mode-plan.md](career-mode-plan.md) (Phase 7) and
[data-model.md](data-model.md). The rules themselves, as they are run in 2026/27, are in one
reference per confederation:

| Confederation | Competitions | Ranking that sets the places | Ranking that seeds the draws | Reference |
|---|---|---|---|---|
| UEFA | Champions League, Europa League, Conference League, Super Cup | association coefficient, 5 seasons | club coefficient, 5 seasons | [continental/uefa.md](continental/uefa.md) |
| AFC | Champions League Elite, Champions League Two, Challenge League | association ranking per region, 8 seasons weighted | association rank + the association's own order | [continental/afc.md](continental/afc.md) |
| CAF | Champions League, Confederation Cup, Super Cup | association ranking, 5 seasons weighted | club ranking, 5 seasons weighted | [continental/caf.md](continental/caf.md) |
| CONCACAF | Champions Cup, Central American Cup, Caribbean Cup (+ Club Shield), Leagues Cup | none: places are fixed per league | club ranking (Elo, includes domestic matches) | [continental/concacaf.md](continental/concacaf.md) |
| CONMEBOL | Libertadores, Sudamericana, Recopa | none: places are fixed per country | club ranking, 10 years depreciated + history | [continental/conmebol.md](continental/conmebol.md) |

Every number in those files comes with its source. Anything not confirmed from an official
document is marked **verify**, as in the league structures.

## What has since been built

This page is the plan as it stood on 2026-10-26, kept for its research and its reasoning. Much of
it has been built, and **not under the names used below** — the plan's `ContinentalRecord`,
`RankingSeed`, `RankingSnapshot` and `IRankingSystem` were never written as such. What exists:

| The plan's piece | What was actually built |
|---|---|
| Ranking ledger, seed, snapshots, five formulas | `CareerGame.Coefficients.cs`: a body's file seeds the ranking with the seasons before the career, and every edition the career plays adds a column and pushes the oldest out (`LiveAssociation`, `PlayedEditions`, `EditionSeasons`) |
| Access lists and what a rank is worth | `CareerGame.Qualification.cs` — `AssociationPlaces`, `LiveOrder` — and `CareerGame.TablePlaces.cs` for the marks on a table |
| Competitions, stages, draws, ties | `CareerGame.Continental.cs`, over `career_cont_entry`, `career_cont_match`, `career_cont_drawn` and `career_cont_won` |
| Domestic cups (build order step 1) | **Built**: `CareerGame.Cups.cs` and `CareerGame.NationalCups.cs`, over `career_cup_entry`, `career_cup_tie` and `career_cup_won` |
| OFC | `data/structures/confederations/ofc/` exists, against "not requested yet" below |
| FIFA's club competitions | **Built 2026-11-24**: `CareerGame.WorldClubCups.cs`. The Club World Cup (every four years from 2029, June–July) and the Intercontinental Cup (every December) are drawn and played like a confederation's cups; their field is filled stage by stage, when each is drawn — the Intercontinental Cup's holders are the latest winners decided by then (every round is dated after the final it waits for, and in a career's first year, before anybody has been crowned, the confederation's best club stands in). The Club World Cup counts as FIFA does (**2026-12-09**, `window` on its holders): the winners of the four editions of each confederation's top cup completed in the four years before it (2029: Champions Leagues 2024/25 – 2027/28, Libertadores 2025 – 2028); a repeat winner's place, and the ranking places, go to the best clubs of FIFA's own ranking (`cwc-clubs` in `fifa/body.json`, method `fifa_cwc_club`): that top cup over the same four editions from the group or league stage on, 3 a win, 1 a draw (after extra time; a shoot-out is a draw) and 3 a round reached after it, UEFA with its coefficient's numbers on the Champions League alone (2, 1, 4 for the league phase, 5 for the round of 16, 1 a round after). Ties: the better single season, then the latest. Seasons before the career come from the ranking's table (one column per cup edition, counted from Wikipedia's results); seasons the career plays, from its matches. The Intercontinental Cup still ranks by points in all of a confederation's club competitions over the cycle. At most `country_cap` per country. Oceania's clubs are not played, so its place goes to New Zealand's champion |

The rules themselves are still data in `data/structures/confederations/`, as planned, and
[league-structures.md](league-structures.md) covers which table settles which place.

## Where the rules live (built 2026-10-26)

Each confederation and FIFA has a folder in `data/structures/confederations/`, next to the country
files: `body.json` for the body itself (its rankings, regions and the order of its competitions)
and one file per competition, named by its id (`uefa/ucl.json`). See
[continental-places.md](continental-places.md) §6. Each has its own entry at the top of the **Structures** list. The model is in
`FootballLifeModing.Domain/Structures/BodyStructure.cs`.

**Editing in the app** works like a country:
- The page edits a copy, which the API checks after every change. The check recounts every
  stage's incoming clubs.
- Revert reloads the file; X saves.
- Editors: the body itself (name, regions, what to verify), each ranking (formula, window, weights,
  numbers, order), each competition (basics, access-list rows, holders, extra places, member rules,
  notes), and each stage (format, draw and tiebreakers, clubs in and out, dates and notes).
- Stages, competitions and rankings can be added, removed and moved.
- Renaming an id carries over to every place, flow and holder in the body. A body's own id is fixed,
  because other bodies refer to it (`uefa/ucl`).

- **Rankings:** the formula, its numbers, and the **table as the body publishes it**: its columns
  (oldest season first, each with its weight) and a row per association, club or league with
  its values.
  - Totals are worked out from the values (cut or rounded as the formula says), and the order
    from the totals, with ties going to the better latest season.
  - The table is the career's seed, and the access list's ranks count down its order.
  - In the app, a ranking's Table tab shows it as published, with the places each rank gets in
    each competition. Every value can be edited.

  | Ranking | Columns | Rows | Source |
  |---|---|---|---|
  | UEFA associations (2026 ranking, sets 2027/28) | 2021/22 – 2025/26 | 55 | UEFA's own 2026 ranking (comp.uefa.com); the computed order matches the published one exactly |
  | UEFA clubs (2026 ranking, seeds 2026/27) | 2021/22 – 2025/26 | 415 | UEFA's own 2026 club ranking (comp.uefa.com, 3 Jul 2026). A club's total is at least 20% of its association's (147 clubs are on that floor); every total matches UEFA's |
  | AFC West / East (2025/26 ranking, sets 2027/28) | 2017, 2018, 2019, 2021, 2022, 2023/24 – 2025/26, weighted 0.3 – 1.0 | 25 / 22 | the AFC's official PDF; every total recomputes exactly |
  | CAF associations (sets 2026/27) | CL and CC per season, 2021/22 – 2025/26, weighted ×1 – ×5 | 54 (27 with points) | Wikipedia's CAF 5-year ranking |
  | CAF clubs | 2021/22 – 2025/26, weighted ×1 – ×5 | 79 | Wikipedia |
  | CONMEBOL clubs (15 Dec 2025) | Historical, Performance | 308 | es.wikipedia |
  | CONCACAF clubs / leagues (26 Oct 2026) | Rating | 193 / 15 | Hypercube, CONCACAF's ranking provider |
  | FIFA men's ranking (7 Oct 2026) | Points | 211 | inside.fifa.com, the official release; the next is due 18 Nov 2026 |
- **Competitions:** each with its access list (places by rank or by member, title holders, extra
  places such as the European Performance Spots, member rules such as Liechtenstein's) and its
  stages in order.
- **Stages:** each one's kind, size, ties (legs, away goals, extra time, penalties, neutral
  venue), groups, pots, draw rules, tiebreakers, dates, and where its winners, losers or places go.
  That can be another competition, or the next edition (a regional cup that qualifies for the
  Champions Cup).
- **The check adds up every stage:** places by rank or member, holders, extra places, and the clubs
  sent on by other stages must equal the stage's size. A stage whose size depends on the entries
  (AFC and CAF preliminary rounds with byes) is only checked not to overflow.
  - With all 55 UEFA associations in, the default access list balances exactly. Taking Russia's
    places away unbalances the three first qualifying rounds UEFA really had to rebalance
    (`BodyStructureTests`).
- **FIFA's file** holds the World Cup (2030, with 2026's places per confederation until FIFA
  announces them), the Club World Cup (2029), the Intercontinental Cup and the men's ranking.
  National teams aren't in the database yet, and the confederations' own national-team cups and
  World Cup qualifiers aren't set up.

## Goals

1. **The real rules, not an approximation.** Who qualifies, at which stage, how draws are seeded
   and restricted, how ties are decided, and how the rankings move. A season simulated in the
   career should produce entry lists and rankings a fan would recognise.
2. **Rankings that live.** Each ranking is recomputed from the career's own results, season after
   season, starting from the real published values. Countries rise and fall, and gain or lose
   places, through the same formulas the confederations use.
3. **Rules as data where they are tables, code where they are algorithms.** Access lists, slot
   tables, point tables, tiebreaker lists and calendars are data, so a rule change (they happen
   every cycle) is an edit, not a release. Swiss draws, rebalancing cascades and ranking formulas
   are code, with tests that reproduce the published 2026/27 results.
4. **Editable like everything else.** Rule sets, rankings and entry lists can be changed in the
   database (sandbox). An edit to a ranking is a logged edit like any other.

## The pieces

```
 domestic season ends ──► qualification ──► entry list ──► draws ──► fixtures ──► results
   (league tables,         (slot sources,     (access list,   (pots,     (calendar   │
    cups, play-offs)        fallbacks)         title holders,  bans,      windows)    │
                                               rebalancing)    brackets)              │
        ▲                                          ▲                                   │
        │                                          │                                   ▼
        └──────────── places per association ◄── rankings ◄── ranking ledger ◄────────┘
```

### 1. Ranking ledger

Every ranking is computed from one ledger of **what each club did in each continental edition**,
plus the seed history from before the career:

- **`ContinentalRecord`**: `ClubId, AssociationId, EditionId, Season, Phase reached, Matches
  (W/D/L split by phase: preliminary / main), Bonuses earned, Eliminated in`. Written as each tie or
  phase ends, so a ranking is always "as of today", like the live tables the confederations publish.
- **`RankingSeed`**: the real values for the seasons before the career, imported once from the
  references: per association and season (UEFA, AFC, CAF), per club and season (UEFA, CAF), the
  CONMEBOL historical coefficient and performance block, and the CONCACAF Elo ratings.
- **`RankingSnapshot`**: a frozen ranking on the date a confederation fixes it (UEFA at the end
  of the season, AFC at the end of the season, CAF after the finals, CONMEBOL in mid-December,
  CONCACAF before each draw). Places and seeds are always read from a snapshot, never from the
  live table, so a match played after the cut-off can't change a draw.

The five formulas are one `IRankingSystem` each (see the references for the exact rules):

| | Window | Season weights | Per association | Per club |
|---|---|---|---|---|
| UEFA | 5 seasons | equal | points ÷ clubs entered, truncated to 3 decimals | sum of 5 seasons, at least 20% of the association's coefficient |
| AFC | 8 seasons | 1.0, 0.9 … 0.3 | sum of preliminary points + average of main-stage points, per region | none (single-season table only) |
| CAF | 5 seasons | 5, 4, 3, 2, 1 | sum of all its clubs' stage points | same stage points per club |
| CONMEBOL | 10 editions + history | 100%, 90% … 10% | none | performance + historical coefficient + domestic champion bonus |
| CONCACAF | running Elo | none | league rating (information only) | Elo; continental, regional and domestic matches all count |

- **CONCACAF's ranking is updated by domestic league matches too** (weight 2.5), so every
  first-division match in CONCACAF updates two ratings. It is a cheap update, done in the day loop.
- **CONMEBOL's seed has no per-year breakdown.** The published ranking gives only a historical
  part and a performance part. The performance part is seeded as one opening balance that loses a
  tenth of its value each year and is gone after ten, alongside the real per-year items the career
  adds. **verify** whether per-club per-year data can be found instead.
- **Tests reproduce the published tables:** UEFA 2025 and 2026 association rankings from their
  per-season values, AFC 2025/26 (the KSA total, 132.545, is already checked by hand), the CAF
  2026/27 association and club rankings, and the CONMEBOL top 30.

### 2. Qualification: slot sources

**Built 2026-11-18**, in a different shape from the sketch below: see
[continental-places.md](continental-places.md).

A place in an access list says *what* a country gets ("rank 6: N3 → UCL Q3 league path"). How a
country fills "N3" or "cup winner" is the country's own business, and very different around the
world: Apertura/Clausura champions, aggregate tables, cup winners and runners-up, league cups,
European play-offs (Belgium, Netherlands), Chile's Libertadores play-off, MLS's Supporters' Shield,
the Leagues Cup. So each country's structure file gets a **`continental`** section: an ordered
list of **slot sources** with fallbacks.

```jsonc
"continental": {
  "confederation": "UEFA",
  "sources": {
    "CH":  { "from": "league", "league": "eng-1", "place": 1 },
    "N2":  { "from": "league", "league": "eng-1", "place": 2 },
    "CW":  { "from": "cup", "cup": "eng-fa-cup", "result": "winner",
             "if_qualified": "next_league_place" },
    "N6":  { "from": "cup", "cup": "eng-league-cup", "result": "winner",
             "if_qualified": "next_league_place" }
  },
  "verify": []
}
```

- **Kinds of source:** league place (a single table, a split-season champion, an aggregate table),
  cup winner or runner-up, play-off winner, another competition's result (Leagues Cup, Central
  American Cup), "best not yet qualified".
- **One cascade for every country:** when a source names a club that already has a higher place,
  the fallback runs, in the order the confederation says (UEFA: the next club in the league table
  moves up a stage, and the next one fills the lowest slot; CONMEBOL: "best not yet qualified";
  CAF: cup runner-up, league first). A relegated club, or one without a licence, is skipped.
- **Confederation rules on top:** title holders, UEFA's European Performance Spots, AFC caps
  (6 per association, 5 in the ACLE) and slot redistribution, CAF's cap of 2 including the holder.
  These are code, one rebalancing pass per confederation, run after the country sources are filled.
- **Domestic cups** come first in the build order below, because nearly every confederation gives
  a cup winner a place. They have since been built (`CareerGame.Cups.cs`), so a cup source is read
  from the cup; the fallback to the next league place remains for a country whose cup has no
  structure yet.

### 3. Seasons that don't line up

| | Domestic seasons feeding it | Continental edition |
|---|---|---|
| UEFA | autumn–spring | July – early June |
| AFC | mostly autumn–spring; the domestic season must end by 30 June from 2027/28 | August – May |
| CAF | mixed | September – May |
| CONMEBOL | calendar year (Feb–Dec) | February – November |
| CONCACAF | calendar year (MLS until 2027), Apertura/Clausura | February – May (Champions Cup) |

Each confederation rule set names the **qualifying window**: which domestic season (or seasons,
for Apertura + Clausura) feeds which edition. A country whose season doesn't fit (Japan moved to
autumn–spring in 2026/27; MLS moves in 2027/28) gets a transition rule in its structure file.

### 4. Competition formats: stage kinds

The data model already describes a competition as a list of stages. Continental competitions need
these kinds, each with its own options:

| Stage kind | Used by | Options |
|---|---|---|
| Knockout tie | everyone | one or two legs; away goals (CAF, CONCACAF: yes; UEFA, AFC, CONMEBOL: no); extra time or straight to penalties (CAF and CONMEBOL two-leg ties: no extra time); who hosts the second leg; neutral venue |
| Fixed bracket | UEFA from the KPO, CONMEBOL from the QF, AFC Finals | slots inherit the seed of the team that won them |
| Round robin groups | CAF, CONMEBOL, ACL Two, Challenge League, Central American Cup, Caribbean Cup | double or single; home and away or centralised; who goes through, and best runners-up across groups |
| Swiss league phase | UEFA (36 clubs, 8 or 6 matches) | pots, opponents per pot, home/away balance |
| Column league | ACL Elite (16 per region, 8 opponents) | the 4×4 grid draw, no same-association opponents |
| Performance table | CONCACAF (who hosts later rounds) | a table across rounds that decides hosting only |

- **Tiebreaker lists** are already data in the league structures. They gain the continental rules:
  head-to-head first (CAF, CONMEBOL, ACL Two), overall first (UEFA, ACLE), opponents' points (UEFA
  league phase), discipline points with each confederation's card values, the club coefficient, and
  a penalty shoot-out between two clubs level after meeting on the last day (AFC).
- **Moving between competitions** is a stage link: "losers of UCL Q2 Champions Path → UEL Q3
  Champions Path", "3rd in a Libertadores group → Sudamericana knockout play-offs", "AFC
  preliminary losers → the next competition's group stage".

### 5. Draws

A draw is a constraint problem. One solver with backtracking handles every draw:

- **Inputs:** pots (from a ranking snapshot), fixed positions (title holders, pre-placed clubs),
  and constraints: no two clubs of one association together, at most N per association, same
  region only (AFC), banned pairs of associations (UEFA), not the same group again (CONMEBOL R16
  allows it, CAF QF doesn't), one club per pot per group.
- **The draw is always completable:** before each club is placed, the solver checks the rest can
  still be placed, as UEFA's software does. Without this, Swiss-phase draws deadlock.
- **Unknown clubs:** UEFA and CONMEBOL draw a round before the previous one is played. A drawn
  "winner of tie X" is a placeholder seeded with the higher coefficient of its two clubs (UEFA's
  rule), resolved when the tie is played.
- **Seeded randomness:** draws use the career seed, so a season replays the same way in tests.
- **Draw days are calendar events,** and the inbox reports your club's draw.
- **First rounds are drawn ahead (2026-12-15):** every stage no round of the same edition sends
  teams to — the opening stage, the Nations League's League A three days after League C, a
  qualifying round only clubs entering at it play (2026-12-17). Clubs' as soon as they can be
  (2026-12-17) — on the season's turn, once every league that sends clubs has finished the season
  feeding the edition —
  or on the stage's `draw_date`, but never back across 1 July or 1 January — the season's turn is
  when the places, the rankings and your fixture list move on. A stage fed by this edition's
  rounds, by holders or by extra places still waits for its first night; FIFA's club competitions
  too. National teams draw three months ahead (docs/national-teams.md).
- **Later rounds** — knockouts, group stages and league phases alike — are drawn the night the
  rounds feeding them are over, or on their own `draw_date` if that comes later. A real draw held
  before the round feeding it is played (UEFA's Q2 before Q1) waits for that round here. Holders
  are in from the edition's start; extra places read from another competition's results wait
  until that one has played its matches. Only FIFA's competitions (holders placed on the day) and
  super cups keep their first day.
- **Real draw dates (2026-12-17):** 86 stages carry the real draw day of their file's edition.
  41 whose draw is not announced yet (the 2030 World Cup and its qualifiers, EURO 2028) carry the
  previous edition's real draw day, moved on by the years between editions. Stages that no draw
  decides (finals, fixed brackets, pairings by ranking) have none.
- **Undrawn rounds show when they will be drawn:** the screens give the expected draw day — the
  opening stage's draw day, or the last night of the round it waits for.

### 6. Calendar

- Each rule set holds its edition's real dates: draws, rounds, matchdays and final venues for
  2026/27 (and 2027 for CONMEBOL and CONCACAF). Later seasons are made by moving each date to the
  same weekday of the same week, unless the rule set has real dates for that season.
- **Continental dates are fixed first,** and domestic fixtures are placed around them. A club in a
  Thursday competition doesn't play the Sunday before at lunchtime when that can be avoided, and
  postponed league matches use the free midweeks.
- Finals at neutral venues (UEFA, CONMEBOL, AFC Finals in Saudi Arabia) are stored as venues; a
  final in your club's own stadium is still allowed when the rules say so (CONCACAF).

### 7. What comes with it

- ~~**Super cups:** UEFA Super Cup, CAF Super Cup, Recopa. Small: one fixture each.~~ **Built
  2026-11-09.** `ContinentalCompetitions` takes a body's `super_cup` competitions as well as its
  `club` ones, so the scheduler stages them and the holders rule — the two clubs that won the
  competitions the file names — fills them. Anything that reads what a LEAGUE PLACE is worth
  filters them back out by kind, because a super cup is not a competition associations have
  places in. An edition whose holders are not both known is not staged at all, which is what a
  career's first season is (docs/objectives.md).
- **Prize money:** enters with the finance phase. UEFA's three pillars and the per-match bonuses
  are in the UEFA reference; the others still need research.
- **Reputation:** continental results feed club and manager reputation, and so job offers.
- **Screens:** each confederation's rankings (association and club, with every season's value as a
  column, like the published tables), each competition's bracket and groups, and "who goes where"
  for your country.

## Build order

Each step ends with tests that reproduce something real.

1. **Domestic cups** in the structures (needed for cup-winner places everywhere). Test: England's
   FA Cup and EFL Cup make draws and fixtures.
2. **Ranking engine and seed data.** The five formulas, the ledger, snapshots and the seed import.
   Test: the published 2026/27 rankings come out of the seed exactly.
3. **Stage kinds and the draw solver.** Test: 10,000 UEFA league-phase draws, none deadlocks and
   none breaks a rule; CONMEBOL, CAF and AFC group draws.
4. **Access lists and rebalancing,** UEFA first. Test: from the 2025 ranking and the real 2025/26
   final tables, the 2026/27 entry list comes out as it really was, including Shakhtar and Sporting
   moving up into the league phase (title-holder rebalancing) and Liverpool and Real Betis taking
   the European Performance Spots. Then the same ranking with Russia readmitted must give the
   career's own 2026/27 rounds (see Decided, 2).
5. **Calendar integration:** continental windows before domestic fixtures.
6. **Confederations end to end,** one at a time: UEFA, CONMEBOL, AFC, CAF, CONCACAF. Each one
   simulates ten seasons and checks the rankings stay believable (e.g. England stays in the top 3
   most seasons; no association's places jump by more than the rules allow).
7. ~~Super cups~~ (built), prize money, reputation (built: [reputation.md](reputation.md)), screens.

## Decided (2026-10-26)

1. **The first season uses the real entrants.**
   - **Why:** the career starts in 2026/27, whose qualification happened in the real 2025/26 season. The career never played that season, so the real 2026/27 entry lists (in the references) are imported as the first season's entrants.
   - **What is imported:** the entry lists only. The draws are made by the career, so they won't match reality.
   - **From the second season on,** entrants qualify from the career's own tables.
   - **Calendar-year competitions:** these are mid-way at the career's start (the 2026 Libertadores and Sudamericana are at the round of 16 in August). **verify** whether their state on the start date is imported too, or whether the career's first CONMEBOL and CONCACAF editions are the 2027 ones.
2. **Russia isn't suspended.** Its clubs enter UEFA competitions from 2026/27, by its rank in the
   2025 ranking.
   - **The 2026/27 qualifying rounds are rebuilt around them** (Zenit, Spartak, Krasnodar and Lokomotiv). See [uefa.md, "The career's 2026/27"](continental/uefa.md#the-careers-202627-real-entrants-with-russia-back-in).
   - **Exclusion stays possible:** it is kept as an option in the rule set, for the sandbox.

3. **Clubs never refuse a continental place,** in any confederation.
   - **What drops out:** the refusal rules (UEFA's unreplaced places, the AFC and CAF redistribution of refused places).
   - **What can still change a country's number of clubs:**
     - title holders;
     - UEFA's two European Performance Spots, always exactly two per season, for the top two associations of the previous season;
     - the AFC's caps.
   - **Licence refusals stay in the rules**, but there is no club licensing in the career yet.

## Decisions needed

1. **Countries without a complete structure.** A continental place needs a league table to fill it.
   Either (a) their places are vacated and rebalanced, like a country that fails licensing, or
   (b) their clubs enter by club strength until the structure is done. (b) keeps the competitions
   full and realistic while the world is being built; (a) is closer to "only real data".
2. **OFC and FIFA competitions.** Not requested yet: the OFC Champions League, the FIFA
   Intercontinental Cup (yearly) and the Club World Cup (2029). They mostly reuse the same stage kinds.
3. **Future rule changes.** Freeze the 2026/27 rules, or keep rule sets versioned by season so a
   new cycle (UEFA 2027–30, AFC's 2027/28 play-off, MLS's switch) can be added as data? Versioned
   is recommended; the references already list the announced changes.
4. **CONCACAF's Elo constants.** The expected-result formula and home advantage are not published.
   They have to be fitted to Hypercube's published ratings.

## Reading what a rank is worth

A coefficient is only interesting for what it buys, so the World tab's **Rankings** carries that
beside it. Every association's row gets a column per club competition of its confederation —
UCL, UEL, UECL for UEFA — holding how many clubs that competition takes from it. Picking a row
spells the places out underneath: which place of the league (or the cup) each one is, and the
stage it enters at.

England, top of UEFA, reads: **UCL 5** (champions, 2nd, 3rd and 4th into the league phase, plus a
European Performance Spot), **UEL 2** (cup winners and 5th into the league phase), **UECL 1**
(6th into the play-off round). Albania, 44th, reads **UCL 1** (champions, first qualifying round)
and **UECL 3** (cup winners, 2nd and 3rd, first qualifying round).

`CareerGame.AssociationPlaces` works it out, reading the same access lists
(`entry.rows`, `entry.extra`, `entry.members`) that `QualificationPlaces` reads when it marks a
league's table. The difference is what it is counted against: a table can only show places that
are league positions, so a cup winner's place has nowhere to go there. Counted for the country,
it does — which is why `CW` appears here and not on a table.

The places a body hands out by rule rather than by rank, such as UEFA's European Performance
Spots, are counted too; they carry the slot `EXTRA` and the rule's own name.

Ranks come from `LiveOrder`, which is the ranking as the career has moved it, not the file's —
so a country that has climbed shows the places its new rank earns.

## The qualification table (built 2026-11-17)

A cup's group stage was eight little tables side by side, each with P W D L GD Pts and nothing
else — so the one thing a club was actually playing for, going through, was the one thing the
table never said. The **Tables** view of a competition is now a single table banded by where each
place leads, and a group's letter sits under the position rather than over a table of its own.

`ZonesOf` (`CareerGame.Continental.cs`) reads it off the stage's own `out` rules, which already
say where each run of places goes, and gives each run a `ContPlaceZone`:

| Kind | What it is |
|---|---|
| `through` | the best places in the table — the first rule written, and any later one that reaches the same round (the best third places of a group stage). A qualifying group's winners reach the finals, which is a different competition and still not a drop |
| `playoff` | a further round of this competition, or of the one the best places reach — and a second route out of places that already have one, which is what a play-off is |
| `drop` | into another competition: the Libertadores' third place into the Sudamericana |

Places no rule mentions are **out**, which is not written down anywhere: the screen fills the gaps
itself, because a place that goes nowhere is a club going home.

`fl-cup-table` (`career/app/shared/cup-table.ts`) draws it with the league table's own columns,
centring, position pill, form squares and chips (`shared/standings.ts`), because a cup table that
reads differently from a league table for no reason is a second thing to learn. What it adds is
the band that opens each zone — with how many places it is worth: "16 places · 1st and 2nd of
each group" — and the group letter under the pill. The chip in the last column is a label rather
than a second copy of the band: a play-off is "Play-off", a drop is named by the competition it
drops into, and going through is named by the round it reaches.

**By group** puts the groups back for anyone who wants to read them one at a time; the bands
become group headings and the zone colours stay on the rows. It is offered only where there is
more than one group — a league phase of thirty-six is already one table.

The columns give way to the panel they are in rather than to the window (a container query): the
goals for and against go first, then the form, so what a place leads to is never the part cut.
