# Awards

What each league hands out, when, and how it is decided. The season's own awards (player, young
player, top scorer, top assists, team of the season) are older and live in `Engine/CareerGame.Awards.cs`; this
page covers those added in December 2026 (`Engine/CareerGame.LeagueAwards.cs`,
`Engine/Sim/SeasonManagers.cs`). The plan they came from is item 10 of
[news-and-stories-plan.md](news-and-stories-plan.md); the screens are artboards 69–72 of the Design
canvas.

## Which leagues have awards

- **Your league:** all of them.
- **Leagues you would have heard of:** player of the month and manager of the season. These are
  the top division of every country whose clubs stand **72 or more on average** (a club's standing
  is its strength on a 0–100 scale, `CareerGame.Standing`), and the top division of the country you
  manage in.
  - On a real save, 72 takes in 22 leagues, from the Premier League down to Greece's and Norway's.
    The list is read again as the clubs' strength changes each season: a season later on the same
    save it was 26, with Croatia, Chile, Colombia and Uruguay in.
  - The leagues are ordered strongest first, in the month's message as on its card.
  - The first rule tried, the league's best club standing 62 or more, took in 200, second divisions
    among them.

There is no manager of the month (decided 2026-12-16): a month says too little about a manager.

## Team of the week

**Your league only.** On the day the last match of a round is played:

- the best of each line of a 4-3-3 by **match rating**;
- only men who played at least an hour of it;
- the line is the one he played that day;
- a tie is settled by goals plus assists.

**Kept:** as `career_award` rows named "Team of the week: N", each with value "CF 7.85" (position
and rating).

**Told:** one short message after the round, saying how many of yours are in it. It is unread only
when one of yours is. Rounds that ended before the career reached them (a league already under way
when you start) are kept but not told.

## Player of the month

**When:** the 1st of each month, for the month before.

**Your league:** as before, from `player_match`. The best average rating among the men who played
at least three-quarters of their club's league matches in the month.

**The other leagues:** the same rule. Those leagues keep no rating for most appearances
([match-detail.md](match-detail.md)), so the month is read from the players' season totals:

- `player_season` now, less a copy of it taken on the 1st before (`career_month_mark`);
- a league seen for the first time has nothing to take away, so it names nobody until the month
  after;
- the totals include cup matches, so a cup tie in the month counts towards it too.

**1 July:** the day the world's year turns used to skip the 1st-of-month work, so June's player of
the month was never named. It is now named before the year turns. Otherwise the leagues abroad
would read June and July together on 1 August. A month already named is not named again.

**Kept:** each award keeps its month beside the rating, as "7.94 5 4 1" (rating, appearances, goals,
assists). An award from before that keeps only the rating is read with the player's season instead.

**Told:** one message a month, not one per league. It holds:

- your league's player of the month;
- the places your men took in the month's teams of the week;
- a table of the players of the month around the world.

## Manager of the season

**When:** judged the day a league's season ends, from its final table (`RecordLeaguesFinishedOn` →
`JudgeSeasonManagers`), before your own season's awards are told.

**How it is judged:** not by points over expectation, which would hand it to the luckiest run of
draws. A season is judged by **the lines of the table it crossed** from where the club was expected
to finish, then by what it won.

- **Expected place:** the rank of the clubs' strength stored at the start of the career's year
  (`career_league_final.expected`). For a calendar-year league that falls mid-season.
- **The bands, read from the table's own place marks:**
  - the drop: relegation, or a play-off down;
  - the middle;
  - the places that lead somewhere: continental places, promotion, a play-off up;
  - the title.
- **The scoring** (`SeasonManagers`), a first proposal to tune against real seasons:

  | | Points |
  |---|---|
  | Into the middle (survival) | +3 |
  | Into the places above it | +4 |
  | Into the title | +6 |
  | Each place gained, or lost, against expected | ±0.4 |
  | The title | +2 |
  | Each cup won | +3 |
  | A continental trophy | +5 |

- **Who cannot win it:** a side that went down, or one that finished a band below where it was
  expected.
- **The shortlist:** the best three, each with the case for him in words, such as "Expected to go
  down (9th of 10), finished 5th and safe." The champion is always on it, but wins only on its
  score, so an underdog that crossed two lines beats a favourite that kept the title.

**Who it is given to:** you, when it was your club, or the club's manager at the season's end
(`career_manager`).

**Kept:** in `career_manager_award`, with the name as it was then.

**Shown:**

- a fourth card beside the season's three on the Awards tab, with the shortlist under it;
- your league's winner is also in the season's awards message.

## Where they show

The Awards tab under **World → a country → the league**. It used to show only for your own
division; it now shows for every league that has awards, which makes it the league picker. On that
tab:

- **Manager of the season:** a card beside the season's three, with the shortlist under it.
- **Team of the week:** a round at a time (◀ ▶), with who has been in it most.
- **Player of the month:** a table of the months with rating, appearances, goals and assists. Your
  own men are picked out in gold.

API: `/awards?competition=`, `/awards/leagues`, `/awards/managers?competition=`.

## Not yet

- **Not built yet:**
  - Manager of the year, the Ballon d'Or and Keeper of the year (build step 9);
  - the managers' awards on a manager's profile.
- **Not possible yet:** match-by-match detail of a player of the month abroad (mockup 70's right
  panel). Those leagues keep no per-match ratings.
- **Left out:**
  - a continental run past the club's seeding, in the manager's case;
  - your own expected place read at the season's real start for calendar-year leagues.

## On manager profiles

A manager's profile lists his awards, newest first: every Manager of the season he won, with the
league, and Manager of the year once the night has named him (a shortlist is not an award). Your
own show on Career → Your record: a count over the record, and the season in focus lists what it
won you. Another man's show under "Known for" on his profile (CareerGame.ManagerHonours).

