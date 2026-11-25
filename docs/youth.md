# The youth academy, and players who age like players

Status: planned 2026-11-18, revised the same day after a second round of questions. Built the same
day, uncommitted: parts 0, 1, 2, 3, 4, 6, 7, and the unsigned half of 8. Part 5 waits for the
market and contracts work. The first run with all of it (stopped after two seasons) showed the
real cause of the decline was growth itself, which was then refitted (part 6, *Growing up*); the
10-season run on the refitted growth is the measure still to come.

## Why

A ten-season run of the top five leagues (`TopLeaguesRunTests`, `FL26_TOP=204,236,210,215,208
FL26_SEASONS=10 FL26_SEED=7`) leaves every league weaker than it started. The best elevens fall by
about 2 to 4 levels, each league's median falls by about 4, and the big clubs' average age rises
from 28.3 to about 29.6. Stars retire or decline, and nobody arrives to replace them.

Three causes, all in the code as it is:

1. **The world has no intake.** The only new players are boys made up by `FillThinSquads`
   (CareerGame.Youth.cs), and only at a club that has dropped below 16 senior players. Liverpool
   carry 64 names and City 55, so they never get any. The boys that are made come in at their
   club's level, so a small club makes small players and nothing else. The source's own young
   players are a one-off stock: about 15,000 club players at each age from 18 to 20 today, all of
   them 25 or older by 2036.
2. **A young player's minutes are guessed, not counted.** Outside your own league,
   `WorldPlayingTime` counts a man by his rank in the squad, because the world keeps a player's
   match line only when something happened to him. A 19-year-old ranked 25th at Real Madrid counts
   as never playing, and `Growth.Wasted` takes up to 18% of his remaining room every half-season.
   Only *surplus* men of 21 or under are loaned out. A *prospect*, the very boy a club keeps for what
   he could become, sits and wastes.
3. **Ageing is the same for everybody.** `Growth.Step` takes the same points off every man of the
   same age, every ability at once, whoever he is and however much he plays. `Growth.Retires` is a
   roll of the dice from 34. That runs against the rest of the career, where outcomes follow from
   factors.

## What was planned before

- [career-mode-plan.md](career-mode-plan.md), Phase 6: "youth intake (regens with generated faces,
  as Mod Studio does)". It was never built.
- [roadmap.md](roadmap.md) §2: U18 and U21 squads and a yearly intake. "An academy has to come from
  an intake, not from sorting the men a club already has."
- [youth-and-potential.md](youth-and-potential.md): how a ceiling is decided (`Growth.Potential`,
  calibrated to the world's peak players), wasted potential, and the academy that was built and
  withdrawn on 2026-11-13. The engine can keep a boy apart from the senior squad (`player.youth`),
  promote him on a first contract (`Promote`, `FirstWage`, three years) or release him. What was
  withdrawn was *guessing* the flag from the source's squads, which cannot be checked. (World files
  older than schema 51 still carry that guess; opening them with the current code clears it.)
- [training-and-staff.md](training-and-staff.md): the head of youth already raises the level of
  the boys a club brings through, and the growth of anyone 21 or under.
- An unbuilt plan for managing your own B team. The world already knows which clubs are reserve
  sides (`club.parent_club_id`, 167 clubs).

## What is decided

From the questions put on 2026-11-18:

- **The new boys are a separate youth team.** Every club in the world takes in a few 15- and
  16-year-olds each summer. They sit in its academy, apart from the first team: not picked, not
  sold, not paid a first-team wage. At 17 to 19 the club gives each one a first contract, keeps him
  another year, or lets him go. Only boys the intake creates are ever academy boys. The source's own
  young players stay in their clubs' squads as the source lists them.
- **A future star can come from anywhere, and the big clubs buy him.** Talent is born in football
  countries, at Lens, Benfica or Santos as much as at Barcelona. The big clubs get most of their
  stars by buying them at 18 to 21, which the market can already do (`Economy.Upside`,
  `SquadAges.Allowance`).
- **Where a young player plays depends on the player.** On his ceiling, his position and his
  level against the club's best side. Good enough for the side, he plays or sits on the bench like
  anybody else. Not yet good enough, he goes out on loan first. His growth is read from the minutes
  he actually plays, everywhere in the world, not from his rank in the squad.
- **The academy follows the club, and money can be put into it, within limits.** It rises and falls
  with the club's standing, its money and its head of youth. You can invest in it, and the board can
  ask you to. It only ever *shifts the odds*, slowly: a better academy makes a good boy a bit more
  likely, or lifts every boy's starting level by a point or so. After ten seasons not every club
  has a perfect academy.
- **You run your academy's decisions, and set its focus.** You decide on each boy, and tell your
  head of youth what to look for (positions, local or foreign boys), which shapes your next intake.
  No youth matches to play.
