# News and stories

Everything the career tells you as news comes from something that happened in it. Nothing is
invented to fill a page. It is shown in one popup, the paper, and on screens that already exist;
there is no new tab. The plan and its decisions are in [news-and-stories-plan.md](news-and-stories-plan.md);
the awards of a league are in [awards.md](awards.md); the supporters in [fans.md](fans.md).

## Where it is kept

The inbox is wiped when you change jobs, so the paper keeps its own tables:

| Table | What |
|---|---|
| `career_news_item` | one line of news, written the day it happened: kind, section (club / world), weight, headline, text, the clubs, player and match it is about, yours, breaking |
| `career_edition` | an edition of the paper: its date, kind (weekly / midweek), the days it covers, its lead and its parts as JSON |
| `career_game_week` | the game of the week for each Monday, what was at stake, and which matches it beat |
| `career_story` | a storyline, from the day it opened to its ending |
| `career_rumour` | a rumour: player, his club, the club linked, the source (bid / wants) |
| `career_saga` | a saga: one player's run of rumours, its state, its ending and the inbox card it updates |
| `career_diary` | a month of the diary, as JSON |
| `career_retiring` | a man who announced in spring that he stops at the season's end, and whether he had his send-off |
| `career_world_award` | the Ballon d'Or, Keeper of the year and Manager of the year: place, name, club, score, why, the parts |

`career_conversation` gains `claim`, `pledge_id` and `quoted` (the words a stand-by question
quotes back); `career_pledge` gains `stakes` (a pledge you stood by counts for more).

## The paper (CareerGame.Paper)

- **Items.** A record fee (a world record over €20m, a country record over €500k in your
  country or €10m elsewhere), your own man sold, a veteran going home to the club he started at,
  a big club sacking its manager, the tables settled at a season's end, the day's top three world
  stories, storylines, send-offs and the jeers for a man who went to the rival.
- **Breaking news** stops the day as a red-chipped alert: a world-record fee, a record fee in your
  country, a famous club sacking its manager, another club winning your league, the Ballon d'Or
  night. Record fees count from a year into the career, when there is a past to beat. Your own
  sales lead the paper but never stop the day: you made them.
- **The weekly edition** comes out every Monday that has something to print. The lead is your
  heaviest match of the week; with none, the biggest story, your country's first. Under it come
  the world (breaking first, then by weight), the game of the week, rumours, storylines, "What he
  said" (your printed words of the week) and the week's awards. A quiet week has no edition.
- **A midweek edition** comes on Thursday when cup or continental nights were played.
- Each edition arrives as one inbox card that opens the popup. LB / RB walk the editions; the
  archive keeps them all, across jobs.
- **Home** shows the latest edition's headlines as the first line of "Your desk today".

## The game of the week

Each Monday, every match of the coming week in your country is weighed by what is at stake:

| Stake | Weight |
|---|---|
| a title race (top two within reach late in the season) | 45 |
| the derby | 30 |
| a late cup round (quarter-final on) | 30 |
| top of the table | 28 |
| the drop | 25 |
| a European place | 20 |
| a giant-killing in the making | 15 |

The heaviest is the game of the week; when nothing at home is at stake, the leagues you would
have heard of fill in. Fixtures tags it, and its panel says why it was picked and which matches it
beat.

## The press (CareerGame.Press)

- **After a match**, the press asks only when the match gave them something: a defeat, a win
  over a stronger side, a red card, a match note that made the news, or the game of the week. The
  question shows on the match report. Every such question can be met with **No comment**, which
  the paper prints as "… declines to comment".
- **Do you stand by it?** On a Monday, a pledge you made in public is quoted back when it looks
  shaky: a finishing place you are four or more places off with a third of the season left, or a
  player you said you would keep who has a bid or a saga. Your words come first, then the
  question. Standing by it raises the stakes (×1.5 when it is judged); backing down withdraws it
  and costs half of what breaking it would have, now; blaming others is its own answer.
