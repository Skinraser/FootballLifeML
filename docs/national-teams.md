# National teams

Status: 2026-10-29, checked 2026-11-08. Companion to
[continental-competitions.md](continental-competitions.md) and
[career-mode-plan.md](career-mode-plan.md). This began as a plan and **all of it has since been
built**; the sections below keep the reasoning and each carries the date its part landed. The one
thing the plan left for later — managing a country — is built too, and is written up under
“Managing a country” in [manager-market.md](manager-market.md).

The world already plays every league, domestic cup and continental club competition. What is
missing is the other half of the football year: the World Cup, the Euro, Copa América, the Africa
Cup of Nations, the Asian Cup, the Gold Cup, the Nations Leagues, and the qualifying that fills
them.

## What already exists

- `BodyStructure` knows a competition can be `kind: "national_team"`, and a ranking can be
  `of: "national_team"` with the `fifa_sum` method. `WorldCalendar` already classes such a
  competition as `national_team`, and the world page already has a label for it.
- `data/structures/confederations/fifa/wc.json` already holds the **2030 World Cup**: the access list
  per confederation (16 UEFA, 9 CAF, 8 AFC, 6 CONMEBOL, 6 CONCACAF, 1 OFC, 6 in the play-off
  tournament) and all eight stages, with pots, tiebreakers and flows.
- `nation` carries a confederation (1 UEFA 55, 2 CONMEBOL 10, 3 CONCACAF 35, 4 CAF 54, 5 AFC 46,
  6 OFC 11) and a FIFA code; `player.nation_id` is set, and **209 nations have 23 or more players**
  in the file, so nearly every association can field a side out of the box.
- Nation badges are already fetched, so a national team has a crest for free.
- `MatchSim.Play` takes two `Side`s built from a lineup, a bench and a plan — it does not care
  whether the eleven came from a club.

## What is missing

1. No national team exists as a thing that can be put in a fixture.
2. No squad: nobody is picked for a country.
3. No competitions but the World Cup finals — no qualifying anywhere, no continental tournament,
   no Nations League, and **no OFC file at all** (the only confederation with no
   `data/structures/confederations/*.json`).
4. The calendar does not know about international windows, so club football is laid out over the
   dates the internationals need.
5. ~~No FIFA ranking as live data.~~ Done: seeded from FIFA's July 2026 table, moved by every international.

## Design

### Teams are clubs with a kind

A national team goes in the `club` table with a new `kind` column (`'club'` by default,
`'nation'` for a country), `nation_id` set and `competition_id` null.

This is the cheap route on purpose. Fixtures, the match engine, `player_match`, goals, events,
stats, the standings code, the crest component and the calendar all take a club id and keep
working unchanged — exactly as cup and European ties became ordinary fixtures rather than a
parallel world. The cost is one audit pass: every query that lists or counts clubs
(transfer market, squads, world lists, league tables, strength) must say `kind = 'club'`.
That is a one-off, and far smaller than teaching `fixture` to hold two kinds of team.

**Built, 2026-10-28.** `kind` is not a schema field — the importer writes club columns positionally,
so it is added to the table by `SchemaSql` the way a player's `level` is, and no import ever sets
it. Schema 16. `CareerGame.EnsureNationalTeams()` makes one team per nation with at least 23
players, at career start and, through `EnsureNationalTeamsOnce()`, on the next day played of a
career that began before this. `End()` takes them away again. On the real world that is **209
teams** (UEFA 55, CAF 52, AFC 46, CONCACAF 35, OFC 11, CONMEBOL 10); only Djibouti, Lesotho and one
placeholder country have too few players.

**The audit pass was almost nothing**, and for a reason worth writing down: a national team has no
`competition_id`, so every league-scoped query passes it by, and no player's `club_id` points at
it, so every squad, strength, market and wage query does too. Strength comes from `player.club_id`,
transfer buyers come from the clubs that have squads — all of it already excludes a country. Only
the editor's own club list and counts needed `kind = 0`.

**No league is made for them.** A country plays cups and tournaments, never a round robin season,
so nothing gives a national team a `competition_id`. They are grouped by **confederation** —
Europe, South America, North and Central America, Africa, Asia, Oceania — which `nation` already
carries, so the grouping costs nothing and every list, page and filter can hang off it. Each
confederation's national-team competitions are separate from its club ones, in the same body file
but their own entries: the Euro is not a stage of the Champions League.

