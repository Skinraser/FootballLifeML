# How big a manager you are

> **Superseded 2026-12-10.** A manager no longer has a 0–100 number. Boards read your record, where
> you are known and what you are known for, and choose between you and a shortlist of other names;
> see [manager-market.md](manager-market.md), "How big a job is — and why you have no number". What
> follows is the history of the number, kept for the reasoning about season worth and club standing.

Status: 2026-11-09. Code: `FootballLifeModing.Engine/CareerGame.Reputation.cs` (a country's campaigns:
`CareerGame.NationReputation.cs`), and the scale in
`CareerGame.Jobs.cs`. Schema 28. Companion to [manager-market.md](manager-market.md), which is
about the jobs themselves, and [objectives.md](objectives.md), which is about what the board asks.

## The bug this replaced

Reputation moved in exactly one place — the end of a season — by one sum:

```csharp
delta = move != null ? (move.Up ? 8 : -5) : Math.Clamp(target - place, -5, 10);
```

`target` is the place the board asked for. So the whole of a manager's standing in the world was
**how far he overshot an expectation**, and three things followed:

- **The better your club, the less you could earn.** A club expected to win its league has
  `target = 1`. Win it and `target - place` is 0. Finish second and it is −1. The best season a big
  club can have was worth nothing, and the second best cost you a point. A manager at a strong club
  could only go down.
- **Trophies counted for nothing.** Winning a cup, reaching a European final, winning the
  Champions League: zero, every one of them. The manager screen said reputation "goes up when you
  beat objectives or win trophies", and the second half of that sentence was simply untrue.
- **Nothing else counted either.** Being sacked cost nothing. A season spent out of work cost
  nothing.

## The rule

**A season is worth a standing — the reputation of a manager who had exactly that season — and
your own moves part of the way toward it.**

```
delta = clamp(round((standing - reputation) * 0.4), -8, +8)
```

That one change is what fixes the perversity. Winning the Premier League is a standing in the
nineties whatever the target said, so it is worth real credit to a manager who has not got there
and costs nothing to one who has. It also makes reputation **settle**: keep winning the same league
and you stop rising, because you are already worth what that season is worth. Drop to a smaller
league and you drift down to what that one is worth, however many trophies you win in it.

### What a season is worth

| | |
|---|---|
| **The anchor** | the standing of the club that *finishes where you finished* when nothing surprising happens: the clubs of your league sorted by how big they are, taken at your place. First in the Premier League is the standing of the biggest club in it; first in the Moldovan Super Liga is the standing of the biggest club in that. Where a league splits, the field is the group your place was actually read from. |
| **Beating the ask** | `clamp((target − place) × 2, ±10)`. Still worth something — it is just no longer the whole of it. |
| **Silverware** | a trophy is worth what the football it was won in is worth. Won: 14. A final: 8. A semi-final: 4. Each scaled by `0.4 + standing/100` — a domestic cup off your own league's standing, a European one off the average standing of the clubs that entered it, so the Champions League is not the same trophy as a third-tier continental cup. A super cup is one match, so it can only ever be won: 14, scaled the same way. Capped at 20 in all. |
| **Going up or down** | up +6, down −10. |

All of it clamped to 0–100, and every move is written to `career_reputation` with the working, so
the manager screen can say *why* rather than showing a number that drifts.

The board's ask about **the books** is not in there. Balancing them is the board's business and
moves its confidence with the cups; it does nothing to what kind of manager the rest of the world
thinks you are ([objectives.md](objectives.md)).

### What is not a season

- **Sacked**: −6, the day it happens, not at the season's end. Being sacked is a fact about you and
  the market hears it at once.
- **Walking out**: −3, but only when the board's patience had already gone. Leaving a job that was
  going well costs nothing; leaving one you were about to be sacked from is the same news to
  everybody else.
- **A year out of work**: −3, and only for a year with no season of yours in it at all. A season
  you were sacked part-way through has already been judged on its own.

## A country's campaigns

Managing a country counts too, at **half the weight** of a club season
(`CareerGame.NationReputation.cs`). A country has no season: its football is a run of campaigns —
a qualifying group, a finals tournament, a Nations League — each starting and finishing on its own
dates, so each is written up **on the day it is over** (its last day gone, every match of it
played) rather than on 30 June. Friendlies are not campaigns; they move the ranking and nothing else.

```
delta = clamp(round((standing - reputation) * 0.2), -4, +4)      // +6 for winning a finals tournament
```

A campaign is weighed the way a season is:

| | |
|---|---|
| **The anchor** | the standing of the country that *gets as far as you got* when nothing surprising happens: the field sorted by how big its countries are (their ranking percentile), taken at the place you finished in. How far is the furthest stage, then winning it, then the place in that stage's group. A competition in tiers is weighed within the league you played in. |
| **Beating the ranking** | `clamp((seed − place) × 20 / field, ±10)`, where the seed is your place in the field by ranking points — the national version of beating the board's target. |
| **Silverware** | finals only, on the clubs' scale (won 14, final 8, semi-final 4), priced off the average standing of the countries in it, and halved for a tiered competition. Qualifying earns none; it is weighed by how far it took you and says whether you qualified. Capped at 20. |

