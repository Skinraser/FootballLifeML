# The other dugouts think: AI managers, team selection and match day (plan, 2026-12-15)

Draft, nothing built. It answers the gaps in [gaffer-comparison.md](gaffer-comparison.md): items 6–8
under *may not work as wanted*, and *Managers and match day*. Paths are relative to the solution
folder; `Engine` = `FootballLifeModing.Engine`, `UI` = `FootballLifeModing.Ui/career/app`.

**Out on purpose:** player roles and individual instructions (FL26 keeps a playing style per
position, not per role) and half-time team talks ([match-day scope](roadmap.md), §8).

**Rules this plan keeps:**
- The match is played in player duels. Nothing here adds a team-rating shortcut. Every change below
  goes into the match through who plays, where he stands, and the `TeamPlan` the duels already read.
- Every outcome follows from factors (the run, the table, the opponent, the man's beliefs and
  temper, his players' legs), never a roll on the day. Where a choice is close, the existing seeded
  "better of two draws" style of tie-break is the most randomness allowed.
- Managers are made-up people ([managers.md](managers.md), "The men themselves"). What makes one
  differ from another is shown through what he does, not through numbers or labels on a screen
  (the same rule as boards, [board character hidden]).
- **Every instruction is a trade.** No bend may give a side free points. The test
  `No_way_of_playing_is_worth_a_season_on_its_own` keeps holding, and gets a sibling for bending
  (§1.5).
- Screens: one popup plus the existing screens, no new tabs. Mockups come first, on the Design
  canvas "Squad and Tactics on a pad" (§10).

---

## 0. Where it stands today

| | Today | Code |
|---|---|---|
| Instructions | The style's `TeamPlan`, the same in every match | `ManagerStyles.cs` (`All`), `CareerGame.Matches.cs:137`, `CareerGame.WorldSeason.cs:680` |
| In-match | A computer-run side drops one mentality step at +2 after 60' or +1 after 80', and goes up one step when behind after 70'. Every manager does the same | `Sim/MatchEngine.cs:946-967` (`PlanNow`) |
| Shape | Kept in `career_shape`. Changed after 6 league matches more than 0.7 points a game below expectation, or after signings that fit another shape by 0.35 | `CareerGame.Shapes.cs:50-131` |
| XI | `Selection.BestEleven` on the day's level: position penalty, fatigue, form, morale. The style's `Fit` is not read | `Sim/Squads.cs:72-87`, `CareerGame.Matches.cs:109` |
| Bench | The best of the rest, a keeper first | `CareerGame.WorldSeason.cs:673-681`, `FillBench` |
| `BestXi` used for judging too | Squad strength in bargaining, market, loans, team talk, club rank and the opposition report all call the same `BestXi` | `Bargaining.cs:481`, `Market.cs:99,247,452`, `Loans.cs:71`, `TeamTalk.cs:65,253`, `Club.cs:153`, `Opposition.cs:163` |
| Your phases | Kick-off / In possession / Out of possession only move the drawn eleven | `UI/pages/tactics.ts:31-35,547-566` |
| Export | One formation, written to all three formation versions of both slot-club tactics; one `GamePlan`, written to both tactic records | `GameLink/RunnerSquad.cs:146-205`, `tools/game-bridge/FL26CE/set_formations.ps1`, `set_tactics.ps1`, `HANDOFF_GAME_PLAN.md` §6 |
| Shirt numbers | Not in the career DB. Export numbers the squad in order (`i + 1`). On the runner path the slot clubs keep the numbers they were installed with | `Engine/CareerGame.GameLink.cs:83`, `GameLink/MatchExporter.cs:77`, `SlotInstaller.cs:109-110` |
| Match report | Score, events, stats, ratings, the two dugouts, history notes | `Views.cs:59` (`MatchView`), `UI/pages/match-report.ts` |
| Opposition | Table, form, season numbers, shape, instructions, danger men, likely XI (plain `BestXi`), verdict | `CareerGame.Opposition.cs`, `Sim/Opposition.cs` |

`BestXi` has two jobs, and that matters for everything below. One is **judging** a squad (how
strong is this club?). The other is **picking** a side for a fixture. Rotation, stakes and a
one-match shape belong only to picking. Judging must stay the plain best XI, or a club resting its
stars on Tuesday would look weaker to the market on Wednesday.

---

## 1. The manager's beliefs and temper

Roadmap §10 asks for personality, temperance and tactical thoughts. This plan needs only the part
that decides match behaviour. Every other part (press, players' moods, boards hiring for it)
can read the same values later.

### 1.1 Design

Two hidden traits per manager, and one set of beliefs per style:

- **Stubbornness** (0–1): how far his instructions and shape bend for anything. A stubborn
  possession man plays his way at 0–2 away at the champions. A flexible one sits deeper.
- **Temper** (0–1, calm → rash): how quickly he reacts and to what.
  - A rash man reads goals and the last two or three results. He reacts early in a match, and
    by more.
  - A calm man reads expected goals and the last five or six. He waits longer, and moves by less.
- **Core instructions** (`ManagerStyle.Core`, new): the axes his style never gives up, however
  flexible he is. Possession: short passing, and the line never goes deep. Low block: deep line,
  mentality never above balanced. Counter-attack: the counter stays on, the press never goes high.
  Gegenpress: high press. Direct: direct passing. Wing play: width never narrow. Youth project and
  Pragmatist: nothing is core. The Pragmatist is also flexible by nature (his stubbornness is capped
  low): "takes the game as it comes" finally means something.

### 1.2 Where the values come from

They are not stored. They are derived the same way board temper is
(`CareerGame.Patience.cs:92`, `Seeded.Rng(c.Seed, 38, club)`):

- A made-up man: `Seeded.Rng(c.Seed, <new stream>, managerId)`, fixed for the man for life. It moves
  with him from club to club, as his style already does ([managers like people]).
- A former player (`career_manager.player_id` set): his playing personality, where the data has it.
  Aggression and composure feed temper; determination and professionalism feed stubbornness.
  Failing that, the seed.
- No schema change. A view that needs them reads `ManagerTraits(managerId)`.
- **Age:** a man softens a little with the years (stubbornness −0.1 from 60). That is a factor, not
  a roll.

Shape reviews read the traits too. `ShapeTrial` (6) and `ShapeShortfall` (0.7) in
`CareerGame.Shapes.cs:16-23` become per man: a rash man judges after 4 matches at a 0.5 shortfall, a
calm one after 8 at 0.8. A stubborn man looks only at shapes close to his own (`Similarity` ≥ 0.7,
`CareerGame.MatchDay.cs:203`). Today any shape can be picked, which is how a low-block man ends up
in a 4-3-3.

### 1.3 Files

- `Engine/Sim/ManagerStyles.cs`: `Core` on `ManagerStyle`; a `ManagerTraits(double Stubborn, double Temper)` record.
- `Engine/CareerGame.ManagerPeople.cs`: `ManagerTraits(long managerId)` and `TraitsAt(long clubId)`
  (club → manager in work, `career_manager.club_id`). A club between managers uses a middle man.
- `Engine/CareerGame.Shapes.cs`: trial and shortfall read off the man.

### 1.4 Screens

No number and no label. He shows himself in three places that already exist:
- the staff's line on how to play him (`ManagerOf`, [managers.md](managers.md), "Where it is read"),
  for example *"He won't change a thing — expect his 4-3-3 whatever the score."* or *"Get a goal
  and he will throw men forward from the hour."*;
- the opposition report's full tier (§8);
- the manager page's *How he plays* bars, which show the instructions he actually used across his
  last ten matches next to his style's own.

### 1.5 Calibration

- Same players, same style: a stubborn and a flexible man must come out within ±2 points a season
  of each other (a new test beside `No_way_of_playing_is_worth_a_season_on_its_own`). Bending must
  buy realism, not points.
- The spread of the shapes used should look real. Measure, per club, the share of league matches in
  the most-used formation over a season. Check WhoScored/FBref formation counts for the top-five
  leagues before tuning: real clubs typically spend most matches in one main shape and use a
  handful of others. Today the career is near 100% for most clubs.

---

## 2. In-match reactions by temper

### 2.1 Design

`PlanNow` (`Sim/MatchEngine.cs:958-967`) becomes per side. `Side` gets a `Bend` profile, built
before the match from the man's traits and core, and carried into `MatchState` next to `HomePlan`
and `AwayPlan`:

| Situation | Calm, stubborn | Rash, flexible |
|---|---|---|
| Behind | +1 mentality from 75' | +1 from 60', +2 from 80'. Width wide and tempo fast if they are not core |
| Ahead by 1 | −1 from 85' | −1 from 70'; line deep and narrow if not core |
| Ahead by 2+ | −1 from 70' | −1 from 55' |
| A man down | nothing | −1 mentality, line deep |
| Level, and the tie needs a goal (second leg, `aggregate_carry`) | +1 from 75' | +1 from 60' |

Behind, a rash man also makes his tired-legs substitutions attacking: a forward on for a defender
or holding midfielder, using the existing `Substitute` (`MatchEngine.cs:1174`) and the bench's best
man for the slot (`BestFor`). Core axes never move. The size of a step is still one enum step, so
each bend stays one of the trades the engine already prices.

**Your side.** You set your side yourself, so nothing bends for you when you play the match live.
When you let a match be simulated, today your side keeps its plan unchanged (`aiHome`/`aiAway`
false). See open question 9.

### 2.2 Factors read

The score, minute, cards and the tie's state (`MatchState`); the man's temper, stubbornness and core.

### 2.3 Into the engine and FL26

- **Engine:** `Side` → `MatchState.HomeBend/AwayBend` → `PlanNow`. It is read every possession, so
  the duels feel it at once. No new duel code.
- **FL26:** in the game, the CPU side is run by the game's own AI during a match. `Tactics.bin` holds
  two tactic records per team (`HANDOFF_GAME_PLAN.md` §6). **To investigate on Windows:** whether
  the game's CPU switches to the second record by score (as PES preset tactics did). If it does,
  `set_tactics.ps1` writes the chasing plan (style + the man's "behind" bend) into the second
  record, and the game plays his temper too. If not, only the pre-match plan (§3) reaches the game.

### 2.4 Calibration

Score effects are among the best-measured things in football analytics. Measured over many world
seasons (`MatchCalibrationTests` and a world run):
- the trailing side's share of shots and xG in the last 30 minutes against the level-score share;
- the share of goals scored after 75';
- points dropped from winning positions per season.

Take the real values from published score-effect studies (Opta / StatsBomb / FBref data) before
tuning. Today's fixed rule already exists; record its numbers first as the baseline. The world
goal total (2.9 a league match, [match-engine.md](match-engine.md)) must not move.

---

## 3. In-season reactions: the plan he picks for a match

### 3.1 Design

Before each match a computer-run side's `TeamPlan` = his style's plan + **bends**, computed by a
pure function `PlanFor(style, traits, MatchContext)` (new `Engine/Sim/PlanBends.cs`). Pressures are
summed per instruction axis:

| Pressure | Read from | Bend |
|---|---|---|
| **Leaking** | Conceded over the recent window above what his league's sides concede at his rank. A rash man counts goals, a calm man xG against | Line −1; narrower (more compact); at a big gap, mentality −1 |
| **Can't score** | Scored below expectation. A calm man only reacts when xG is low too: low goals on decent xG is finishing, not tactics | Mentality +1; tempo +1 or width +1, whichever is not core |
| **Flying** | Points over the window clearly above expected (`ExpectedPointsPerGame`, `Shapes.cs:44`) | Line +1 or press +1: "higher" |
| **The opponent** | The gap between the two XIs' strengths, plus home or away | Much stronger, away: mentality −1. Much weaker, at home: +1 |
| **The match** | `MatchStakes` (§4): must win (second leg behind, final day), or protecting an aggregate lead | +1 / −1 |

Rules:
- the sum on an axis × (1 − stubbornness), rounded: at most one step per axis, and at most two axes
  bent for one match;
- core axes never move;
- the window is the last 3 competitive matches for a rash man and the last 6 for a calm one;
- nothing is stored; the plan is recomputed each match from the record. (The record itself is
  already stored: `fixture` and `match_stats` for league matches. World cup and continental ties
  have no `match_stats`, so their xG is not counted. That is acceptable, since the league is most
  of a season.)

### 3.2 Into the engine and FL26

- `SideOf` (`Matches.cs:131-138`) and `AiSide` (`WorldSeason.cs:673-681`) take the plan from
  `PlanFor(...)` instead of `StyleOf(club).Plan`.
- The plan travels in `MatchSquad.Instructions` → `GamePlan.Of` (`GameLink/GamePlan.cs:31`) →
  `set_tactics.ps1`. So **this one reaches FL26 with no new game-side work**.

### 3.3 Performance

World matches are about 6 ms each, roughly 77,000 league matches a season. Each club's recent window
is read once a day from one query over that day's clubs, not per fixture. The opponent gap reuses
the XI strengths `PlayWorld` already builds.

### 3.4 Calibration

- **Neutral in points.** The bend test in §1.5 covers it.
- **The real spread of how sides play.** Possession and shot shares by game state and by opponent
  strength in the world run should match published top-five-league splits. Examples: a big side's
  possession away at a rival against at home to the bottom club; a weak side's shots against the
  top three.
- **How often he bends.** Report the share of matches with any bend and its split by trait. There
  is no hard real target. Sanity: most matches have no bend, and a run of defeats produces visible
  changes.

---

## 4. Picking the side by what the match is worth

### 4.1 `MatchStakes` (new, `Engine/CareerGame.Stakes.cs`)

A value from 0 to 1 per club per fixture:

- **Competition base.**
  - Friendly 0; domestic cup early round 0.25, rising by round to 0.9 for a final.
  - League 0.5.
  - Continental group 0.6–0.8, knockout 0.85, final 1.
  - National teams: a friendly 0.1, a qualifier 0.7, a finals match 0.9+.
- **League state.** Lines come from the structures (title, continental places, play-offs,
  relegation; [structures control everything]). For each line: is the club still in reach of it,
  or in danger from it? Reach = points gap ≤ 3 × the matches left × a closeness factor.
  - A *six-pointer*: both clubs alive around the same line → +0.25.
  - A *title decider*: both in the title race in the last 6 rounds → 1.
  - A *dead rubber*: no line in reach and none threatening (worked out before the match) → 0.15.
  - A continental group already settled for the club → 0.15.
- **A derby.** `RivalOf` (`CareerGame.Fans.cs:151`) knows only your club's rival today. Use it for
  matches against you. World derbies wait until rivals are known for every club.
- **Look-ahead.** The club's next match within 4 days, and its stakes. A bigger match next pushes
  this one down for anyone the manager wants fresh.

The day's tables come from the same cached league tables the world already writes. Each line's
"in reach" test is per club, once a day.

### 4.2 Selection (`Engine/Sim/Squads.cs`: `Selection.Pick`)

`BestEleven` stays as it is, for **judging** (§0). A new `Pick(formation, squad, PickWeights)` is
for **playing**. Each (player, slot) pair scores:

```
LevelAt(slot)                                  level, position, fatigue, form, morale (as today)
+ f · style.Fit(level, age, abilities)         §6
+ signing lean                                 §5
− rest(stakes, next) · tiredness to come       fitness, matches in the last 10 days, the style's Effort
+ chance(stakes, gap) · youth claim            age ≤ 21, his potential above his level, the style's AgeTilt
```

- **High stakes** (≥ 0.8): rest and youth weights are 0, and tiredness weighs half. He plays his
  best men even if they are tired.
- **Low stakes and a weaker opponent:** rest and youth weights rise, within a **rotation budget**.
  The XI's plain strength may fall below the best XI by at most
  `budget = max(0, expected margin − safety)`. The margin is the gap between the sides' best XIs
  plus the home edge. Safety rises with stakes: a cup tie at a fourth-division side can rest five;
  a league match at a mid-table side, one or two.
- **Youth claim.** Only a manager whose style leans young (AgeTilt < 0) gives a boy the claim at full
  weight; others at a third. The academy's players (`Academy`, `Matches.cs:55`) count when the first
  team is short or the stakes are ≤ 0.25.
- **The bench** follows the same scores. In a low-stakes match, rested starters sit on the bench.

### 4.3 Files and plumbing

- A `MatchContext(FixtureId, Opponent, Home, Stakes, NextStakes, DaysToNext, Leg/Carry)` passed to
  `LineupOf`, `SideOf`, `AiSide`, `CareerGame.Live.cs:28`, `CareerGame.GameLink.cs:76`, and the
  national paths (`CareerGame.NationJob.cs:176`, `CareerGame.Internationals.cs`).
- `BestXi(clubId, squad)` keeps its signature for judging. A new `MatchXi(clubId, squad, ctx)`
  serves picking.
- Your own club is untouched. You pick your side.
- **FL26:** the XI already goes out through `SquadFor` (`GameLink.cs:69-90`), so a rotated opponent
  is in the game with no extra work.

### 4.4 Calibration (from FBref squad pages and published studies; check before tuning)

| Measure | Where to read the real value |
|---|---|
| Starting XI changes per league match, top-five-league clubs with and without European football | FBref match logs |
| Changes in early domestic cup rounds by top-flight sides (clearly more than in the league) | FBref |
| Players with at least one league start per season; minutes share of the top 11 | FBref "Starts" |
| U21 share of minutes by league | CIES Football Observatory reports |
| Starts of a side's best XI in title deciders and continental knockouts (close to all) | FBref |

[managers.md](managers.md) says big clubs change "two or three starters a match and use fifteen to
seventeen". Check that figure: real big clubs give league starts to many more men than that.

The stakes picker must not lower a strong side's league points by more than about one point a
season (it rests men only where the margin covers it). Measure that with `MatchupRunTests`-style
runs of the same squads with and without stakes.

---

## 5. Expensive signings play

### 5.1 Design

A **signing lean**, in level points, for a man bought by the manager still in charge:
- size: his fee against the club's own scale (its record fee, or its biggest fees of the last three
  seasons, from `transfer`). A club-record signing gets about +1 level; a fee in the club's top 10%,
  +0.5; anything smaller, nothing;
- it fades to nothing over about 6 months, and faster if he plays badly (form < 6.2 over five);
- only for the manager who bought him (`transfer.date` inside his spell, `career_manager_spell`). An
  inherited signing gets nothing; a new man has no need to justify his predecessor's money;
- a stubborn man leans a little more (he trusts his own judgement). That is a factor of the man,
  not of the fee alone;
- never across a clear gap: it adds about a level at most, so a man two levels worse still sits.

### 5.2 Files, engine, FL26

- In `PickWeights` (§4.2). The fees are read once a day per club into a small dictionary (player →
  lean).
- To the engine and FL26: through the XI, as in §4.3.

### 5.3 Calibration

Share of league starts in the first season for signings in the club's top three fees that season,
for top-five-league clubs (Transfermarkt fees × FBref starts). Compare the world's figure before and
after. Do the same for mid-fee signings: they should not change.

---

## 6. `BestEleven` reads the style's `Fit`

- `Pick` adds `f · Fit(level, age, abilities)` (§4.2). Start at f = 0.5: in transfers, `Fit` is
  counted in full when choosing between candidates, but in selection the duels already read the
  same abilities.
- `Lineup.Strength` keeps reading plain `LevelAt` (`Squads.cs:63`), so shape reviews
  (`RefitAfterSignings`, `ChangeShape`) and squad strength are unchanged.
- [managers.md](managers.md) "What he does with it" then becomes true: "his best fit eleven".
- **Calibration:**
  - the average age of each style's XIs (the youth project clearly youngest, the low block
    oldest);
  - the XI's plain-strength cost of picking by fit: under 0.3 of a level on average, or the
    weight is too high;
  - points per season by style within the ±3 band of [match-engine.md](match-engine.md).

---

## 7. A one-match shape when a line is short

### 7.1 For the computer

In `MatchXi`, before the pick: if the day's best XI in `ShapeOf(club)` leaves a slot empty, puts an
outfield man in goal, or puts **two or more men** where they cannot play (`Penalty` = 4), he looks
at other shapes:
- **Candidates:** his style's own shape, and shapes with `Similarity` ≥ 0.6 to his current one
  (`MatchDay.cs:203`). A stubborn man only looks at ≥ 0.8.
- **Score:** `Pick` strength minus what the unknown shape costs. That cost =
  `Unlearned` × (1 − drill) × the share of defenders and midfielders, with drill =
  `Similarity(current, temp) × AiDrill` (`MatchDay.cs:227`).
- **Change** only if it beats today's shape by `ShapeRefit` (0.35, `Shapes.cs:100`) or more.
- **Not stored:** `career_shape` is untouched, and the next match starts from his shape again.
- **To the engine:** the `Side` carries the one-match formation and its lower `Drill`
  (`Prepared`, `MatchDay.cs:296`).
- **To FL26:** the match's formation already goes out per match (`MatchSquad.Formation` →
  `set_formations.ps1`), so it reaches the game with no new work.

