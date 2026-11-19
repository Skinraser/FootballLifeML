# The people who pay to be there

Status: 2026-11-12. Code: `FootballLifeModing.Engine/Sim/Fans.cs`,
`FootballLifeModing.Engine/CareerGame.Fans.cs`. Schema 44. Part of [economy.md](economy.md).
Screen: **Club → Supporters**.

## What this replaced

A club's gate was a season's takings divided by nineteen, paid out on the day whatever had
happened: the same cheque for a derby in a title race as for a dead rubber in February with four
straight defeats behind it. Nobody came and nobody stayed away, because there was nobody to come
or stay away — the crowd was a line in a spreadsheet.

## Your ground only

Like morale, and like the rest of a player's match ([match-detail.md](match-detail.md)): the
world's twelve thousand clubs keep the flat seasonal gate they always had, and the one ground
somebody actually looks at has people in it. There is nobody to model a crowd for anywhere else.

## What they make of you

One number, 0 to 100. **60 is settled**, and it is settled on purpose: at 60 the ground is exactly
as full as the old flat gate assumed, so a career already running takes the same money until
something actually changes. (The first cut of this came to 1.04 at 60 and would have handed every
club a raise for nothing the day it shipped.)

| | |
|---|---|
| a win | +14, and more against a better side |
| a draw | +2 |
| a defeat | −16, and worse against a worse side |
| **a derby** | **worth double, either way** |
| the table, weekly | up to ±6, against where the board said you would be |
| charging over the going rate | up to −22 |

They travel 22% of the way to each of those, so nothing is a cliff — and they notice being gouged
far more than being given a discount.

> *patient · restless · turning · they want you out · behind you · they would carry you out on your shoulders*

## Who comes

```
fill = 62%  × the mood  × who is visiting  × what you are charging  × a derby
```

- **The mood** is 1.0 at settled, about a third off at their angriest, a fifth on at their happiest.
- **Who is visiting**: a big name brings people who do not come every week, up to +22%.
- **What you are charging**: no floor, because a ticket nobody can afford is a ground nobody is
  in. The takings peak about **13% over the going rate** and fall away after it — there is a right
  price and it is near the going one. (With a linear fall-off they merely converged, so charging a
  hundred times the rate was revenue-neutral and cost you only goodwill.)
- **A derby** is +25%.

A sell-out is a sell-out, and even at their angriest a fifth of the ground still turns up.
Measured over half a season at Chornomorets Odesa — a 6,288 ground — crowds ran 3,364 to 4,254:
Dynamo Kyiv and Shakhtar Donetsk drew the biggest, Kryvbas the smallest, and the gates came to
€17k–€21k against the flat €20,000 the world still gets.

## The ticket

You set it. The **going rate** is what the economy was built on — a believable crowd at a
believable price coming to the season's gate the club was always reckoned to take. Charge over it
and you take more a head from fewer people, and they hold it against you.

## Derbies, and the city

A club has a **city** now (schema 45), and where two clubs share one that settles it: the biggest
of your neighbours is your derby, because a city with three clubs in it has one match that matters
more than the others.

### Where the city comes from

Two sources, and neither of them is a guess.

**The club's own name**, where it says a town — but only against a list of towns a person has been
through (`Domain.Places`). Guessing was tried first and measured, because it looks tractable: strip
the club words from 4,453 real club names and keep what two clubs of one country share, and the
commonest "cities" in the world come out as *ACS*, *CSM*, *Hapoel*, *Maccabi*, *Deportes*,
*Boldklub*, *Kulübü*, *Città* and *Esporte* — the word for "club" in languages a stop-list written
blind never finishes covering. Of the sixteen biggest groups only two were real places. So the
machine finds and a person decides: the 487 tokens two clubs of one country share were read by
hand, and then every word of every club name in some fifty countries, sixty or seventy apiece.

