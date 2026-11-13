# What is kept from a match, and for whom

Status: 2026-11-12. Code: `FootballLifeModing.Engine/CareerGame.MatchDetail.cs`,
`SimDetail` in `FootballLifeModing.Engine/Sim/MatchSim.cs`. Schema 41.
Screen: **Squad → On the ball**.

## The problem

Every match in the world is played by the real engine, and the engine counts a great deal about
every player in it — shots, passes, passes completed, key passes, dribbles, dribbles got away
with, tackles, duels lost, saves. It has to: a rating is made of them. Then it threw all of it
away, keeping only goals, assists, cards, minutes and the rating itself.

Keeping the rest for everybody is not an option, and the numbers say so plainly. Measured on a
real save:

| | |
|---|---|
| `player_match` rows in a half-played season | **799,870** |
| rows one more month of world football writes | **+221,947** |
| what `player_match` and its indexes took | **50.8 MB of a 232.5 MB save** (34.1 MB since schema 42) |
| detail rows your own club produced in that month | **40** |

Nine more columns on 222,000 rows a month would be the largest thing in the file by the second
season, to show numbers nobody will ever open. A career in the Moldovan second division does not
need to know how many dribbles a reserve in Paraguay got away with in March.

## What the world's tier costs, and what it was paying for nothing

Measured on the same save, `player_match` and its indexes came to **50.8 MB of a 232.5 MB file**:

| | |
|---|---|
| the table | 27.9 MB |
| `sqlite_autoindex_player_match_1` | **13.1 MB** |
| `player_match_player` | 9.8 MB |

That middle line was pure waste. The table has a primary key of `(fixture_id, player_id)` and no
use for a rowid, but SQLite gives every table one unless told otherwise — so it kept the rows in a
rowid B-tree and then built a **second** B-tree holding `(fixture_id, player_id)` again just to
find them by. Declaring the table `WITHOUT ROWID` makes the primary key *be* the table.

**Schema 42 rebuilds it.** Nothing is lost — all 799,870 rows, every column:

```
player_match  50.8 MB -> 34.1 MB     (a third off)
the save      232.5 MB -> 213.0 MB
```

The rebuild leaves the old pages free inside the file, so the migration vacuums once afterwards —
about four seconds, the only time it ever runs — and the save actually shrinks on disk rather than
holding the space back.

Three other shapes were measured and rejected or left to the manager:

| | size | what it costs |
|---|---|---|
| as it was | 50.8 MB | — |
| **WITHOUT ROWID** (done) | **34.1 MB** | nothing |
| also dropping `position`, `started`, `injured` | 45.7 MB | the match report's line-up detail, for 10% |
| also keeping only rows that record something *(done)* | **10.3 MB** | see below |
| also keeping only starters elsewhere | 26.8 MB | substitute appearances outside your club |

**70% of the rows record nothing at all** — no goal, no assist, no card, no injury — and **schema
43 stops keeping them**, everywhere except the football you actually read numbers about.

The line is drawn at your **division**, not at your club. Keeping your whole league costs nothing
(10.4 MB against 10.3) because it is sixteen clubs of twelve thousand, and it is what keeps your
league's top scorers, its match reports and your next opponent's season whole.

```
                                        table      rows      the save
as it was                              50.8 MB   799,870     232.5 MB
WITHOUT ROWID                          34.1 MB   799,870     213.0 MB
+ only what happened, outside your league  14.5 MB   310,074     200.4 MB
```

(the last line measured after playing a further month, so it is carrying more football than the
first two). **71,714 of the surviving rows are there because of an assist and nothing else.**

What it costs, for clubs outside your division: a player's appearances become the matches he did
something in, his minutes and average rating with them, and a match report shows the men who did
something rather than the twenty-two who played. Goals, assists and cards are untouched
everywhere — which is what the leaders table, the world news ([world-news.md](world-news.md)) and
an opposition report's danger men are made of.

Where those numbers are no longer whole they are **not shown** rather than shown wrong: an
opposition report on a club from another division leaves out apps and ratings and says why.

## The two tiers

**Across all leagues** — the headline numbers, as before, one row per player per match in
`player_match`: goals, assists, yellows, reds, minutes on and off, and a rating. That is what the
rest of the career reads: top scorers, the squad screen, the danger men in an opposition report
([opposition.md](opposition.md)).

**Your own club** — everything, in `player_match_detail`, written only for the players of the club
you manage and only in matches they played. **40 rows a month against the world's 222,000**, which
is 0.02%, and 8 KB of table against 48 MB.

The tiering is a decision about **storage**, not about the match: `SimDetail` comes out of the
engine for every player in every match, exactly as it always did. What changed is that somebody
keeps it now, where somebody will look at it.

A player who leaves takes his numbers with him (`LeaveClub`). He is not in your squad, so nothing
would show them.

## On the ball

**Squad → On the ball** is the screen, one row a player, ordered by minutes:

```
POS  PLAYER               MIN  SHOTS  /90  PASSES  PASS%  KEY  DRIBBLES  PAST%  TACKLES  DUELS%  SAVES
GK   Maksym Koval        1800      0  0.0      13     69    0         0      0        0       0     11
RB   Yuriy Romaniuk      1767      2  0.1      85     74    0        10     80       41      95      0
LWF  Artur Avahimian     1721     10  0.5      34     53    8         9     33        5      50      0
CF   Vladyslav Kulach    1689     11  0.6      18     72    3         5     40        4      57      0
LWF  Danyil Alefirenko    267      3  1.0      10     60    1         1      0        2      67      0
```

Shots are given per 90 as well as in total, because a total is mostly a statement about who has
been picked: Alefirenko's 1.0 shots per 90 off the bench is a different fact from Kulach's 0.6 in
nineteen hundred minutes.

## What these numbers are, and what they are not

**They are the engine's own counters, from the moves it plays out — not every touch of the ball.**
A full back's 85 passes over twenty matches is the build-up the engine simulated, not his real
pass count, which would be in the thousands. The same goes for saves.

So the **ratios** are the honest part and are what the screen is for: pass accuracy, who comes out
of a duel on top, how often a man gets past his marker. The raw volumes compare players with each
other fairly — they are all counted the same way — but they are not football's own numbers, and
the screen says so under the list rather than letting anybody assume otherwise.

Making them real would mean the engine simulating possession it currently skips, which is a change
to the match engine rather than to what is stored.

## What is not modelled

Keeping the detail for a player you have sold, so you could see what he did for you. Any of it for
the opposition, which would make a far better opposition report. Distance covered, touches,
offsides, clearances, blocks, interceptions — the engine does not count them, so there is nothing
to keep. Per-match detail on one screen: this is the season's totals, and the match report still
shows only goals and cards. And no history across seasons: the table holds whatever is in the
save, but nothing reads last season's back.
