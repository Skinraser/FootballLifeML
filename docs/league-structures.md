# League structures

Status: draft, 2026-10-26. Structures are built one country at a time. A competition only enters
the career calendar once its structure is complete. See
[import-newlife.md](import-newlife.md), decision 4.

## Editing them

In the app, **Structures**:
- **Country list:** every country with clubs, with search, a confederation filter and each one's state (not started, problems to fix, complete).
- **Starting a country:** a country with no file yet can be drafted from its leagues in the data. That gives one league per league name, levels ordered by player strength, and club counts filled in, all marked to verify. It can also be started empty.
- **Pyramid:** the country's leagues by level. Each league card shows its size, whether its season splits or runs in two tournaments, how many go up (▲), how many play off (PO, with the number of ties) and how many go down (▼), and whether it has problems.
- **League editor:** five tabs, switched with LT / RT:
  - **Basics:** name, level, clubs, how often pairs meet, how the season is played (one table, a split, or two tournaments), first and last match day, points.
  - **Movement:** how many go up directly, any number of play-off ties, and how many go down. Targets are chosen by league name from the level above or below, and positions are worked out from the counts.
  - **Tiebreakers:** an ordered list chosen from a fixed set of rules, or a preset.
  - **Clubs:** which leagues in the data feed this league.
  - **To verify:** the notes still to check.
- **Groups:** the parallel-league groups and their feeders are kept in step automatically.
- **Problems:** checked after every change, including whether as many clubs go down between two levels as come up.

## Where they live

