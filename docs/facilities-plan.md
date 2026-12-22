# Facilities that matter: a plan

Status: **built 2026-12-17** (`Sim/Facilities.cs`, `Sim/Learning.cs`, `CareerGame.Facilities.cs`,
`CareerGame.Learning.cs`; Club → Facilities; tests in `FacilityLevelTests`). Not yet calibrated
over a ten-season world run. It replaces the two money-moved ratings built on 2026-12-16; the
ground's stands stay as they are. The mockups (artboards 93–99) are removed from the canvas.

**Built differently from the plan below:**
- *Start levels* come from the club's prestige (decided 2026-12-18, `CareerGame.ClubPrestige`):
  its country's top flight on Opta's world scale for leagues (`Sim/LeaguePrestige.cs`, from
  `data/strength/opta-leagues-2026-11-26.json`), plus how far the club's eleven stands above or
  below that top flight's average, on the same scale at three quarters (buildings outlast squads,
  so a pyramid's levels are a little flatter than its football). A country's divisions keep their
  order and a club keeps its place in its league, while the order between countries is the world's, not their
  squads' (so Morocco and Egypt sit above Mali and Sudan, Belgium above Saudi Arabia). A country
  Opta doesn't rate is placed by its top flight's strength on the line the rated ones draw.
  Prestige 55 or less starts at 1, a big Premier League club (about 96) at 8. **No club starts
  above 8**, and the world's clubs build to 9 at most; only your club can reach 10.
- *Calibration accepted as it is* (2026-12-18): over ten seasons of the big five, growth runs about
  4% (under-23s) to 8% (all) above the pre-facilities baseline, about +0.04 levels a player a
  season, and the top 50 clubs end with about one skill a player more; injuries and the home share
  of signings are unchanged. Not to be tuned down.
- *Training and medical differ:* the training ground follows prestige alone; the medical centre
  also follows money, up to a level higher for a club far richer than its league's median and a
  level lower for one far poorer. Debt takes a level off both; the academy moves youth a level per
  eight points it stands above or below the club; until the academy has a rating (the first summer),
  youth follows how far the club's under-21s stand above its league's.
- *Learning* is kept in its own table, `player_learning(player_id, skill, skill_done, position,
  position_done)`, not on `player_training`. It is set from two selects on the Development
  page's player panel ("Skill he works on", "New position"), not a "His plan" popup. A month's
  progress is written on the 1st; a finished skill sets the player's `skill_…` column, a
  finished position raises its grade one step.
- *Dropped:* "New signings fit in faster" — the game has no settling-in, so the training ground
  has no such benefit (decided 2026-12-17). Formation familiarity is the drill days', sped up or
  slowed by the training ground.
- *Recovery* between matches works the same for every club: its fitness coach and its medical
  centre, with the week's work at a normal intensity for the world's clubs.
- *Investors* build one more level the summer after they buy a club.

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

**At career start** each club's levels are read from what it is, not drawn: its prestige (its
league's standing in the world and its place in it), its money against its league and its
balance. A big club of Europe's richest leagues starts at 8, the most anyone starts with; a
part-time club at 1–2. Nothing is random: two clubs alike start alike.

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
- **It reads your contract.** Facilities belong to the club, and managers come and go. A board
  will not start a project that opens after your contract ends unless you have shown you are
  staying: with six months left it turns down a year-long build ("not while your future here is
  open"), or agrees if you sign on. A long contract makes the big projects easier to win.

There is no money slider any more. What was put in on the old dial is refunded as nothing was
paid yet; the old rating maps to a level (rating − standing → levels above the start).

### 3. What each level does

Each facility has one job, and every effect shows on a screen already used:
- **Training ground: the football.** It makes players better and more versatile.
- **Medical centre: the body.** It decides how much the squad can carry.
- **Youth facilities: the academy.** It decides how good the academy can get.

Effects are measured against **the world's average level of that facility** (recomputed each
summer), so the world's calibrated growth, injuries and recovery stay where they are; what changes
is the gap between a club that built and one that did not. Nothing here touches ageing, and the
facilities do not double what staff do: where both act, the facility decides **how much of the
staff's quality counts**, the staff stay the quality.

#### Training ground

The training ground never sets a fixed time for anything. How long a player takes to learn comes
from **him**: his age, his abilities, his professionalism, his coach and his minutes. The ground
only makes that **faster or slower** than at a ground of the world's average level.