### Squads are picked, not contracted

There is no national-team contract. When a window opens, a side is picked and written to
`career_national_squad`, keyed by (team, window): three keepers, seven defenders, eight midfielders
and five forwards, best first by level, with the best of the rest filling any line that runs short,
and nobody hurt, banned or retired. The same window always gives the same side back, even after
somebody is injured mid-window; the next window picks again, which is how form, growth, injury and
retirement feed in without any machinery of their own. Asked outside a window, `NationalSquad`
works out who would be picked today and keeps nothing.

Known limitation to record now: the file gives a player **one** nationality, so there is no
choosing between two countries. If FL26's file carries a second nationality, it is worth importing
before this is built rather than after.

### Keeping a country's players

A free agent is in his country's pool (club 0, shown as "Free agent"): a small nation's players
mostly play local football the database doesn't have. Left alone, a country would wear away. An
academy's boys take its own country's nationality, so Martinique's men retiring at French clubs
were replaced by French boys, and free agents never grew, aged or stopped. 169 of the 215 countries
with a side have fewer than half their men at home, and in 129 of them most are free agents
(`CareerGame.NationIntake`):

- **Local football.** A country none of whose clubs plays in a league in the database plays local
  football. Its free agents grow, age and retire twice a year and every summer, as a man at a club
  does, counted as playing every week as a regular. A local footballer who stops has no club for
  anybody's intake to replace him.
- **A country's own intake.** On the career's first day each country with a side records its size
  in `career_nation_size`: its players who have not stopped, whatever their age, never fewer than 30
  (`NationFloor`), so injuries still leave it 23. At the end of its clubs' season (31 December for a
  calendar-year country, 30 June otherwise and for one with no league), after the academies' intake,
  it takes in boys of 16 and 17 for whatever it is short of against that size. Counting only the men
  of 35 or under was tried: every man turning 36 made his country short while he still played, and
  the academies replace only the men who stop, so it added about 4,000 boys a year too many. They go to its own
  clubs' academies where it has a league, a better academy taking more, and into local football as
  free agents where it has none. They are made as an academy's boys are, their ceiling rolled from
  the country's talent. A save from before this records its sizes the first summer it plays.

### The international calendar comes first

This is the part that will go wrong the way cup ties on league matchdays went wrong. The FIFA
International Match Calendar is a fixed list of windows — roughly nine days in September, October
and November, in March and in June, two matches each — plus the June–July slot for a final
tournament, and January for the Africa Cup of Nations and the Asian Cup.

So before any international is played:

**Built, 2026-10-28.** `data/structures/calendar.json` holds the published 2026-2030 calendar —
eighteen windows and the final tournaments — read by `MatchCalendar`. `CareerGame.ClosedDays()`
hands those days to every scheduler: `FixtureGenerator.Spread` leaves them out of its Saturdays
and Tuesdays, and `Midweek` sends a cup round or a European night looking further afield when the
day its file names falls in a window. Falling back is always possible: a league with nowhere else
to go still gets its rounds.

The tournaments are carried as data and block nobody yet. A final tournament falls in its own
confederation's close season, so keeping those dates clear worldwide would be wrong; it wants a
confederation-scoped block, which is work for the stage that actually plays them.

A save made before this has its fixtures on the old dates and needs the same repair pass the cup
dates did.

### Competitions are more body files

Everything a national-team competition needs — an access list, stages, groups, pots, draws,
flows — is already in `CompetitionDef`/`StageDef`. The work is authoring, not modelling, with
three engine additions:

- **Editions spanning seasons.** `career_cont_entry` is already keyed by edition year rather than
  season, but qualifying runs over two or three years of windows. A competition needs to hold a
  field open across seasons and play its stages whenever their dates come round.
- **Entry from another competition's result**, not from domestic places: the group winners of UEFA
  qualifying enter the Euro finals. `out`/`to` already crosses competitions within a body.
- **Entry across bodies**: confederation qualifying feeds `fifa/wc-gs`. The `body/competition`
  convention already exists for holders; it needs to work for a flow.