- **Decline depends on the player.** Abilities age differently: pace and stamina go first, while
  passing, vision and positioning hold. A man who plays regularly stays sharp longer. A professional
  lasts longer than a careless one. Serious injuries in his thirties take something away for good.
- **Retirement depends on the player.** He stops when nobody wants him at a level he would accept,
  when he has fallen well below what he was and no longer plays, when his personality says so (love
  of the game keeps some going to 40, others stop at 33 while still good), or after a serious injury
  late on. There is no roll of the dice.
- **The target is the start of the career.** Ten seasons on, the world should have about the same
  number of players at each level, the same age pyramid, and leagues as strong as in 2026/27. Drift
  either way is a bug to find at its cause, not a number to correct afterwards.

## The parts

### 0. The talent ledger: measure first
`TopLeaguesRunTests` reports each league's strength and age, but not *why* the strength falls.
This part adds the bookkeeping that does, written at the start of the career and after every
season:

| What | Why |
|---|---|
| **The world by level band**: club players at 85+, 80–84, 75–79, 70–74, under 70 | Is the top of the world thinning? |
| **The age pyramid**: club players at each age from 15 to 40, with their average level | Is the world getting older? Which ages are emptying? |
| **Flows in and out of 80+ and 75+**: grew in, declined out, retired, left clubs unsigned | Inflow should equal outflow. This says which side is wrong. |
| **Tracked cohorts**: the men aged 20, 24, 28, 31 and 34 at the start, followed season by season (level, minutes, still playing) | The real ageing curve as the career plays it (parts 5 and 6) |
| **Retirements** by age and by reason | Is retiring spread like the start's ages 33 to 40? |
| **Ceilings lost** to `Growth.Wasted`, split into academy, young squad players, and others | How much talent is thrown away (part 4) |
| **Where the 80+ players come from**: country, the club that raised them, the club they play for at 23 | Are stars born everywhere and bought (parts 1 and 2)? |
| **Squad sizes**: names, seniors and academy per club, free agents in the world | Does the intake bloat the world (part 8)? |

One 10-season run is made on the code as it is and kept as the baseline,
`docs/sweep/youth-baseline.txt`. Every later part is compared with it.

Rough numbers from the world file, to be redone from a real career start: about 168,000 club
players, 13,600 at 75+, 1,294 at 80+, and 32 at 85+. Every age from 26 to 30 holds 110 to 136 men of
80+. So **about 110 to 130 players a season must reach 80** for the world to stand still.

**Measured by:** the report exists and the baseline is kept.

*Built:* `FootballLifeModing.Tests/TalentLedger.cs`, written by `TopLeaguesRunTests` beside its
report as `<report>-ledger.txt`. **What the baseline says** (seed 7, the code as of 2026-11-18): the
world's 80+ players fall from 1,294 to 953 in the first season and 629 by the third; 75+ from 13,596
to 8,254. In season one 10 men came into 80+ and 351 went out — 210 by declining, 136 by retiring —
and the old retirement rule took 7,535 players, every man of 38 or more. By season three retirement
is a trickle (the old are gone) and **decline takes about 155 men a season out of 80+**, against
about 30 growing in. An intake of 15-year-olds cannot fix that inside ten seasons — its first boys
are 25 at the end — so the drop is mostly parts 6 and late growth, and the academy is for the
longer run.

**The first run with parts 1 to 4, 6 and 7** (stopped after two seasons, ledger not kept) found the
cause under all of it: **the young hardly grew.** The men who were 20 at the start were 62.5 and two
seasons later 63.1, where the world's own age curve goes from 62.5 at 20 to 64.8 at 22; the men of 24
went from 66.3 to 66.5. Every age from 20 to 26 came out a point or more below the men it replaced,
and 80+ still lost 157 to decline against 33 growing in. Ageing and retirement were not the problem,
and neither was the intake. See part 6, *Growing up*.

### 1. The academy and the yearly intake
A new `CareerGame.Intake.cs`, and the rules in `Sim/Intake.cs`. On each club's intake day (the start
of its season), every club with a league place takes in a year of boys.

- **How many.** Enough that the world's count at ages 17 to 19 stays where the world file has it.
  Shared out by club size: a big club takes more than a village club. On average that is about three
  or four boys a club a year, about 15,000 in the world. This is the *professional-track* intake,
  not a whole youth team: the boys who never become footballers need no row.
- **Who he is.** Aged 15 or 16, named from his country (`NamePool`). Mostly his club's own nation,
  with the share of foreign boys the club has in the source, or more if you choose it (part 7). His
  position follows the club's gaps over the next few years, or your head of youth's focus.
- **What he is.** His *level today* comes from the world's own spread for his age, not from his
  club's level: a 16-year-old at Lens and one at Arsenal start within a few points of each other. He
  is copied from a real player of his position (`TemplatePool`), as fill-ins are now, so the duels
  read a consistent footballer. His *ceiling* is part 2's.
