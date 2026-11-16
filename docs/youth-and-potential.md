# Youth and potential

The most important thing about a young footballer is not how good he is. It is how good he can
become, whether he will get the chance to, and whether anybody can tell in advance. This document
is about those three questions, and it is written against measurement rather than taste.

## What the world actually looks like

Every number below comes from the 164,446 real players in the database who are between 24 and 30 —
men at their peak, so where they ended up *is* what they had in them. This is the shape potential
has to produce.

| peak level | share of the world |
|-----------|--------------------|
| under 55  | 6.0% |
| 55–59     | 21.5% |
| 60–64     | 36.1% |
| 65–69     | 22.3% |
| 70–74     | 9.4% |
| 75–79     | 4.2% |
| 80–84     | 0.45% |
| 85+       | 0.01% — sixteen players in the entire world |

A low hump with a long thin tail. The bulk of professional footballers never get near 70, and the
very top is rarer by an order of magnitude at every step.

And it is not spread evenly. Grouping competitions by the average level of their peak players:

| league strength | share of its peak players at 78 or better |
|-----------------|-------------------------------------------|
| elite — Premier League, La Liga, Serie A, Bundesliga | 71.6% |
| strong — Championship, Eredivisie, Süper Lig… | 15.8% |
| middling | 1.1% |
| weak | 0.05% |

Again about ten times rarer each step down. **But never zero.** The weakest leagues in the world
still hold a 79 in Malaysia, a 78 in Thailand, and 77s in Vietnam, Singapore and China. A model
that cannot produce those is wrong, and a duller place besides.

## How potential is decided

`Growth.Potential(level, age, academy, rng)`.

Before this, headroom was a flat roll — `rng.Next(8, 22)` for an eighteen-year-old — so a boy was
as likely to get 22 points as 10, and every academy in the world was a wonderkid factory.

It is now three things multiplied together:

1. **A ceiling by age.** The most anyone of that age could still add: 26 points at 16, 23 at 18,
   17 at 20, 10 at 23, 4 at 26, nothing after. Nobody reaches it.
2. **A skewed roll.** `u^shape` with `u` flat in 0–1, which pulls the result down towards nothing.
   The bigger the shape, the rarer the top of the band.
3. **A rarefied top.** Above 76, the excess is rolled again. The last stretch — what separates a
   very good player from one of the best alive — is not simply more of the same. Without this step
   a boy who is already 78 walks into 85, and the world ends up with ten times as many as it has.

**The academy does not hand out a number; it moves the odds.** It sets the shape, from 2.6 at the
best club in the world to 8.5 at the worst. A good academy is not generous — it is merely less
brutal. Arsenal still produces mostly ordinary players.

What that gives, rolled over the 52,337 real players aged 15–20 in the database:

| | all youth | elite academy | weak academy |
|---|---|---|---|
| could reach 75+ | 9.4% | — | — |
| could reach 80+ | 0.95% | 3.5% | — |
| could reach 85+ | 0.09% | 0.58% | — |
| could reach 78+ | — | — | 0.49%, best 85 |

About fifty players in the world could reach 85 and sixteen will. A weak-league academy produces a
78 roughly one time in two hundred, and can — rarely, memorably — produce an 85.

## Potential is a ceiling, not a promise

`Growth.Wasted(level, potential, age, playing)`.

A boy who does not play does not pause. The years when he could have been learning are the years
he is losing, and at some point the club stops thinking of him as a prospect at all. So every
half-season below `Enough` (45% of the minutes) takes a bite out of the room he has left — up to
18% of it for a half-season of nothing, falling to zero as he approaches a regular place. He can
still reach whatever is above him; there is simply less of it than there was.

Only the growing years count. A man of 28 who is not playing has no potential left to waste, and
his decline is `Growth.Step`'s business.

This is why an 85 can retire at 74, and why giving a wonderkid minutes is a decision rather than a
formality.

## What he is worth

`Economy.Value(level, age, potential)` and `Economy.Upside`.

A seventeen-year-old who can reach 85 is not priced as an 85 — he might not play, he might get
hurt, he might simply stop improving. Nor is he priced as what he is today, because everyone can
see where he is going. Clubs pay for the bet, discounted twice:

- **by time** — how much career he has left to climb in: 0.92 at 17, 0.85 at 19, 0.74 at 21, 0.55
  at 23, 0.30 at 26, nothing after;
- **by doubt** — `1 / (1 + room/11)`, so a man two points short of his ceiling is nearly certain to
  get there, and one twenty points short is a story somebody is telling themselves.

The raw age multipliers in `Economy.Value` came down to 1.15 and 1.10 for the young bands as part
of this. The 141 real players measured against this database say a twenty-year-old is worth about
five times a twenty-five-year-old of the same ability — but that premium was never about his
birthday. It was the ceiling, showing up through age because age was the only place it could show
up. With potential in hand it goes where it belongs, and a twenty-year-old with nothing above him
is priced like the squad player he is.

## Where potential is decided, once

`CareerGame.PotentialOf(id, level, age, raisedAt)` is the single definition, so a player's card,
his price and the growth that actually happens to him all read the same number. It is a pure
function of the career's seed, his id and the club that raised him, so it can be worked out for any
of the 428,000 players in a world file without a row having been written for him — and the number
is the one he will be given the day he does get a `player_growth` row.

`AcademyOf` reads the club's standing on the usual 0–100 scale. A club the career keeps no strength
for — most of the world, most of the time — is treated as an ordinary one rather than a bad one, so
a player is never punished for the career simply not having looked at where he came from.

## The whole world grows old, not only your league

