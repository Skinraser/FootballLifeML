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
5. No FIFA ranking as live data, which the World Cup draw and most qualifying draws need.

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
| Asian Cup 2027 | hosts Saudi Arabia and the AFC's best 23 in the ranking | the same shape | 7 January – 5 February 2027 |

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

The Copa América brought the one new mechanism: a tournament that **invites another
confederation's countries**. An entry row naming a confederation rather than a country takes that
many of its best, which is how the six CONCACAF guests get in.

**The Nations Leagues**, left out at first, were built afterwards — see below.

Other **verify** notes worth knowing: the OFC Nations Cup's format follows the 2024 edition
because the 2028 one is unpublished; the Copa América's sixteen teams in four groups is as
reported rather than as published, and its host is unannounced.

### The Nations Leagues

**Built, 2026-10-28.** Both of them, and they now fill what they really fill.

**UEFA's** is four leagues — A and B and C of sixteen and D of seven, played over the September
and November 2026 windows — with League A's four group winners going on to a semi-final and final
in June 2027. **CONCACAF's** is League A of twelve in four groups of three, League B of sixteen
and League C of the rest, with League A's winners meeting in March 2027.

What changed around them matters more than the competitions themselves:

- **The Euro play-offs stop inventing their field.** Four of the eight were a placeholder — "the
  best of the ranking not in yet". They are now two group winners from League B, one from C and
  one from D, which is roughly how the real paths fill.
- **The Gold Cup stops taking its sixteen off the ranking.** It is League A's twelve, League B's
  three best group winners and League C's best — which is what the real play-in round decides.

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

**CONCACAF's** are written the same way but approximated more: its League A really gives the top
four a bye and plays the other twelve in two Swiss groups of six, and the leagues here are 16, 12
and 7 rather than 16, 16 and 9, because the world's database has 35 CONCACAF members where
CONCACAF has 41.

### The World Cup

**Built, 2026-10-28.** Every confederation now has a `wcq` of its own, played over the
international windows of 2028 and 2029, and each sends its own allocation straight into FIFA's
competition — 16 UEFA, 9 CAF, 8 AFC, 6 CONMEBOL, 6 CONCACAF, 1 OFC, with CAF, AFC, CONMEBOL, OFC
and CONCACAF sending one, one, one, one and two into the play-off tournament. That is 46 direct
and 2 from the play-off: the 48 of the 2030 finals, which had been sitting dated-less in
`fifa.json` since before any of this. The finals now have days: the play-off in March 2030, the
groups from 13 June, the final on 21 July.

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

**The seed is not FIFA's published table** — that is 211 rows and is not in the repository. A
country starts instead on what its own players say it is worth: the average level of the eleven
best of its nationality, spread over the range FIFA's points really occupy, about 750 to 2000 on
the 2026 table. On the real world that gives France, Spain, Brazil, England, Argentina, Portugal,
Germany at the top and American Samoa at the bottom, which is close enough to the real list's shape
to play with, and it has the merit of agreeing with the players actually being simulated. Replacing
it with the published table is a **verify** item; from the first window on it moves by results alone
either way.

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
