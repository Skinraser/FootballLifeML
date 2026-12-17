# Training and staff

Status: 2026-11-13. Code: `FootballLifeModing.Engine/Sim/Training.cs`,
`FootballLifeModing.Engine/CareerGame.Staff.cs`, `CareerGame.Training.cs`. Schema 25.

Until now a player grew purely from his age, his potential and how much he played, every club in
the world was equally good at bringing players on, and a week between matches was something the
career ran through rather than something you did anything with. This is the week: who you employ
to coach your players, and how you work them.

## Staff are people where they need to be, and a number everywhere else

The world has no managers of its own ([manager-market.md](manager-market.md)): a club's standing
is read off its squad, and that is all the career needs. Staff follow the same rule, because
twelve thousand clubs do not need sixty thousand coaches nobody will ever look at.

- **At your club** the staff are real people, with a name, an age, a quality (0â100), a wage and a
  contract. You hire and sack them, and their wages are part of the club's bill
  ([economy.md](economy.md)).
- **Everywhere else** a club's coaching is derived from its standing, the 0â100 the job market
  already ranks every club on. A strong club coaches well; a weak one does not.

When you take a job, that club's staff are made real at that moment, at the quality its standing
says it has had all along. So walking into a big club means walking into a good coaching team,
and walking into a small one means seeing exactly how little you have.

## The seven roles

| Role | What he changes |
|---|---|
| **Assistant manager** | How well the club reads a player: a better assistant narrows the potential range you are shown. Lends a little to every other role. |
| **Coach** (up to four) | How fast outfield players grow. Their average is what counts, so four ordinary coaches beat one good one. |
| **Goalkeeping coach** | The same, for keepers. |
| **Fitness coach** | How much fitness comes back each day, and how safe hard training is. |
| **Physio** | How long an injury keeps a player out. |
| **Head of youth** | The level the youth brought through at your club come in at, and extra growth for anyone 21 or under. |
| **Scout** (up to three) | Goes and watches the players you have only heard of, and tells you what he saw ([scouting.md](scouting.md)). |

## Training

Two settings for the whole squad, on **Development â Training**:

- **Emphasis** â balanced, attacking, defensive, technical or physical. It decides which abilities
  go up when a player improves, and a player being coached in what suits his position improves a
  little faster.
- **Intensity** â light, normal or hard. Hard training grows players faster and tires them more,
  and men get hurt in it; light training is safe and slow.

And one per player: a **focus**, the same five, which biases that player's own growth towards it
whatever the squad is doing.

Nothing here is free. Hard training with a poor fitness coach costs you players; a technical
emphasis all season leaves a side that cannot run. The point is a choice, not a bonus.

## What the numbers do

All of it lives in `Sim/Training.cs`, so it can be read and tuned in one place.

| | |
|---|---|
| Growth | multiplied by 0.74 to 1.36, from coaching quality, intensity and whether the emphasis suits the player — and up to 1.63 for a player of 21 or under with a good head of youth |
| Which abilities rise | the emphasis (and the player's own focus) gets an extra point where the level rises |
| Fitness back a night | a share of what he is short of, two-fifths when nearly fresh and less the more tired he is, scaled about 0.7 to 1.3 by fitness coach and intensity (`FitnessRules.Recover`, docs/match-engine.md) |
| Training injuries | a small weekly chance per player, higher the harder they work, lower with a good fitness coach |
| How long an injury lasts | 0.7 to 1.15 of what the match gave him, by physio |
| The potential range shown | Â±4 with no assistant to Â±1 with a good one |

## The staff screen

**Team → Staff** is where the backroom is run. It is built around the one decision the screen
exists for — whether a man is worth his wage — so it puts the three things that decision needs
beside each other: what he is, what he costs, and what the club has left to spend.

- **What it costs** — the backroom's weekly wage, what share of the club's whole bill that is,
  and the bill itself against the budget the board set. Hiring is refused above the budget before
  you click, for the same reason the engine refuses it.
- **What it buys** — how fast the squad comes on against a club that employs nobody at all, for
  the outfield players, the keepers and the under-21s separately; the fitness a man gets back
  overnight; the chance in a week that somebody breaks down in training; how much of an injury
  the physio takes off; and how near the truth the potential range you are shown is. These are
  measured at the work the squad is actually doing this week, so changing the intensity on
  Development changes them. A coach's 78 means nothing on its own; "your players are coming on
  half again as fast as they would with nobody" is the same number said usefully.
- **The jobs** — all seven, each with how many men you have of the room you are allowed, what
  they are worth together (and what the assistant adds), what they cost, and a mark on the bar
  showing what a club of your standing would normally have there. Above the mark is a backroom
  better than your league position deserves; below it is the thing holding your youngsters back.
- **The men** — pick a job and you see who does it for you and everybody out of work who would,
  best first, each at what he would ask of *this* club. Someone better than the man you have is
  marked as such, and hiring is closed when the job is full, which is when you sack somebody.

The Development screen keeps a narrow summary of the same thing beside the training plan, because
who coaches a player belongs next to how he is being brought on.

## The staff market

Free staff are listed on the staff screen. There is a pool of them from the start, topped up
every summer as people retire or come back into the game. A club will not employ two assistants,
two goalkeeping coaches, two physios or two heads of youth; it may have four coaches and three
scouts.

## What staff are paid

A man is paid by the club he works for, not on a world scale: the same physio costs Real Madrid
far more than Dynamo Kyiv. What he asks is worked out from the average wage of the club's
best-paid eighteen players, and it rises far more slowly than theirs does:

```
coach = 30 × (first team's average weekly wage)^0.4 × (0.5 + quality / 100)
```

That curve goes through what real coaches earn ([salarysport](https://salarysport.com/football/jobs/coach/),
[physios](https://salarysport.com/football/jobs/physio/)): a middling first-team coach on about
€3k a week in the Premier League, where players average about €80k; about €700–1,000 in League
One, where they average €2.3k; and at a club paying €300 a week, about what the players earn.
So a coaching team is a few percent of a big club's wage bill and a larger share of a small one's.

| job | against a coach |
|---|---|
| Assistant manager | 1.6 |
| Coach, head of youth | 1.0 |
| Goalkeeping coach | 0.9 |
| Fitness coach | 0.85 |
| Physio | 0.6 |

The market shows what each man would ask of the club you manage, and that is what he signs for.
Staff priced on the old world-wide curve — a 95 physio wanted €52k a week wherever he went, so
Dynamo Kyiv paid its backroom two-thirds of what it paid its players — are repriced the first
time a save is opened, and their club's wage bill moves with them.

Sacking a man costs you half his remaining wages, as releasing a player does.

## What is not modelled yet

Staff who improve over time, staff poaching between clubs, coaching badges and courses, individual
position retraining, and the assistant's advice on team talks and opposition. Scouts are a staff
role now, hired and paid like the rest ([scouting.md](scouting.md)); what they still lack is a
network to run. The rest is in [roadmap.md](roadmap.md).
