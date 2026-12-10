# How a career takes the world's updates

A save is a copy of the world database taken the day its career began, and the world goes on
being edited after that: structure files changed in the Structures tab, leagues restored, clubs
and real players added, names and kits corrected. None of it used to reach a career that had
begun — or, for the structure files, all of it did, at once, in the middle of whatever was being
played. Now each competition takes the world's updates when it is not being played.

## A career's own structure files

Every career plays from a folder of its own beside its save — `saves/<name>.structures/` — and
never from the general folder (`data/structures`) the database app edits. The folder is made from
the general one the first time the save is played (`World.PlayingDir`), and moves and goes with the
save when it is renamed or deleted (`SaveStore`). It is the same layout as the general folder: a
file per country, a folder per confederation with a file per competition, the calendar and the
FIFA ranking.

Each part of it is taken from the general folder only when it is not being played
(`CareerGame.StructureRefresh`):

| What | Taken from the general folder |
|---|---|
| A country's leagues and its own rules — season dates, phases and splits, play-offs, promotion and relegation, groups, continental places | on the day the country settles its season, just before its next season is laid out (`SettleCountryIfDone`) |
| A domestic cup or super cup | when no edition of it is being played (its last round decided): on the country's settling day, and on the career's turn of the year, 1 July, before the year's cups take their entries |
| A confederation's competition — club cup or national-team tournament | when its edition is won and no other edition of it is being played (once the day's matches are over), and on the turn of the year |
| A confederation's own file — its rankings, the order of its competitions | on the turn of the year; a competition it no longer lists is kept while it is being played |
| A country or confederation the career has never had; the calendar and the FIFA ranking | on the turn of the year |

And any cup or confederation competition that has **not started** takes the general folder's
version the day after the folder changes (`RefreshUpcoming`), not only on the turn of the year.
Started means something of its edition has been drawn or played: a World Cup whose qualifiers have
sent teams to its play-off and groups, but which has drawn nothing yet, has not started, and nor
has a domestic cup with its entries in but no tie drawn. A new version without the stage or round
those waiting teams were sent to is not taken until the edition is over. A country's leagues and a
confederation's own file still wait for the moments in the table.

So an edit made today never changes a season or an edition already under way. A league's split
changed from 6+10 to 8+8 in the middle of a season splits 6+10 that season and 8+8 from the next.

A career run with no general folder — the tests, a game handed a folder of its own — plays its
folder as it is.

## The world database's new rows

At the same moments the career takes from the world database what it does not have yet
(`CareerGame.WorldSync`):

- **A country settling its season** takes its new leagues, its new clubs — into their league,
  unless that league is already as big as its structure says, which the career's promotion and
  relegation now decide — and its new players, and the names, short names, towns and kits of the
  clubs it has, and its own name and code.
- **The turn of the year** brings the countries the career has never had, with their leagues,
  clubs and players, which the year's start then lays out like any league without a season; and
  the world's new free agents.

Nothing the career has played is touched: a player it already has keeps his club, age, level and
contract. A row is recognised by where it came from (`source_link`), a nation by its country
number, never by its id — a career makes players and clubs of its own, so the world's next new id
may already be taken in the save. A new row keeps the world's id where the save has not used it,
so its badge, kept by id, is its own. Only the columns both databases have are copied, so a world
a schema version behind or ahead of the save still works.