### 7.2 For you

One line in the match-day work column ([managers.md](managers.md), "Match day"), from the assistant.
For example: *"With Silva and Dias out, Akanji at centre-back costs a level. A 3-5-2 has room for
Gvardiol; the side knows it 60%."* A pick opens the existing plan popup (`UI/shared/tactics-plan`)
on that shape. Nothing changes unless you pick it. If you play on, your saved shape stays.

### 7.3 Calibration

- How many matches a season a club plays outside its main shape, and why (injury-led changes
  should be a minority of all shape changes): compare WhoScored formation logs.
- An injury crisis (three centre-backs out) at a back-four side should mostly produce a back four
  with a midfielder dropping in, not a flip to a back three. Similarity and the drill cost take
  care of that. Check a dozen cases by hand.

---

## 8. Opposition report: injuries, suspensions, head-to-head, and his likely set-up

Additions to `CareerGame.Opposition.cs` (`OppositionReport`) and `UI/pages/scouting.ts`'s *Next
match*, at the existing depths ([opposition.md](opposition.md), "How much you are told"):

| Addition | Thin | Fair | Full |
|---|---|---|---|
| **Out:** injured (`injured_until` after the match date) and banned (`banned`) men from their squad, best first, with the return date | Long injuries (≥ 3 weeks) and bans: they are public | All | All, plus doubts (fitness < 70 on the day) |
| **Head-to-head:** your career's meetings with them (league `fixture`, `career_cup_tie`, `career_cont_match`; internationals for a country), last six and the record overall | Yes: it is history, not scouting | Yes | Yes |
| **Their manager against you** | Already shown in the dugout panel. Link it, don't repeat it | | |
| **The side they will put out** | — | Plain best XI, as today | `MatchXi` with stakes (§4): *"They host Porto on Tuesday: expect changes."* A one-match shape (§7) is shown as the shape |
| **How he will set up** | — | — | `PlanFor` (§3) read as words: *"Three defeats in a row: he has gone deeper and narrower."* |