| Benefit, as the game names it | What it does | Hook | Level 1 … 10, against the world's average |
|---|---|---|---|
| **Players improve faster** | each growth step realises more of a player's growth; his focus still decides which abilities move | `People.cs` growth factor (`ground`), `WorldGrowth.cs` the same | 9% slower … 15% faster |
| **Coaches get more out of players** | how much of a coach's quality counts: a top coach at a poor ground works like an ordinary one | `TrainingRules.GrowthFactor` staff term | 70% … 100% of his quality |
| **Players learn new skills** (new) | a player can work on one skill that suits him (below) | new `player_training.skill`, checked each growth step | 30% slower … 40% faster |
| **Players learn a new position faster** | speeds the staff plan's "New position" (§3.1), whose own time comes from his age, how far the position is (below), the coaches and his minutes there | the §3.1 formula, times the ground's factor | 30% slower … 40% faster |
| **The team learns a new formation faster** | familiarity with a formation grows faster | formation familiarity, per formation | 30% slower … 40% faster |

**How far a position is.** Named on screen in plain words, from the game's 13 positions:
- **Next door:** the same role on the other side (LB ↔ RB, LMF ↔ RMF, LWF ↔ RWF), or one step
  along the pitch in the same lane: CB ↔ DMF, DMF ↔ CMF, CMF ↔ AMF, AMF ↔ SS, SS ↔ CF, LB ↔ LMF,
  RB ↔ RMF, LMF ↔ LWF, RMF ↔ RWF, LWF/RWF ↔ CF, CB ↔ LB/RB.
- **Two steps away:** anything reached through one next-door position, e.g. CB → CMF, LB → LWF,
  CMF → SS, DMF → AMF.
- **Far:** three steps or more, e.g. CB → CF, LB → AMF. A goalkeeper never learns an outfield
  position, nor an outfielder goal.
The distance changes **how long** it takes (the staff plan's formula), never whether he may try;
the ground's level only speeds it up or slows it down.

**Learning a skill.** From the ~45 skills the game has, a player may work on one at a time, set
in the Development page's "His plan" popup (the staff plan's popup gains a fourth row).
- **Which skills.** Only skills that suit him: his position group and the abilities the skill
  relies on (Heading needs height and the Heading ability; Long Range Drive needs Kicking Power and
  Finishing; Penalty Specialist needs Finishing). A skill that doesn't suit him says what's missing,
  e.g. "needs Finishing 75". The ground never blocks a skill.
- **How long.** It comes from the skill and the player: the abilities it relies on (the further
  above the need, the quicker), his age (quick under 23, slow after 28, none after 31), his
  coach and his professionalism; then the ground's factor. A table beside the skill list gives
  each skill how much it asks of a player, shown in plain words on screen ("quick to learn",
  "takes a season", "a long project") and never as a fixed number of months.
- **The world.** The world's players learn skills too, at their clubs' grounds, a few a season
  per club, picked by the same fit, so a top club's players gather skills and the market reads it.
- No skill is ever lost by this; the game's file is written back with the new skill bit.

#### Medical centre

| Benefit, as the game names it | What it does | Hook | Level 1 … 10, against the world's average |
|---|---|---|---|
| **Injured players return sooner** | days out | `Matches.cs` and `Training.cs` `Treated` | 10% longer … 20% shorter |
| **More players treated at once** | players healed at full speed together; the rest wait and heal at the basic rate | `Treated` per player by queue place | 2 … 9 players |
| **Physios get more out of players** | how much of a physio's quality counts | the physio term in `Treated` / `Recovery` | 70% … 100% of his quality |
| **Players recover faster between matches** | the fitness won back each day between matches (sports science) | `FitnessRules.KeptOvernight(factor)`, left by the fitness retune | 8% slower … 10% faster |
| **Fewer injuries in hard training weeks** | the training-injury risk at hard and brutal intensity | `Training.cs` `InjuryChance` | 12% more … 25% fewer |

So the medical centre is what lets an XI play twice a week and a club carry Europe and a cup run.

#### Youth facilities

| Benefit, as the game names it | What it does | Hook | Range |
|---|---|---|---|
| **The academy can get better** | the academy rating can't rise past what the buildings allow: `standing + (level − avg) × 3` | `Intake.Move` | a ceiling on the academy |
| **More youngsters come up each year** | the size of the yearly intake | `Intake` draws | 1 fewer … 2 more |

