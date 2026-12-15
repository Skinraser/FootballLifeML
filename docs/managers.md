# The other dugouts

Every club in the world is managed by somebody, and he has a way of going about it. It decides the
shape his side plays, the instructions it plays with, which places he goes shopping for and which of
two players of the same level he comes back with.

A club gets the manager **its squad suits** (`AssignStyles`, `CareerGame.Managers`), chosen when a
career starts and kept in `career_style` (schema 53); a save from before that is given them the next
time it is opened. Each style is scored against the squad in level points (`StyleFits`):

- the strength of the best XI in the style's shape — a squad of wingers fits a front three;
- what that XI has of the abilities the style looks for, 0.15 a point — quick players for the
  counter-attack, passers for possession;
- how the XI's age sits with the age the style leans towards, at 40% of what it counts when he buys.

A club's scores are held against **the average of its own league's clubs**, and it gets the style it
suits better than its rivals do, with up to 0.6 of a level of chance between two that are close.
Held against the whole world instead, every top-flight squad passes better than most and nearly all
of them got the possession man; held against nothing, most squads are built for a 4-3-3 and half
the world got the same two styles. With the league as the yardstick all eight turn up in every big
league: City's wingers get wing play, Barcelona and Bayern possession, Inter a back five.

Before this a style was a draw from the career's seed and the club's id, so a squad built for one way
of playing was as likely to be handed any other — and one of them, at the time, was worth twenty
points a season more than another (docs/match-engine.md).

What it replaced was arithmetic on the club's id. The XI came out of `Formations.All[clubId % 3]`
and the instructions out of `TeamPlan.Ai(clubId % 6)`, so every league was the same three formations
in the same order, with nothing behind any of them, and every squad in the world was built towards
the same seven defenders, seven midfielders and four forwards.

## The styles

`Sim/ManagerStyles.cs`. Eight of them, deliberately few and plain: a manager you never meet needs to
be recognisable from the touchline, not modelled to the last detail.

| | Shape | Plays it | Looks for |
|---|---|---|---|
| **Possession** | 4-3-3 | High press, high line, slow tempo, short passing | Passing, tight possession, control |
| **Gegenpress** | 4-2-3-1 | Attacking, high press, high line, fast | Stamina, pace, ball-winning · young |
| **Counter-attack** | 4-4-2 | Defensive, low press, deep, direct, counters | Pace, acceleration |
| **Low block** | 5-3-2 | Defensive, deep, narrow, slow | Defensive awareness, strength, heading · experienced |
| **Direct** | 4-4-2 | Balanced, fast, wide, direct | Heading, power, strength |
| **Wing play** | 4-2-3-1 | Attacking, wide | Pace, crossing, dribbling |
| **Youth project** | 4-3-3 | Balanced, high press | Pace and stamina · strongly young |
| **Pragmatist** | 4-1-2-1-2 | Balanced throughout | Nothing in particular |

A style is one record holding the three things that hang together — the `Formation`, the `TeamPlan`
the match engine reads, and what he weighs in a player (`Looks` and `AgeTilt`). They are not three
settings that happen to sit side by side: the shape is also what his squad needs, which is why the
counter-attacker's two up top and the possession manager's front three send them to different
markets.

## What a manager makes of a player

`ManagerStyle.Fit(level, age, abilities)`, in level points either side of a player's level.

- **What he is good at.** Each entry in `Looks` is worth its weight at an ability of 99 against 50,
  so a 95-pace winger is worth about two levels more to a counter-attacker than a 50-pace one, and
  nothing at all to the man who plays a low block.
- **How old he is.** `AgeTilt` is a slope, not a cliff, with its ends at 20 and 34. Negative builds
  with young players, positive buys men who have done it before. The youth project's −2.6 is the
  strongest opinion anybody holds about anything.
- A player nobody has recorded any abilities for is judged on his level and his age alone, as he is
  everywhere else in the engine.

His level is still most of the decision. `Fit` is what decides between players of a level, which is
what a transfer market mostly consists of.

## What he does with it

- **The XI** (`BestXi`, `CareerGame.Matches`) — his best fit eleven in the shape he plays now
  (`ShapeOf`).
- **Changing the shape** (`ReviewShapes`, `CareerGame.Shapes`, every Monday) — he starts in his
  style's formation. After six league matches in a shape it is judged against what his squad should
  take: about 2.2 points a game for the strongest squad of the league down to 0.9 for the weakest
  (`ExpectedPointsPerGame`). Short of that by more than 0.7 a game, he tries the formation his players
  fit best of the ones he is not playing, keeps his instructions, and gives the new shape six
  matches of its own. It is kept in `career_shape` (schema 52), so it carries across saves and into
  the next season.
- **Looking again after signings** (`RefitAfterSignings`, the same Monday review) — a club that has
  signed somebody in the past week sets its squad, every man fresh, against every shape. If another
  fits better by 0.35 of a level across the XI — one man who would otherwise play somewhere he
  cannot, or a few somewhere he only can — he changes to it. A side that bought two wingers plays a front three.