- **Where he goes.** The academy (`youth = 1`). He grows as a youth-team player does now
  (`Growth.Enough`), with the club's coaching and head of youth.

`FillThinSquads` stays, but runs last, after the intake and the summer decisions (part 3). From the
second season on it should make almost nobody.

*Built:* `Sim/Intake.cs` (the rules), `CareerGame.Intake.cs` (`YearlyIntake`, run each 30 June from
`Summer` through `AcademySummer`), boys made by `MakeBoy` in `CareerGame.Youth.cs`. About 16,000 boys
a year. Three seasons in, an academy holds about six boys a club.

**Measured by:** the age pyramid. The counts at 17 to 19 stay within 15% of the start over 10
seasons, and the counts at 20 to 25 refill instead of emptying. `FillThinSquads` makes almost nobody
after season two. Tests: every club gets an intake, the size follows the club, and the same seed
gives the same boys.

### 2. Where talent is born, and what an academy is worth
`Sim/Intake.cs`, read by `Growth.Potential`. A boy's ceiling is rolled as now, but the odds it is
rolled with come from two things:

- **His country's talent.** Measured once from the world file: the share of each nation's players
  aged 24 to 30 who reached 75 or better, smoothed for countries with few players. Brazil, France,
  Spain, England, Argentina and Germany carry the most. A small country carries little, but never
  nothing.
- **His club's academy** (part 3's number). It shifts the odds and nothing more, as it does now: a
  great academy is less brutal, not generous.

The weights are set so that **most future 80+ players come from outside the elite academies,
simply because there are so many more clubs.** The big clubs then buy them. Nothing new is needed
for that, but part 0 checks it happens.