**Who wants to come.** A club's facilities against the player's current club's count in
`Wishes.MoveScore`: ±0.25 for every two levels of difference in the training ground, more for an
ambitious man under 26, nothing for a veteran. A staff candidate (`CareerGame.Staff` `Hire`)
weighs the facility of his trade: a physio the medical centre, a coach the training ground, the
head of youth the youth facilities; below his level he asks more pay or turns you down.

**The world plays too.** Every effect above holds for every club through the world's own growth,
skills and injuries (`WorldGrowth.cs`, the world's match injuries), so a club with a top training
ground really does produce better and more varied players, and the market reads it.

### 4. The screen (mockup 93–99)

Club → Facilities is **one page**, no tabs.
- **Four rings across the top:** training ground, medical centre, youth facilities, the ground.
  Each facility's ring is cut into ten parts, one per level; the lit parts and the number inside
  are its level, and a gold tick on the rim marks the league's average. Under it: the league's
  and the world's average, and one word on where it stands (above the league, level with it,
  holding the academy back). The ground's ring shows how full it is, with the seats inside.
- **◀ ▶ moves between the rings.** Under them, for the one in focus:
  - **what it does now and at the next level**, one row per benefit by its plain name (for the
    training ground: players improve faster, coaches get more out of players, players learn new
    skills, players learn a new position faster, the team learns a new formation faster), each as "x% faster than an average ground";
  - **the next level:** its ring, cost, time, upkeep and your assistant's read, with A to ask;
  - **the league ranked by it**, top four, your neighbours and the last, yours marked.
- **The ground in focus:** the three ways to build (seats, cost, opening, upkeep), this season's
  home crowds with the sell-outs lit, and the league by seats.

A opens the popup asking for the next level, with both rings, what changes and the board's answer
on the spot. Other clubs' three levels show as small rings in the club-past popup's Records part.
Learning a skill is set from Development's "His plan" popup (mockup 99), which shows which skills
the ground can teach him and how long each takes.

## Schema

- `career_facility` becomes `(club_id, kind, level, worn INTEGER, building_to INTEGER, starts,
  opens, cost, paid, monthly, refused)`, one row per club and kind, filled at career start.
  `kind`: training, medical, youth. Old saves: filled on open from the start rule; your old
  rating maps to a level.
- `career_ground` unchanged.
- `player_training` (from the staff plan) gets `skill INTEGER NULL` (the skill he is working on)
  and `skill_learned REAL` (the fraction). A learned skill sets the bit in the player's `Skills`
  column, as the game file holds them.
- A fixed table in the engine, beside the skill list: each skill's difficulty and the position
  groups and abilities it needs. No new column on `club`.

## Calibration

- A ten-season world run: the world's average growth, injuries per club-season and recovery
  must stay within 2% of today's (after the fitness retune).
- Skills: the world's skills per player may rise a little over ten seasons (about +1 a player at
  the top 50 clubs, near none at level-1 clubs), never more than the real game's top players carry.
- The world's level spread after ten seasons: each country's divisions keep their order and the
  countries keep Opta's; the top 50 clubs between 7 and 9 (nobody in the world above 9); nobody
  below 1. The world's median is not a target: most clubs play in lower and small-country
  divisions, so it sits near 3.
- A top-level-9 club's under-21s gain about 10% more ability over three seasons than a level-4
  club's with the same coach, minutes and potential.
- Signings: the home share (60–70%) must not move.

## Build order

1. Levels for every club, the start rule, wear and world investment (no effects yet); the page
   reads levels. Check the spread on a ten-season run.
2. The effects on growth, coaches, injuries, the treatment queue and recovery, world and yours,
   against the world average. Calibrate.
3. Learning a skill: the skill difficulty and fit table, the "His plan" row, the world learning
   them, writing the skill back. (After the staff plan's "His plan" popup; the new-position
   factor lands with that popup.)
4. Formation familiarity.
5. Youth facilities' cap on the academy and the intake size.
6. Asking the board for a level; the popup.
7. Facilities in `MoveScore` and in staff hiring.
8. Other clubs' levels in the club-past popup.

## Open questions

1. Should a level also be lost when an asset-stripper sells the club, not only by wear?
2. Should you be able to ask for a level *down* (selling the training complex for money)? Not
   proposed: it is the kind of extra decision the game keeps small.