Until the database can edit them in place, each country is one JSON file in `data/structures/`
(`england.json`, …). The importer reads them after the clubs and players, and the database will
later read and write the same model. Each file only describes **rules**. Which clubs are in a
league comes from the database (the club's league name in the source), unless the file says
otherwise.

## Format

```jsonc
{
  "country": 204,                        // FL26 Country.bin id, as in the source
  "name": "England",
  "season": {                            // the country's season, used for the calendar
    "starts": "2026-07-01", "ends": "2027-06-30",
    "windows": [ { "opens": "2026-06-15", "closes": "2026-09-01" }, … ]
  },
  "leagues": [
    {
      "id": "eng-1",                     // stable id inside this file
      "name": "Premier League",
      "source": ["Premier League"],      // league name(s) in the source data that feed it
      "level": 1,                        // pyramid level, 1 = top
      "clubs": 20,
      "rounds": 2,                       // how often each pair meets
      "dates": { "first": "2026-08-22", "last": "2027-05-30" },
      "points": { "win": 3, "draw": 1, "loss": 0 },
      "tiebreakers": ["points", "goal_difference", "goals_for", "h2h_points", "h2h_away_goals", "playoff"],
      "phases": null,                    // or a season in two phases, below
      "promotion":  [ { "to": "…", "places": [1, 2] } ],
      "playoffs":   [ { "for": "promotion", "to": "…", "places": [3, 8], "format": "…" } ],
      "relegation": [ { "to": "eng-2", "places": [18, 20] } ],
      "bottom": false,
      "verify": [ "things that still need checking" ]
    }
  ],
  "groups": [ … ]                        // several leagues at the same level (e.g. North/South),
                                         // and how relegated clubs are shared between them
}
```

- **`places`** is an inclusive range of final league positions.
- **`rounds`** above 1 does not repeat the first pass in the same order. Every later pass plays the
  same pairings in an order drawn for it, as real leagues do (`FixtureGenerator.Rounds`): the second
  and fourth swap every venue, nobody plays three running at home or away where the size allows it,
  and a pair never meets in two rounds running. The same holds for groups and tournaments that
  meet more than once.
- **Play-off `format`** names a reusable bracket:
  - `eliminator2-semis2-final1`: 5v8 and 6v7 one-off, then two-legged semis against 3 and 4, then a one-off final.
  - `semis2-final1`: 3v6 and 4v5 over two legs, then a one-off final.
  - `qf1-semis1-final1`: one-off rounds, the top two seeds get a bye to the semis.
  - `semis1-final1`: all one-off matches.
- **Play-off rows** follow the automatic promotion places, one after another, each taking exactly
  as many places as its format has (less the one an `against` club of the league above fills). A
  league can carry **several ties**: Romania's 13th and 14th each meet a Liga II club, so Liga II
  has two `final2` rows, `[3, 3]` against Liga I's 14th and `[4, 4]` against its 13th. Each tie
  sends one club up and, when it has an `against`, one club down, and the check counts them that
  way when it balances a level against the one below.
- **Bottom of the pyramid:** a league with no league below it in the career has `"bottom": true`
  and no relegation rows. Its bottom clubs stay where they are.
- **Parallel leagues at one level** (a `group`, e.g. National League North/South) share clubs by
  **league history, not geography**. The source has no club locations, and the league a club
  plays in already tells where it belongs:
  - Going **up** into a group: the `feeders` map says which league each lower league feeds
    (e.g. Northern Premier → North, Isthmian → South).
  - Going **down** into a group, or up from a league that feeds several: the club returns to the
    league it last played in at that level.
  - If it has never played at that level, it goes to the one fed by the league it came from, or
    otherwise to whichever league is short of clubs (`keep_sizes`). Ties are broken by fewest clubs.
  - The database can always move a club by hand before the season's fixtures are made.
- **`verify`** lists anything not confirmed from an official source. The importer shows them, but
  doesn't block on them.

## Seasons in two phases

A league whose season isn't one table carries a `phases` object. Its `rounds`, `clubs` and
movement rows keep their meaning: `rounds` is how often a pair meets **in the regular phase**
(or inside **each** tournament), and the promotion and relegation `places` are read from the
table the season ends with.

**A split** after the regular rounds (Scotland, Denmark, Austria, Greece, Romania, Israel, …):

```jsonc
"rounds": 3,                             // 12 clubs meet 3 times: a 33-match regular phase
"phases": {
  "kind": "split",
  "carry": "full",                       // full | halved | none: the regular phase's points in the split
  "groups": [
    { "name": "Championship round", "places": [1, 6],  "rounds": 1 },
    { "name": "Relegation round",   "places": [7, 12], "rounds": 1 }
  ]
}
```

The groups take every place of the regular table in order, best first, and none may have fewer
than two clubs. Each club then plays `rounds` more meetings inside its group, so Scotland's
33 + 5 = 38 matches come out right.

**Two tournaments** over the same clubs (Apertura/Clausura: Argentina, Mexico, Uruguay,
Paraguay, Honduras, Costa Rica, Guatemala, Nicaragua, El Salvador, Venezuela, Ecuador):

```jsonc
"rounds": 1,                             // each pair meets once inside each tournament
"phases": {
  "kind": "tournaments",
  "table": "aggregate",                  // aggregate | each: which table promotion and relegation read
  "tournaments": [
    { "name": "Apertura", "rounds": 1, "dates": { "first": "2026-07-03", "last": "2026-11-15" } },
    { "name": "Clausura", "rounds": 1, "dates": { "first": "2027-01-09", "last": "2027-05-16" } }
  ]
}
```

Each tournament has its own champion. `"table": "aggregate"` is the usual case: the clubs go up
and down on one table over the whole season, as the Apertura/Clausura countries decide
relegation. The league's own `dates` still cover the season from the first match of the first
tournament to the last of the last.

**Tournaments in zones** (the Liga Profesional): the clubs are drawn into zones once a season,
and every tournament is then a round robin inside each zone, plus rounds against the other zones.

```jsonc
"phases": {
  "kind": "tournaments",
  "zones": ["Zona A", "Zona B"],          // drawn once, kept for every tournament of the season
  "interzonal": 1,                        // rounds per tournament in which every club meets one of another zone
  "tournaments": [
    { "name": "Apertura", "rounds": 1, "dates": { … },
      "playoff": { "places": [1, 8], "format": "", "final": "2027-05-24" } }   // the best 8 of EACH zone
  ]
}
```

- A zone of an odd size leaves one club free each round, and the free clubs of the zones meet
  each other that day, so the Liga Profesional's fifteen-club zones give 14 + 1 + 1 = 16 matches.
- A match inside a zone carries the phase `Apertura · Zona A`, a match between zones `Apertura`
  (`TournamentZones`). The tournament's table is all of them; a zone's table is the zone's clubs
  over all of them, its interzonal matches included. The screens list each tournament, then its zones.
- A tournament's `playoff.places` are read off **each** zone, and the field is seeded firsts first:
  1st A, 1st B, 2nd A, … so a seeded draw pairs 1st A with 8th B, as the real knockout does.
- Promotion and relegation still read the season's table over every tournament.

**Stages** — the general form, for a season that is neither a plain split nor two tournaments:
a league whose *first* phase is already groups, or which has a third stage after the split, or
whose groups take clubs from another division. Moldova is the case it exists for.

```jsonc
"rounds": 3,                             // what a pair meets in a first-stage group
"phases": {
  "kind": "stages",
  "stages": [
    {
      "name": "First phase",
      "carry": "none",                   // what each group carries into the next stage
      "dates": { "first": "2026-08-01", "last": "2026-12-06" },
      "groups": [                        // no "from": the league deals its own clubs between them
        { "name": "Group A", "rounds": 3 },
        { "name": "Group B", "rounds": 3 }
      ]
    },
    {
      "name": "Second phase",
      "carry": "none",
      "dates": { "first": "2027-02-27", "last": "2027-05-23" },
      "groups": [
        {
          "name": "Phase II Group 1", "rounds": 2,
          "from": [                      // where this group's clubs come from
            { "group": "Group A", "places": [1, 2] },
            { "group": "Group B", "places": [1, 2] },
            { "league": "mol-1", "places": [7, 8] }   // and from the division above
          ]
        },
        {
          "name": "Phase II Group 2", "rounds": 1,
          "from": [
            { "group": "Group A", "places": [3, 6] },
            { "group": "Group B", "places": [3, 6] }
          ]
        }
      ]
    }
  ]
}
```

A group's `from` is a list of runs of places, each taken from a named `group` of the stage before,
or from another `league` of the same country. A first-stage group with no `from` is dealt the
league's own clubs, shared out as evenly as they go. `carry` is per stage, not per group.

A group can set `"among": true`, and then only the matches against the clubs that come into the
group with it count towards what a club carries in — its results against the clubs that went to
the other groups are struck out. The stage's `carry` is applied to what is left, so Moldova's
championship group, with `"among": true` and `"carry": "halved"`, opens with half of what the six
took off each other and nothing of what they took off the two who dropped into the relegation
group. It works the same way on a `split` season's groups.

A group can also set its own `"carry"`, which overrides the stage's for that group alone:
Moldova's relegation group is `"carry": "none"`, so the two who dropped into it and the four
clubs of Liga 1 who join them all start at nothing, while the championship group above it keeps
its halved points. Left out, a group carries what its stage says.

Whatever the rule, **only the points come over**. A club arrives in its group with what the stage
before was worth to it and an otherwise clean sheet: the matches, wins, draws, losses and goals of
that stage stay in that stage's table. So a group's table counts the group's own matches, and
ranks the clubs on the points they brought plus the points they win in it.

A division can lend its clubs to another's stage and play no later stage of its own: Moldova's
Liga 1 Group B ends in December, and its clubs go on into Phase II Group 1 and 2. Its promotion
and relegation then read a group it does not own, which is what `"group"` and `"in"` are for on a
movement row.

**Seeing what a file will play.** The structures screen gives every league a **Season preview**
tab: each stage, each group, where its clubs come from, how often they meet and how many matches
that is, with anything wrong called out. Write the file, read the preview, and fix what does not
match the real competition — no need to start a career to find out.

### Which table settles a place

A league's places lead somewhere — Europe, promotion, a play-off, relegation, or simply the
group a split divides into — and each of those marks belongs to **the table that settles it**,
not to whichever table happens to be on screen. For a season in one table that is the same
thing. For a season that splits it is not, and getting it wrong says a club has qualified for
something it has not played for yet.

`CareerGame.TablePlaces` works it out from the file's own shape. `DecidingGroups` reads the
**last** stage's named groups; every `from` run that takes this league's own places (no
`league`, no `group`) says which places that group settles. So Moldova's

```jsonc
{ "name": "Championship group", "from": [{ "places": [1, 6] }] },
{ "name": "Relegation group",   "from": [{ "places": [7, 8] }, … ] }
```

gives 1–6 → the championship group and 7–8 → the relegation group. A mark is then moved onto
that group **and renumbered on it**, because a group's table counts from its own first row: the
8th of the league is the 2nd of a relegation group holding 7th and 8th.

The result:

| Table | What it is marked with |
|---|---|
| Regular phase | the split alone — which group each place carries into |
| Championship group | the title and the continental places |
| Relegation group | relegation, and its own promotion row |

A place **no group covers** keeps its own number and no group, and so stays on the table its
clubs last played: Albania's 5th to 10th play no further round, so their marks belong to the
opening phase's table. A file can also name the deciding group outright with `placesGroup`,
which overrides reading it off the shape.

None of this changes as the season goes on. The opening phase's table says the same thing in
August and in May, so a table you can still open does not say something different every time.

**A season already played** keeps its structural marks but replaces the continental ones with
the clubs a confederation really took, read back out of the season outcome. Those replayed
marks go through the same settling, so a finished season puts Europe on the championship group
exactly as a running one does. (Before, they did not: they came back at their league position
with no group and landed on the regular phase.)

### Continental play-offs and places

A play-off can be played for a continental place: `"for": "continental"`, with an `"id"` the
country's `"continental"` section points at, and either fixed places (Austria's Championship
group 5th against its Relegation group winner) or `"best": n`, the best n clubs of the final
table with no continental place yet (the Eredivisie's European play-offs). It moves nobody
between divisions, and the country's season does not wait for it. In a confederation that
gives its places by ranking (UEFA, the AFC, the CAF) it says `"takes": "last"`, the last
place the ranking gives off the table; in one that names its countries (CONMEBOL, CONCACAF)
the country's `"continental"` section names the place it is for, and says which club takes
every other place: [continental-places.md](continental-places.md).

### Champion play-offs

The knockout that decides a champion rather than a division — the Mexican *liguilla*, the
semi-finals and final a Central American tournament ends in, Uruguay's championship play-off,
the tie between Ecuador's two stage winners. A tournament has its own under `"playoff"`, and a
play-off over the whole season sits on the league as `"champion"`:

```jsonc
{ "name": "Apertura", "rounds": 1, "dates": { … },
  "playoff": {
    "name": "Liguilla",
    "places": [1, 8],                    // the places of the tournament's own table that enter
    "format": "legs2",                   // legs2 | semis2 | final2 | "" (single matches)
    "final": "2026-12-13"                // the final's day; the rounds before it come a week apart
  } },

"champion": {                            // played over the season's tournaments, not inside one
  "name": "Championship play-off",
  "from": "winners",                     // table (default) | winners: each tournament's champion
  "annual": 1,                           // that place of the season's table waits at the final
  "format": "final2",
  "final": "2027-12-19"
}
```

The clubs are seeded by where they finished: the best-placed take the byes when the field is not
a power of two (Guatemala's 1st and 2nd go straight to the semi-finals), and the better-placed
club of a pair is at home. A `"winners"` play-off whose tournaments were won by the same club
leaves it with nobody to play, and it is champion outright, as Ecuador's rules say. The winner
is kept like any other cup winner, so the league screen names it above the table.

A calendar-year league has one of its tournaments shifted into the career's July-to-June year,
and its play-off goes with it; the dates in the file are the ones that league really plays.

### When a round is drawn

A knockout round is **drawn as soon as the round before it is decided**, not on the morning of its
matches (`CareerGame.Draws`). The ties are written down with the day they are played on and played
when it comes (`PlayTiesDueOn`); a tie of yours goes into your fixtures at the draw, and the inbox
says who you have got. A cup's first round is drawn once its entries are settled, at the start of
its season.

- **Domestic cups** (`DrawCupsAhead`): the next round is drawn the day every tie of the last one has
  a winner. A round nobody can be paired up for is passed over, and the one after it drawn instead.
- **League and title play-offs** (`DrawPlayoffsAhead`, `DrawTitlesAhead`): once their league has
  played its last, round by round in the same way. A field that is only known that morning (a
  final waiting on the table above) is still drawn on its day.
- **Continental and national-team knockout stages** (`DrawStagesAhead`): drawn once every stage
  that sends clubs into them has been played, when all of those stages are the same competition's.
  A stage that also takes clubs from another competition, or extra places or holders a file names,
  is still drawn on its first day, because what feeds it may still be being played elsewhere.

A tie drawn for a club whose manager you stop being is the world's to play; one drawn for a club
you take over is yours (`ReleaseDrawnTies`, `ClaimDrawnTies`). A round that comes round undrawn —
an older save — is drawn on its day as before.

### Byes in a play-off

A play-off read off a `format` fills each round out to a power of two, the best-placed taking the
byes: that is how six clubs over three rounds send their top two straight to the semi-finals. A
play-off whose `stages` are written out does not: every club a stage is given plays, and only an
odd field gives one bye, to the best-placed club. Its writer has counted the clubs — the Primera
Nacional's Reducido opens with fourteen and sends seven on, which a bracket padded to sixteen
would have turned into eight, and its final into two finals and two promotions.

A season can also be written as **one stage** when that stage is already groups: the Primera
Nacional is two zones and then only its play-offs.

### Dates a play-off can actually be played on

A play-off written as a `format` is laid out **a week apart, counting back from its `final`**, and
a round is only drawn once the table that seeds it is finished. So the final has to leave room:

```
first round = final - 7 days x (rounds - 1)   and that has to fall after the league's last match
```

Six clubs play three rounds, so a final seven days after the last match puts the first round a
week *before* it, and a round that cannot be drawn on its day is never played at all. Nobody is
promoted through it, the champions still go up, and the division quietly leaks clubs downward
every season — which is what Argentina's second and third tiers were doing. The check reports it
(`its play-off ends on ... so it would start on ..., before its last match on ...`), and
`PlayoffDatesSweepTests` holds every country to it.

### A season that began before the career did

A country that runs its season over the calendar year is already months into it when a career
begins on 1 July: an Argentine third tier kicks off in March. Those matches belong to the season
being played, so the world plays through from **the first match of the season**, not from the
career's own first day.

It used to play only the career's first day and then go forward, which left such a league one
matchday short of finished for ever. A league that is one table hardly noticed — its table was
complete enough to read — but a league written out in stages never finished its first stage, so
the stage after it was never laid out, nobody was promoted through it, and the division leaked
clubs every season. It is what stopped the Torneo Federal A being written out as the four zones
and four groups it really is, and what cost Argentina, Paraguay and Uruguay a club a season.

### Your own league in a calendar-year country

A league that plays January to December (Argentina, Georgia, Brazil, Norway) keeps its country's
year even when it is yours. It used to be bent into the career's July-to-June year: numbered by
it and laid out on 1 July, so the second season of such a career was laid out with its first
three months already in the past and nobody to play them, and December to June had no league
football at all. Now (`CareerGame.YourSeason`):

- **It is laid out like any other league.** Its country settles its season on its own last day,
  its clubs move, and the next season is laid out there and then, on the file's dates.
- **"Your season" is the league's own.** The table, your fixtures, what the board asks and
  judges, and the season's write-up all read the season numbered by the year it is played in
  (`YourSeason`), not the career's. The board's expectations come on **1 January**.
- **The career's year still turns for the world**, but it is no longer a stop: the year is
  written up at the end of 30 June (`FinishSeason`, `YearClosed`) and the next begins on 1 July
  (`TurnTheYear`), as days of the calendar. A calendar-year league of yours goes straight through
  it; a July-to-June board's expectations for the new season are what stop it on 1 July.
- **A promotion moves you at once.** The career goes with your club the day its country settles
  in December, not at the July turn, because its next season starts weeks later.

**The calendar has no end of its own.** The career used to stop twice at the end of every
year — "the season is over" on 30 June and "the season begins" on 1 July — which in a
calendar-year league fell in the middle of your season. Now the one season-end stop is **your
season's**: the day your league settles (May in England, December in Argentina), with its
write-up (`SeasonToReport`, `WithSeasonEnd`). Between jobs, the world's year is the season you
have, and 30 June is its end. `Info().SeasonOver` means your season has ended and the calendar is
on the last day before your next one; `NextSeason()` plays the world on to that next season's
first day.

**31 December is a calendar-year club's 30 June** (`CareerGame.SeasonTurn`). What a club's
season end does — the old retire, contracts that run out are let go, loans come home, the academy
decides on its boys and takes in a new year, thin squads are filled, and the club is given next
season's money with the season gone kept in its books — runs on 30 June for the July-to-June
clubs and on 31 December for the clubs of the calendar-year countries (`ClubsSeasonEnd`). On
1 January their yellow cards are wiped, as everybody else's are on 1 July. A contract signed there
runs to 31 December (`ClubSeasonEnd`), and a loan to a club there ends with its season. Growth
(1 January and 30 June), the free agents nobody signs and the staff market stay the world's.

**The world begins on 1 January** (since 2026-11-25; docs/real-past.md). A career begun today
is in the world's 2026/27, which starts on 1 January 2026:

- **The calendar-year countries** (Brazil, Norway: the 34 files that describe 2026) start their 2026
  season then, with the real 2025 one behind them, and so does everything of theirs: cups, play-offs,
  and every competition that starts after 1 January (the 2026 Libertadores, Concacaf Champions Cup).
- **The July-to-June world** has finished its 2025/26: its real tables, cup winners and
  confederation winners are taken as they are, and nothing of that season is simulated, its
  play-offs included (`Playing` guards them). It plays nothing until its 2026/27 starts in the
  summer, and its 30 June does not run a season end that once (its squads are already 2026/27's).
  The World screen's calendar shows its 2026/27 as still to come, not its 2025/26 as under way
  with nothing in it (`WorldCalendarEndpoints.Competitions`). A national-team tournament is
  shown on its own cycle (`Cycle`, `NationalEdition`): the World Cup written for 2030 is the 2026
  one in 2026, starting at its groups since its real 48 skip the intercontinental play-off.
- **A competition already under way on 1 January** (the 2025/26 Champions League, AFCON 2025) is
  not joined half way (`BeganBeforeTheCareer`): its real winner stands.
- **A tournament whose qualifying was over before 1 July 2026** is played by the teams that really
  qualified: an entry row can name the edition it is for (`edition`), and that edition is filled by
  such rows alone (the 2026 World Cup's 48, the 2027 Asian Cup's 24).

**A career at a calendar-year club** begins on 1 January 2026 with its league's season. **A career
at any other club** begins on 1 July 2026: the world's January to June is played on the way in
(`BeginSeason`, from `WorldBegan`), every competition left at the stage it reaches that day. The
world's year turns on 1 July 2027 either way. The old wait for the next January (`Arrives`,
`ToArrival`, `Arrive`) is only read by careers saved before this change.

### Your matches, wherever they are played

A season written out in stages can send a club into a group **another league owns**: Moldova's
Liga 1 clubs play the Super Liga's relegation group, so those fixtures are filed under the Super
Liga's competition while the club still belongs to Liga 1. Four things follow, and each of them
was once wrong:

- a club's **calendar** is its own matches, whichever competition they are filed under;
- its **competitions** are every league it is playing in, not only the one it belongs to, so that
  group can be opened and its table read;
- the **stages** shown are those of the league being looked at, which is why the screen asks for
  them by id rather than taking your own league's;
- and the world plays **everything but your matches** — not merely everything but your league —
  or a match of yours is simulated before the career stops to ask you for a side.

### Reserve sides and cups

A reserve side enters no cup. Most associations bar them — a club cannot be drawn against itself —
and the few that allow it are not worth the corner cases. It is enforced where the entry lists are
settled, so it holds for every country, every domestic cup, and every play-off bracket, without a
file naming anybody.

That makes a country's real cup field smaller than its divisions add up to, which is what a
qualifying round is for. A round is only played when it has clubs to knock out: Moldova's
thirty-four clubs are thirty-two once the two reserve sides are left out, that is a bracket
already, and the qualifying round written into the file is simply not played.

## Levels split by region

Much of the world plays its lower levels as two or more leagues side by side, one per region:
Belgium's third level is a Flemish league and a Francophone one, England's sixth is North and
South. A rule can name the level rather than one of its leagues — `"to": "bel-3"` for bel-3a and
bel-3b — and the career then has to decide which of them a club joins.

By default it joins whichever has the most room, which keeps the leagues their declared sizes and
is right where the split is arbitrary. Where it is not — a club plays in the Flemish league
because it holds a Flemish licence, not because there was space — the country lists its regions
and each league of the level names its own:

```jsonc
"regions": [
  { "id": "ffa", "name": "Francophone", "clubs": ["RWDM Brussels", "KAS Eupen", "..."] },
  { "id": "vv",  "name": "Flemish",     "clubs": ["Jong KAA Gent", "R Antwerp FC", "..."] }
],
"leagues": [
  { "id": "bel-3a", "region": "ffa", "...": "..." },
  { "id": "bel-3b", "region": "vv",  "...": "..." }
]
```

A club is named by the name the data has for it, and it belongs to its region wherever it is
playing, so the list covers the levels above too — any of their clubs may fall this far. A club
the file names nowhere falls back to the room rule, so only the clubs that need naming need naming.

Where a club goes is then fixed, so such a league cannot be kept the size its file says by
choosing who joins it. **A champion is promoted whatever that does to its league's size**, so the
career keeps the sizes in two other ways, in this order.

First, **which clubs come down**. A league of a split level may drift no more than two clubs from
the size its file gives it, counted on the size it will actually end the season at — the clubs it
has, plus the ones on their way down, less the ones it will send up — and not the size it passes
through in the middle of the season. When the clubs coming down would carry a league past that,
the last of them is spared and the best-placed club of the league that needs one is sent down in
its place, reported as "relegated in place of ...".

A league already at its limit therefore takes no more clubs than it sends up: the clubs going down
become the lowest of each league in turn, one for one, and the level stops moving. Belgium's own
wing rule did this, relegating "the next-highest non-U23 team instead" when the drops fell the
wrong way.

Second, **how many each league sends up**, for a level whose leagues have more than one place. A
place is moved from a league that would be left short of its size to one that would be left over
it, while such a pair is left — so a league that gives two places may give three while another
gives one. A league never gives away its last place, which is what keeps its champion safe, so a
level whose leagues promote one each is left exactly as its file writes it and leans on the first
rule alone.

Neither rule changes how many clubs the level sends up altogether, so the league above is
untouched, and neither does anything at all in a season where the clubs coming down are shared out
evenly. The second applies only where each league of the level has a single plain promotion row,
from the top of its table, to the same league above; anything subtler is left as the file writes it.

A level split this way is also never dealt again (see `keep_sizes`): a club is in its region's
league because of where it is from, and no season changes that.

### One division, or two leagues that share a level

Leagues played side by side are shown as one division: one heading, and a tab for each of them.
Which leagues those are is the file's to say, and the career reads it the way a movement row's
target is read (`LeagueFamilies`):

- the `groups` entry that names them, where the country declares one;
- failing that, ids that are the level's with a letter added — `ita-3a`, `ita-3b`, `ita-3c` are
  the Serie C.

Everything else stays separate. Two leagues at one level are not a division by that alone: the
United States has `usa-1` and `usa-2` at level 1, and MLS and the USL Championship are two
leagues, not one shown in halves.

The division's name is the part its leagues' names share, less the word that is only there to
tell the groups apart (`Group`, `Girone`, `Conference`, …), so "Serie C Girone A" and its two
neighbours are the **Serie C** while "Dutch Derde Divisie A" and "B" are the **Dutch Derde
Divisie** — a division is what that league is called, not how it is split. Where the names share
nothing worth a name, the division goes unnamed and each league keeps its own.

## Reserve sides

A club's lower teams (-2, B, II, U23, "Jong …") are linked to the team directly above them: the
club's **Team above** field, so Rodina-3 → Rodina-2 → Rodina. The rule: a lower team never plays at
the same level as a team of its club above it, or higher, even in a different group of that level.

- **Linking.** "Link reserve sides" on the Database screen finds each unlinked reserve side's team
  above by name in the same nation ("Spartak-2 Moscow" → "Spartak Moscow", "Rodina-3" → "Rodina-2"
  first). Only unambiguous matches are linked, each as an edit that can be undone; the rest are set
  by hand on the club. A link that would make a loop is refused.
- **Checks.** Two teams of one club in the same league turn that league red on the Leagues screen.
  With a structure, the levels count: a reserve side at its upper team's level (in any league of
  it) or above is a problem on the reserve side's league.
- **Between seasons** (`ReserveTeams.Settle`): going from the first team down, each lower team ends
  at least one level below every team above it. A promotion into the upper team's level doesn't
  happen (the place goes to the next club in line), and an upper team relegated onto its lower
  team's level sends the lower team down a level; below the lowest level, it leaves the pyramid.

## Cups

A country's cups are listed under `"cups"`, next to its leagues. Cup ids share one namespace with
the league ids (`eng-fa`, `eng-lc`), so a problem or a qualification rule can name either.

```jsonc
{
  "id": "eng-lc",
  "name": "League Cup",
  "kind": "knockout",                    // or "single_match" for a super cup
  "rounds": [                            // in order; the last is the final
    { "id": "r1", "name": "First round", "date": "2026-08-08", "legs": 1,
      "if_level": "penalties",           // extra_time (then penalties) | penalties | replay
      "venue": "home",                   // home | neutral
      "draw": "regional" },              // open | regional
    { "id": "sf", "name": "Semi-finals", "date": "2027-01-12", "legs": 2, "second_date": "2027-02-02", … }
  ],
  "entries": [                           // who enters where; a club takes the first row that picks it
    { "round": "r3", "league": "eng-1", "selection": "in_continental", "count": 9 },
    { "round": "r2", "league": "eng-1", "selection": "all" },
    { "round": "pr", "league": "eng-4", "selection": "promoted_in", "count": 2 }
  ],
  "verify": [ … ]
}
```

- **Selections:**
  - `all` takes the league's clubs that no earlier row took.
  - `in_continental` takes its clubs in a continental competition. `count` is the number to expect, used only by the preview.
  - `promoted_in` takes the clubs that came up into the league last season.
  - `lowest` takes the lowest-placed clubs that stayed, not counting the relegated.
- **Bracket preview, filled from the top:** working back from a final of 2, each round wants twice the clubs the next round takes from it, so the late rounds stay full (64, 32, 16…). A round with more clubs than that plays only the ties it needs and gives the rest byes; a round with fewer plays fewer ties, or none. A cup's missing lower-level clubs therefore show as byes in the early rounds, never as odd numbers in the late ones. The check requires exactly 2 clubs in the final, and the database's Bracket tab shows the preview round by round.
- **Super cups** (`single_match`) have one round (the match) and two `participants`:
  - `{ "kind": "league_place", "league": "eng-1", "place": 1 }`
  - `{ "kind": "cup_winner", "cup": "eng-fa" }`

  The `fallback` takes the second place when both name the same club (for example the double
  winner), and also covers a career's first season, where nobody has won a cup yet. They are
  played by `CareerGame.SuperCups`: the two clubs are only knowable once last season has been
  written up, so they are settled on the day the match is staged rather than when the season is
  laid out, and written down then as the entries of a two-club cup. The board asks for the trophy
  ([objectives.md](objectives.md)). Before 2026-11-09 none of them was ever played.
- **Partial pyramids:** the data stops at level 4 everywhere except England, which goes down to
  level 6 (lower leagues were deleted on 2026-10-27), but the FA Cup and FA Trophy start lower. Only the rounds where a league in the data enters are listed. The clubs from below aren't
  there, so the early rounds are mostly byes.
- **England's cups** are the FA Cup, League Cup, FA Trophy and Community Shield. The EFL Trophy is
  left out (under `excluded`), because it needs the Premier League and Championship under-21 academy
  teams, which aren't in the data.


## Checking one country

A country on its own plays out of the real game data in about fifteen seconds, where every
league of every country takes minutes. A career started with only that country's structure file
in front of it has only that country's leagues in its world, which is the way to see whether a
file you have just written actually plays:

```
FL26_COUNTRY=223 dotnet test --filter OneCountryTests
```

It copies the database the apps use (it never writes to it), plays the country's season through,
and writes a report beside that database: every league's table, who played each group, every tie
of every knockout with its score, and who changed division and what moved them. It fails when a
league comes back a different size from the one its file gives, which is what a structure file
most often gets wrong.

- `FL26_WORLD` — another database to read.
- `FL26_REPORT` — where to write the report.
- `FL26_SEASONS` — play more than one season, which is how promotion and relegation are seen.

## Reading a country's season

Promotion and relegation are a country's business rather than a division's: a club dropping out
of one division is the club coming up into the next, and reading them one division at a time
hides half of each move. So a country has a screen of its own — the World tab's tree, where
clicking a country opens `/world/country?scope=<slug>`.

Its first tab, **Up & down**, lists the country's divisions in level order and, for each, how its
season ended: who was champion, who went up, who went down and with what reason, and who took the
continental places. A season still being played says so rather than guessing. A season picker
looks back over the ones already finished. Its second tab is the country's competitions, which is
what the World tree used to filter to.

Behind it:

- `CareerGame.CountrySeason(country, season)` — the whole thing. `country` is the code the
  structure files use (`"country": 191`), not the nation's id in our database.
- `GET /api/career/world/country?scope=albania&season=2026` — resolves the slug
  (`WorldCalendar.Slug` of the country's name, the same id every competition carries as its
  `scopeId`) to that code.

It reads each division through `SeasonOutcome`, which is what the Competition screen's own
Outcome panel shows — so a division says exactly the same thing whether it is read alone or with
the rest of its country. The world's moves are worked out once and handed to every division,
because `Moves` computes the whole world and doing that per division would be the same work a
dozen times over.