- **The XI from match to match** (`BestXi`) — picked again before every match on each man's level
  on the day: his position in the shape, his fitness, his recent form and his morale. A new signing
  is in the squad for the next one. Over a season the big clubs change two or three starters a
  match and use fifteen to seventeen.
- **The instructions** (`SideOf`, `AiSide`) — the `TeamPlan` of his style, so a side set up to
  counter really does sit deep and break, and the match engine reads it the same way it reads yours.
- **What the squad is short of** (`Needs`, `CareerGame.Managers`) — his shape, two deep in every
  place he plays and one spare keeper, against what the club actually holds. A squad that fits a
  4-4-2 is two wingers short for a man who wants a front three and a centre-back short for one who
  wants a back five.
- **When he can sign at all** (`TradeIn`, `CareerGame.WorldMarket`) — a club whose first team
  (players within twelve levels of its best eleven) is already 24 strong signs only a man who would
  walk into that eleven: it goes for the line of its shape whose weakest starter is weakest
  (`LineCover.Weakest`), and only for a man better than him (`LineCover.WouldStart`). It used to
  shop for a position drawn from its manager's wishes and sign anybody at the level of its eleven,
  which is how Real Madrid came to own six first-choice central midfielders and play two of them out
  wide, three levels below its best eleven. It used to be a head count of everyone on the books, and the source data
  lists whole clubs with their youth and reserves: City carry 55 names, Liverpool 64, so every big
  club in the world was always "full", and in four seasons the top five leagues made one signing.
  Its wage room is read off what it really pays (`career_club.wage_bill`), not off a first-team wage
  for every one of those names.
- **Where he looks** — at home for most players, as before; and at players of level 75 or better
  anywhere in the world (`KnownAbroad`), who are known everywhere. A club asks what it wants for its
  best three as before, and lets a man who starts for it go only to a club at least as strong as
  itself: stars move up, squad players move on. Who starts is read off its shape — the best of each
  line, as many as the shape plays there — so a sixth good central midfielder is a squad player
  and can be sold. A man moves once in a window and may move again
  in the next one (`SettlingSince`): bought in the summer he can go in January, bought in January
  he can go in the summer. Before any rule one player went round five clubs in a summer.
- **Buying a man back** (`BuyBackReason`) — for two years after selling a man a club needs a
  reason to have him back: it is short of starters in his line and he would start there, he has
  become three levels better than the player it sold (the level is kept with each transfer), or he
  comes on a free. Without one it does not; Frimpong went from Liverpool to Arsenal and back inside
  seven months. A club never sells a man whose line it would leave short in the first place
  (*Every line covered*, below).
