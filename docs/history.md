# History: runs, firsts, records, the season looked back on

Built 2026-12-15. Mockups 66–68 on the "Squad and Tactics on a pad" canvas.

Until now the news had no memory. A side could go twenty matches unbeaten, a seventeen-year-old
could score on his debut, a crowd could be the biggest the ground had seen, and nothing said so.
This adds that sense of history, all of it read from what the save already keeps:

| Kept already | Gives |
|---|---|
| `fixture` (every result in the world, never pruned) | runs, record wins and defeats |
| `fixture_goal`, `player_match` | a man scoring in game after game |
| `player_season` (every player, every season, every club) | debuts, first starts, first goals, top scorer, most appearances, most goals in a season |
| `career_attendance` | record crowd, crowds of a season |
| `career_season`, `career_cup_won`, `career_cont_won`, `career_division_move`, `transfer` | the season review |

One small table is new: `match_note`, what a match of yours meant, written the evening it is
played. The totals it is worked out from move on with every match after it, so it cannot be
worked out again later.

## Since the career began

Nothing before the career is known: the real past is earlier league tables and cup winners, and
no player history. So every record is **since the career began**, and every screen says so. A
club's real all-time top scorer is in no file this app reads.

The same goes for debuts. A man at the club when the career began may have played for it a
hundred times, so a first appearance is only called one for a man who cannot have: a signing of
the career's (a transfer or a loan into the club), a made-up boy (`player.generated`), or a real
one of 17 or under on the day the career began (`History.UnplayedBefore`).

## What FL26 matches don't say

For a match played in FL26 the game link reads per-player counts only: goals, penalty goals and
set-piece goals. There is no goal list with minutes, and nothing on how a goal came. So nothing
here is built on a goal's minute ("fastest goal", "late winner") or its kind (headers, crosses).

## Runs (`Sim/History.cs`)

Counted back from a club's latest competitive result; friendlies and a country's matches count
for nothing. Six kinds: unbeaten, winning, winless, losing, clean sheets, no goal.

| Run | A report line from | News at | An end is news from |
|---|---|---|---|
| Unbeaten | 6 | 10, 15, 20… | 10 |
| Winning | 4 | 6, 8, 10… | 6 |
| Winless | 5 | 8, 12, 16… | 8 |
| Losing | 3 | 4, 6, 8… | 4 |
| Clean sheets | 3 | 5, 7, 9… | 5 |
| No goal | 3 | 4, 6, 8… | 4 |

A winning run is an unbeaten one too, so the longer of the two is said, not both. A long good run
of the other side's that you end is said from your side: "You ended Dinamo Tbilisi's 12-match
unbeaten run".

A man who has scored in three games in a row gets a line; five, seven, nine… is news.

## Your match: the notes and the news

`CareerGame.KeepMatchNotes` runs in `AfterYourMatch`, and again when an FL26 result is kept over
the sim's. It writes:

- **run** and **ended**: as above.
- **debut**: "Debut: X", or "X scored on his debut", with the age for a youngster (19 or under).
  News for a youngster or a goal.
- **start**: a youngster's first start.
- **goal**: a first goal for the club, or a first senior goal anywhere. News for a youngster.
- **scoring**: games in a row with a goal.
- **record**: a club record broken (below).

The lines show on the match report under the scoreboard ("What it meant") and on the match card
in the inbox. The ones marked news also go out as one news message (card `history`) under Media.

## Records (`CareerGame.ClubRecords`)

Eight, each since the career began: record win, record defeat, longest unbeaten run, most wins in
a row, record crowd, top scorer, most appearances, most goals in a season. They show on Trophies
as the Club records panel, ◀ ▶ through the clubs you have managed.

A record broken by a match of yours is news, but only once the club has been playing for most of a
season in the career (240 days, `History.RecordsAfterDays`); before that every match would break
something. A run that already is the record is news the day it passes the old one, not every
match after. Passing the leader in goals or appearances is news once the old mark is worth
something (10 goals, 50 appearances).

## Around the world (`CareerGame.WorldNews`)

Two kinds join Around the grounds, under the same "would you have heard of them" bar and the
same four-a-day cap:

- **Runs**: a club's unbeaten run at 15, 20…, winning at 8, 10…, winless at 10, 15…, losing at 6,
  8…; a long good run ending (unbeaten from 15, winning from 8). One line per club per day.
- **Debut goals**: a boy (19 or under) scoring in his first senior match. Everybody's season is in
  `player_season`, so a first appearance anywhere is a total of one.

## The season review (`CareerGame.SeasonReview`)

One popup for the season's end: when your league season is over it opens by itself, in place
of the board's verdict card and the awards card (both stay in the inbox, read). It also opens from
your record on the Manager screen (A on a season; X now opens the club) and from Trophies. Nothing
is kept for it: it is read from the season row, the objectives, the confidence ledger, the
promises and the season's matches, so a season five years back reads as it did the night it ended.

Three pages; ◀ ▶ walk them, A goes on and says "Got it" on the last; LT RT walk your other seasons.

- **The board**: the place against the target, the record, board confidence over the season, the
  board's words, the five rows around you; every objective with its result and your promises
  (kept or broken); what the board asked the season after; on the latest season, your contract
  and the transfer budget.
- **Your season**: the figures over every competitive match (matches, W–D–L, goals, clean
  sheets, players used, crowd), who did what, debuts, runs, best and worst matches, crowds, the
  season's stories and the club records set.
- **The league** (`SeasonReviewLeague`, read on its own as the table's places take a few
  seconds): the final table cut to its marked places and the rows around yours, who came up, the
  country's cups, the league's awards (with Top assists), the team of the season, scorers and
  assists, the league in numbers, and the league records that fell — most and fewest points, most
  goals, fewest conceded, biggest win and most goals by a player, counted from the career's first
  season.

## Not done

- Record transfers, and titles won and clubs relegated around the world as news.
- Head-to-head history.
