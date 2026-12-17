# The match engine

Status: 2026-10-28. Code: `FootballLifeModing.Engine/Sim/MatchEngine.cs`, `Sim/Abilities.cs`.
Calibration: `FootballLifeModing.Tests/MatchCalibrationTests.cs`.

## How a match is played

A match is a run of **possessions** on a running clock (seconds). The ball is in one of four
zones from the side with it: its own third, midfield, the final third, the other box. Each step of
a possession is an **action**, and every action is a **duel between two players**: the one on the
ball (or the one it's meant for) and the opponent who meets him there.

| Action | Where | Attacker's numbers | Defender's numbers | If it fails |
|---|---|---|---|---|
| Short pass (keep the ball) | any third | passing | pressing | turnover, or out |
| Pass forward | own third → box | passing + the receiver's movement | marking | cut out where it was going |
| Carry | own third, midfield | dribbling, pace | tackling | tackled, or fouled |
| Long ball | own third, midfield | lofted pass + the target's aerial play or pace | aerial defending | won by the defence, or out |
| Through ball | final third | passing + the runner's movement and pace | marking (a high line helps the runner) | cut out, or offside |
| Take-on into the box | final third | dribbling | tackling | tackled, fouled (penalty), or a corner |
| Cross | final third (wide players most) | crossing, then the target's heading | marking, then aerial defending and the keeper's claiming | cleared, a corner, or the second ball |
| Shot from distance | final third | long shooting | (keeper) | blocked, wide, saved |
| Counter-attack | after winning the ball | pace + the passer | marking, worse if their side has men forward | a tactical foul (often a booking) |

- **The odds of a duel.** Each action has its own base odds. The ability gap between the two
  players moves them by `Skill · DuelCap · tanh(gap / DuelCap)` on the log-odds scale — 0.08 a point,
  counting nearly in full up to about ten points and levelling off past it, so a far better player
  still loses the ball now and then (see *Strength and the result* below). Every duel also takes the
  same small shift against the side with the ball (`Difficulty`, 0.15) — the same for every side
  and level, so that real squads create the 25–27 shots a match a top league does. Both sides' plans shift them further. On top come home advantage, being
  a man down, and the last half hour, when legs and concentration go.
- **What the players bring.** They play with their real 25 abilities, minus being out of position,
  tiredness and bad form. Tiredness is read from his fitness at that minute: a little off
  everything, a good deal off his speed, acceleration, spring and strength (*Fitness* below).
- **Who meets whom.** Who is on the ball depends on the zone: defenders and the keeper at the back,
  midfielders in the middle, forwards up top. His opponent is chosen the same way, from the
  same flank more often than not: a left winger usually meets the other side's right-back.
- **Shots.** A shot is worth what such a chance is usually worth (its **xG**):
  - an ordinary shot in the box 0.105
  - a cut-back 0.24
  - one-on-one 0.28
  - a header 0.11
  - a corner header 0.085
  - long range 0.032
  - a penalty 0.76
  - a rebound 0.30

  How much room the shooter had adjusts it. Whether it goes in then depends on the shooter's
  finishing against the keeper's shot-stopping, measured from the usual gap between them in the
  real data (keepers rate about 6 above their level, shooters below theirs). So goals match xG
  over a season, and a great finisher beats it.
- **Set pieces.** Corners, free kicks (a few shot directly, most crossed), penalties, rebounds,
  blocks, saves and goal kicks each restart play in the right place.
- **Fouls and cards.** They come from duels the defender loses, by his temper next to his own
  level: aggression above his level means more fouls. Pressing and tactical fouls on a counter
  add more; most fouls are free kicks, and a few in the box are penalties.
- **Instructions:**
  - **Mentality:** sending men forward makes the final third easier for you and harder for them at
    the back, and sitting deep the opposite.
  - **Pressing:** pressing high wins the ball higher, fouls more and tires players; sitting off
    gives the other side time on the ball and wins it back deep.
  - **Defensive line:** a high line lets through balls and long balls in, and wins the ball back
    higher up the pitch; a deep one closes them and wins it back on its own edge of the box
    (`WinHeight`).
  - **Passing:** short passing keeps the ball and arrives better placed; direct football skips the
    midfield.
  - **Tempo and width:** fast tempo means fewer, quicker passes; a wide side crosses more, and
    better, for stretching the defence; a narrow one gives the flanks away to the other side's crosses.
  - **Counter:** breaks a little more often.
  - **Every instruction is a trade.** Against the whole field of styles with equal players, each
    option is worth within about ±2 points a season, and the eight styles within about ±3
    (`No_way_of_playing_is_worth_a_season_on_its_own`). Before this they ran from 44 points for the
    gegenpress to 63 for the counter-attack, which was enough to put Fulham above Manchester City.
  - **Game state:** a computer-run side sits on a lead late on and chases a deficit.
  - **Computer managers** each have a style of their own (an attacking pressing side, a deep
    counter-attacking one, a fast direct one, and so on). Each instruction moves a match by a few
    tenths of a goal, so that a league of mixed styles still scores like a real one.
- **Substitutions.** An injured player is replaced once, at once. The computer makes about four
  changes a side (four and a half when it presses high and fast), four in five after the hour, the
  tiredest legs first and the sooner the more tired they are; one in ten sides changes a man at
  half-time. No side ever has more than 11 on the pitch: the old engine could fill one injury
  several times over.

### Captain, takers and a shape the side knows

- **Takers.** On the Tactics screen you can name a captain and the men who take the penalties,
  free kicks and corners (`CareerGame.MatchDay`, table `career_set_pieces`, one row for the club
  and one for the country). A man you name takes the job while he is on the pitch. If he is off,
  or you named nobody, the job goes to the best man on the pitch for it. That is the same rule
  every club in the world plays by. The Penalty Specialist skill adds 6 to a penalty and, in a
  shoot-out, to the chance of scoring.
- **Captain.** If the man wearing the armband has the game's Captaincy skill, the side tires 10%
  more slowly and fouls 10% less rashly. Without the skill the armband changes nothing. If you
  take the armband from a man, he loses 3 morale, plus 1.5 for each season he has been at the
  club (up to six). The new captain gains 3.
- **Familiarity.** Defenders and midfielders lose up to 4 points, in proportion to how much of
  the shape the side has still to learn. Keepers and forwards don't lose any. A club the computer
  runs knows its shape fully, unless its manager or its shape is newer than the career. In that
  case it starts at 60% and learns the shape over eight weeks. Your club begins knowing the shape
  it played before you came (`career_drill`). A new shape starts from the share of places it has
  in common with the best shape the side knows. Each match played in a shape closes 15% of what
  is left to learn, and each week of training closes 6%. Shapes the side doesn't play lose 1
  point a match, down to 30%. A country is not tracked.

## Fitness

Everything about fitness is in one place, `Sim/FitnessRules.cs`.

- **What a match takes.** A minute costs `0.72 × √effort × stamina × workload` points of fitness
  (0–100). Effort is the plan's pressing and tempo (`TeamPlan.Effort`), counted by its square root
  so that a press tires a side without leaving it on the floor; stamina runs from a fifth slower at
  90 to a quarter faster at 50; wide men run 10% more, centre-backs 15% less and keepers a quarter
  as much. A midfielder, forward or full-back who plays the whole 90 of a standard match finishes on
  30–40 (centre-backs about 45, the spread of the outfield 31–52); with a high, fast press 22–42,
  median 30. Under 30 the risk of injury is nearly doubled.
- **What it costs.** From 100 down, every point takes 0.025 off all his abilities and 0.10 more off
  speed, acceleration, jump and physical contact (`Playing.Legs`). At 35 that is a point and a half
  off his passing and eight off his pace: a fresh winger off the bench runs past a tired full-back.
  The duels read it, so it is a footrace he loses, never a flat penalty on the side.
- **Substitutions.** The computer changes about four men a side (four and a half when pressing),
  four in five after the hour, sooner the more tired its tiredest man is under 62.
- **What he carries home.** Six-tenths of what the match took (`FitnessRules.Drain`, about 38 for a
  midfielder's full 90): breath and fuel come back within hours, muscle damage and soreness take
  most of a week.
- **What comes back.** A night gives back a share of what he is short of (`FitnessRules.Recover`):
  two-fifths when he is nearly fresh, less the deeper he is in it, never under 0.15. A man a little
  tired is soon himself; one with a match on top of a match comes back slowly. Playing every minute
  of Saturday, Wednesday, Saturday, then a free week, he starts on 100, 86, 68 and 83. Kept up, he
  starts each match on about 94 at one a week and sinks to 55 on Saturdays and Wednesdays.
- **Matches played in FL27.** The game tires its players itself, so their abilities go to it as
  they are and its lineup screen shows their real level; each man's fitness goes in the squad file
  only as information (`fitness`). Afterwards the minutes it reports drain him here as above.
- **The hook.** How fast it comes back is one factor, `FitnessRules.KeptOvernight(fitness, factor)`:
  1 for every club of the world; for yours the fitness coach and the week's work
  (`TrainingRules.Recovery`) times the medical department (`Facilities.Recovery`). Anything else
  that should speed it, such as a training ground, multiplies in there.
- **Measured** (`FitnessTests`). An XI that never rotates through Saturdays and Wednesdays wins 26%
  of home matches against the same players fresh, against 40%. Before this change a full 90 ended
  on 75 for everybody, keepers included; fitness came back eight points a day, so the same XI
  started every match on 96–100 and lost nothing; and a man on 75 played a third of a level below
  himself.

## Every match in the world

Every match is played by this engine: your own, every other league's, the domestic cups, the
league play-offs and the continental competitions (`CareerGame.WorldSeason.cs`, `PlayWorld`).
There is no shortcut from team ratings any more.

- **Squads.** Each club fields its own players as they are on the day: injured and banned men
  miss out, tired ones play worse. The computer picks its best XI in its formation and the best of
  the rest for the bench.
- **Stand-ins.** A club the database has too few players for, or no fit keeper, gets typical
  players of its own level (negative ids). They play, but are never saved as players.
- **What is kept.** A world league match is saved like one of yours: score, scorers, cards,
  injuries, every player's line and the match stats. It changes the players' fitness, form and
  bans too. A world cup or continental tie keeps its score, extra time and shoot-out, but no
  player lines, because it has no fixture of its own.
- **Ties.** A first leg or a group match is just a match. The match that settles a tie is played
  under its round's rule, with the first leg counted in: extra time and penalties on the pitch,
  or straight to penalties. A round that is replayed plays the replay at the other ground. A final
  at a neutral ground has no home edge (`MatchState.Neutral`).
- **Speed.** The matches of a day are played in parallel and saved in one batch (`Save` over a
  list). On the real career (about 72,000 world league matches a season) the rest of a season,
  5 December to 30 June, took 4 min 11 s: 40,062 league matches plus every cup and continental
  round. That was on a busy machine, so roughly 6 ms per match all told. The database grows by
  about 100 MB for those 40,000 matches.

## What a tie's score means

A knockout tie carries three numbers, and the difference between them is where most of the bugs
in this area have come from.

- **The score** — `home_goals` / `away_goals`.
- **What extra time added** — `extra_home_goals` / `extra_away_goals`, stored the *tie's* way
  round even for a second leg played the other way round.
- **The shoot-out** — `pens_home` / `pens_away`, which is never part of a score. A tie that
  never went to penalties is written `0–0`, so a level pair is how we know there wasn't one.

A match that goes to extra time finishes at 120 minutes, so **the post-extra-time score is the
result**; the ninety minutes are the footnote. Anywhere a tie is shown, the number in the score
column includes extra time, marked `a.e.t.`, with the shoot-out beside it in brackets:
`1–0 (a.e.t.)`, `2–2 (a.e.t., 6–5p)`, and over two legs `2–1 (3–2, a.e.t.)`
(`career/app/core/cup-legs.ts` for the domestic cups, `career/app/pages/world-body.ts` for the
continental ones).

### The two tables keep extra time differently

| | `career_cup_tie` (domestic cups) | `career_cont_match` (continental) |
|---|---|---|
| `home_goals` | the **ninety minutes only** | the **whole match**, extra time already in it |
| `extra_*` | **added** to the score | a **subset** of the score, there so it can be said |

`PlayTieMatch` makes the first explicit — `(h, a) = (r.HomeGoals - extraHome, r.AwayGoals -
extraAway)`. In the continental table every path writes the whole match: `PlayContinentalMatches`
stores the score with its extra time in it, and `DecideTies`, when it plays out a tie still level
after the last leg (a night of yours whose score was entered by hand, with no shoot-out on it),
adds that extra time into the last leg's score as well as noting it apart. Nothing reading
`career_cont_match` may add `extra_*` to the score: the coefficients, the club ranking, the
world club cup's points, the trophy screen and the continental screen all read `home_goals` as
it is, and the screen says `a.e.t.` beside it.

Saves from before this was settled are put right once on opening (`cont_extra_in_score` in
`meta`, `WorldDb.PutContinentalExtraTimeInTheScore`). A tie played out after a level aggregate
had its extra time written beside the score; it is found by being decided in extra time on a
level aggregate, or by extra-time goals outnumbering a side's whole score, and moved into it. A
leg whose extra time was level and went to penalties cannot be told from one goalless after
ninety minutes, and is left alone: either way it reads as a draw.

## Calibration (per team per match)

| | Engine, equal sides | Real squads, AI styles (Championship pairs) | World season, real career | Real |
|---|---|---|---|---|
| Goals | 1.34 | 1.5–1.75 | 1.45 | 1.3–1.65 |
| Shots / on target | 11.9 / 4.1 | 13–15 / 4.5–5 | 12.7 / – | 12.5–13.5 / 4.3–4.7 |
| xG | 1.43 | 1.6–1.8 | 1.57 | ≈ goals |
| Corners / fouls | 5.0 / 12.0 | 5.2 / 11–12 | – / 12.8 | 5 / 11–12 |
| Yellows / reds / penalties | 1.86 / 0.076 / 0.15 | 1.7 / 0.065 / 0.17 | | 1.8–2.1 / 0.07 / 0.15 |
| Home win / draw | 42 / 24 % | | 45 / 21 % | 44 / 26 % |
| Ball in play | 54 min | 53 min | | 54–56 min |

- **The whole world** (measured 2026-12-14 on a five-season world save, about 77,000 league
  matches a season) scores 2.9 goals a league match, 2.88–2.95 every season, and goals come to
  1.01 of xG. Top divisions 3.02, the fourth level 2.79; domestic cups 2.98, continental matches
  3.2. The old figure of 3.4, and 4.6 where a side's keeper was far below it, predate clubs
  keeping their keepers.
- **A few countries still score too much in their first seasons**: India 5.0, Hong Kong 4.5,
  Vietnam 4.3, Cambodia 4.5, with goals up to 1.5 of xG. The source data gives their sides of
  foreign imports local keepers up to fifteen levels below them (617 of the world's 4,834 clubs
  start with their best keeper ten or more below their eleven). The world market now signs such a
  club a better keeper even where none good enough to start can be had (docs/managers.md, *Every
  line covered*); India came down from 4.0 to 3.05 in a season. Where the best shooters' finishing
  is level with the keepers' shot-stopping, as in Hong Kong and Vietnam, every chance is worth
  about half as much again as its xG whatever the keepers' levels: the shot sets the usual gap at
  thirteen (`Shot`), and nothing narrows it there.
- **The AI styles** together score 2.8 a match between equal synthetic sides, against 2.7 for two
  default sides.
- **Strength and the result.** In this database a division is about three levels below the one
  above it (Premier League 81, Championship 77, League One 75, League Two 72), and a league's
  strongest and weakest sides are about six apart. What a stronger side gets out of a match is
  whatever its players win in their duels; nothing is set per club. Real squads, a few thousand
  matches each (`MatchupRunTests`):

  | Match | Gap | Stronger side's W/D/L |
  |---|---|---|
  | Liverpool v Crystal Palace | 3.0 | 57 / 20 / 22 |
  | Liverpool v Hull | 5.6 | 71 / 19 / 9 |
  | Real Madrid v Málaga | 7.7 | 80 / 13 / 6 |
  | A Premier League side away at a National League one (synthetic) | 12 | 96 / 3 / 1, 47% by 4+ |

  Over a season a level of the side a club actually fields is worth about 6–7 points (4.5–8.7), and the strongest
  squad of each top-five league wins its first season. The gap used to stop counting past about four
  points (`DuelCap` 4): a world-class winger beat a full-back twenty points slower barely more often
  than one five points slower, a level was worth about five points a season, and Liverpool, Real
  Madrid and Inter finished 10th, 14th and 12th with the best squads in their leagues.
- **Everything else counted in levels was scaled with it.** Out of position a man loses nothing in
  a position he plays as well, a level in one he can play and four in one he cannot (it was 1, 5
  and 14); form and morale are worth up to half a level each (it was two). Left as they were, a
  winger in wide midfield cost five levels — City's XI played two and a half below its best eleven
  — and his own abilities, which the duel already reads, were being counted against him twice.
- **Tiredness** is now read ability by ability (*Fitness* below). In levels, for picking a side
  (`SquadPlayer.Fatigue`), a man at 80 is about a level down. It was once four times
  what it became while a level was worth a quarter as much, and it sank every club with European
  football; then for a while it was a level for every 25 points under 90, which was nothing at all.
- **Speed:** about 1.5 ms per match for the engine alone.