What has to be written, with a source for every number as in the continental files:

| Body | Competitions to add | First edition a 2026/27 career meets |
|---|---|---|
| UEFA | Nations League, Euro qualifying, **Euro 2028** | Nations League, autumn 2026 |
| CAF | ~~AFCON qualifying, **AFCON 2027**~~ (built), AFCON 2028 | AFCON finals, June-July 2027 |
| AFC | ~~**Asian Cup 2027**~~ (built), Asian Cup 2031 qualifying | Asian Cup finals, 7 Jan - 5 Feb 2027 |
| CONCACAF | Nations League, **Gold Cup 2027**, Gold Cup 2029 | Nations League, autumn 2026 |
| CONMEBOL | **Copa América 2028** and its qualifying arrangement | 2028 |
| OFC | a new `ofc.json`: OFC Nations Cup (and later its club competitions) | — |
| FIFA | qualifying rounds per confederation feeding the 2030 finals | 2028 onwards |

The Asian Cup runs 7 January to 5 February 2027, inside the first career season, so the AFC is
the first real test and should be the one built against; AFCON moved to June-July and sits in the
close season like the Euro.

### Draw days (2026-12-15)

An edition's opening stage — a qualifying campaign's groups, a Nations League's leagues, a finals
tournament whose field is not sent in by qualifying — is drawn **three months before its first
match** (`NationalDrawLeadDays`), or on the stage's own `draw_date` in its file (yyyy-MM-dd, moved
with the edition like its dates). The edition's field is settled that day by the same rules and
ranking as before, the matches are laid out on their own days, and they are on the competition's
screens and, for the country you manage, on your fixture list and in the inbox ("…: the draw")
from then on. Before this the stage was drawn and played on its first match day, so a qualifier
appeared in the calendar the day it was played and the simulation never showed it coming.

A stage whose field or pots are not settled by its draw day waits for its first match day as
before: one fed by a round of this edition (a finals tournament by its qualifying, the Gold Cup's
prelims by the Nations League), one with places filled from another competition's results or by
holders, one whose smaller groups' teams are not known yet, and one whose own last edition (a
tiered competition's promotions) or the competition it is seeded from still has a match before the
stage begins. Later rounds are drawn as soon as the rounds feeding them are over, as before.
A match drawn for a date in next season's months is filed under next season on your fixture list.

### The AFC and CAF competitions

**Built, 2026-10-28.** Almost none of this needed new engine code, which was the point of making a
national team a row of the club table: the draws, the groups, the knockout ties, the tables, the
flow from one stage to the next and the tables it is all kept in are the very same code the
Champions League goes through. `CareerGame.NationalCups` holds the three things that do differ —
the field (from the ranking, or from qualifying), the dates (the tournament's own, not moved to
midweek, because a tournament plays straight through and has no league to keep clear of), and the
ranking, which every match moves.

| Competition | Field | Format | Dates |
|---|---|---|---|
| AFCON qualifying | all 54 CAF members | 12 groups of 4, home and away, top two through | CAF's own matchday windows: Sep–Oct 2026, Nov 2026, Mar 2027 |
| AFCON 2027 | the 24 who come through qualifying | 6 groups of 4, top two and the 4 best thirds, then R16 to the final | 19 June – 17 July 2027 |
| Asian Cup 2027 | the 24 who really qualified (qualifying was over before a career begins); from 2031, AFC joint qualifying | the same shape | 7 January – 5 February 2027 |

AFCON is the one that runs end to end: its finals field is whatever comes out of its qualifying,
through the ordinary stage flow. The Asian Cup's is not, and is marked **verify** — qualifying for
2027 finished before a 2026/27 career begins, so the 24 finalists are the ranking's best rather
than the teams that really qualified.

A country with a tournament or a qualifier in a window plays no friendlies in it: friendlies are
arranged a match day at a time, leaving out anyone with a real match within three days, because a
tournament's draw may not have been made when the window opened.

**One bug fixed on the way**, in code the club competitions share: a group stage dated its matches
one match at a time rather than one match day at a time, so a group of four put three of its six
matches on the last date and left clubs playing twice in a day and not at all on another. It now
goes through the same round-robin helper the leagues use.

### The rest of the confederations

