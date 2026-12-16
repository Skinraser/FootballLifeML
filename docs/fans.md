# The people who pay to be there

Status: 2026-12-13. Code: `FootballLifeModing.Engine/Sim/Fans.cs`,
`FootballLifeModing.Engine/CareerGame.Fans.cs`, `FootballLifeModing.Engine/CareerGame.FanPlayers.cs`.
Schema 44; the mood's log and the players they are on are tables made on every open. Part of
[economy.md](economy.md). Screen: **Club → Supporters** (`career/app/pages/club-support.ts`;
mockup: artboards 54–57, 54a and 54b on the "Squad and Tactics on a pad" design canvas,
https://claude.ai/artifact/GZYdZ7xLpB6H7hjNpQPxoT).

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

## Beyond the stadium

The mood used to reach the gate, the press and the sack. It reaches four more places now, and at
the settled point every one of them is exactly what it was before, so nothing already calibrated
moves until the supporters do.

### The noise in the ground

The home edge in the duels (`MatchEngine.HomeEdge`) was a constant. At your own ground it is now
scaled by the crowd: how full it is and what mood it is in (`Fans.HomeCrowd`), worked out at
kick-off the way the gate is. A settled ground of the ordinary size gives exactly the old edge; an
empty one keeps 0.4 of it; a full, delighted one gives up to 1.15. Every other ground in the world
keeps the old edge, because nobody counts its crowd.

The calibration is the empty-stadium seasons of 2020–21: across 4,844 matches in eleven countries
the home side's edge fell from 0.39 points a match to 0.22, a little over half of it surviving
(Leeds and Northumbria, *Psychology of Sport and Exercise*). The engine has some home edge outside
the duels already — with the duel edge at nothing a home side still takes 0.12 points a match more —
so the duel edge has to fall further than the points do. Measured over 12,000 matches of equal
sides:

| duel edge | home points a match over the visitors |
|---|---|
| 1.0 (the ordinary crowd) | 0.29 |
| 0.6 | 0.21 |
| **0.4 (nobody there)** | **0.16 — 55% kept** |
| 0.0 | 0.12 |

Other studies found smaller drops, some none at all; the Leeds figure is the largest sample with
points a match, which is what the engine is calibrated in.

### The reception

After a home match everybody who played gets a small move of morale from how the ground sent them
off (`Fans.Reception`): at most 0.6 either way, scaled by the man's temperament as everything said
to him is. A win is worth 2.2 to a man who played, so the reception is felt, not decisive.

### Sponsors

A sponsor is buying the people who look at the shirt. New offers for your club's slots are
multiplied by `Fans.Commercial`: exactly 1 at settled, 0.85 at their angriest, 1.10 at their
happiest. Deals already signed are signed. When the mood moved the offers the message says so.

### The jobs market

A club weighing you hears about the ends of the scale and nothing in between (`Fans.Heard`): a
crowd that is behind you (70+) is worth two points on the job-size scale and one that would carry
you out three; a turned one (under 35) costs two and one that wants you out three. It is the crowd
at your club, or — out of work — at the club you left in the last two years, whose mood is still
kept. It shows as **The supporters** among the factors, and only when it says something.

## The players

### Favourites

A crowd has players it would not swap for anybody. How much it thinks of a man (`Fans.Love`,
0–100) is read off what he has given the club, never drawn:

| | |
|---|---|
| each season he has played for the club | 8, up to eight seasons |
| one of their own | 25 |
| the best player in the squad | 30; second or third 18; fourth or fifth 9 |
| goals and assists, this season and last | one each, up to 20 |

**One of their own** is a player the club made — generated in its academy or to fill its squad —
who was never bought by it and was a teenager when he first played for it. The source data has no
date a player joined, so seasons are counted from what the career has seen: a man's years before
the career began are not his to count, and a squad starts with its stars as its only favourites:
the best player in it is one from his first season, the next two once they have scored or made a
few.

At 38 a man is a favourite, and a crowd has three at most. Selling one costs goodwill on the day
he goes (`Fans.AfterDeparture`): about a third of how far he is past 30, so 3 for a man just over
the line and 17 for the one they come to watch. It is softened by what the supporters can see — he
asked to leave (to 40%), he is 31 or older (60%; 34 or older 40%), the fee is well over his value
(down to half) — and a favourite whose contract simply ran out costs half of what a sale does,
because nobody chose to cash him in. A bid for a favourite carries your assistant's read of what
the sale would do, in words and without a number.

**To the derby rival** (2026-12-16) it costs 1.6 times as much, and no fee softens it: the crowd
does not care what the rival paid (`Fans.RivalSale`). He asked to go and his age still count. Only
the real derby rival counts (`RivalOf`), so a club with no derby never pays it. The assistant's
read on the bid names the rival, and the news says so.

### A man coming in

Since 2026-12-16 a signing can move them too (`Fans.OnSigning`, read in
`CareerGame.SigningSeen` before he joins, so the squad is the one he joins). Most signings do
nothing. They notice what they can see:

| | |
|---|---|
| one of theirs back (three seasons or more for the club before) | +12 |
| he started here and comes home (`Homecoming`) | +6 |
| better than anybody in the squad | +10 |
| a club record since the career began, and at least twice what the squad is worth a head | +6 |
| from the derby rival, and one of the three best in the squad | +8 |
| from the derby rival, and not | −8 |
| 32 or older on 1.5 times the squad's average wage | −5 |
| a fee over 1.8 times his value | −4 |
| below the squad's middle by more than 3, while they are not patient (under 52) | −5 |

Added together and held between −10 and +14, then felt through the same 22% pull as a result, so
the most a signing can do is about a win either way. It is logged as "a signing", and told as a
news line in words ("The supporters like it. He is the best player they have now."), never with
a number.

### The ones they turn on

A crowd judges a man on his last six rated matches for the club this season, against the average
of the others in his line — keepers against keepers, forwards against forwards — and turns on him
when he has fallen 0.6 of a point below them over at least four. A favourite gets 0.85 before
they do; a man bought in the last year for more than twice what the squad is worth a head gets
0.4, because they know what was paid. A crowd is on two men at most, the worst first: past that
it is the team they are angry with, not a man. A rating's own noise over six matches is about a seventh of
a point, so this is a real slump, never a bad afternoon. Once they are on him they stay on him
until he is back within a quarter of a point of where they turned (`career_fan_player`).

While they are on him he is jeered at every home match he plays: −1.6 of morale on top of the
reception, scaled by his temperament. Nothing else pays for it — leaving him out spares him, and
playing him is your call. A message says when they turn on a man and when they come round.

## The season's line

Every move of the mood is written down with what moved it (`career_fans_log`): a match, the
table on a Monday, the price, a favourite leaving, or something you said in public. The screen
draws the season from it, under every home crowd.

## The ticket on the pad

The price is stepped rather than typed: a twentieth of the going rate a step, or a euro where a
ticket costs only a few, from about 30% under the going rate to 60% over it. Each step carries
what it would bring on an ordinary day — an ordinary visitor, no derby, the mood as it is — and
the supporters' read of being asked it.

## The screen

Club → Supporters is laid out as the Board page is, with three tabs on LT / RT:

- **The crowd.** Left: the mood as a ring, the season's line with every home crowd as a bar under
  it, and what moved it, each with the mood it left (the Monday table moves are drawn, not
  listed). Middle, the one list that takes the focus: the ticket, the favourites, anyone they are
  on, and what they want. Right: the row you are on, in full. A on the ticket puts the stepper
  there with the nearby prices; A sets it, B keeps the old one. Picking a row (a click, or the
  focus) only shows it in full; Y, a button beside it, opens the player's profile. ◀ ▶ from the
  list walks the season line a point at a time.
- **Who wants a word.** The conversations, waiting ones first, with the one you are on and its
  answers on the right (▶ into them, ▲ ▼ to pick, A to say it), and your word on the left.
- **The club behind the team.** The staff you employ and the ground, a row at a time, with what
  each does; Y, a button beside it, opens Staff.

## What is not modelled

Attendance for anybody else. Season tickets, away followings, a ground that can be expanded.
Weather, kick-off times, a midweek crowd against a Saturday one. Cities, until somebody fills them
in. A player's years at a club before the career began. A favourite going out on loan, or a
contract not renewed at another club's request. And a player the crowd has turned on is jeered
only at home: your travelling supporters are a corner of somebody else's ground.
