# Additions: clubs and players found on the web

Status: 2026-10-26. NewLife lacks many clubs of real leagues, and many of its clubs have only a
few players. Additions fill those gaps from web research, without touching anything until you
accept them.

## Scope

- UEFA and CONMEBOL countries: the top **3** levels of the pyramid.
- Every other confederation: the top **2** levels.
- Leagues the database already has get their missing clubs added. A league it doesn't have yet is
  marked `"new": true` and is created with the first of its clubs that is accepted (Moldova's Liga 2).

## Files

One JSON file per country in `data/additions/` (`<country>.json`, snake_case keys):

```jsonc
{
  "country": 236,                        // the country's number (as in data/nations.csv)
  "name": "Spain",
  "researched": "2026-10-26",
  "notes": [ "anything the research couldn't settle" ],
  "leagues": [
    {
      "league": "Spanish Federation Second Group 5",   // the league's name in the database, exactly
      "level": 4,
      "real_clubs": 18,
      "sources": [ "https://…" ],
      "missing_clubs": [                                // real clubs of the league the database lacks
        {
          "name": "CD Example", "short_name": "Example",
          "home_kit": "plain #ff0000 #ffffff #ffffff",   // optional: shirt, shorts, socks
          "sources": [ "https://…" ],
          "players": [ PLAYER, … ]                       // its current squad
        }
      ],
      "squad_additions": [                              // players missing from clubs the database has
        { "club": "Real Example CF", "sources": [ … ], "players": [ PLAYER, … ] }
      ],
      "new": false,                                     // true: the league isn't in the database yet
      "moved_clubs": [                                  // clubs the database has in another league (or none)
        { "club": "CF Example B", "sources": [ "https://…" ] }   // that really play this one
      ]
    }
  ]
}
```

Squads list only real people who play for the club. A confirmed player whose exact birth date or
position isn't published still goes in: his birth date is an approximate year (stored as approximate)
and his position the best clue, with the file's notes saying which values are approximate. A player
whose source gives only his group (defender, midfielder, forward: Concacaf's rosters,
national-football-teams.com, a match report) is written `"DF"`, `"MF"` or `"FW"`, never a guessed
CB, CMF or CF.

`PLAYER` is:

```jsonc
{ "name": "Juan Pérez", "birth_date": "2001-03-14",    // or "2001" when only the year is known
  "nationality": "Spain",                                // the name as in data/nations.csv
  "position": "CB",                                      // GK CB LB RB DMF CMF LMF RMF AMF LWF RWF SS CF, or DF MF FW
  "other_positions": [ "RB" ], "height": 185, "foot": "Right",
  "sources": [ "https://…" ] }
```

### A country without a league of its own

Some nations have no league in the database and, in the game file, no players either: Bonaire,
French Guiana, Guadeloupe, Martinique, Saint-Martin and Sint Maarten, which CONCACAF counts but
FIFA doesn't. They're brought in by their players alone. Each has a row in `data/nations.csv`
(an id from 901 up, clear of the game's own country numbers), and its file lists its national-team
players under `"players"` instead of leagues:

```jsonc
{
  "country": 904, "name": "Martinique", "researched": "2026-11-25", "notes": [ … ], "leagues": [],
  "free_agent_level": 60,                       // the level of those without a club (default 57)
  "players": [
    { "name": "Kenny Lala", "birth_date": "1991-10-03", "nationality": "Martinique", "position": "RB",
      "club": "Brest", "sources": [ … ] },      // a club of the database, of any country
    { "name": "Daniel Hérelle", "birth_date": "1988-10-17", "nationality": "Martinique", "position": "CMF",
      "sources": [ … ] }                        // no club: local football the database doesn't have
  ]
}
```

- A player the database lacks is added to the club he names (at its league's level) or as a free agent.
- A player it has (same name and birth date) keeps the record: picking him gives it this nationality and
  the club the file names, a logged edit.
- The nation itself is created from `data/nations.csv` with the first player accepted. Any file's
  player may have a nationality that is only in `data/nations.csv`.
- The Additions screen shows them as one more league, "Players of the country", a squad a club.

## What happens on review

- The **Additions** screen lists each country's file. Each club is marked pending, already in the
  database, rejected, added, or invalid (with the reason).
- **Accepting a club** adds it to its league with its whole squad. **Accepting a club move** moves a club
  the database already has into the league (a logged edit, so it can be undone on the Changes screen). **Accepting a player** adds him
  to the club the database already has. A snapshot of the database is taken first.
- **Players the database already has** (same name and birth date) aren't added again. When the
  database has them at another club or as free agents (a reserve side's players listed under the
  first team, a promoted club's players still at their old club), the screen says where, and
  picking them moves them to the club once it's in the database. A move is an ordinary logged
  edit, so it shows on the Changes screen and can be undone there.
- **Group-only positions** (`DF`, `MF`, `FW`) are spread across the club's squad when it comes in
  (`PositionSpread`). The positions a squad of about 25 needs (four centre-backs, two of each
  full-back, three central, two defensive and two attacking midfielders, one of each wide midfielder,
  three centre-forwards and two of each winger), less those its sourced players already fill, go first.
  A known foot sends a player to his side, and a known height of 184 or more to the centre. Each also
  gets the positions next to his main one as second-best (a spread left-back can play CB and LMF). The
  same squad always gets the same positions. Players accepted before this rule, when a file still wrote
  CB, CMF or CF for a group, are spread the same way once their file says DF, MF or FW. This happens
  when the Additions screen loads, once per player, unless his position has been edited since.
- **Ratings:** added players get abilities from `PlayerEstimate`, shaped by their position and set
  so their level is their league's average from rated players, or a default by level. Younger and
  older players come out a little lower. They're marked **Ratings are estimated** and can be edited
  like any other player.
- **Decisions** are stored in the database's `addition` table, so a file can be reviewed a part at a
  time and research can be re-run without bringing rejected items back.