Growth (`GrowthStep`, 1 January and 30 June) and retirement (`Retirements`, 30 June) used to run on
the clubs of your own league and nowhere else. The other two hundred thousand players at clubs never
changed: four seasons into a career Neuer was still 83 at forty-four, Yamal was the player he was at
nineteen, and every big club fielded the identical eleven it started with.

`CareerGame.WorldGrowth` now does the same for every club outside your league and every boy in its
academy, on the same days and by the same rules — the same potential (decided once and kept in
`player_growth`, so a man's ceiling does not drift as his level moves), the same curve of minutes
played (`WorldPlayingTime`: his share of his club's minutes since the last step, from every match
the world keeps), the same coaching factor and the same chance of retiring. What it does not do is
write a report or an edit-log line for each change: that is your own league's, where you read it.
Abilities and level are written in bulk (`ChangeAbilitiesInBulk`), by the rule an edit would follow.
The world's squads are topped up every summer as before (`PromoteToFillSquads`, `FillThinSquads`).

## Whether anybody buys him

A ceiling nobody shops for is a number in a database. Four seasons of England, played out with
`YouthRunTests`, said the market was not shopping:

```
age bought     transfers      what it did
21-23                  8
24-27                 16
28+                  123      and not one player under twenty-one
```

Three things were wrong with it, and two are fixed.

**It could not see him.** `WorldMarket` only looked at players within three levels of its own first
eleven, and ranked them by the level they are at today. A nineteen-year-old is never within three
levels of a good side, so he was invisible — not rejected, invisible. It now reads a player's
*reach*: his level plus `Economy.Upside`, the ceiling discounted for time and doubt. And it looks
further down for a young man than an old one (`SquadAges.Allowance`: six levels at 19, four at 21,
two at 23, none after), because what he is now is not what he is being bought for.

**It had no idea how old it was.** A club asked "which position am I short of?" and never "am I
about to be old?". `SquadAges` gives it a shape in years — 20% coming through, 30% rising, 30% at
their peak, 20% going on — and being short at one end is now a need like any other, worth up to
five levels when two players are close. Never more than that: a club short of youth does not sign
a boy over a far better player, it signs the boy when the two are close, which over a few seasons
is the whole difference between a squad that renews itself and one that ages out.

## The academy: a squad the career knows about and nothing fills

*Built 2026-11-13, withdrawn the same day. Schema 51.*

FL26 ships one list of players per club and no column saying which of them is a footballer and
which is a sixteen-year-old. So a club here carries 34 names where a real one carries 23, 27.8% of
the world's club players are twenty or under, and Chornomorets Odesa's squad is 57 men, 23 of them
twenty or under. That is the game's own data, not anything this project added.

The engine can keep a club's academy apart from its senior squad (`player.youth`). A boy in the
academy is not picked, not sold, not scouted and not on the wage bill; bringing him through costs
his first professional contract, three years at what any player of his ability earns, against the
same wage budget as a signing; letting him go costs nothing. `Squad(club)` and `Academy(club)` read
one or the other by name, so a query that forgets which it wants gets the first team.

**Nothing sets the flag.** It was derived, for about four hours, from age and standing in the
squad, and the derivation is gone. The lesson is worth keeping:

- The first cut was *22 or under and outside the best eighteen*. It read beautifully in aggregate —
  senior squads averaged 22.9, exactly a real squad — and it was wrong, because it called sixteen
  thousand reserve-team men of 21 and 22 "youth". A tidy average is not evidence.
- Narrowing it to 20 and adding a third condition (*more than three levels below the eighteenth
  man*) fixed the cases anyone could name: Pau Cubarsí and Myles Lewis-Skelly stopped being
  youth-team players, Arsenal's seventeen-year-old Max Dowman stayed one.
- It still had no ground truth. The source has nothing to check against — no squad number, no
  contract, no team-within-the-club; the only hint the game itself carries is a shirt number in its
  binary files, which the NewLife export does not pass on. A reconstruction nobody can check is not
  worth the men it puts in the wrong squad, and every club in the world would carry its mistakes.

So every player is in his club's one squad, as the source has him. The flag stays on the row and
stays editable by hand ("In the academy" in the database app's record editor), because deciding a
particular boy is an academy player is a judgement a person can make and a rule cannot. If an
academy is ever filled properly it will be by the thing that is actually missing — a yearly intake
and under-18 and under-21 sides playing their own fixtures ([roadmap.md](roadmap.md)) — not by
sorting the squad that already exists.

**Which players are counted matters enormously.** The squad lists here are not real squads: a club
carries forty names where a real one carries twenty-three, and 52% of the English ones are under
twenty-one, because the academy is on the list. Read whole, every club in the country looks
desperately young and would never sign another boy — the first version of this did exactly that
and made things worse. Read as the eighteen who would be on the teamsheet, the same clubs come out
13.5% under twenty-one, 33.2% rising, 31.2% at their peak and 22.1% going on: a real football
squad, slightly short of youth. `SquadAges.FirstTeam` is that cut, and it is the whole fix.

Prospects signed went from 2 to 7, the 21-23 band from 8 to 13. But 115 of 141 transfers are still
men of twenty-eight or more, because of the third thing, which is not a market problem at all:

**An old player is cheap twice over.** The same level-80 player costs €23.5m and €144,000 a week at
twenty-five, and €10.6m and €70,000 a week at thirty-one. The fee is right. The wage is not — a
thirty-one-year-old of that ability is paid as much or more in real football, because a wage is for
what he does on Saturday and he does exactly as much of it. It falls only because it is read off
the depreciated value, and an AI asking "how good is he, can I afford him" will take that deal
every time it is offered. See "What is still wrong" in [economy.md](economy.md): the fix is to run
wages off ability, and it cannot land until a club's income stops being derived from what its
squad would sell for.
