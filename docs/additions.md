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
and his position the best clue or CMF as a placeholder, with the file's notes saying which values are
approximate.

`PLAYER` is:

```jsonc
{ "name": "Juan Pérez", "birth_date": "2001-03-14",    // or "2001" when only the year is known
  "nationality": "Spain",                                // the name as in data/nations.csv
  "position": "CB",                                      // GK CB LB RB DMF CMF LMF RMF AMF LWF RWF SS CF
  "other_positions": [ "RB" ], "height": 185, "foot": "Right",
  "sources": [ "https://…" ] }
```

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
- **Ratings:** added players get abilities from `PlayerEstimate`, shaped by their position and set
  so their level is their league's average from rated players, or a default by level. Younger and
  older players come out a little lower. They're marked **Ratings are estimated** and can be edited
  like any other player.
- **Decisions** are stored in the database's `addition` table, so a file can be reviewed a part at a
  time and research can be re-run without bringing rejected items back.