**Built, 2026-10-28.** Ten national-team competitions now exist across the six bodies, and
**Oceania has a file at last** — `ofc.json`, the one confederation that had none. Its club
competitions are still to be written.

| Body | Competition | Field | When |
|---|---|---|---|
| UEFA | Euro 2028 qualifying | all 54 | 12 groups, March–November 2027 |
| UEFA | Euro play-offs | 4 remaining runners-up + 4 standing in for the Nations League | March 2028 |
| UEFA | **Euro 2028** | 12 winners + 8 best runners-up + 4 from the play-offs | 9 June – 9 July 2028 |
| CONMEBOL | **Copa América 2028** | all 10, plus 6 guests from CONCACAF | June–July 2028 |
| CONCACAF | **Gold Cup 2027** | the best 16 | 19 June – 11 July 2027 |
| OFC | **OFC Nations Cup 2028** | the best 8 | June 2028 |

Euro qualifying is the first competition with **uneven groups** — 54 countries in 12 groups means
six of five and six of four, which is what UEFA really does, so the checker no longer insists a
national-team group stage divides evenly.

**The draw** (`seed_from` and `small_groups` in `euro-q.json`): the pots come from the 2026-27
Nations League's interim ranking — league by league, then group position, points, goal difference
and goals, from the league phase alone (`TierRanking`) — so pots of twelve, and with Russia, ranked
inside League D, a fifth pot of seven: seven groups of five and five of four. Each group takes one
team of every pot, the fifth only the groups of five (`PotDraw`, which steps back when a choice leaves
the rest no way through). The 24 countries with **Nations League matches in March 2027** — eight
quarter-finalists and the sixteen of the A/B and B/C play-offs — go in a four-team group, which plays
only the last six match days, or one to a group of five, whose two rounds without it are put on the
March match days: nobody plays both competitions in that window. UEFA's other conditions (hosts and
Northern Ireland apart, prohibited pairs, winter venues, travel) are left out on purpose (2026-12-11).

The Copa América brought the one new mechanism: a tournament that **invites another
confederation's countries**. An entry row naming a confederation rather than a country takes that
many of its best, which is how the six CONCACAF guests get in.

**The Nations Leagues**, left out at first, were built afterwards — see below.

Other **verify** notes worth knowing: the OFC Nations Cup's format follows the 2024 edition
because the 2028 one is unpublished (since 2026-11-24 with its qualifying too: the four lowest
ranked play a group in September 2027, `ofc-nations-cup-q`, and its winner joins the best seven —
an entry place with the slot `lowest` takes the bottom of the ranking); the Copa América's sixteen teams in four groups is as
reported rather than as published, and its host is unannounced.

### The Nations Leagues

**Built, 2026-10-28.** Both of them, and they now fill what they really fill.

**UEFA's** is four leagues — A and B and C of sixteen and D of seven, played over the September
and November 2026 windows — with League A's four group winners going on to a semi-final and final
in June 2027. **CONCACAF's** is described below: League A with four byes, League B, League C, and the Finals
in March 2027.

What changed around them matters more than the competitions themselves:

- **The Euro play-offs stop inventing their field.** Four of the eight were a placeholder — "the
  best of the ranking not in yet". They are now two group winners from League B, one from C and
  one from D, which is roughly how the real paths fill.
- **The Gold Cup stops taking its sixteen off the ranking.** It takes its sixteen from the Nations
  League, its prelims and one guest, as below.

One engine rule came with it, and it is general rather than a special case: when a stage is drawn,
anyone already entered in the competition that stage feeds is dropped from its pool. A Nations
League group winner sent to the Euro play-offs who then wins his qualifying group is in the finals
already and plays no play-off. It does nothing unless a stage flows into another competition, so
no club competition is touched.

