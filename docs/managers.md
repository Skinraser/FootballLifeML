# The other dugouts

Every club in the world is managed by somebody, and he has a way of going about it. It decides the
shape his side plays, the instructions it plays with, which places he goes shopping for and which of
two players of the same level he comes back with.

Nothing of him is written down. A **style** is derived: a pure function of the career's seed and the
club's id, so four hundred clubs cost four hundred numbers, no table, no migration, and the same man
is in that dugout every time that career looks at it. It is the bargain the dressing room struck for
personalities and the staff struck for coaching (docs/dressing-room.md,
docs/training-and-staff.md): a man is made real where somebody will look at him.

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

- **The XI** (`BestXi`, `CareerGame.Matches`) — his best fit eleven in his own shape.
- **The instructions** (`SideOf`, `AiSide`) — the `TeamPlan` of his style, so a side set up to
  counter really does sit deep and break, and the match engine reads it the same way it reads yours.
- **What the squad is short of** (`Needs`, `CareerGame.Managers`) — his shape, two deep in every
  place he plays and one spare keeper, against what the club actually holds. A squad that fits a
  4-4-2 is two wingers short for a man who wants a front three and a centre-back short for one who
  wants a back five.
- **Who he signs** (`TryBuy` in `CareerGame.Market`, `Sign` in `CareerGame.WorldMarket`) —
  candidates in those positions, ranked by level plus `Fit`, and the pick is the better of two draws
  so the best fit usually wins but not always. In your own league the abilities come with the
  candidates; out in the world the pool is a whole country read at once, so there his eye comes down
  to the shape he needs and the age he leans towards.

## Where it is read

- `StyleOf(clubId)` — the style itself, for the engine.
- `ManagerOf(clubId)` — what a screen shows: the style's name, the sentence that says what it means,
  the shape, and the instructions written out. **Your own club answers with nothing**: that dugout
  is yours, and the side is set up the way you set it up.
- `GET /api/career/fixtures/{id}` carries `homeManager` and `awayManager`, and the **Fixtures**
  screen draws the other dugout beside the match — before it, because it is worth knowing, and after
  it, because it is worth knowing then too.

## What it does not do yet

- A manager never changes. Nobody is sacked, nobody is appointed, and a club that has been awful for
  three seasons keeps the man who made it so. The world has no managers of its own to appoint
  (docs/manager-market.md), so this would be the thing to build first.
- A style never bends. He plays the same way at home to the bottom club and away to the champions,
  and the same way at 0-3 down. The instructions are his, not the game's.
- Nothing about the club shapes the style. A seed draws it, so a club with no wingers at all may
  still be handed a manager who wants two, and will spend a season buying them — true enough to life,
  but it is chance rather than circumstance.
- He has no name. The screens say the style, not the man.