- **Every line covered** (`Sim/LineCover.cs`, both markets) — a line is the keeper,
  the centre-backs, the full-backs, the holding and the central midfield, the wide men, the
  attacking midfield and the forwards. A man is a starter for his line when he is within six levels
  of his side's eleven, and the shape the club plays says how many starters each line needs: a
  4-3-3 two centre-backs, a 5-3-2 three. A club short in any line goes for that line first, on any
  day it can trade, and only for a man good enough to start, looking as far down as a starter may be
  (six below its eleven, not the usual three: the world's best keepers are 83–85, so a side whose
  eleven is 85 could otherwise never find one); if nobody is to be had it shops as it otherwise
  would. A world club short of a keeper takes one three levels better than its best where no
  starter can be had, looking at most twenty below its eleven (`KeeperGain`, `KeeperReach`): the
  source data gives sides of foreign imports in India, Hong Kong, Malaysia and Vietnam keepers
  fifteen levels below them, none better was ever for sale where they looked, and they kept them
  season after season, conceding goals no real side does (docs/match-engine.md). A club never sells a man whose line it would leave short — whether he stays at the end of
  his contract is a matter of talks he has a say in (docs/contracts.md) — and never keeps fewer than two keepers fit for its first team (within twelve levels of
  its eleven; the academy's boys do not count). Counting them was how Real Madrid, with four academy
  keepers rated 53–70, sold Lunin in July, lost Courtois to retirement in June and played a 57 in
  goal for the next two seasons. It came from City, who sold their
  keeper, let the next two go on frees, played two academy keepers rated 40, let in a hundred and one
  and went down; and Werder Bremen, who did the same and took no points at all.
- **Who he signs** (`TryBuy` in `CareerGame.Market`, `Sign` in `CareerGame.WorldMarket`) —
  candidates in those positions, ranked by level plus `Fit`, and the pick is the better of two draws
  so the best fit usually wins but not always. In your own league the abilities come with the
  candidates; out in the world the pool is a whole country read at once, so there his eye comes down
  to the shape he needs and the age he leans towards.

## The men themselves (2026-12-11)

> Planned 2026-12-15: the standing number below goes, and the world's managers are read the way
> you are, by record, where known and known for. See [manager-standing.md](manager-standing.md).

`CareerGame.ManagerPeople`, tables `career_manager` and `career_manager_spell`. Every manager is
made up for now; real ones may come later for the top leagues of the bigger nations.

- **The first day** (`CreateManagers`) — every club of the world's leagues and every country gets a
  man, your own club and country apart. His name comes from his club's country (the same name pool
  the academies use), his age from the size of the job (40s at a small club, 50s at a big one, older
  at a country's), his standing is the club's, and his style is the one the squad was given above.
  He has been there up to four years. A save from before this gets its men the first time it opens.
- **The style is his.** `Appoint` writes his style for the club and drops the old man's shape, so a
  club plays the new man's shape from his first match and shops for what it needs. Before this the
  style belonged to the club and never changed.
- **Leaving** (`ManagerLeaves`) — sacked (standing −6), not renewed, gone for a bigger job, or
  retired. Each spell is kept with how and why it ended.
- **Who takes a job** (`MoveManagersUp`, `HireFor`) — the man doing best a step below it moves up
  as before, and now it is him who moves. Failing him, the biggest name out of work it is within
  reach of: not more than 15 below the job, and not more than 8 above it, a bar that rises a point
  for every month he has been out of work, and 20 further for a former player's first job. A
  country leans to its own. Failing anybody, a man new
  to the game, given the style his new squad suits.
- **Standing** — earned at a bigger job (halfway to it on appointment) and moved every summer: a
  fifth of the way to his job's standing, and up to four points for finishing above where his squad
  should have been, or down for finishing below it.
- **Stopping** (`ManagersSummer`, `Stops`) — at 75 whatever else; before that, from 58 on, his age
  pulls him, a lack of drive pulls him earlier, and every year out of work past the first pulls
  him hard. Fixed per man, so each in effect has an age he stops at. A man in work who stops leaves
  a job in the news while there is room for it, otherwise filled the same day.
- **Former players** (`PlayersIntoManagement`, called from `RetireAmong`) — a retiring player with a
  peak of 78 or more and the drive for it (ambition, determination and professionalism averaging a
  half or more) is a manager out of work from the day he stops. There is no waiting period: he can
  be appointed that summer if a job within his reach opens. His standing is what his name is worth,
  (peak − 62) × 2.2, so 35 for a peak of 78 and 57 for 88. His style is the one whose eye is for
  what he was good at — a passer manages possession, a quick forward the counter.

## Where it is read

- `StyleOf(clubId)` — the style itself, for the engine.
- `ManagerOf(clubId)` — what a screen shows: the style's name, the sentence that says what it means,
  the shape, the instructions written out and your staff's line on how to play him; and the man —
  name, country, age, what he played, since when, titles and record at the club, the board's view
  in a word, his record against you and the last meeting. **Your own club answers with nothing**:
  that dugout is yours, and the side is set up the way you set it up. A club between managers
  answers with the style alone.
- `GET /api/career/fixtures/{id}` carries `homeManager` and `awayManager`, and the **Fixtures**
  screen draws the other dugout beside the match — before it, because it is worth knowing, and after
  it, because it is worth knowing then too.

## On the screens (2026-12-11)

The approved mockups (claude.ai artifact 37Rof9CutbH3muPfLF3jaU), built:

- **A club's page** (`/team`) has *The dugout* under the player card: the man, how his sides play,
  how long he has had the job, his record and titles there, his record against you and the board's
  word. Y (or a click on his name) opens his page. On a short window the column scrolls.
- **His page** (`/world/manager?id=…`, `ManagerProfile`) in the player page's layout: seasons,
  trophies and his record against you across the top; *How he plays* (style, instructions as bars,
  what he looks for); *His record* season by season with how it ended, a spell from before the
  career as one greyed line; *Known for* (titles, cups, sackings, journeyman, stays, first job).
  A former player has *As a player* too — position, best level, his clubs in the career and his
  apps for each, *yours* where he played for you — and LT / RT switch the middle column to it.
  X goes to his club.
- **World › Managers** (`/world/managers`, `Managers()`), after Club coefficients: In work, Out of
  work (why: sacked, not renewed, left) and Coming through (former players without a first job),
  Y moves between them; the man pointed at opened out beside the list with his last five seasons.
- **The inbox** (News) hears of a sacking or an appointment in your league, any change at a club
  you used to manage, a former player of yours taking a job, and a well-known name (75+) retiring;
  the card shows the man, his style and the club, and A opens his page. Nothing else in the world
  is reported.
- **Match day**: the work column opens with *The other dugout* — the opponent's man, his style and
  shape, his record against you, the last meeting and the staff's line on how to play him.

World managers have contracts with no wage (docs/manager-contracts.md): a club renews or lets one
run out in the summer it ends, from how the side did against its squad. The screens still say how
long he has been in charge rather than when his contract ends.

## What it does not do yet

- A style never bends. He plays the same way at home to the bottom club and away to the champions,
  and the same way at 0-3 down. The instructions are his, not the game's; only the shape changes,
  and only when it has stopped working.
- Nobody's career before the game began is known beyond how long he had been in his job.