- The **likely XI** treats a player who is out as missing, so a missing centre-back shows as the
  stand-in.
- **The verdict** gains one line each when it matters: *"Their best centre-back is out"* (an absent
  man in their top three by level); *"You have not beaten them in five."*
- **No schema change.** The report is still worked out fresh each time.
- **Not to FL26:** this is information for you; nothing goes to the game.
- **Calibration:** none needed. Check that the report's likely XI matches the XI actually fielded
  on the day, at full depth (target: 10 or more of 11 in most matches; the misses are injuries on
  the day).

---

## 9. Post-match debrief

### 9.1 Design

A panel on the existing match report (`UI/pages/match-report.ts`), *The assistant's read*: four to
six sentences, each drawn from a measured fact with a threshold, like the opposition verdict. It is
the assistant's read, not marks ([dynamic conversations]):

- **Luck against chances.** Goals against xG for both sides, past a threshold: *"We made 2.1 of
  chances and scored once; their keeper had a night."*
- **Where it was lost or won.** The line, or the flank, with the worst or best duel share against
  the man he met most: *"Their right winger beat Castro in 7 of 10 duels."*
- **What the plans did.** Read from the chance kinds against the two plans: *"Our high line let
  them in behind four times; they broke from deep all night."*
- **Legs.** Men finishing under 60 fitness, against the next match's date: *"Four finished on empty
  and Saturday comes quickly."*