- Every answer has its own printed line, which is what the paper and the diary quote.

## Storylines and the season's end (CareerGame.Stories)

Opened on Mondays and closed by what happens:

- **race**: a title race between two clubs late in the season;
- **wonderkid**: a man of 19 or younger with eight or more games at 7.0 on average;
- **hotseat**: you, or a big club's manager, with the board losing patience;
- **return**: you against a club you managed, or one of your men against his old club;
- **revenge**: a club that put you out of a cup or beat you by four, inside the year;
- **finalday**: a title settled on the last day;
- **escape**: a club that stayed up from the bottom late on;
- **retiring**: the veterans who stop.

The season review shows "The season's stories" and "At the season's end", and the league's
Manager of the season.

**Spring retirements.** On 1 April, men whose retirement is already certain (they would retire at
next year's age) announce it. An announced man can't be renewed, listed or shelved, and retires at
the season's end. At his last home match the ground gives him a send-off: a match note, a news
item and a lift to his morale.

**A favourite sold to the rival comes back.** When a man whose sale to the derby rival angered
the crowd plays at your ground for them, he is jeered: a match note, a news item, and his morale
pays (Fans.JeeredOnReturn). The crowd's own mood was already spent the day he was sold.

## Rumours and sagas (CareerGame.Rumours)

- Rumours come only from real things: a bid that has been made, or a club known to want the
  player (a suitor). The world market decides and signs on the same day, so it can't yet say whom
  a club would sign before it does; "the talk" is not built.
- Three or more rumours about one man inside 21 days make a **saga**: one inbox card, updated in
  place, with its steps, its source and its state (open, hot with two clubs, over). It closes when
  he moves or the window shuts.
- His profile shows "In the papers": the saga or the last two months' talk.

## The diary (CareerGame.Diary)

Written on the 1st for the month before, and kept across jobs: the results, who came and went,
the supporters and the board (in words, with why), what you said and what was judged, the awards
and the stories. It arrives as a quiet inbox card; Manager → Your record lists the season's months,
and each opens its page. LB / RB walk the months.

## The Ballon d'Or, Keeper of the year, Manager of the year (Sim/BallonDor)

A rating alone does not win it. A season is scored in nine parts, each 0 to 1:

| Part | Weight | What |
|---|---|---|
| Club trophies | .18 | the league, the cups, a continental trophy, weighted upwards |
| Form | .17 | his average rating where it is kept, else his level |
| Output | .15 | goals and goals made against what his line is expected to give |
| League | .12 | how strong his league is |
| His country | .10 | his country's summer: a trophy, how far, his goals |
| Continental run | .09 | knockout rounds his club played in its continent |
| Honours at home | .08 | player of the season, top scorer, team of the season, months |
| Minutes | .07 | how much of the season he played |
| Profile | .04 | who he already was: his level and his club's standing |

- The sum is then scaled by **the stage**, 0.25 to 1: the biggest of how strong his league is, how
  far his club went in its continent and his country's summer. A great season in a weak league
  barely reaches the voters; a long continental run or a summer with his country can carry a man
  from one.
- The candidates are men with twelve games or more and a level of 76 or 18 goals.
- **Keeper of the year** uses the same parts, with goals let in instead of output.
- **Manager of the year** is each league's Manager of the season, his score weighted by the
  league's strength, plus a continental trophy, plus the manager of a country that won its summer.
- The shortlists (30 / 10 / 10) come out on **20 September**, in no order; the day stops for it
  only when one of yours is on it. The winners are named on
  **1 December** as breaking news, each with why, from the parts that counted most for him.
- There is no Young Ballon d'Or.

## Supporters and signings

A signing's inbox card now shows the player, the fee and what the supporters made of it, in words
([fans.md](fans.md) has the rule).

## Not built

- **The talk**: rumours from what the world market means to do, before a bid exists.
- **Goal of the season** and journalists of varying reliability were dropped.
