# Roadmap: what the career still needs

Status: 2026-11-04. What the world does is largely built — every league, cup, play-off,
continental competition and national team plays its own season, the match engine plays duels
([match-engine.md](match-engine.md)), and contracts, growth, retirement, awards, the manager
market and national jobs all exist. What is thin is the **manager's week**: everything between
one match and the next.

This file is the to-do list. Three items are built and have their own documents:

- **Club finances** — [economy.md](economy.md). *Built.*
- **Loans** — [loans.md](loans.md). *Built.*
- **Training and staff** — [training-and-staff.md](training-and-staff.md). *Built.*

Everything below is still to do, roughly in the order it is worth doing.

## 1. Scouting, and not knowing everything

Today `/transfers/search` returns every player in the world with his true level, and
`player_growth.potential` is shown to you as a range for your own players
(`Sim/People.cs`, "a potential as a scout would put it"). There is no scouting at all: the
transfer market is a database query, which is the opposite of the decision it should be.

- Scouts as staff (the staff system is there to hang them on), each with a quality and a region,
  and a scouting assignment that takes days.
- What you see of an unscouted player is a guess: a level range that narrows as he is watched,
  and that can be wrong.
- Reports on your next opponent (the match engine already stores xG, shots and chance kinds).

## 2. What training and staff still lack

The system is built ([training-and-staff.md](training-and-staff.md)). What it does not do yet:

- Staff who get better (or worse) over time, and staff poached between clubs.
- Coaching badges and courses for the manager himself.
- Retraining a player into another position.
- U18 and U21 squads playing their own matches, and a yearly intake rather than only the youth
  brought through to fill a thin squad.
- The assistant's advice: team talks, opposition reports, who to rest.

## 3. The dressing room

~~Nothing models what a player feels.~~ **Built 2026-11-09** ([dressing-room.md](dressing-room.md)).
A personality is derived from the career's seed, so all hundred thousand players have one for
nothing; morale is written only for the club you manage and starts at a settled point worth
exactly nothing on the pitch, so a career already running carries on unchanged. It moves with
playing time against what a man's standing expects, with results, and with what you tell him, and
it is felt in the duels through the same handicap form goes through. A player who has had enough
asks to leave; you let him go, refuse him, or refuse him with a promise that has a day by which it
has to be true. Four things to say before kick-off, each landing on a different kind of man.

What it still does not do:

- Team talks at half-time, with the score in front of you.
- Promises made when you sign a player, and when you take a job.
- Players who down tools rather than ask: a refusal that turns into a strike.
- Cliques, and a captain whose own mood carries the room.
- Personality feeding growth as well as mood (professionalism should make a player train better).

## 4. The board, properly

~~Expectations per competition, not one league target.~~ **Built 2026-11-08**
([objectives.md](objectives.md)): one `career_objective` row per competition you are in — the
league, each domestic cup, and a European campaign the day you are drawn into one — written once
and judged as written, each with its number and a sentence saying what it means.

~~What reputation should reward.~~ **Built 2026-11-09** ([reputation.md](reputation.md)): a
season is now worth a standing — the reputation of a manager who had exactly that season — and
yours moves part of the way toward it, so winning a league you were meant to win is worth what
winning it is worth rather than the nothing an overshoot sum paid for it. Trophies, European
runs, being sacked, walking out and a year without a job all count, every move is written down
with its working, and the scale a club is measured on was rebuilt with it: it was a percentile
over every club in the world, which squeezed every league worth managing into its top three
points.

~~Financial objectives, and a cup objective for a super cup.~~ **Built 2026-11-09**
([objectives.md](objectives.md)): every club now has an ask about its books, judged on the
season's own ledger — break even, put money back, or how much it may lose, depending on where the
club actually stands. The super cups needed staging before anything could be asked about them:
nearly every country's file had one (`kind: "single_match"`) and the world never played a single
one of them, nor UEFA's, CONMEBOL's or CAF's. They are played now, their two clubs taken from
last season's table and last season's cup (`CareerGame.SuperCups`).

~~Advertising proposals of different kinds, worth more to a bigger club.~~ **Built 2026-11-09**
([sponsorship.md](sponsorship.md)): a club's commercial income is the sum of four signed deals —
shirt, kit, ground, sleeve — and when one falls in under you three companies propose for it in
three different shapes: the whole rate guaranteed for four years, 75% with up to 80% more for
winning things, or 95% for a single season. What a slot is worth leans on the club's STANDING and
on whether it is in Europe, not only on what its players cost, so going up is worth money off the
pitch. Every club in the world has them and signs its own; only yours is asked. Most of them carry
a **division clause** and a **summer review**: the first moves the rate with the league the club
is in, the second with where it finished in it — a club going fifteenth to fifth is paid more
without being promoted or winning anything. Both are read off where the club is each summer
rather than written in when they fire, and the three shapes differ in whether the deal can change
at all: the safe one never, the short one upward only, the gamble both ways on everything.