**Promotion and relegation** (built 2026-10-29, to UEFA's own rules). A country keeps its league
from one edition to the next. `CompetitionDef.Tiers` marks a competition played that way, and
`Movements` says what happens, one rule a line: a position in every group, or a play-off's
winners or losers, leaving one league for another. Anyone no movement touches stays where they
were; a country that played no part last time starts in the bottom league; nobody is lost or
invented on the way. Only the very first edition a career plays is split by the ranking.

UEFA's rules as they really are, which are not the simple swap this started as:

| League | Up | Play-off | Down |
|---|---|---|---|
| A | — | 3rd, against League B's runners-up | 4th, directly |
| B | 1st | 2nd against A's 3rd; 3rd against C's runners-up | 4th, directly |
| C | 1st | 2nd against B's 3rd; the two **best** 4th against D's runners-up | the two **lowest** 4th, directly |
| D | 1st | 2nd, against C's two best 4th | — |

That is where the cross-group ranking comes in: `best` and `worst` on a movement rank the teams
that finished in the same position against each other — points, then goal difference, then goals
scored — which is how two of League C's four fourth-placed teams go down while the other two get
a play-off. The three play-offs are real two-legged ties, drawn and played in March.

The counts balance exactly: A keeps 8 and takes 4 group winners and 4 play-off winners; D keeps 3
and takes C's two worst fourth-placed and two play-off losers.

**Verify**: the ranking is points, goal difference and goals, where UEFA's own also counts wins
and away goals. UEFA really plays the League C/D play-off a year after the other two, to leave the
March window free for World Cup qualifying; here all three go together. The finalists get a full
Euro qualifying group where UEFA gives them a reduced one, so their June 2027 is crowded.

**CONCACAF's** follows the real 2024–25 format, for its 41 members (reviewed 2026-11-25):
- **League A (16):** the four best in the ranking skip the groups and go straight to the
  quarter-finals (the competition's `byes`). The other twelve play two groups of six, four
  matches each: four of the five rounds, standing in for the real Swiss draw.
  - The top two go to two-legged quarter-finals.
  - Third and fourth go to the Gold Cup prelims; fifth and sixth go to the play-in and are relegated.
- **League B (16):** four groups of four.
  - The winners are promoted and go to the Gold Cup.
  - All four runners-up go to the prelims (the real format sends the two best); the
    fourth-placed teams are relegated.
- **League C (9):** three groups of three. The group winners and the best runner-up are promoted
  and play the play-in against League A's fifth and sixth.
- **The Finals:** semi-finals, a third-place match and the final, in March.
- **The Gold Cup's sixteen:**
  - 4 quarter-final winners and League B's 4 group winners, directly.
  - 8 winners of the March prelims (16 teams: the quarter-final losers, League A's third and
    fourth, League B's four runners-up and the four play-in winners).
  - No guest (2026-12-09): the real Gold Cup invites one (Saudi Arabia in 2025 and 2027), whose
    place goes here to an eighth prelim tie instead, fed by League B's two other runners-up.
- **The missing members:** the six non-FIFA members (Bonaire, French Guiana, Guadeloupe,
  Martinique, Saint-Martin, Sint Maarten) are not in the game file. They come in as players of
  those nationalities added to the data. World Cup qualifying leaves them out with
  `entry.exclude`, which any national-team competition can use.

### The World Cup

**Built, 2026-10-28.** Every confederation now has a `wcq` of its own, played over the
international windows of 2028 and 2029, and each sends its own allocation straight into FIFA's
competition — 16 UEFA, 9 CAF, 8 AFC, 6 CONMEBOL, 6 CONCACAF, 1 OFC, with CAF, AFC, CONMEBOL, OFC
and CONCACAF sending one, one, one, one and two into the intercontinental play-off. That is 46 direct
and 2 from the play-off: the 48 of the 2030 finals, which had been sitting dated-less in
`fifa.json` since before any of this. The finals now have days: the play-off in March 2030, the
groups from 13 June, the final on 21 July.

Settled with the user on 2026-11-24: the 2030 hosts (Spain, Portugal, Morocco) play their
confederation's qualifying like everyone else, the places are 2026's until FIFA announces 2030's,
and the intercontinental play-off keeps 2026's format. OFC's qualifying is the 2026 cycle's three
rounds, moved four years on: the four lowest ranked in a knockout (September 2028), its winner and
the best seven in two groups of four (October–November 2028), the top two of each in a knockout
(March 2029) whose winner qualifies and whose loser goes to the play-off.

CAF's qualifying is the 2026 cycle's (settled with the user on 2026-12-08): nine groups of six,
the winners through, and the four best runners-up to semi-finals and a final at one venue
(13 and 16 November 2029) whose winner goes to the intercontinental play-off. Where the groups are not
all one size, the runners-up are ranked without their results against the sixth-placed teams
(`same_matches`), as in 2026 after Eritrea withdrew.

The intercontinental play-off itself is 2026's (settled 2026-12-08): six teams by FIFA ranking, the two
best waiting in the two finals while the other four play semi-finals (21 March 2030), then each
waiting team against a semi-final winner (26 March), the two winners into the finals. A knockout
stage's `seeds_through` says how many of its best-ranked wait out the round in the one its winners
go to, where each is drawn against a winner and never against another waiting team.

CONCACAF's qualifying is the 2026 cycle's format moved four years on, since 2030's is not
published (settled with the user on 2026-11-25). The 10 lowest-ranked play two-legged ties
(22 and 26 March 2028). The 5 winners and the best 25 play six groups of five, each team meeting the
others once, over the June 2028 and June 2029 windows. The top two of each group play three groups
of four, home and away (September–November 2029). For 2030's 6 + 2 places, each final-round group's
top two qualify and the two best thirds go straight to the intercontinental play-off.

Two things in the engine made it work.

**A flow can cross bodies.** `uefa/wcq` names `fifa/wc-gs`, and the target is now looked up in the
body the id names rather than only in the flow's own. FIFA is read as a competition for countries
too: its kind is "world" rather than "confederation", and its members are the whole world rather
than one confederation's.

**A flow can cross years.** This one was a bug, and an old one: a stage sent its teams on under
*its own* edition year, so qualifying played in 2028 filled a 2028 World Cup that nobody plays. It
had been wrong since AFCON went in — AFCON qualifying runs 2026 into 2027, so its finals would have
been drawn with an empty field. A flow now shifts the edition by the difference between the two
competitions' own years, and a test plays qualifying in one year through to a trophy lifted in the
next.

**Verify**, and there is a lot of it here: FIFA has published no qualifying format for 2030, so
each confederation's is a plausible shape sized to deliver its real allocation, not a published
one — CONMEBOL in particular plays one round robin rather than its real home-and-away eighteen
rounds, which will not fit two years of windows. The three hosts play qualifying like everyone
else rather than being seeded in, the same choice AFCON's co-hosts got.

**No host places, in any cup** (the user's rule, 2026-11-24). A host country, or a host club in a
club competition, gets no free place: it qualifies like everyone else, and no structure file gives
a `host` slot. Where a real field is copied in for a first edition (the 2027 Asian Cup), a host
that really was seeded in is listed with the qualifiers, not as a host. The Club World Cup's host club
place goes to CONCACAF, whose club (Inter Miami) held it in 2025, as its best-ranked club not yet in.

### What a window costs a club

**Built, 2026-10-28.** Internationals used to happen entirely to one side: played, rated, trophies
decided, and the players came back exactly as they left. Now `career_national_cap` keeps a cap for
everyone who plays — minutes, goals, assists, rating — and the match tires him and can hurt him,
through the same `player_state` a league match uses. `CareerGame.Caps()` reads your own players'
back.

What it deliberately does **not** do is ban anyone from club football. A card for your country is
served in your country's competition, not in your league, so yellows and reds stay out of this
entirely. Nor is a club paid gate money for a match it did not stage.

You are told two things: who has been taken, in one message a window listing every player of yours
and the country that called him, and separately when one of them comes back injured, with how long
he is out.

**This will make your side worse in the week after a break**, which is the point — two matches in
nine days with the travel that goes with them is why real managers complain about the international
calendar — but it is a change you will feel in results.

Still not kept: an international's line-ups, cards and match stats as a report you can open. That
needs internationals to be fixtures, which they are not, because a country plays in no competition
a fixture belongs to.

### The FIFA ranking

**Built, 2026-10-28.** `career_nation_rating`, one running rating a country, moved by FIFA's own
SUM formula after every international: a team's points change by the match's importance times how
far the result was from what the two ratings expected, the expectation being Elo's
`1 / (10^((other - mine) / 600) + 1)`. Home advantage does not count, because FIFA's formula
ignores it. The importance numbers are FIFA's: 5 for a friendly outside a window, 10 inside one,
15 Nations League, 25 a qualifier, 40 a confederation's finals, 55 the World Cup.

**The seed is FIFA's published table** (2026-11-24): `data/structures/fifa-ranking.csv`, the
20 July 2026 edition — the first after the World Cup and the last before a 2026/27 career begins —
211 rows of rank, FIFA code, name and points, taken from inside.fifa.com. A country is matched by
its nation code; FIFA's KOS and SGP are the game's KVX and SIN. A country the table does not rank
starts on the points of the ranked country nearest it in strength (the average level of its
eleven best), so it can never start above the table's own best; where the file is missing
altogether, every country starts on that strength spread over 750 to 2000, as before. A career
already seeded keeps its ratings. From the first window on the ranking moves by results alone.
The World screen's Rankings tab shows the whole table (`/career/world/fifa-ranking`), with a
confederation filter and the places each country has moved since the published table.

### Friendlies

**Built, 2026-10-28.** When a window's first day comes round, every country is given that window's
matches — two, or four in the long September-October one — against teams of its own confederation,
a different opponent each match day, on days three and seven (and eleven, fifteen) into the window.
They are played by the same engine as everything else, with the squad picked for that window, and
stored in `career_international` rather than `fixture`, because a country plays no competition that
a fixture belongs to.

Step 6 has since closed this: an international now records a cap (minutes, goals, assists, rating)
in `career_national_cap`, and tires and can hurt the player through the same `player_state` a
league match uses — see “What a window costs a club” above. Bookings stay out on purpose.

### Where the player sits

v1: the user manages a club and the internationals are simulated around them. What they see is
their own players called up (a message), away for the window, and back tired — plus the
tournaments in the world pages, with groups, brackets, crests and results like any other
competition.

**Managing a country is built** (`CareerGame.NationJob.cs`): `career.nation_club_id` names the
country, held beside a club job rather than instead of it, and the match path keys on your team,
not your club, exactly as this section asked. The rules are in
[manager-market.md](manager-market.md).

## Order of work

0. ~~**Windows in the calendar.**~~ Done: club football no longer makes internationals impossible.
1. ~~**Teams and squads.**~~ Done: `club.kind`, selection per window, `NationalTeams()` and
   `NationalSquad()`. The audit pass turned out to be almost nothing — see below.
2. ~~**Friendlies and the ranking.**~~ Done: the whole loop — pick, play, rate.
3. ~~**One confederation end to end**: AFC and CAF.~~ Done — see below.
4. ~~**The rest of the confederations**, plus the OFC file.~~ Done — see below.
5. ~~**World Cup qualifying into the 2030 finals**, the cross-body flow.~~ Done — see below.
6. ~~**The club's side of it**: call-up messages, fatigue and injury coming back from a window.~~
   Done — see below.
7. ~~**A national-team job.**~~ Done: `CareerGame.NationJob.cs`, written up in
   [manager-market.md](manager-market.md).

## To verify

- Whether the FL26 file carries a second nationality, and whether it marks a player as retired
  from international football.
- The exact FIFA window dates for 2026–2030 (the calendar is published through 2030).
- Whether the existing saves can take the window change, or need the same repair pass the cup
  dates did.

### CAF's two qualifying competitions kept off each other's days (2026-11-29)

AFCON qualifying is played every two years, September to March, and World Cup qualifying every
four. Both were written for one season each, and in a World Cup qualifying season (2028-29, 2032-33)
the AFCON qualifying edition moved on by two years landed on three of the World Cup days: 24
September, 2 October and 24 March. Every African country then played twice on each of them, and a
manager of one was stopped twice on the same date with the same tired players.

The international windows of a season have ten match slots, and World Cup qualifying took all ten,
so no choice of days could have kept both in one season. World Cup qualifying now runs over two
seasons, as CAF actually plays it: six matchdays in 2027-28 (22, 26, 30 September, 4 October, 10
and 14 November) and four in 2028-29 on the slots AFCON qualifying leaves free (20 and 28
September, 5 and 9 June). It still ends on 9 June 2029 and still fills the 2030 World Cup — the
edition it fills is read from the two files' own years. Laid out edition by edition to 2040, no
CAF national-team competition shares a day with another. A career already playing the 2028
edition keeps its days until that edition is over, as with any structure edit.
