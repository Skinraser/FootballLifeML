# News and stories: a plan

Status: built 2026-12-16, except "the talk" (rumours from the market's intent); what was built is in
[news-and-stories.md](news-and-stories.md). Planned 2026-12-15. It covers the "News and story" gaps in
[gaffer-comparison.md](gaffer-comparison.md) and two items from its fans list: supporters reacting to
signings, and more anger when a favourite is sold to a rival.

Read alongside [world-news.md](world-news.md), [conversations.md](conversations.md) (which replaced
[press.md](press.md)), [history.md](history.md) and [fans.md](fans.md).

## Where things stand

| What | Today | Code |
|---|---|---|
| World news | Up to four lines a day ("Around the grounds"): upsets, thrashings, hauls, runs, debut goals | `Engine/CareerGame.WorldNews.cs:32-66`, `Engine/Sim/WorldNews.cs` |
| Your match's meaning | `match_note` lines on the report; the ones that are news become one `history` message | `Engine/CareerGame.History.cs:82,334`, `UI/pages/match-report.ts:71` |
| Other news | Separate `Send(d, "news", …)` calls: transfers, draws, promotion and relegation, retirements, manager moves, free departures | `Market.cs:128`, `Draws.cs:273`, `Movement.cs:522`, `People.cs:476`, `WorldGrowth.cs:208`, `ManagerViews.cs:415` |
| Where it shows | The Inbox **Media** folder (`news`, `match`, `award`), the World page's last six news subjects, and the alerts dialog when a day stops | `UI/pages/inbox.ts:20-26`, `UI/pages/world.ts:408,1441`, `UI/shared/alerts-dialog.ts` |
| Press | At most one question a week, picked from that week's events; answers are fixed choices; the printed line is kept | `ConversationTopics.cs:20-128`, `career_conversation.printed` (`Data/SchemaSql.cs:855`) |
| Awards | Player of the Month (your league only), and at season end Player and Young Player of the Season, Top Scorer, Team of the Season | `Awards.cs:33-66,69-120`, `career_award` (`SchemaSql.cs:306`), `UI/shared/award-board.ts` |
| Season review | A popup read from the season row and the season's matches | `SeasonReview.cs`, `UI/shared/season-review-dialog.ts` |
| Favourites sold | Lose goodwill on the day they go, reduced if he asked to leave, if he is old or if the fee is high | `FanPlayers.cs:85-123`, `Sim/Fans.cs:301-317` |

Three facts from the code shape this plan:

1. **The inbox is wiped when you change jobs** (`YourSeason.cs:311`, `DELETE FROM message WHERE date < @day`).
   Anything meant to be kept, such as an archive of editions or a diary, needs
   its own table. It cannot live in `message`.
2. **The world market has no looking stage.** An AI club decides and signs on the same day
   (`CareerGame.WorldMarket.cs`, around `Needs` at :600). A rumour that later comes true needs to know
   what a club *would* do before it does it. See item 2.
3. **FL26 matches give no goal minutes and no goal types** ([history.md](history.md), "What FL26
   matches don't say"). Anything that depends on a goal's minute or kind can't be judged fairly. That
   rules out a goal of the season (dropped, 2026-12-16).

## One place for it: "The paper", a popup, not a tab

**A newspaper screen is worth it only as a popup.** Keep features small: a
popup plus existing screens, no new tab. The paper does not invent any news. It is the week's real
messages, ranked and laid out, plus the few new stories below. Without it, the new stories would
pile up as more inbox lines. With it they get a front page.

- **Edition.** One a week, on **Monday** (the day the fans' table move is logged), covering the seven
  days before. A short **midweek edition** comes out only when a European or cup night gave it
  something to say. That is at most two a week.
- **Front page.** One lead story, chosen by weight from the week's stories, with your club's stories
  ranked first in the same way your country goes first in world news (`WorldNews.cs:51-54`). Beside
  it: the game of the week (item 3), the rumour column (item 2), the storylines (item 7), "What he
  said" (item 5), and the awards of the week (item 10).
- **Breaking news.** A story big enough to stop the day uses the stop that already exists
  (`Importance.Stop` and the alerts dialog). It carries a **Breaking** chip and goes into the next
  edition. Breaking means: your player sold or in a saga that has just ended, a record fee in your
  country, a big club sacking its manager, a title or relegation settled, the Ballon d'Or.
- **Ticker.** One line of the latest edition's headlines on Home's "Your desk today" panel
  (`UI/pages/home.ts:168`), and in place of the World page's six subjects (`world.ts:408`). The line
  scrolls only on focus. There is no moving marquee on a pad screen.
- **Archive.** LB / RB in the popup walks back through editions, the way LT / RT walks seasons in the
  season review. Editions are kept in their own table, so they survive a change of job.
- **Opened from:** the edition's inbox card under Media, the ticker, and the season review ("the
  paper that week").

Data: `career_edition (id, date, club_id, kind 'weekly'|'midweek'|'breaking', lead TEXT, items JSON)`.
The items are kept already written, because the facts they came from change (a run grows, a table
moves). This is the same reason `match_note` exists.

Code: a new `Engine/CareerGame.Paper.cs` that collects the week. Its sources are the week's `news`,
`award` and `history` messages, `career_story`, `career_rumour` and `career_conversation.printed`.
UI: `UI/shared/paper-dialog.ts`, plus the card kind `edition` in `shared/message-card.ts`.

---

## 1. Newspaper

Covered above. The world news that is missing today also becomes stories here, because the career
already knows these things ([world-news.md](world-news.md), "What is not modelled"):

| Story | Trigger | Data |
|---|---|---|
| Title won / relegated, around the world | The league settles (`Movement.cs:522` already gathers these) | the existing message; the paper ranks it by club standing |
| Record transfer | A fee above the country's or the world's highest **since the career began** | `transfer` (fee, date), max per country |
| A big club sacks its manager | `ManagerLeaves(…, "sacked")` for a club of standing ≥ 62 (`Jobs.cs:204`) | already sent (`ManagerViews.cs:415`); flagged as breaking |
| A follow-up | A side that had a shock last week plays again | the fixture id kept on the story; "a week after losing to Auxerre, PSG …" |

The follow-up is the one new behaviour. A story keeps its fixture or club, so the next edition can
find the next match of the club it was about.

## 2. Transfer rumours and sagas

**Trigger.** Rumours come only from three real sources. There are no invented rumours and no journalists of varying reliability (dropped, 2026-12-16): the paper prints what the world actually intends, and whether it happens is up to the market.

1. **A bid exists** (`transfer_offer` pending). This is true by definition.
2. **A club has said it wants him** (`career_suitor`, `SchemaSql.cs:805`). Also true.
3. **The world market's own choice, made ahead of time.** While a window is open or two weeks away,
   once a week the market runs its choice for each club of standing in your country and in the top
   leagues *without signing anyone* (`Needs` → candidate → `Goes`), and keeps the top one or two
   picks as **intents** for the next weeks. If the market later signs that man, the rumour comes true.
   Most intents never happen, because budgets, other buyers and the player's wishes decide, and that
   is what a real rumour mill looks like. *This needs the world market to expose a dry-run of its
   pick. That belongs to the world-market plan (see Still open).*

**Sagas.** A player in three or more stories within about three weeks (rumours, a bid, the press
asking about him, a refusal to sign again) becomes a **saga**. It is one thread with a state: open →
hot (two or more bids or clubs) → over (he moved, he signed a new deal, or the window shut). For your
own man, the saga uses what already exists: the "Is he for sale?" press question (`Topics.Rumour`,
`ConversationTopics.cs:69-84`), the suitor rule (`career_suitor`, he won't re-sign), and his
personality. A saga adds **no new morale rule**. Outcomes follow from factors,
whatever unsettles him is already a factor. The saga is the telling of it.

**Data.**
- `career_rumour (id, date, player_id, from_club_id, to_club_id, source 'bid'|'suitor'|'intent', window_closes)`, so the same rumour is not printed twice and a saga can count them.
- `career_saga (player_id, opened, state, closed, last_told)`, or a `saga` kind in `career_story` (item 7).

**Shows.** The rumour column on the paper's front page. A rumour about **your** player also arrives
as an inbox line under Clubs. A saga has one inbox card
that updates instead of adding new lines, and it shows on the player's profile as "In the papers".

**Code.** `Engine/CareerGame.Rumours.cs` (new), `Engine/Sim/Rumours.cs` (which intents are worth printing). It hooks into `CareerGame.WorldMarket.cs` (intents) and `Suitors.cs`. The press question
`ConversationTopics.cs:69-84` can name the paper: "The papers say Dynamo want him."

## 3. The big game of the week

**Trigger.** On Monday, for the week's fixtures in your country (and the world's top leagues when
nothing at home qualifies), each match gets a weight from real stakes:

| Stake | Read from |
|---|---|
| a derby | `RivalOf` (`Fans.cs:151`), only real cities |
| a title race | both sides in the top three and within 3 points, with a third of the season or less left |
| a European place | both within 2 points of the line, which comes from the structure's continental places ([continental-places.md](continental-places.md)) |
| a relegation fight | both within 3 points of the drop line, a third of the season or less left |
| a cup tie | a knockout round from the quarter-finals on, or a giant against a minnow |

The heaviest match is **the game of the week**. If it's yours, the press question that week is about
it (the existing derby question, `ConversationTopics.cs:27-33`, widened into a "big game" question
with the stake in its facts). This replaces nothing: it is the derby question for more kinds of
match.

**Data.** Nothing new: tables, `fixture`, structure lines. The pick is kept as an item in the edition.

**Shows.** A front-page box on Monday, and a "Game of the week" tag on the fixture in Fixtures and
the Calendar. The result leads the next edition, ahead of the world round-up's own weighting.

**Code.** `CareerGame.Paper.cs` (pick), `UI/pages/fixtures.ts` and `calendar.ts` (tag).

## 4. Homecomings

**Trigger.** A move where `Homecoming(player, buyer) == Wishes.HisClub` (`Wishes.cs:33-40`): a
veteran back at the club he started at. Today "first club" means the first club he left *during the
career*. The real boyhood club is part of the player-past plan, and this item just reads whatever
`Homecoming` returns, so it improves when that lands.

- **The world:** a line in "Transfer news" (`Market.cs:128`) and a paper story when the club or the
  man is of standing.
- **Yours, coming home to you:** the supporters' reaction (item 11). If the crowd loved him before he
  left (`Fans.Love` is computed from `player_season`, so seasons at the club before he left still
  count), it is a warm one.
- **Yours, going home:** the favourite rule's "he asked to go" softening applies, and the story
  frames it ("going home") so the anger is smaller.

**Data.** None new.

## 5. Your press quotes, quoted back

**Trigger.** Three moments, all from what is already kept (`career_conversation.answer_text`,
`printed`, `career_pledge`):

1. **A pledge falls due** (`Pledges.cs:92` already sends the verdict). The paper prints the original
   quote beside the result: "In August he said Dynamo would be beaten. They were not."
2. **A pledge is going wrong before it falls due.** For example, a "finish 4th" pledge is 4+ places
   short with a third of the season left, or the man you said was not for sale is in a saga. The press
   asks a new question, **"Do you stand by it?"**, quoting the line. The answers are the existing
   kinds (stand by it, take it back, put it on someone), read by who hears them the same way as
   every other answer. Taking a pledge back is a broken word, judged now and a bit cheaper than
   breaking it on the day. Standing by it raises the stakes.
3. **Words that were not a pledge** but were printed: "I have no worries about the squad" followed by
   five defeats. This needs a small tag on the printed answer saying what it claimed (`claim`: squad,
   title, player, crowd). The paper quotes it on the first edition where the facts turn against it.
   Words only; this has no effect.

**Data.** One column, `career_conversation.claim`. The "stand by it" question is a new topic in
`ConversationTopics.cs` (press, rate-limited like the others).

**Shows.** The paper's "What he said" box, and the question in **Who wants a word**
(`club-support.ts`).

## 6. Press conferences after matches, and your own words

**Trigger (decided 2026-12-16: only when there is something to ask).** After a competitive match of
yours, **one** post-match question, and only when the match gave the press something: a defeat (the
existing Defeat topic), a win against a clearly bigger side, a red card, a debut or record from
`match_note`, a crowd that jeered a man, or the game of the week (item 3). An ordinary win or draw
gets no question. It is not a full conference. It is asked in the **match report popup** under
"What it meant", answered or skipped there; skipping costs nothing ("No comment" is a fair answer
after a match). It takes the press's slot for that week, so a week has at most one press question
plus one per match that earned one.

**Your own words (decided: predefined answers only).** No typed text. This is mostly there already:
every answer carries its own printed line (`career_conversation.printed`, written at
`Conversations.cs:253`), and that line is what the paper quotes back (item 5).

**Data.** The existing `career_conversation` (`fixture_id` is already there).

**Code.** `ConversationTopics.cs` (post-match facts), `UI/pages/match-report.ts` (one question card,
reusing `shared/conversation.ts`).

## 7. Season storylines

A storyline is a thread that opens when real facts say so, is retold in each edition while it
lasts, and closes with an ending that the season review keeps.

| Storyline | Opens when | Closes when |
|---|---|---|
| **Title race** | two or more sides within 3 points at the top with a third of the season left (your league, and the world's top leagues) | it is settled (`Movement`/season end) |
| **Wonderkid** | a player of 19 or under who is a regular (more than 50% of minutes over 8 matches) **and** stands out (a debut goal, 5+ goals and assists, or the best rating in his line at his club). Your own boys and any in your league | he turns 21, stops playing, or moves (then: "the wonderkid sold to …") |
| **Hot seat** | a manager's board patience is nearly gone. For you: board confidence below `Board.WarningBelow` (`Jobs.cs:761`). For the world: `run.Behind` near `ClubPatience` (`Jobs.cs:179`) at clubs of standing | sacked, or safe again |
| **Return to a former club** | a fixture against a club you managed, or a player of yours against a club he played 30+ matches for in the career | the match is played; the note says what happened |
| **Revenge match** | a fixture against a side that knocked you out of a cup, beat you in a final, or beat you by 4+ in the last 12 months | the match is played |

The world's hot seat is the one an AI manager would feel, so it's shared with the AI-managers plan,
which may give it a press life of its own. Return and revenge are **one-match stories**: a preview
line in the edition, the press question that week if it's yours, and a `match_note` line ("Faced his
old club, and scored").

**Data.** `career_story (id, kind, season, club_id, player_id, other_club_id, fixture_id, opened, closed, ending, last_told)`.
Retelling is rate-limited per story (at most once a fortnight unless the facts changed).

**Shows.** The paper (a "Storylines" column), the press question for the week where one is yours,
and the **season review**, as a new "The season's stories" block in the right column.

**Code.** `Engine/CareerGame.Stories.cs` (new), `Sim/Stories.cs` (the thresholds),
`History.cs:82` (the one-match notes), `SeasonReview.cs` (the block).

## 8. Season-end stories

| Story | Trigger | Data |
|---|---|---|
| **Final-day title** | the leader before the last round is not the champion, or the title is won in the last round by ≤ 3 points | the table before and after the last round, recomputed from `fixture` |
| **Great escape** | bottom-3 (or in the drop places) with five games left, and survived | the table five rounds from the end, recomputed from `fixture` |
| **Retiring veterans** | today a list (`People.cs:462-477`). Proposed: a send-off for any man who retires with 200+ career appearances or a favourite's love. Your own get a line in the season review; the world's best five a paper story | `player_season` totals, `Fans.Love` |

### Retirements announced in spring (accepted as "could be")

Retirement is decided at the season turn (`SeasonTurn.cs:74`, `People.cs:462`), so a man can't be
cheered off in his last home match. Proposed: run the same retirement rule on **1 April** for players
whose age and minutes already make it certain, announce them then, and keep the season-turn check
for everyone else, who still retire unannounced. An announced man's last home match gets a send-off:
a `match_note` line, a reception lift (`Fans.Reception`, the same small morale move as any home
match), and a paper story. A man announced as retiring can't be renewed or sold. This touches the world's retirements (`WorldGrowth.cs:194`) as well, so check with
whoever owns ageing before building it.

**Shows.** The paper's season-end edition, which is breaking for your own league, and the season
review.

## 9. The manager's diary

**Trigger.** On the 1st of each month, from what the month held. Nothing is written by you. It is a
**summary**, not a journal you type into.

- record W-D-L, places gained or lost, the best result and the worst;
- who arrived and left, and the biggest fee;
- the supporters' mood at the start and the end, and what moved it most (`career_fans_log`);
- the board: any warning, objective or pledge that changed;
- what you said that was printed (item 5) and the storylines still open;
- Player of the Month at your club, and how many places your men took in the Team of the Week.

It also carries the monthly crowd report the comparison asks for (gaffer-comparison.md:152-153).

**Data.** `career_diary (month TEXT, club_id, text JSON)`, kept across jobs like the edition.

**Shows.** A **popup** from its inbox card (Media), with LB / RB through the months, and on the
**manager profile** (`pages/manager-profile.ts`) as "Diary" below the career record, by season and
month. That is a list in an existing screen, not a new tab.

**Code.** `Engine/CareerGame.Diary.cs`, run beside `PlayerOfTheMonth` (`CareerGame.cs:780`).

## 10. Awards (Team of the Week, Player of the Month abroad, Manager of the Season built 2026-12-16: [awards.md](awards.md))

| Award | Trigger and rule | Data | Shows |
|---|---|---|---|
| **Team of the Week** | the day a round of your league ends: the best 4-3-3 by match rating, by the line the man played (`LineOf`, `Awards.cs:20`), at least 60 minutes | `player_match`; kept as `career_award` with award "Team of the week: N" | the edition; the Awards tab, a round at a time |
| **Manager of the Season** | with the season's awards, for your league and every league you would have heard of, judged on what the season meant against what was expected (below). There is no Manager of the Month (decided 2026-12-16) | `career_league_final` (its `expected` column, the rank of the strengths stored at the start of the career's year); the table's place marks; cups and continental trophies | a fourth card beside the season's three on the Awards tab, with the shortlist and each one's case in words; the season awards message; the manager's profile (feeds the AI-managers plan's record) |
| **Manager of the Year** | once a year, worldwide, beside the Ballon d'Or: the season's manager scores weighted by league strength, plus trophies (league, cup, continental, a national team's tournament) | the same, across leagues | the Ballon d'Or popup; Trophies; the manager's profile |
| **Player of the Month beyond your league** | the same rule run for the top division of every country whose clubs stand 72 or more on average (22 leagues on a real save; 62 for the best club took in 200), plus your own country's | `player_season` less a mark of it taken on the 1st (`career_month_mark`): other leagues keep no rating for most appearances ([match-detail.md](match-detail.md)) | one round-up message and the edition, not one message per league |
| **Ballon d'Or** | yearly, worldwide. A shortlist of 30 in September, the winner in late autumn, for the season just ended. Score: the season score of `SeasonScores` (`Awards.cs:162`) **weighted by league strength** ([league-strength.md](league-strength.md)), plus trophies (league, domestic cup, continental, a national-team tournament), plus the share of big-game minutes | `career_award` (season, "Ballon d'Or"), shortlist kept as "Ballon d'Or shortlist" rows | breaking news; a popup with the podium and the 30; Trophies' Awards board; player profiles |

**Decided 2026-12-16: a Keeper of the year comes with it; no Young Ballon d'Or.** It uses the same
scoring and the same day. Their conditions are still to be discussed; the proposal is:

| | Eligible | Judged on |
|---|---|---|
| **Ballon d'Or** | at least half his club's league matches, any age | season score × league strength, + trophies, + national team (a tournament in that year counts double) |
| **Keeper of the year** | goalkeepers with at least half their club's league matches | the keeper line of `SeasonScores` (clean sheets, goals let in, rating) × league strength, + trophies |

A keeper can win both, as happens in real life.

### How the manager of the season is judged

Not by one figure. Points over expectation alone would hand it to whoever had the luckiest run of
draws, and would treat a side expected to go down that finishes ninth the same as one expected
ninth that finishes first. A season is judged by **which lines in the table it crossed**, then by
what was won.

1. **Expected place.** The rank of the clubs' strength as the career stored it at the start of its
   year, already kept beside the final table (`career_league_final.expected`). For a calendar-year
   league that start falls in the middle of its season; good enough for now.
2. **The lines.** Each league's table has bands from its structure: the title, the continental
   places, the middle, the play-off places, the drop. A season is scored by the bands between where
   the club was expected to finish and where it did:
   - climbing out of the drop zone it was expected to be in (survival) counts;
   - reaching continental places from the middle counts more;
   - winning the title from outside the top two counts most;
   - places gained inside one band count a little, so a good season with no line crossed still
     scores something.
   A side that went down cannot win it, and neither can one that fell a band below its expected place.
3. **What was won.** The league title, a domestic cup, a continental trophy, and a continental run
   past where the club's seeding put it (from `career_cont_won` and the competition results). Built
   without the continental run: a trophy only.
4. **The shortlist.** The best three, each with its case said in words: "Expected to go down (9th of
   10), finished 5th and safe by March." "Expected 4th, champions by six points." The winner is the
   highest score; the champion is always on the shortlist, so a title is never forgotten, but it
   does not win by being a title alone. An underdog that crosses two lines can beat it.

The weights are a first proposal, to tune against real seasons once it runs.

`Awards(competition)` reads one league's awards, and the Awards tab under World → a country shows
for every league that has them: that is the league picker, so no new one is needed. The world awards (Ballon d'Or, Keeper and Manager
of the Year) get their own popup in step 9.

## 11. Supporters reacting to signings (built 2026-12-16)

**Trigger.** A signing completes at your club (`Club.cs:514`, `Suitors.cs:84`, loans in). The crowd
reads it from what it can see. This follows the rule that supporters reach decisions ([fans.md](fans.md)): it moves
the mood, and the mood already reaches the gate, sponsors, home edge and job market.

| What they see | Read |
|---|---|
| a man better than the squad's best, or a club-record fee (since the career began) | delighted, more if the board's target is high |
| one of their own coming home (item 4), a former favourite | delighted |
| from the derby rival | split: a coup if the man is good, an insult if not |
| a man past 32 on a big wage, or a fee far over his value | doubtful |
| a man below the squad's level, while they are restless | doubtful |
| neither | no reaction, which is most signings |

The size is small and bounded: each thing seen adds or takes a little (the table in
[fans.md](fans.md), "A man coming in"), held between −10 and +14 before the same 22% pull as
every other mood move, so at most about a win either way. It goes into `career_fans_log` as "a signing". A reaction is told
in words on the signing card and in the paper ("The supporters like it"), with no number shown.

**Code.** `Sim/Fans.cs` (a `Fans.OnSigning` beside `AfterDeparture`), `FanPlayers.cs` (call site, the
log), the `signed` move card in `message-card.ts`.

## 12. A favourite sold to a rival (built 2026-12-16, except the jeering on his return)

**Trigger (decided 2026-12-16: the derby rival only).** `FansAfterDeparture` (`FanPlayers.cs:106`)
when the buyer is the derby rival (`RivalOf`, `Fans.cs:151`). A club with no real derby has no such
rival, so this never fires there. The hit is multiplied by **×1.6**, applied before
the "he asked to go" and age softening. Being sold to the rival is **not** softened by a high fee,
because the crowd does not care what the rival paid. Your assistant's read on the bid
(`Fans.DepartureRead`, `Fans.cs:314`) names it: "To *them*? That will not be forgiven."

He is then **jeered when he comes back**: a line on that fixture's `match_note`, a paper story, and
the press asking you about him that week. He is not your player, so the jeering has no effect on
your squad, and his morale isn't modelled at his new club beyond what it already is.

**Data.** None new: `RivalOf`.

---

## Mockups (drawn 2026-12-16)

On the "Squad and Tactics on a pad" canvas (https://claude.ai/artifact/GZYdZ7xLpB6H7hjNpQPxoT), built
from `career.scss` / `app.scss` and the real templates. The boards drawn before these (34–72) are all
built and were taken off the canvas the same day; they are in its version history.

| # | Screen | Where it sits |
|---|---|---|
| 73 | The paper: Monday edition | popup from its Media card, the ticker, the season review |
| 74 | The paper: an older edition | the same popup, LB / RB; a midweek edition |
| 75 | Breaking news | the alerts popup, with a Breaking chip |
| 76 | The paper on your desk | one line on Home's "Your desk today" |
| 77 | A question after the match | a panel under "What it meant" on the match report; also the send-off note |
| 78 | Do you stand by it? | Club → Supporters → Who wants a word |
| 79 | A saga | one inbox card, changed in place |
| 80 | The season's stories | two blocks in the season review's right column |
| 81 | The diary | popup from its card on the 1st, LB / RB through months |
| 82 | A season, month by month | Career → Manager → Your record, the season in focus |
| 83 | The Ballon d'Or | popup: podium, shortlist, Keeper and Manager of the year |
| 84 | A signing and the crowd | the signing's inbox card |
| 85 | The game of the week | a tag in Fixtures (and the Calendar), with why it was picked |

The awards boards (69–72) are built: [awards.md](awards.md).

## Decided (2026-12-16)

- **The paper** is a weekly popup (Monday edition, a midweek one only when needed) with an archive.
  The user is not certain; revisit after the first cut is played.
- **Press answers** are predefined only. Each already has its printed line.
- **Post-match question** only after matches with something to ask about.
- **Keeper of the year** comes with the Ballon d'Or (no Young Ballon d'Or); conditions to be discussed
  (proposal in item 10).
- **Sold to a rival** means the derby rival only.
- **Retirements announced in spring**: could be; proposal in item 8.
- **No goal of the season, and no journalists of varying reliability.** Rumours are printed from
  real sources only.

## Still open

1. **Award conditions** (item 10): built as nine weighted parts, so a rating alone does not win
   ([news-and-stories.md](news-and-stories.md)); the weights are a first guess to tune.
2. **Spring retirements** (item 8): built with the 1 April announcement; an announced man can't be
   renewed, listed or shelved.
3. **Rumour intents need a dry-run in the world market.** Can it expose "who would this club pick
   now" without signing? That is the world-market plan's decision. Without it, true rumours start only
   once a bid or a suitor exists.

## Build order

Each step is small and useful by itself. Later steps only add to what earlier ones built.

1. **Fans: signings and selling to a rival** (items 11, 12). **Built 2026-12-16**, the jeering on
   his return to your ground with the storylines. These are rule changes in `Fans.cs` and
   `FanPlayers.cs`, with no new screen beyond a line on the signing card. Tests beside the fans tests.
2. **Awards** (built 2026-12-16): Team of the Week, Player of the Month for other leagues, Manager of the
   Season, and the Awards tab for every league with awards (item 10, without the Ballon d'Or, Keeper and
   Manager of the Year).
Steps 3–10 were built on 2026-12-16 ([news-and-stories.md](news-and-stories.md)); step 8 has rumours
from bids and suitors only, and step 10 is the news line for a veteran going back to the club he
started at.

3. **The paper, first cut**: `career_edition`, the Monday collector, the popup with archive, the
   ticker, and breaking news. At first it is fed only by what already exists: world news, history
   news, awards, transfers, manager moves, titles and relegation. Mockups 73–76.
4. **Game of the week and the missing world stories** (items 1 and 3): titles won, record fees, a big
   sacking, follow-ups.
5. **Press, quotes back and post-match** (items 5 and 6): the `claim` column, the "stand by it" topic,
   and the question in the match report.
6. **Storylines and season-end stories** (items 7 and 8), with the season review block.
7. **The diary** (item 9).
8. **Rumours and sagas** (item 2). This comes last because it depends most on others: the
   world market's dry-run, and the transfer-deals plan's leaked bids.
9. **Ballon d'Or, Keeper of the Year and Manager of the Year** (rest of item 10). It needs a full world season of ratings and trophies, and the
   national-team tournaments.
10. **Homecomings** (item 4). The news line is cheap and can go in with step 4, but it is only right
    once the player-past plan gives a real boyhood club.

## Shared with the other plans

- **Transfer deals:** leaking a bid to the press makes a rumour from source 1, and deadline day can be
  a breaking edition. A signing ceremony or unveiling, if planned, is where item 11's reaction shows.
- **World market:** the dry-run intents (open question 5).
- **Player past:** the real boyhood club behind homecomings.
- **AI managers:** the world's hot seat, Manager of the Season and of the Year, and a manager's own record.