- **Your changes.** What happened after each substitution (goals for and against, the sub's duels).
- **One player** worth a word: best rating, or a young man's first full ninety.

### 9.2 What it needs

- **Per-side duel and chance counts for your matches only.** `SimDetail` already comes out of the
  engine for every player ([match-detail.md](match-detail.md)); the opponent's is thrown away.
  Store one small row per your fixture, `career_debrief (fixture_id, facts json)`: per line and
  flank, duels won and lost by side; chance kinds by side (the engine knows `Shot.Kind`,
  [opposition.md](opposition.md)); fitness at the end; minutes of subs. Written in `Save` for your
  club's and your country's matches only: about 60 rows a season.
- **The sentences** are built on reading (new `Engine/CareerGame.Debrief.cs`, pure rules in
  `Engine/Sim/Debrief.cs`), so the wording can change without a migration.
- **A match played in FL26.** The result comes back through the bridge with the score and, when
  stats reading works, the stats. The detail is the engine's replay fitted to that score
  (`ApplyResult`, `Matches.cs:341-358`). The debrief must not claim what the game did not report:
  for `played_by` = game, it speaks only from the score and the read stats (xG if any, shots,
  possession), and says so in a footnote.
- **Inbox:** one line under the result card that opens the report. No new inbox kind.

### 9.3 Calibration

Not a statistical target. Check the thresholds by reading 30 debriefs from a season and counting:
lines that state the obvious (cut them) and lines that say something wrong when checked against
the match feed (must be zero).

---

## 10. Your tactics: a shape for each phase

### 10.1 What the game offers

Each tactic record in `TacticsFormation.bin` holds **three versions** of the formation (the slot's
high nibble is 0, 1 or 2; `HANDOFF_GAME_PLAN.md` §6). `set_formations.ps1` writes the same places
into all three today. FL26's own fluid formation is very likely these three: defending, kick-off
and attacking.

**To investigate on Windows first:**
1. which version is which;
2. how far the game lets a man stand from his kick-off place in each (a test write of a wide gap,
   then the Game plan screen);
3. whether the CPU side uses them too.

### 10.2 Design

- **Store:** `career_phase_shape (club_id, phase, slot, position, depth, width)`. One set for your
  club and one for your country (the nation's club id), the same split as `career_set_pieces`.
  Kick-off is the formation you pick (`c.Formation`). In possession and Out of possession are
  per-slot moves of it.
- **Edit:** on the pitch, in the phase being shown, move a place. The same D-pad grammar as the
  kick-off pitch (LT / RT switch the phase, as today). Moves are limited to the range the game
  allows (finding 2 above). The drawn shift in `placed` (`tactics.ts:552-566`) becomes the default
  for a phase nobody has edited.
- **Engine.** `LiveLine` gets an in-possession and an out-of-possession position.
  - Who is on the ball reads the side's in-possession positions. Who meets him reads the other
    side's out-of-possession positions. That keeps "who meets whom" (zone and flank,
    [match-engine.md](match-engine.md)) working off where men actually stand in each phase.
  - The out-of-position cost (`Penalty`) is read per phase. A full-back pushed into wide midfield
    in possession pays the wide-midfield cost when he attacks, and his own position's when he
    defends.
  - **Familiarity:** a phase shape is learned like a formation. Drill is kept per (kick-off shape,
    phase shape) pair; an untouched phase is learned with its kick-off shape.
- **Export:** `RunnerSquad.cs:166` `formation.places` becomes three lists (by finding 1), and
  `set_formations.ps1` writes each to its own version. The opponent keeps one list for all three
  until open question 3 is settled.
- **Calibration:** a phase shape must also be a trade. Run the instruction test with the common
  real phase shapes (a 4-3-3 that attacks as 3-2-5, a 4-4-2 that defends as 4-4-2 and attacks as
  4-2-4). None may be worth more than about 2 points a season against the field.

---

## 11. Editable shirt numbers

### 11.1 Design

- **Store:** `career_shirt (club_id, player_id, number)`, for every club, since the opponent wears
  numbers in FL26 too. About 12,000 clubs × 30 players: small. A national side keeps its own
  numbers, assigned per call-up window.
- **First day:** the real numbers, if the source data carries them. The game's squad table packs
  the number into each assignment (`Core/Pes/Layouts.cs:83`, `Pack` = order << 10 | shirt). The
  importer does not keep it today (no shirt column in `Data/SchemaSql.cs`).
  **Investigate:** whether the world DB's source rows have it. If not, assign by convention: the
  keeper 1, back four 2–5, and so on by the shape, then the lowest free number.
- **A move:** a signing keeps his number if it is free at his new club; otherwise he takes the
  lowest free number that suits his line. The computer never takes a number off a man.
- **Yours:** a *Shirt number* popup from the player's card on the squad screen: free numbers, or a
  swap with the man who wears it (his morale −1 if he is a senior player and you take his number;
  nothing else).
- **Export:**
  - **Older slot route:** pass the number to `MatchSquadPlayer.Shirt` instead of `i + 1`
    (`GameLink.cs:83`); `MatchExporter.cs:77` already writes it.
  - **Runner route:** players are written into fixed slots, and numbers stay as installed. It needs
    the assignment table's `Pack` written for the slot clubs per match while the game is closed,
    the same way as the formations (a `set_numbers.ps1`, or a step in `set_formations.ps1`).
  - **Check:** result reading (`names_lib.ps1`) matches by name, not number, so nothing reads
    numbers back.
- **Calibration:** none.

---

## 12. Mockups (before any screen work)

On the Design canvas "Squad and Tactics on a pad", one 1920×1080 artboard per screen, numbered on
from the last artboard there. Each has a blue note under it, with a title note over the row. Built
from `career.scss` and `app.scss` and the real templates of the screens involved:

1. Match report with *The assistant's read* (§9).
2. Scouting → Next match with Out, Head-to-head and his likely set-up (§8).
3. Tactics, *In possession* being edited (§10).
4. The shirt number popup (§11).
5. The match-day assistant line for a short line, and the plan popup it opens (§7).
6. The manager page's *How he plays* with used-vs-style bars (§1.4).

---

## 13. Open questions (the user's to decide)

1. **Do managers' traits show anywhere?** Recommended: no numbers or labels; only through behaviour,
   the staff's line and the used-instructions bars (as with boards).
2. **A former player's temper from his playing personality?** Recommended yes. That ties the
   hothead striker to the hothead manager.
3. **Phase shapes for computer managers too?** For example, a possession man attacking as 3-2-5.
   Recommended not yet: your side first, then decide from the calibration.
4. **Phase moves:** free, or only within what FL26 allows? It depends on the game check (§10.1).
   Recommended: the game's limits, so the app never shows a shape the game won't play.
5. **Shirt numbers on the first day:** real numbers where the data has them, convention otherwise?
6. **Rotation in national friendlies:** caps for young players, experiments, a manager with a
   qualified side resting men in a dead qualifier? Recommended yes, by the same stakes.
7. **Should the assistant also suggest rotation for you?** For example, *"Rodri has played four in
   ten days; the cup tie is the one to rest him."* Recommended: one line on match day, nothing
   automatic.
8. **Long injuries and bans public at the thin depth?** Recommended yes, since newspapers print
   them.
9. **When you let a match be simulated, does your side bend in-match?** Today it never does.
   Options: (a) never (today); (b) the assistant bends it by a fixed middle temper; (c) a setting on
   the plan popup, "Hold / chase as I would". Recommended (b), as the least new UI.
10. **World derbies.** Stakes would read a rival for every club. Is inventing them for the world
    (city first, as `RivalOf` does) welcome, or wait for real rivalry data?

---

## 14. Build order

Each step ends with the tests green and a calibration report (the env-gated run style of
`ManagerCalibrationRunTests`).

| # | Step | Needs | Notes |
|---|---|---|---|
| 0 | Mockups (§12) and answers to §13 | — | Screens only after approval |
| 1 | Split judging (`BestXi`) from picking (`MatchXi`, `MatchContext` plumbed through every match path) | — | No behaviour change; golden test: identical results on a fixed seed |
| 2 | `Fit` in the pick (§6) | 1 | Smallest real change; calibrate f |
| 3 | Manager traits and core instructions (§1) | — | Shape reviews read them |
| 4 | In-match bends by temper (§2) | 3 | Baseline the score-effect numbers before the change |
| 5 | `MatchStakes`, rotation, rest, youth (§4) | 1 | The biggest calibration step |
| 6 | Signing lean (§5) | 5 | |
| 7 | Pre-match plan bends (§3) | 3, 5 | Reaches FL26 with no game-side work |
| 8 | One-match shape (§7) | 1, 3 | Assistant line for you after the mockup |
| 9 | Opposition additions (§8) | 5, 7, 8 | Its likely XI and set-up use the real pickers |
| 10 | Debrief (§9) | — | Can run beside 2–9 (it touches `Save` and the report only) |
| 11 | Shirt numbers (§11) | Windows check of the assignment table | |
| 12 | Phase shapes (§10) | Windows check of the three formation versions | The largest engine change, last |

In parallel, on Windows (the game-bridge side, no app code):
- which `TacticsFormation` version is which, and the movement limits (for step 12);
- whether the CPU uses `Tactics.bin`'s second record by score (for §2.3);
- writing the slot clubs' shirt numbers (for step 11).

[board character hidden]: board.md
[managers like people]: managers.md
[structures control everything]: league-structures.md
[dynamic conversations]: conversations.md
