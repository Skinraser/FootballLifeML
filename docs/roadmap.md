# Roadmap: what the career still needs

Status: 2026-11-12. What the world does is largely built — every league, cup, play-off,
continental competition and national team plays its own season, the match engine plays duels
([match-engine.md](match-engine.md)), and contracts, growth, retirement, awards, the manager
market and national jobs all exist. What is thin is the **manager's week**: everything between
one match and the next.

This file is the to-do list. These are built and have their own documents:

- **Club finances** — [economy.md](economy.md). *Built.*
- **Loans** — [loans.md](loans.md). *Built.*
- **Training and staff** — [training-and-staff.md](training-and-staff.md). *Built.*
- **Haggling** — [negotiation.md](negotiation.md). *Built.*
- **Scouting** — [scouting.md](scouting.md), [opposition.md](opposition.md). *Built.*
- **What is kept from a match** — [match-detail.md](match-detail.md). *Built.*
- **The world's news** — [world-news.md](world-news.md). *Built.*
- **The fans** — [fans.md](fans.md). *Built.*
- **The media, the board and your players** — [conversations.md](conversations.md). *Built* (it replaced [press.md](press.md)).
- **The other dugouts** — [managers.md](managers.md). *Built.*

Everything below is still to do, roughly in the order it is worth doing.

## 1. Scouting, and not knowing everything

~~The transfer market is a database query.~~ **Built 2026-11-12** ([scouting.md](scouting.md)):
`/transfers/search` used to return every player in the world with his true level on it, sorted by
that level, so the right signing was whoever had the biggest number you could afford.

How well you know a player is one number now, and everything you are shown is read through it —
his level, his abilities, what he might become. There is a floor you get for nothing (your own
men, your division, your country, your confederation, and fame wherever he plays) and **scouts**
raise it above that floor for the men they go and watch. A scout is staff like any other, with a
quality and a country he knows; a trip is days of the calendar, and what it adds is a share of
what you did not know, so it closes on the truth and never jumps to it. A 22-year-old in Brazil
read **52–70** before anybody looked, **61–67** after one trip, **64–66** after two and **66** —
exactly right — after three.

**Nothing in the simulation reads any of it.** The world still buys, sells and picks its sides on
true levels, so a wrong guess costs you a signing and cannot corrupt a season.