~~A money ask that can be failed.~~ **Built 2026-11-09** ([economy.md](economy.md)): the European
money reached one club in the world — yours — and was worth more than a television deal, the
costs that are not wages were a flat share of the payroll, and budgets were set from a reckoning
that knew about neither prize money nor Europe. Measured over a season of the real world file, a
Premier League club now spends 86% of what it earns against 55% before, and half the league
finishes a season in profit rather than all twenty of it. The board's money ask can be missed.

~~Squad values down the pyramid.~~ **Built 2026-11-09** ([economy.md](economy.md)): the value
curve was a straight line in the log, ten times the money every twelve levels from the worst
professional to the best player alive. It is an S now — flat at the bottom, steep through the
levels the money bids over, flat again at the top — fitted against the real market. A German
third-division squad went from €100m to €7m, Mohamed Salah from €15m to €37m. Broadcasting, the
wage divisor, the operating share and staff wages were all fitted against the old values and
moved with them. What is left: second divisions keep too much, because a league's television
money is its country's top division divided by the cube of the level rather than a deal of its
own; and the curve flattens below level 62, so the very bottom of the world is still worth more
than it should be and bleeds slowly.

Still missing on the board:

- Youth objectives.
- Promises made when you take a job ([manager-market.md](manager-market.md) has the job; the
  interview does not exist).
- Asking the board for money: a bigger transfer budget, moving money between transfer and wages.
- Board demands: play the youth, sell before you buy, a style of football.
- A board that raises its demands after a good start, or objectives you can argue down.

## 5. Transfers, the rest of them

What exists is a one-shot fee + personal terms offer, and a bid you accept or reject
(`CareerGame.Club.cs`, `CareerGame.Market.cs`). Missing:

- **Selling.** You cannot offer a player out at all — only `Release` him. Needs an asking price,
  a transfer list, and clubs that come in for a listed player.
- Fees in instalments, sell-on percentages, appearance and goal bonuses, buy-back clauses.
- Swap deals.
- Pre-contracts: a player out of contract in the summer can be signed from 1 January.
- Competing bids, and a deadline day that means something.
- Agents and their fees.
- Real transfer windows per country. `SeasonCalendar.Window` hardcodes June–August and January
  for the whole world; the structure files are the right place for a country's own dates.

## 6. Squad rules and registration

Nothing stops you fielding whoever you like. This is a database-driven world, so the rules
belong in the country structure files, where no other game can follow:

- Squad lists (25 men), homegrown quotas, foreign-player limits.
- Continental A/B lists and cup-tied players.
- Under-21 eligibility, and youth who do not need registering.

## 7. Media, fans and the club

- Attendance that follows form, the opponent and the ticket price (the economy work gives the
  stadium and the gate; the fans' side of it is still to come).
- Fan confidence, separate from the board's.
- Rivalries and derbies, with the result weighing more than a point.
- Press conferences and their effect on players and the board.

## 8. Match day

The manager's instructions are team-wide (`Sim/TeamPlan.cs`: mentality, pressing, line, tempo,
width, passing, counter). Missing:

- Player roles and duties, not just a position in a formation.
- Opposition instructions and specific marking.
- A captain, and chosen set-piece and penalty takers (today the engine picks the best ability).
- Tactical familiarity: a side that has drilled a shape plays it better.

## 9. Pre-season

There are no club friendlies at all; only countries play them
(`CareerGame.Internationals.cs`). July is empty.

- Friendlies you arrange, tours that earn money, training camps that build fitness.

## 10. The manager as a person

- Coaching badges, a preferred style, reputation that differs by continent.
- Job interviews, contract terms, bonuses, severance when sacked.
- A career record worth keeping: records, a hall of fame, each player's full career history.

## 11. The world as a story

Every match in the world already produces player-level data. Almost none of it is read back.

- A world news feed: unbeaten runs, a teenager scoring in Paraguay, a giant going down.
- A data hub over what is already stored (xG, chance kinds, ratings) for your own side.
- Season reviews and all-time records.

## From real life, worth stealing

- **Multi-club ownership and feeder clubs.** `club.parent_club_id` exists and reserve sides are
  already handled (`CareerGame.Reserves.cs`), so B-teams and loan partners are nearly free.
- **A director of football** to delegate negotiations to — the answer to managing a club whose
  league has forty transfers a window.
- **FFP / PSR, squad-cost ratios, salary caps** in the leagues that have them: a per-country
  rule, which this project can express and the big games only approximate.
- **Work permits** and registration deadlines.
- **Nationality switching and naturalisation**, which matters because national jobs exist.
- **A medical department**: workload, recurring injuries, a physio who shortens them.