Only a campaign you were there for counts: your country played at least once under you. Each is
written once, tagged by body, competition and edition, and an inbox message says what it did.

**Sacked by an association**: −3, half a club sacking. **A national job is a job**: a manager with
only a country is not charged the year out of work.

## How far a club will look above you

A club will consider a manager whose reputation is within **reach** of its own standing. The base
is 20, as it was, but it is no longer flat:

```csharp
reach = clamp(20 + form + climb, 10, 40)
form  = clamp((confidence - 60) / 4, 0, 8)      // a board delighted with you
climb = clamp(what the last two seasons did to your reputation, -5, +10)
```

What a club gambles on is a manager **on the way up**, not the number he has got to so far — and
it narrows the same way when both are going against you. A club will approach you unasked up to
three quarters of that reach above you, where before it was half of a flat twenty.
`JobsView.Ceiling` and `ManagerView.Ceiling` carry the figure so the screens can say it.

## What a club reads off your past (2026-12-11)

The ceiling is shown but not enforced: any open job can be applied for, and the club decides
(`CareerGame.JobCase`). Your case there starts at the job's own size, so two things in it keep a
career from climbing faster than its name.

**Honours count by where they were won.** Every good label (title winner, cup manager, continental
nights, took a side up, …) and every trophy in *Record* carries the size of the biggest job it was
earned at. A club of size `s` counts it in full up to 10 above that, and it fades to nothing over
the next 25:

```csharp
worth = clamp(1 - (s - earned - 10) / 25, 0, 1)
```

A Georgian title won at a 45 counts fully to a 55, about half to a 67, and almost nothing to Boca
at 77. Bad labels (sacked, walked out, falls short) count wherever they happened.

**The step up is measured from your name, not only your last job.** A board reads you at
`max(reputation, (reputation + biggest job held) / 2)`: one move that came off is not yet a career at
that level. The first 15 points above that are free; past it each point costs 0.75, up to 20
(it was 0.5, capped at 8). The other names on a shortlist pay for a step the same way.

The case that showed it: a reputation of 59 after Dinamo Batumi (45) and a promotion with
Heidenheim (76). Boca (77) said "they'll have you" on Georgian honours, and Como (89) leaned your
way. Now both say no, while Köln, Wolfsburg and Málaga, a step from a promoted Bundesliga side,
still say yes.

## The scale both numbers are on

A club's standing and a manager's reputation are read on one 0–100 scale, and **that scale
changed with this work.** It used to be a percentile: how many of the world's clubs this one is
better than. That is the wrong question here. Four thousand of the five thousand clubs in a world
file are lower-division and reserve sides whose best elevens sit within a few points of each
other, so a percentile spent nearly its whole range on them:

| | old (percentile) | new (strength) |
|---|---|---|
| Premier League | 97–100 | 80–98 |
| Sky Bet Championship | 84–99 | 70–86 |
| Eredivisie | 79–99 | 69–88 |
| Ukrainian Premier League | 74–85 | 51–79 |
| Moldovan Super Liga | 7–67 | 27–57 |
| Moldovan Liga 1 | 1–15 | 14–32 |

Every league worth managing was squeezed into the top three points of the old scale, so the ladder
from 40 to 90 ran entirely through leagues nobody wants and the last three points held everything
anybody does. The standing is now read straight off the eleven —
`clamp((strength − 55) / 30 × 100, 0, 100)`, where strength is the average level of a club's best
eleven — which is a fact about the club alone rather than about how many other clubs happen to be
in the file with it.

**What did not change:** a club's coaching. Staff are derived from `PyramidPlaces()`, which is the
old percentile under its own name, because *how far up the pyramid a club sits* is the right
question for what its coaching budget looks like and is a different question from how big a job it
is. Moving staff onto the new scale would have quietly changed how the whole world's players
develop, which is not what this work is.

Countries are untouched: a national job's standing is still where its ranking points place it
among the countries of the world, and there are two hundred of those rather than five thousand, so
a percentile spreads them properly.

## On the screen

**Manager** carries it: the five steps as before, then *What your reputation is made of* — a row
per move with its number, what it was for, and the working under it. The headline now reads
"Reputation 46 of 100 · clubs up to 71 will look at you, yours is 85" instead of the old claim
about trophies, which was false.

**Jobs** says the same ceiling in the header and on each job's tiles, and a job out of reach says
what the gap is and what widens it rather than only "build your reputation".

The season's own write-up ends with the move, so the inbox and the manager screen cannot drift
apart.

## What is not modelled

Nor is there any decay for a long spell at one club, any difference between a reputation earned recently
and one earned a decade ago, or any notion of a manager being known for a style rather than for
results.
