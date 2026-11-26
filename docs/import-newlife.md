# Importing the NewLife database

Status: draft, 2026-10-26. Source: `NewLife-1.5b7/` (NewLife Database 1.5b7, made from real-world
2026/27 squads, with ratings converted from FM data to FL26's own scale). Companion to
[data-model.md](data-model.md).

## What's in it

Seven parts, one per continent plus free agents. Every part has the same three files: `clubs.csv`,
`players.csv` and `newlife.json`. Europe also has `crests/*.png` (38) and `logos/*.png` (league logos).
In the repo, only Europe is unpacked. The other parts are zips, packed with a newer zip method
that macOS's old `unzip` can't open; `tar -xf` (bsdtar), .NET's `ZipFile` and Python can.

| Part | Clubs | Players |
|---|---:|---:|
| Europe | 7,751 | 135,907 |
| South America | 1,910 | 29,937 |
| Africa | 1,319 | 22,824 |
| Asia | 1,229 | 28,278 |
| North America | 685 | 10,514 |
| Oceania | 42 | 573 |
| Free agents | 0 | 262,484 |
| **Total** | **12,936** | **490,517** (228,033 at clubs) |

- Ids are unique across all parts, for both clubs and players, so the parts can be imported in any order and re-imported one by one.
- Every player's `club_id` points to a club in the files. Free agents have an empty `club_id`.

### `clubs.csv`

| Column | Meaning | Maps to |
|---|---|---|
| `newlife_id` | the club's id | `SourceLink(newlife, id)` |
| `in_game` | 1 if FL26 has the club | not imported: the game only sees two placeholder teams |
| `name` | club name | `Club.Name` (the short name is derived) |
| `country` | FL26 `Country.bin` id (e.g. 204 England, 210 Germany, 236 Spain) | `Club.NationId` via the nation table |
| `league` | league **name** only, e.g. "Premier League" | `Competition`, matched by (country, name) |
| `home_kit`, `away_kit` | `<pattern> #c1 #c2 #c3` (e.g. `plain #cd1018 #cd1018 #080808`) | `Club.Kits` (colours for the UI; generic kits in FL26 use them later) |
| `game_id` | FL26's team id, filled for 10 clubs only | not imported |

### `players.csv` (102 columns)

It's **already in FL26's own field set and scale**, so no conversion profile is needed:

| Column(s) | Maps to |
|---|---|
| `newlife_id` | `SourceLink(newlife, id)` |
| `game_id` (21,917 players) | not imported: FL26's player id, not needed (see "Mapping to the game" in data-model.md) |
| `name` | `Player.Names.Full`. There's only one name; shirt and short names are derived |
| `birth_date`, `Age` | `BirthDate`; `Age` is only cross-checked |
| `club_id` | the player's club and a derived contract; empty = free agent |
| `Registered Position`, `GK` … `CF` (0–2) | `RegisteredPosition`, `PositionRatings[13]` |
| `Height (cm)`, `Weight (kg)`, `Nationality`, `Stronger Foot`, `Weak Foot Usage/Accuracy`, `Form`, `Injury Resistance`, `Playing Style` | the same fields |
| the 20 outfield + 5 GK abilities (40–99) | `Abilities` |
| the 48 skill columns (0/1) | `Skills` |

It isn't in the data, so it's **derived** (data-model principle 7): potential, personality, contract
end, wage, value, the club's reputation and finances, stadium capacity, managers, and every
competition's format and dates.

## Findings that need decisions

1. **Squads are often too small to play.** The median club has 12 players, and **7,039 of 12,936 clubs
   have fewer than 16**. Most of them are lower-league clubs, where the source only knows a few
   players. A matchday needs at least 11 + a few subs, and a season needs ~20.
2. **Big clubs include their youth and B teams.** 598 clubs have more than 50 players (San Lorenzo
   111, Boca 104, Sassuolo 98). There's no column that says first team or youth team.
3. **The league structure isn't in the data.** There's only a league name per club: no division
   level, no promotion or relegation, no format, no dates.
   - Some "leagues" are buckets of many real leagues: Argentine Torneo Federal C (672 clubs),
     French Regional Divisions (422), Argentine Torneo Regional Federal Amateur (283), Spanish
     Regional Division (68). There are 25 "leagues" with more than 24 clubs.
   - 429 leagues have fewer than 8 clubs: only part of the real league is in the data.
   - 23 clubs have no league at all, e.g. several Italian clubs (Acireale, Chieti, Sora), and
     San Marino's club, which plays in Italy.
   - In total there are 1,136 (country, league) pairs in 163 countries.
4. **Free agents: 262,484 players**, more than all club players together.
5. **Approximate birth dates:** 4,030 players were born on 1 January and 3,180 on 31 August, which
   means only the year was known. 555 players' `Age` doesn't match their birth date.
6. **Small gaps:** 84 players have no nationality. 4 club names appear twice in one country
   (e.g. "C.D. Castro" in Spain, "YT").
7. **Nations:** countries are FL26 `Country.bin` ids with no names in the files. The app needs a
   nation table (id → name, code, confederation), built once from the game's `Country.bin`, which
   `Core` already reads, plus confederations.
8. **Possibly wrong players:** you'll ask for a web check later. The importer only marks rows as
   "to verify" and doesn't fix them.

## Decisions (2026-10-26)

1. **Small squads stay as they are.** The importer doesn't add players to any club. A club that's
   too small to play is flagged, and so is any league holding it, once that league gets a structure.
   It can still be fixed by hand in the database. Since then the career answers this at its own end: `CareerGame.FillThinSquads`
brings youth through at every club under `MinSquad` (20) when a career starts, so a thin squad in
the source no longer means a club that cannot field a side.
2. **Big squads:** not decided yet. Until then, every player stays at his club exactly as the source has him.
3. **Free agents:** all 262,484 are imported into the database as free agents, and nothing more.
   Hiding them from lists or the market is a UI filter, not an import rule.
4. **League structure is built one league at a time.** It's specific to each country and each
   league, so there's no generic default. The importer creates one competition per (country,
   league name) with `Structure = missing`. Structures are then defined one by one: level, size,
   format (including conferences, zones and groups), promotion/relegation and play-offs, cup and
   continental qualification, and dates. A competition only enters the season calendar once its
   structure is complete. The career can start with only the leagues that are done. Every other
   club exists and can be scouted and bought, but doesn't play league matches.
