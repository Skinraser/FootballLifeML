# Training and staff

Status: 2026-11-04. Code: `FootballLifeModing.Engine/Sim/Training.cs`,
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

## The six roles

| Role | What he changes |
|---|---|
| **Assistant manager** | How well the club reads a player: a better assistant narrows the potential range you are shown. Lends a little to every other role. |
| **Coach** (up to four) | How fast outfield players grow. Their average is what counts, so four ordinary coaches beat one good one. |
| **Goalkeeping coach** | The same, for keepers. |
| **Fitness coach** | How much fitness comes back each day, and how safe hard training is. |
| **Physio** | How long an injury keeps a player out. |
| **Head of youth** | The level the youth brought through at your club come in at, and extra growth for anyone 21 or under. |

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
| Fitness back a day | 8 by default, about 6 to 11 by fitness coach and intensity |
| Training injuries | a small weekly chance per player, higher the harder they work, lower with a good fitness coach |
| How long an injury lasts | 0.7 to 1.15 of what the match gave him, by physio |
| The potential range shown | Â±4 with no assistant to Â±1 with a good one |

## The staff market

Free staff are listed on **Development â Staff**. There is a pool of them from the start, topped
up every summer as people retire or come back into the game, and what each asks in wages follows
his quality the way a player's does. A club will not employ two assistants, two goalkeeping
coaches, two physios or two heads of youth; it may have four coaches.

Sacking a man costs you half his remaining wages, as releasing a player does.

## What is not modelled yet

Staff who improve over time, staff poaching between clubs, coaching badges and courses, a scout
network (scouting is its own item), individual position retraining, and the assistant's advice on
team talks and opposition. They are in [roadmap.md](roadmap.md).