*Built:* `Intake.NationTalent` (worked out each summer from the world's men of 24 to 30) and
`Intake.Odds`; the ceiling is written to `player_growth` the day the boy arrives.

**Measured by:** 80+ inflow per season equals outflow within ±15% over seasons 3 to 10. The world's
counts at 80+ and 85+ stay within ±10% of the start. Each confederation's share of 80+ players stays
within a few points. And of the 80+ players raised outside the top five leagues, most play in them by
23.

### 3. An academy that moves, within limits
Each club gets an **academy rating** (0–100), kept per career, starting from its standing as
`AcademyOf` reads it now. Once a season it moves towards a target made of:

- **the club's standing**, so a club that rises builds a better academy, slowly, and one that falls
  lets it slide;
- **money put into it**: a share of the operating costs ([economy.md](economy.md) already counts "the
  academy" in them). An AI club spends what its finances allow. You set it yourself (part 7);
- **its head of youth** (staff at your club, the standing-based figure elsewhere).

Limits, so ten seasons do not end with every academy perfect:

- It moves only a few points a season, and each point above the club's standing costs more than
  the last.
- Money stops counting well above what a club of its standing could hold. A League Two club cannot
  buy La Masia.
- With no money it sinks back to its standing.
- Its effect is small and only on the odds: about one ceiling roll in a few is better, or every boy
  starts a level or so higher. It never sets a boy's number.

*Built:* `career_academy`, `Intake.Move`, `Intake.MoneyLift`, `CareerGame.MoveAcademies`. An
ordinary year's spending (a tenth of the running costs, what an AI club with money puts in) is worth
nothing; nothing at all is −5; no amount is worth more than +5; a head of youth better than the
club's standing counts at your club only, where staff are real. At most 3 points a season, never more
than 15 above the club's standing.

**Measured by:** the spread of academy ratings after 10 seasons is about as wide as at the start, and
its average is within a few points. A club that went up two divisions has a better academy than it
started with, and no club's rating is far above its standing.

### 4. The summer decision: contract, another year, or release
`CareerGame.Academy.cs` (`PromoteToFillSquads` grows into this). Each summer, after the squad plans
([contracts.md](contracts.md) part 1) and before the window opens, every club but yours looks at its
academy boys aged 17 or over:

| He gets | When |
|---|---|
| **A first professional contract** (`Promote`, three years, `FirstWage`) | His ceiling reaches a *prospect's* level at this club (the test `SquadPlan` uses for the Prospect role), or he is already good enough for its 18, or the club is short in his line. A club short of men to field a side promotes its best boys first. A club with no wage room promotes fewer. |
| **Another year in the academy** | He is 17 or 18, not there yet, but still growing towards it. |
| **Released** | He is 19 and not there, or the club needs the place. He is a free agent, and the world market already signs free agents, so a boy too ordinary for Arsenal can still make a career at Stevenage. |

**The boy has a say** (`Sim/Wishes.cs`, [dressing-room.md](dressing-room.md)). A talented boy with
no path to the side, and other clubs that would have him, may turn down his first contract. His
club then gets training compensation, as in real football. He weighs it with the reasons a senior
man uses about a new deal (playing time, ambition, loyalty).

No academy boy is over 19.

*Built:* `Intake.Decide`, `CareerGame.AcademyDecisions`: each boy is put through `SquadPlan.Of`
beside the club's seniors; starter, cover or prospect is a contract. The boy's own say and training
compensation are not built yet.

**Measured by:** boys promoted, kept, released and refusing per season, by age and ceiling. First
contracts come at about 18 on average. Few boys who could reach 80 are released. Released boys find
clubs at a rate the free-agent figures show. Tests for each rule.

### 5. A young player's place, and his real minutes
Two changes, so that growth reads what actually happens to him:

- **Count the minutes for every club in the world.** Every match the world plays already picks two
  sides for its duels. From now on it also writes down, cheaply, who started and who came on: an
  appearance count and minutes per player per half-season, not the full match detail
  ([match-detail.md](match-detail.md)). `WorldPlayingTime` reads that instead of squad rank, so a
  19-year-old who makes Real Madrid's bench and comes on counts for what he played, and one who
  never gets on counts as never playing. Part 6 reads the same minutes.
- **Prospects go out on loan.** In the window review a club lends a *prospect* (contracts.md part 1)
  who will not get minutes at home to a club where he would play, before it lends anybody else.
  A boy good enough for the 18 stays and is picked like anybody else (`Selection`). A loan is called
  back when a place in the side falls open. Borrowing and recall follow [loans.md](loans.md).

This touches files the market and contracts work is editing (`CareerGame.Loans.cs`,
`CareerGame.Listing.cs`), so it waits until that work is committed.

**Measured by:** ceilings lost by young squad players fall by at least half. Fewer future-80+ boys end
below 80. More prospects are loaned each season. The big clubs' best-18 average age stays within ±0.5
years of 28.3. The 10-season run is no more than a few percent slower for the extra bookkeeping.

### 6. Ageing that depends on the player
`Growth.Step`'s decline and `Growth.Retires` are replaced. The source of truth for the shape is the
world file itself: after 10 seasons, the average level and the number of players at each age from 28
to 40 should look like the start.

**Decline, ability by ability.** Past his peak a man loses some abilities faster than others, and
`ChangeAbilities` / `ChangeAbilitiesInBulk` move each one on its own clock instead of all together:

| Abilities | How they age |
|---|---|
| Pace, acceleration, stamina, jumping | Go first, from about 29, faster after 32 |
| Strength, balance, physical contact | Hold to about 32 |
| Ball control, passing, shooting, technique | Hold to about 32, then slowly |
| Positioning, vision, defensive awareness, composure | Hold longest, and can still rise a little to about 31 |
| Goalkeeping | Hold to about 34 |

A player's *level* is worked out from his abilities as now, so position takes care of itself: a
winger who lives on pace drops faster than a playmaker or a centre-back, and a keeper lasts longest.
Three things move each man's clock:

- **Playing regularly** (part 5's minutes): a man who plays every week loses his physical abilities
  more slowly, and one who sits fades faster.
- **Professionalism** ([dressing-room.md](dressing-room.md)): a professional ages a year or two
  later than a careless man of the same age.
- **Injuries**: long or repeated injuries after 30 take a permanent point off his physical
  abilities. This needs each man's injury days per season to be kept, for the world as for your club.

**Retirement, from what is happening to him.** Each summer every man of 32 or over weighs it up, in
the style of a contract answer (`Sim/Renewal.cs`, `Sim/Wishes.cs`), with no dice:

| | |
|---|---|
| **Nobody wants him** | His deal ends and no club offers one at a level and wage he would accept. He waits as a free agent for a window, then stops. |
| **He has fallen off** | Well below his own best (a peak level is kept in `player_growth`), and hardly playing. |
| **His personality** | Determination and ambition keep a man going towards 40. A low one stops at 33 while still good. |
| **Injuries** | A long injury after 33 can end it. |

*Built:* `Sim/Ageing.cs` and `CareerGame.Ageing.cs`; `Growth.Step` is now the climb alone, and a man
can climb until 32, less the older he is (ceilings of 12 at 21–23, 8 at 24–26, 5 at 27–29, 3 at
30–31, 1 at 32, nothing after; rates of 10% of his room a half-season to 27, 8% to 30, 6% at 31–32).
Retirement is fitted to the world file's own pyramid: of its men of 32, about a fifth have stopped
by 33, half by 35, four in five by 37. The best level each man reaches is kept in `player_peak`.
Not built: injury history (only an injury he has on the day counts), so "long or repeated injuries
take something for good" is still to do.

*Growing up* (refitted after the first run). A man's ceiling (`Growth.Potential`) was one roll,
skewed hard towards nothing so that stars stay rare, and it was the only room anybody had: a typical
20-year-old had about 2.6 points to come and got a quarter of it in two seasons. A small model of
growth (the fitting script is in the hand-over note) gave the same +0.6 over two seasons that the
run showed. The ceiling is now two parts:

- **What an ordinary man of his age still has in him** (`Growth.Ordinary`): 8 at 16, 7 at 17–19, 6.5
  at 20, down half a point a year to 3 at 27, then 2.4, 1, 0.6 and 0.3 to 31. That is the world
  file's age curve from his age to his peak, with what his legs will lose put back, over the share
  of it he reaches in time. Each man gets between half and one and a half times it.
- **The exceptional part**, the old skewed roll at half its size, which is where the academy shows
  (its skew now 2.6 at the best academy and 11 at the worst).

And the climb is steadier: 15% of the room left a half-season to 23, 13% to 27, 12% to 30, 8% at
31–32, times the share he plays. In the model an average man now follows the world's curve within
half a point over four years from any age 16 to 26; the potential tests still hold (a good academy's
boys mostly ordinary, 80+ ten times rarer from a poor one, a 29-year-old with at most a point or two).

*Second pass* (2026-11-19, after one season of the refitted run, kept as
`docs/sweep/youth-growth-1season.txt`). Ordinary men now followed the curve (the men of 20 gained
1.1 in a season, the curve says 1.2), but 80+ still fell 20%. Following each age a year on against
the world file showed two holes: too few young men climbing into 80 at 21 to 25 (of 61 at 24, 67
were 80+ a year later where the file has 87), and the 80s of 32 to 35 falling out twice as fast as
the file's ages say. Three changes:

- **A bug in the ceiling.** The squeeze that makes every point above 76 rarer was applied from 76
  to everybody, so a man already at 79 to 81 was handed a ceiling under his own level about half the
  time, and never grew again. It now squeezes only what is above both 76 and where he already is.
- **Growth follows the man.** The climb is now multiplied by his drive, professionalism and
  determination together: up to a third faster for a driven man, a third slower for one who coasts
  (0.7 + 0.6 × drive). With playing time and coaching, which already counted, that is the three
  factors: some men follow the ordinary curve, some beat it.
- **Good men hold on longer.** Ageing at 31 to 36 is about a quarter slower (pace 1.3 at 31–32 and
  1.9 at 33–34, strength 0.9 and touch 0.7 at 33–34), on top of what playing and professionalism
  already slow it by.

That run (kept as `docs/sweep/youth-growth-5seasons.txt`) held the top five
leagues: every best eleven and median within about ±1 of the start, England's best 1.6 above. But
the world swung the other way: 80+ 1,294 → 1,343 and still rising, 85+ 32 → 60, and 22% more club
players (35.1 names a club → 43.4), because the intake was a fixed two to five boys a club, sixteen
thousand a year, against about seven thousand men retiring.

*Third pass* (2026-11-19):

- **The intake replaces what the world lost** (part 8). Every retirement is recorded with its date
  and last club (`player_retired`), and each summer the world takes in exactly as many boys as men
  stopped over the year: half shared by where they stopped, half by academy rating
  (`Intake.Share`), so every club still brings boys through now and then. Unsigned retirements now
  run before the intake, so they are counted the same summer.
- **85+ a little rarer.** The squeeze above a man's own level is steeper the higher he already is
  (shape 1.6 + 0.12 a point above 76: 2.3 for an 82), so an 83 has less room above him than a 77.

A 5-season run (seed 7, [sweep/youth-balance-5seasons.txt](sweep/youth-balance-5seasons.txt))
measures it, against the start and the run with the fixed intake before it:

| | start | fixed intake, S5 | balanced, S1 | S2 | S3 | S4 | S5 |
|---|---|---|---|---|---|---|---|
| club players | 167,984 | 212,518 | 168,918 | 168,598 | 167,875 | 167,094 | 166,251 |
| retired / made that year | | | 10,450 / 10,192 | 4,634 / 4,533 | 5,967 / 5,821 | 6,881 / 6,719 | 7,713 / 7,541 |
| 85+ | 32 | 72 | 29 | 27 | 40 | 51 | 65 |
| 80–84 | 1,262 | 1,314 | 1,067 | 1,112 | 1,170 | 1,236 | 1,284 |
| 75–79 | 12,302 | | 11,728 | 12,734 | 13,676 | 14,452 | 15,180 |

The world holds its size (names a club 35.1 → 35.0), and the boys made match the men who stopped
each year. 80+ is back to the start's 1,294 by S4 and a little over it by S5. 85+ is down from 72
to 65 but still double the start, and still rising. Every league's best elevens stay within about
±1 of the start; Spain's top club rises to 86.4.

Two things the run shows that this pass did not fix:

- **A thin cohort rolls through.** The source data has few boys of 15 to 17 (63, 1,793 and 7,576 at
  the start, against 15,000 at 19 and 20). Those years are now 20 and 21 (4,955 and 1,797 men, against
  15,000 at the start). That is why 80+ aged 23 or under fell from 94 to 36. The intake fills the
  years below them, so it passes as they age.
- **The oldest retire sooner than in the data.** At the start 3,845 men were 36 or older; by S5
  there are 764. Most retirements fall at 32 to 36.

*Fourth pass* (2026-11-23), after the user's answers on the run above:

- **85+ about 50 for good**, a little more some seasons and a little less others, never near 100.
  A second squeeze above 84 and above where a man already is (`EliteFrom` 84, `EliteShape` 2): a
  ceiling one point past 84 survives it about three times in ten, two points past it half the time.
- **Retirement mostly at 35 to 38, nearer 38; some past 40, mostly goalkeepers.** `Ageing.Retires`
  now has the body's pull reach half on its own at 38, three years later for a goalkeeper. Drive
  moves that from 35 (none) to 41 (full). Still being good keeps a man up to two years more. Only
  falling off without playing, or a long injury, stops a man at 32 to 34. The oldest an outfielder
  plays is 42, a goalkeeper 45. A free agent nobody signs stops after 7 months at 34 or over, and
  after a year at 30 to 33.

A 10-season run (seed 7) measured it, cut short at season 8. Retirements peaked at 36 to 38 as
meant. 85+ stayed at about 30 with `EliteShape` 1 (24 with 2), so it is now 0.5. 80+ held at the
start's 1,300, and the world's size held (165,000). But the average age went 24.5 → 26.9 and was
still rising. Almost none of the intake's boys were released: the 18-year-olds of season 4 add up to
the intake's boys from the first two summers. The cause was the size of the intake and the hole
below 17.

The user's rule for the squad stays as built: a senior stronger than a boy is not released for him,
and a boy whose ceiling reaches about the side's level gets a contract and waits in the squad to
reach it (`SquadPlan` Prospect, to 23).

- **Academies at the start** (`StartingAcademies`). On the career's first day the years of 15 and
  16 are made up to the size of the file's own year of 17 (7,516), shared out by academy rating, the
  boys made exactly as an intake makes them: about 13,200 boys, some 2.9 a club.
- A loan now counts a club's senior squad only, not its academy boys, when deciding whether the
  club has room for a loaned player.

A 10-season run with the starting academies (seed 7; ledger in
[sweep/youth-academy-10seasons.txt](sweep/youth-academy-10seasons.txt)). Its start counts the
academy boys, so the average there is 23.8:

| | start | S1 | S2 | S3 | S4 | S5 | S6 | S7 | S8 | S9 | S10 |
|---|---|---|---|---|---|---|---|---|---|---|---|
| average age | 23.8 | 24.5 | 25.2 | 25.7 | 26.1 | 26.3 | 26.4 | 26.5 | 26.5 | 26.5 | 26.5 |
| 85+ | 32 | 26 | 26 | 34 | 40 | 48 | 54 | 53 | 53 | 47 | 33 |
| 80–84 | 1,262 | 1,092 | 1,128 | 1,173 | 1,258 | 1,298 | 1,319 | 1,248 | 1,167 | 1,042 | 889 |
| club players | 181,206 | 182,262 | 181,215 | 179,703 | 177,347 | 176,858 | 176,190 | 175,095 | 174,656 | 174,783 | 174,667 |
| retired | – | 2,520 | 2,582 | 4,277 | 5,975 | 7,827 | 8,972 | 9,022 | 9,655 | 10,362 | 10,659 |

The average age levels at 26.5 from season 7. To season 6 the leagues' best elevens stay within
about ±1 of the start, but from season 8 talent falls: 80+ ends at 922 against 1,294, 80+ aged 23
or under at 18 against 94, and the top leagues' 80+ at 413 against 748. At season 10 England's 3rd,
6th and median elevens are 2.3, 2.6 and 3.1 below the start, Germany's median 1.6.

**Cause: a wave in the pyramid.** The intake follows the year's retirements, and those were small
in the first summers (2,520 and 2,582), as the file has few men past 33. So the boys taken in during
seasons 1 to 3 are thin year-groups. At season 10 they are 22 to 24 (4,602, 3,050 and 2,195 men,
against 10,000 to 12,000 at the start), just when they should be reaching their best, while the
file's big year-groups are 29 to 33 and declining. The wave would deepen until those thin years pass
their peak, about season 15, then recover.

**Even intake** (`Intake.WorldIntake`): the world takes in its club players over `CareerYears` (20)
each year, about 9,000 boys, shared out half where men stopped and half by academy. A 10-season run
([sweep/youth-even-intake-10seasons.txt](sweep/youth-even-intake-10seasons.txt)):

| | start | S2 | S4 | S6 | S8 | S9 | S10 |
|---|---|---|---|---|---|---|---|
| average age | 23.8 | 24.6 | 25.2 | 25.6 | 25.9 | 26.1 | 26.2 |
| 85+ | 32 | 26 | 41 | 50 | 49 | 43 | 32 |
| 80–84 | 1,262 | 1,108 | 1,242 | 1,314 | 1,178 | 1,050 | 934 |
| club players | 181,206 | 194,142 | 198,440 | 197,522 | 194,640 | 192,570 | 189,594 |

The year-groups are now even (8,000 to 9,000 at every age from 16 to 25), but 80+ fell the same way.
So the wave was not the cause. **The cause: the intake's boys rarely become good.** At 25 they were
75 or better 6% of the time and 80 or better 0.3%, against 10% and 0.9% for the file's own men of 25.
Ten seasons on, 95,000 made-up men were at clubs, and 106 of them were 80+. `Growth.Potential` was
read off every player in the file, its 256,000 free agents among them, and an academy boy is made
for a club. A boy of 16 at 58 from an ordinary academy had a ceiling of 75+ 8% of the time and 80+
0.4%; the club world's men at their peak are 75+ about one in seven and 80+ one in fifty.

**Fix** (`BoysExceptional`, `FarBelow`, `FarShape`): a boy of 15 or 16 gets 0.9 of his age's
headroom in the exceptional roll instead of 0.5, so the same boy's ceiling is 75+ about 15% of the
time and 80+ about 3%. And the elite squeeze grows steeper a point for every level he is below 70, so
85+ stays about one boy in a thousand: a boy of 58 with room to be 88 is a guess ten years away. A
man already 70 or better is squeezed as before.

A 10-season run with it ([sweep/youth-boys-ceilings-10seasons.txt](sweep/youth-boys-ceilings-10seasons.txt)):

| | start | S2 | S4 | S6 | S7 | S8 | S9 | S10 |
|---|---|---|---|---|---|---|---|---|
| average age | 23.8 | 24.6 | 25.2 | 25.6 | 25.7 | 25.9 | 26.1 | 26.2 |
| 85+ | 32 | 26 | 41 | 54 | 55 | 53 | 46 | 37 |
| 80+ | 1,294 | 1,142 | 1,274 | 1,430 | 1,492 | 1,521 | 1,598 | 1,639 |
| 80+ in the top 5 leagues | 748 | 725 | 711 | 708 | 698 | 665 | 670 | 638 |
| 80+ aged 23 or under | 94 | 72 | 61 | 90 | 210 | 274 | 293 | 310 |
| club players | 181,206 | 193,977 | 198,536 | 197,865 | 196,352 | 195,307 | 193,929 | 191,269 |

The boys now become what the men they replace were: 765 made-up men are 80+ at season 10. But the
world overshoots and is still rising (+27%), and too many of them are young (310 aged 23 or under
against 94). 85+ falls at the end, from 55 to 37: the file's stars stop before the boys with an 85
ceiling (65 of 21 or under) get there. And the top five leagues hold fewer of the 80+, 638 against
748 (39% of them against 58%): the good young men stay at the clubs that raised them. England is
weakest at season 10, its 6th and median elevens 3.1 and 2.5 below the start; Spain, France,
Italy and Germany are within about ±1, some above.

**Decided: the average age settles at about 26.5 to 27.** With a world of stable size, careers to
35–38 and seniors kept while they are stronger than the boys, the average cannot stay at the file's
24.5. That figure comes from many weaker men leaving professional football in their 20s, which the
user chose not to bring back. So "young men who don't make it leave football" below is not
built, and the average age is not a target to tune against.

**The thin age group: causes and possible fixes.** The world file has almost no club players under
18: 3 at 14, 63 at 15, 1,731 at 16, 7,516 at 17, then 12,854 at 18 and 15,000 a year at 19 to 21.
Its free agents thin out the same way (276 at 16, 2,013 at 17, 9,743 at 19).

Probable causes:

1. **The game file lists first-team squads, not academies.** Real clubs have boys of 15 to 17, but
   the file barely holds any. That gap is the hole now rolling up the pyramid.
2. **The intake is the size of the year's retirements, about 5,000 to 8,000.** The file's
   year-groups at 19 to 22 are twice that. Once the hole has passed, every new year-group is still
   about half the size of the ones in the file. The world gets older (24.5 → 25.6 in five seasons),
   and later retirement makes the intake smaller still.
3. **Young men hardly ever drop out.** In the real world many players of 19 to 24 are released and
   leave professional football. That is why the file is wide at 19 to 21 and narrows after. Here a
   young man stops only after two years unsigned, so few leave, and the intake that replaces them
   stays small.

Possible fixes, which go together:

- **An academy at the career's start** (fixes 1). On the first day every club gets the boys of 15
  to 18 the file lacks, made the same way as an intake: from the club's academy rating and its
  country's talent. Each club gets enough to bring its year-groups up to the size of the file's own
  at 18 and 19. This was already listed as open.
- **Young men who don't make it leave football** (fixes 2 and 3). A man of 19 to 24 who doesn't
  play, has stalled well below his ceiling and is not wanted stops, from those factors as
  retirement does. The balanced intake already counts every man who stops, so it grows to match,
  and the pyramid keeps the file's shape: wide young, thinning later.
- Smaller alternatives: let the intake include some 17-year-olds, or have clubs sign young free
  agents into thin year-groups first. These smooth the hole but leave the year-groups half-size.

**Measured by:** the tracked cohorts and the age pyramid. After 10 seasons the average level at each
age from 28 to 36 is within 1 of the start, the counts within 15%, and retirements spread over 33 to
40 as the start's ages suggest. There are still a few 80+ men past 33. Tests: a professional who plays
outlasts a careless one on the bench, a winger declines faster than a centre-back of the same level,
and a wanted, fit 35-year-old with drive does not retire.

### 7. Your own academy
The academy screen already exists (`CareerGame.Academy()`, promote and release). What it adds:

- **Intake day.** A message names the boys who arrived, with position, age, and ceiling as a range
  (`Growth.Range`, as wide as your assistant is poor at judging, `TrainingRules.PotentialSpread`). The
  head of youth picks out one or two worth watching.
- **The summer decision** (part 4) is yours for your boys. The screen marks who is 19 and must be
  decided on now, and who might refuse.
- **Focus.** You tell your head of youth what to look for: positions, and local or foreign boys. It
  changes who arrives next year, not how good they are.
- **Investment.** What you put into the academy each season, from the club's budget, and what it is
  doing to the rating (part 3). The board can make it an objective
  ([objectives.md](objectives.md)).
- **News**: the world's most promising intakes, and first contracts at well-known clubs.

*Built:* the academy screen's header shows the rating, four levels of spending (nothing, ordinary,
generous, lavish) and the head of youth's focus (a line of the pitch, or boys from abroad);
`SetAcademyPlan`, `POST /api/career/academy/plan`. An intake-day message lists your new boys with
their ranges. Not built: the head of youth picking out the one or two to watch, the board asking for
it, and world news of the best intakes.

**Measured by:** tests that your intake, decisions and investment follow the same rules as
everybody else's, and the screens checked in the career app.

### 8. Keeping the world the same size
An intake adds about 15,000 boys a year. The world must lose about as many, to retirement (part 6),
to released boys and to men nobody signs. Otherwise squads, the database and the run time grow every
season.

- A man who has been without a club for a full season leaves the world: at 30 or over he retires,
  and younger he drops out of football.
- The intake and `FillThinSquads` use one squad shape (`YouthShape`), so they never fight over the
  same places.

*Built:* `Ageing.UnsignedRetires`, `CareerGame.UnsignedRetirements`, for men let go during the career
only. The world file's own 256,000 free agents are left alone: when they last had a club is not known,
and they are the pool the world signs from. Three seasons with the intake put names per club at 42
(36 seniors, 6 in the academy) against 35 at the start, so this part is still open.

**Measured by:** names, seniors and academy per club and free agents in the world all stay within
10% of the start over 10 seasons. The 10-season run takes no more than about 10% longer than its 44
minutes now.

## Order

0 first, before any rule changes, so there is a baseline. Then 1 and 4 together (the academy and
the decision about each boy), with 2 inside 1. 3 next, as its effect is small and needs 1 to be
seen. 5 waits until the market and contracts work is committed. 6 needs 5's minutes, so it comes
after. 7 follows 1 to 4. 8 runs alongside each part.

Each part ends with a 10-season run (seed 7; seeds 1 to 4 for the last check), compared with the
baseline. **The plan is done when, over 10 seasons,** every league's 1st, 3rd and 6th best elevens
and its median are within ±1 level of 2026/27, the big clubs' average age is within ±0.5 years, and
the world's counts at 75+, 80+ and 85+ are within ±10%.

## Still open

- **How big each club's intake is.** By size of club, roughly three or four, is the working rule.
  Whether it also follows the academy rating (more boys, not only better ones) is to be decided in
  part 3.
- **Big clubs signing boys of 16 to 18 from other academies**, with compensation. Real, but a market
  feature. Leave it out unless part 2 shows the big clubs are not getting their share of stars by
  buying them at 19 to 21.
- **U18 and U21 matches** stay on the roadmap. The academy's boys grow at a youth-team rate without
  them.
- **What "a level and wage he would accept" is for an old free agent** (part 6) should come from the
  wage expectations by age that the market session is changing now.
- **Generated faces and exporting made-up boys to FL26** are the game's side, not the simulation's
  ([import-newlife.md](import-newlife.md)).