~~Reports on your next opponent.~~ **Built 2026-11-12** ([opposition.md](opposition.md)): every
match in the world is played by the real engine and leaves possession, shots, corners, fouls and
expected goals behind it, and none of it was read back — you walked into a match knowing the
other club's name and its position. A report now reads their season: their shape and their
instructions, the side they will put out by the slot each man fills, the men who have actually
done the damage, and a verdict drawn from the numbers rather than from how good they are
(*"they have let in 2.6 a game off 1.5 of chances: they are being punished for what they give
up"*). How much of it you get depends on your scouts, and the players in it read through the same
knowledge the transfer search uses.

Still missing:

- The **chance kinds**. `Shot.Kind` knows whether a goal was a cross, a counter or a set piece,
  but only cards, injuries and substitutions reach `match_event`, so it is computed and thrown
  away. Storing it is what "they live off crosses" needs, and it is a change to the match
  engine's hot path.
- Their injuries and suspensions, so a report cannot say their best centre half is out.
- Head-to-head history, and how they set up against a side like yours rather than in general.
- A scouting network: assignments to a region or a position rather than a named player or
  competition, and recommendations that arrive unasked.
- Scouts who get better, or who are poached (shared with §2).
- Knowledge that decays when nobody has watched a man for two years.
- A scout's own bias, so two reports on the same player disagree.

## 2. What training and staff still lack

The system is built ([training-and-staff.md](training-and-staff.md)). What it does not do yet:

- Staff who get better (or worse) over time, and staff poached between clubs.
- Coaching badges and courses for the manager himself.
- Retraining a player into another position.
- U18 and U21 squads playing their own matches, and a yearly intake of new boys. The engine can
  hold an academy apart from the senior squad and bring a boy through on his first contract
  ([youth-and-potential.md](youth-and-potential.md)), but nothing fills it: the attempt to derive
  one from the squads FL26 ships was withdrawn, because the source has nothing to check it against.
  An academy has to come from an intake, not from sorting the men a club already has.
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

~~Youth objectives, and boards that differ.~~ **Built 2026-12-13** ([board.md](board.md)): every
board has a hidden character read off its club (careful, backed, develops, hungry, local, patient),
which picks its asks (young players' minutes, money from sales, home players' minutes, the derby,
the wage bill) and weights every ask Must, Should or Would like.

~~The board two ways.~~ **Built 2026-12-13** ([board.md](board.md), parts 2–5): a season meeting
where each ask is accepted, argued down with a true reason, or traded for money or a season's grace;
asking the board for money or to move it between transfers and wages; standing demands (young players
every month, sell before you buy, a wage cap, keep the favourite) and a halfway review that raises or
lowers the league ask; promises asked for before you sign, which a board can break.

Still missing on the board: long-term asks (Europe within three seasons), style asks (goals scored or
conceded), a style-of-football demand, and the promises moving into
[manager-contracts.md](manager-contracts.md)'s terms flow when that is built.

## 5. Transfers, the rest of them

What exists is a one-shot fee + personal terms offer, and a bid you accept or reject
(`CareerGame.Club.cs`, `CareerGame.Market.cs`).

~~Bids for your players come from your own league and nowhere else.~~ **Fixed 2026-11-09**: they
are drawn from the whole world now. The clubs that could want one of yours are found through the
two things the career already keeps a row a club for — how strong the side is (`career_strength`)
and what it has to spend (`career_club`) — so looking at twelve thousand clubs is one indexed
query rather than twelve thousand squad loads. The biggest clubs that want somebody are the ones
that come, and the bid says which league it came from. Before this, a good player at a club in a
small country was invisible to everybody outside it, and the thing every such career ends in —
somebody bigger coming for your best player — could not happen at all.

~~The world's clubs cannot refuse a sale.~~ **Fixed 2026-11-09**: every club weighs a bid the
same way now (`TransferRules.Answer`), so a side's best player is no longer available to
whoever can cover his value. The selling club's squad is already in memory when its country
trades, so asking it costs nothing. Measured over a season of the real world file, ordinary
players go for a median 1.15× their value and a seller's three best for 1.47×.

~~Free agents are stuck in their country.~~ **Fixed 2026-11-09**: a world file carries a quarter
of a million players without a club, so showing every one of them to every club is out of the
question — but nearly all of them are nobody. The **best eight hundred in the world** are read
once a market day and shown to every country beside its own local list, which is what makes a
free agent worth having known about across a border. The day's signings are shared between the
countries trading, so two of them cannot sign the same man.

~~Selling.~~ **Built 2026-11-09** ([selling.md](selling.md)): a transfer list with an asking
price. Naming no price takes the one a club would ask — 1.1× his value, 1.5× for one of your
three best — and a listed player draws a bid on 45% of a window's Mondays against 15% for the
squad at large. Ask what he is worth and a club offers exactly that; ask over a third more and
you get the odd try-on; ask more than twice his value and nobody comes, which the screen says
when you list him.

~~Every number the world names is its last word.~~ **Fixed 2026-11-10**
([negotiation.md](negotiation.md)): a demand is a position now, not a number — what they ask,
the least they would take, and how hard they hold between the two, all of it coming from how
badly that side wants the deal. A club whose man is out of contract in June came down from
€33k to €25k over three goes and took €24.75k; a club asked for a 27-year-old it is built
around named €810k, would not move a euro however often it was asked, and ended the talks.
It covers buying (the selling club, then the player on wages), new contracts, borrowing, and a
club asking for one of yours on loan. Walking away costs you: 21 days of silence, and a harder
stance when you come back.

~~A deadline day that means something, and competing bids.~~ **Fixed 2026-11-10**
([negotiation.md](negotiation.md)): a negotiation knows how long it has — the window for a
transfer, his own contract for a renewal — and a closing deadline makes every side **more of what
it already was** rather than uniformly desperate. Measured across a Ukrainian Premier League
window, clubs with a reason to sell gave more ground and talked longer as the deadline came, while
clubs with none went from 1 in 25 immovable to **11 in 25**. And somebody else can be in for the
same player: drawn only from clubs that could actually take him, it cuts the seller's keenness to
55% and carries a 16% chance per push that he is simply signed from under you — which happened in
9 of 51 contested negotiations on the real world file. That is what makes going back one more time
a decision instead of a free move.

Still missing:

- Fees in instalments, sell-on percentages, appearance and goal bonuses, buy-back clauses.
- Swap deals.
- Pre-contracts: a player out of contract in the summer can be signed from 1 January.
- A rival you can outbid: another club in for him signs him or it does not, and paying more does
  not see it off.
- A bidding war for one of YOUR players. Two clubs in for him should be worth money to you, and is
  not: bids for your players arrive one at a time and never know about each other.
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

~~Attendance, fan confidence and derbies.~~ **Built 2026-11-12** ([fans.md](fans.md), screen
**Club → Supporters**): a club's gate was a season's takings over nineteen, paid out
whatever had happened. Your ground has people in it now, who come or stay away with the mood, the
visitors, the price and whether it is the one match of the season. Confidence is 0–100 anchored so
that 60 takes exactly the old money, derbies count double, and a rivalry is a club in your own
city — or nobody at all, which is the ordinary case and is never papered over with an invented one.

~~Fan confidence beyond the stadium, and fans who care about players.~~ **Built 2026-12-13**
([fans.md](fans.md#beyond-the-stadium)): the crowd at your ground scales the home edge in the duels
— calibrated to the empty-stadium seasons, where a little over half the edge survived — sends the
side home a little taller or quieter, moves a sponsor's next offer and, at the ends of the scale,
a club hiring you. A crowd has up to three favourites, read off years, the academy and stature;
selling one costs goodwill, less if he asked to go, is past his best or fetched a fee they would
have taken. And a man six matches into a real slump against the rest of his line is jeered at home
until he is back near them. Every move of the mood is logged with what moved it, and the price is
stepped on the pad with the crowd it would bring. The Supporters screen is reworked
for the pad: the Board page's layout, with The crowd, Who wants a word and The club behind the team
on LT / RT.

~~Press conferences.~~ **Built 2026-11-12** ([press.md](press.md)): three rooms hear the same
sentence differently and no line pleases all of them, which is the whole feature. At most one a
week, never the same question twice in a month, and one you never answer lapses.

Supporters have expectations of their own now — beat the ones below you, beat the rivals, finish
higher than the board will settle for — and a turned crowd makes a sacking likelier once the
board already doubts you, though it can never cause one on its own. Clubs have a **city** (schema
45), and two in one city is a real derby.

~~Filling the cities in, and taking the invented derby out.~~ **Built 2026-11-13**
([fans.md](fans.md#derbies-and-the-city)): a club's town now comes from two sources and neither is
a guess. Its own name, read against a list of towns a person went through — because guessing was
tried, measured, and produces *ACS*, *Hapoel*, *Boldklub* and *Kulübü* as the commonest "cities"
in the world — and, for the thousands of clubs whose names say nothing, a lookup club by club from
the web, which wins wherever it has an answer. That places **4,619 of 4,705 first teams across
3,620 towns**, leaving **480 towns with more than one club in them**: Merseyside, the Old Firm,
the Milan, Rome and Turin derbies, Munich, Madrid, Lisbon, Cairo.

The two sources were checked against each other first — 841 clubs whose town the names had already
given were looked up blind, and the sources agreed on 710, with every disagreement the source
being finer rather than wrong.

And the **invented derby is gone**. A club with nobody in its town now has no rival at all, which
is the honest answer and true of most clubs. The seeded pairing that stood in for it was deleted
rather than left unused: it told you a fixture was the one match of the season when it was nothing
of the kind, and swung the crowd, the mood and the papers on it.

Still missing:

- The 86 clubs no source would name, and the leagues where the sources give a province rather than
  a town. A city typed in by hand is always kept.
- Mixed granularity in a few places: the Australian and New Zealand sources name suburbs where the
  club names say the city, so Auckland and parts of Brisbane and Melbourne are split.
- Anything you say being held against you later — a promise is a one-off effect.
- Season tickets, away followings, a ground that can be expanded, midweek against Saturday.

## 8. Match day

The manager's instructions are team-wide (`Sim/TeamPlan.cs`: mentality, pressing, line, tempo,
width, passing, counter). Missing:

- Opposition instructions and specific marking.

Done: a captain and chosen set-piece and penalty takers, and familiarity with a formation
(docs/match-engine.md, "Captain, takers and a shape the side knows"). Left out on purpose: player
roles (FL26 keeps a playing style per position, not per role) and half-time team talks.

## 9. Pre-season

There are no club friendlies at all; only countries play them
(`CareerGame.Internationals.cs`). July is empty.

- Friendlies you arrange, tours that earn money, training camps that build fitness.

## 10. The manager as a person

- Coaching badges, a preferred style, reputation that differs by continent.
- Job interviews, contract terms, bonuses, severance when sacked.
- A career record worth keeping: records, a hall of fame, each player's full career history.

### Every manager a person, not a style (2026-12-10)

Today a dugout is a style ([managers.md](managers.md)): a shape and instructions, no name, no
temper, no opinions. Give every manager in the world — yours included — three things of his own,
each something the world reads and reacts to, never a number on a screen:

- **Personality** — what he is like to work for and with: demanding or warm, loyal or ruthless
  with veterans, at ease with the press or prickly, a builder of youth or a buyer of finished
  players. Players' moods, boards' patience and what the press asks follow from it, the way
  [conversations.md](conversations.md) already judges answers by situation.
- **Temperance** — how he behaves under pressure: calm through a bad run or rash, how quickly he
  changes the side after a defeat, how he takes a red card or a referee's call, whether he
  falls out with a star who answers back. It decides how a run of results turns into decisions,
  rather than a fixed rule that changes the shape after N bad games.
- **Tactical thoughts** — the convictions behind the style: what he believes football is (press
  or wait, build or go long, which shapes he trusts), how stubborn he is about it, and what he
  will bend on for a given opponent, scoreline or squad. A style that bends by belief rather than
  never bending ([managers.md](managers.md), *What it does not do yet*).

Clubs hiring (the manager market, and the job market without a reputation number — the CV,
where you are known, what you are known for, being scouted, a real shortlist) should weigh
these too: a board that wants youth looks for a builder; a club that just sacked a hothead looks
for calm.

## 11. The world as a story

Every match in the world already produces player-level data. Almost none of it is read back.

~~A world news feed.~~ **Built 2026-11-12** ([world-news.md](world-news.md)): shocks, thrashings
  and one-man afternoons from everywhere, filed in the inbox under Media. A result has to clear
  two bars — somebody you have heard of, and something worth repeating — and your own country
  clears the first at a much lower one. What is still missing is anything needing history rather
  than a day: unbeaten runs, a teenager on debut, titles won and clubs relegated.
~~A data hub over what is already stored for your own side.~~ **Started 2026-11-12**
([match-detail.md](match-detail.md)): the engine counts shots, passes, key passes, dribbles,
tackles, duels and saves for every player in every match — a rating is made of them — and threw
all of it away. It is kept now for your own club, and read back on **Squad → On the ball**.
Keeping it for everybody was never on: the world writes 222,000 player-match rows a month and
your side writes forty. The world's own tier was cut to what actually happened at the same time:
50.8 MB of player_match became 14.5 MB with goals, assists and cards untouched. What is still to
do in §11 is season reviews and all-time records.
- ~~Season reviews and all-time records.~~ **Built 2026-12-15** ([history.md](history.md)): runs,
  debuts and first goals, club records since the career began, and the season review popup.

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