**And a lookup, club by club, from the web** (`Domain/cities.tsv`), because no rule will ever read
London off *Arsenal*, Liverpool off *Everton* or Cairo off *Zamalek*. Nearly three thousand clubs
had their town taken off Wikipedia's league tables, league by league, and that file wins wherever
it has a row: a source beats a rule. Where no source could be found the club is simply left out,
which is why some clubs still have no town.

The two were checked against each other before being trusted. 131 clubs whose town the names had
already given were looked up blind as controls: 118 came back identical, and every one of the
thirteen disagreements was the source being *finer*, not wrong — San Miguel de Tucumán for
Tucumán, A Coruña for Coruña, Cluj-Napoca for Cluj.

The thing that actually breaks a derby is not a wrong town but **one town written two ways**.
*Cluj* and *Cluj-Napoca* are one place; stored as two, a city is split in half and its derby
quietly stops existing. So the spellings are merged — *Prague* and *Praha*, *Tel-Aviv* and *Tel
Aviv*, *Bălţi* and *Bălți*, *Antwerp* and *Antwerpen*, *Trabzonspor* and Trabzon — the longest
match wins, so Club Central Córdoba **de Santiago del Estero** is not filed under Córdoba, and
every stored town is checked against every other town in its country for near-duplicates.

Readings that looked plausible and were wrong got struck out by hand: Santiago Wanderers play in
Valparaíso, Cittadella Vis Modena in Modena, Virtus Francavilla in a different Francavilla, and FC
Thun **Berner** Oberland in Thun rather than Bern — a region in a name dragging a club sixty miles
to a derby it has nothing to do with. Two sourced answers were overridden the other way, where a
stadium's postcode would have ended a derby football treats as real: Zamalek's ground is over the
river in Giza, and Red Bull's is in Wals-Siezenheim rather than Salzburg.

On a real world file that places **4,619 of 4,705 first teams in 3,620 towns** — 98% of them —
with **480 towns holding more than one club**, which is the number that matters, because that is
how many real derbies there now are. Merseyside, Manchester, Sheffield, the Old Firm, the Milan,
Rome and Turin derbies, Munich, Madrid, Lisbon, Cairo and Salzburg are all among them. The 86
clubs still without a town are the ones no source would name.

### When there is no city

Then there is **no derby**, and the club simply has none.

There used to be an invented one here: within a division the clubs were shuffled by the career's
own seed and paired off, so everybody had exactly one rival — mutual, stable, free, and a lie. It
told you a fixture was the one match of the season when it was nothing of the kind; the crowd and
the mood swung double on it, the board's supporters wanted you to beat a club they had never
thought about, and it went in the papers. A made-up rivalry is worse than no rivalry, so it is
gone. Most clubs have no derby, which is also true of most clubs in life.

A city filled in by hand later takes precedence and is never overwritten, so a derby can always be
made real by naming the town.

## What they want, which is not what the board wants

The board wants a league position and a set of books. Supporters want the things people actually
shout about, and all three are read off the season as it stands rather than written down:

- **Beat the ones you are supposed to beat.** Two defeats to sides below you are a bad day; more
  is what empties a ground.
- **Beat your rivals.**
- **Finish three places higher than the board will settle for.** They always want more.

## The job

The crowd is not the board. It **cannot put you in danger** — the board's own patience is still
the only thing that decides whether you are in trouble — but once you are, a turned ground makes
it worse: up to 7 points off the board's confidence for the purposes of deciding, never stored.
Counting it before that gate instead of after meant a weak side with a restless crowd could not
survive a season at all, which is how this was found.

And a defeat nobody expected — at home, to a side well below you — costs more than the result
alone. Losing at the champions is a Tuesday.

## What is not modelled

Attendance for anybody else. Season tickets, away followings, a ground that can be expanded.
Fans turning on a player rather than on you, or on a sale: selling a favourite costs you nothing.
Weather, kick-off times, a midweek crowd against a Saturday one. Cities, until somebody fills them in. And fan confidence does not reach
the players or the jobs market — only the gate, the press and, once the board already doubts you,
the sack.