5. **Bucket leagues** (one name in the data covering several real competitions or groups, see
   below) are handled by that same per-league work: when a structure is defined, a bucket can be
   split into the real leagues or groups it stands for, and each club assigned to one.

### Bucket leagues: what they are

In the data a club has only a league *name*. Some names cover many real competitions at once:

| Name in the data | Clubs | What it really is |
|---|---:|---|
| French Regional Divisions | 422 | France's regional leagues (Régional 1, 2, 3 in each of 13 regions), dozens of separate leagues |
| Argentine Torneo Federal C | 672 | a nationwide amateur tournament played in many regional zones |
| Spanish Regional Division | 68 | Spain's regional leagues below the national levels |
| Greek Amateur Lower Division - Athens | 38 | the lower levels of the Athens regional FA |

Others with many clubs are real single competitions **split into groups or conferences**, so
they're one competition with a group format, not a bucket. For example: Major League Soccer
(30, two conferences), Argentine Second Division (36, two zones), Brazilian National Fourth
Division (63, groups).

The data can't tell these two kinds apart, and it doesn't say which club belongs to which
region or group. That has to come from you or a web lookup when that league's structure is built.

### Country names: `data/nations.csv`

The source has only FL26 country ids, so `data/nations.csv` names them, one row per id that
appears in the data. Each row has the name, FIFA code, confederation, a `confidence` and the
evidence: the player count, the biggest league and the best three players of that nationality.
The names were worked out from that evidence and from the ids running alphabetically within
each confederation (e.g. 144 → Messi, Álvarez, Di María → Argentina).

- **Confidence:** 184 ids are `high`, 20 are `medium` (small nations placed by their players
  and their place in the order), and 7 are `low` (Caribbean and Pacific islands with little
  evidence). One, id 250, has a single player and is left unnamed.
- **Used by:** the importer reads the file. On an existing database, Database → Nation names →
  Apply writes it as logged edits (origin "nations file"), so each rename can be undone.
- **Precedence:** a Country.bin from the game still wins over the file for names.

### Other handling

- **Birth dates:** the date is kept as given, with `BirthDateIsApprox` set for the 1 January and
  31 August clusters. These players get their birthday events, but don't show an exact date.
  The `Age` mismatches are listed in the review.
- **Kits and crests:** kit colours are stored per club, and the 38 crests and league logos are
  imported as images.
- **Game ids:** not imported. FL26 only ever sees two placeholder teams, whose squads are
  replaced before each match, so nothing in the database is matched to the game's own clubs or players.
