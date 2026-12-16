# Players' real past and a fuller profile: plan

Status: plan only, 2026-12-15. Nothing here is built. It answers the "Players" gaps and items 5
and 10 of "may not work as wanted" in [gaffer-comparison.md](gaffer-comparison.md).

Paths are relative to the solution folder: `Engine` = `FootballLifeModing.Engine`,
`UI` = `FootballLifeModing.Ui/career/app`.

## What is wrong today

- **A player has no past.** [history.md](history.md) says it outright: nothing before the career
  is known. The world database holds a name, a birth date, a nation and a club for each man
  (`player`), and `source_link` points him back at a NewLife row or a web addition. Nothing
  says where he came through, who he played for, or that he arrived last summer.
- **Homecoming has no real home.** `CareerGame.Homecoming` (`Engine/CareerGame.Wishes.cs:33`)
  calls a club "his" if it is the first club `FirstClubs` finds him leaving in `transfer`, which
  only holds the career's own moves. At the start of a career no veteran has a first club, and a
  man who never moves has none ever. The world market's veteran reach
  (`CareerGame.WorldMarket.cs:528-583`) reads the same thing.
- **Real signings are not protected.** The squads are 2026/27's, so the summer 2026 window has
  already happened in them. But `SettlingSince` (`WorldMarket.cs:78`) reads `transfer`, which is
  empty when a career starts: a man who really joined in July 2026 can be sold again in the
  career's first window. The two-year buy-back rule (`BuyBackYears`, `WorldMarket.cs:171-187`)
  is blind to real sales the same way.
- **Value ignores performance.** `Economy.Value(level, age, potential)`
  (`Engine/Sim/Economy.cs:53`) is worked out on the spot at 49 call sites. A man who scored 25
  goals and one who sat on the bench at the same level are worth the same. Minutes only move
  growth (`CareerGame.WorldGrowth.cs:47-49`).
- **The profile is thin.** `PlayerCard` (`Engine/Views.cs:181`) carries this season's apps,
  goals, assists, minutes and rating. There is no list of past seasons, although `player_season`
  holds every man's season at every club since the career began. There is no injury history:
  `player_state` keeps only the current injury, and it is cleared the day he is fit
  (`CareerGame.Matches.cs:602`). The radar exists only on the squad page (`UI/pages/squad.ts:220`).
  There are no similar players, no fit for a manager's style, and no photo.

## 1. Where the past comes from

### The sources, and what each is good for

| Source | Gives | Weak at | Use |
|---|---|---|---|
| **Wikidata** | an id per player (QID), birth date, citizenship, `P54` "member of sports team" with start and end times, sometimes a loan marker, `P18` picture | lower leagues; `P54` dates are often a year only; youth teams are thin; no fees | identity, senior clubs, photo |
| **Wikipedia infobox** (`Infobox football biography`, top of the article) | `youth_clubs` / `youth_years`, `clubs` / `years` / `caps` / `goals` per stint, `→` and "(loan)" marking loans | written by hand, inconsistent; one language per article; only players with an article | youth clubs, loans, apps and goals per stint |
| **Wikipedia transfer lists** ("List of … transfers summer 2026" and each league's "2026–27 … transfers") | date, from, to, fee, loan with option or obligation | top leagues only, a page format per language | the last real window, with fees |
| **Wikimedia Commons** | the photo file named by `P18`, its author and licence | many are old or from another club; licences need credit | photos |
| Transfermarkt and other stats sites | everything | their terms forbid scraping | **not used**, as with crests (Transfermarkt crests come by an id taken from Wikidata, never by crawling the site) |

Wikidata is the spine: it gives a stable id to match on and to store. The Wikipedia article it
links to (`sitelinks`) fills youth clubs, loans and per-stint numbers. The transfer lists give the
one window that matters most for the market.

### Matching a player

NewLife has no outside ids: a player is a name, a birth date (approximate for 15,147 of 434,483),
a nation and a club. Matching goes club first, then man:

1. **Clubs to Wikidata.** `BadgeFetcher` already asks Wikidata for clubs (the Transfermarkt ids,
   `FootballLifeModing.Api/Badges.cs:567`). The same query, with the club's QID kept, becomes a
   `source_link` row (`entity 'club', source 'wikidata'`). Names go through `ClubNames.Candidates`
   (`Api/BadgeSources.cs`), so FL26's long and invented names are handled as crests handle them,
   `data/badges/aliases.json` included.
2. **A club's people.** One SPARQL query per matched club returns everyone Wikidata has as a member
   of it (`P54`), with birth date and English and native labels. Squads are matched against that
   list locally, by name (accents and order ignored, as `ClubNames.Key` does) and birth date.
3. **Grades.** Same name and same birth date: matched. Same name and birth year, and only one such
   man: matched, marked *by year*. Several, or a name that matches with a different birth date:
   **uncertain**, listed for you to settle, as `import_issue` rows are today. A player not found at
   his club is looked for once more by name across Wikidata (`wbsearchentities`), footballers
   only (`P106` = association football player), and the same grades apply.
4. **Never guessed.** A man with no match keeps no past. He is not given an invented one.
   Generated boys (`player.generated`, 4,835) are skipped: they are the career's own.

The match is kept as `source_link (entity 'player', source 'wikidata', source_id QID)`, so a
second run finds him again without asking.

### Coverage

Measured on 2026-12-15 against a copy of the world database: random players at clubs, matched on
exact birth date and the same name (word order and accents ignored), in one SPARQL query. That is
the strict match only. Matching by year and by search would add some.

| Sample (random, at a club, not generated) | Players in the world | Matched | Has `P54` clubs | Has a photo | Has an English article |
|---|---|---|---|---|---|
| Level 70 and over | 43,109 | 59 of 80 (74%) | 37 | 21 | 54 |
| Level 60–69, born before 2005 | ~80,000 | 14 of 80 (18%) | 6 | 3 | 10 |
| Anyone at a club | 168,718 | 21 of 80 (26%) | 9 | 5 | 14 |
| Premier League | | 10 of 15 | 7 | 8 | 10 |
| Portuguese top flight | | 8 of 15 | 2 | 1 | 5 |
| Kazakhstan top flight | | 6 of 15 | 6 | 0 | 2 |
| Austrian second division | | 9 of 15 | 1 | 2 | 0 |
| Kenyan top flight / Italian Serie C | | 3 and 1 of 15 | | | |

What it says:

- **The men the market and the news care about are mostly there.** Three in four at level 70 and
  over have an item; two in three of those have an article to read youth clubs and loans from.
  Homecomings and protection work for them.
- **Below that, most men have no past.** Many of the misses are the academy boys NewLife pads
  squads with (46,678 club players born 2006 or later). Others are real lower-league
  professionals that Wikidata knows by name and birth date but without clubs (the Austrian second
  division: 9 matched, 1 with clubs).
- **Photos are few:** about one man in four at level 70+, a handful below. Photos are a
  nice-to-have, not part of the profile's layout.
- **Being polite is not optional.** A probe of single requests 0.6 s apart to the Action API was
  answered 429 within about forty requests. The SPARQL query that matched 240 men in one go was not.
  So the tool asks in batches (one query a club, or a list of birth dates) rather than one
  request a man.

### The rate limits, and how a run stays inside them

| Service | Limit | What the tool does |
|---|---|---|
| Wikidata Query Service (SPARQL) | 60 s of query time per query; a budget of about 60 s of query time a minute per client, and errors counted too; 429 with `Retry-After` when exceeded | one query at a time, per club; waits as told; stops for the run after five refusals in a row, as `BadgeFetcher.WikipediaGaveUp` does |
| Wikidata and Wikipedia Action API (`wbgetentities`, `query&prop=revisions`) | no published number, but requests must be serial, carry `maxlag=5` and a User-Agent that names the app; the probe was turned away at about 1.6 requests a second | 50 entities or articles per request, one request at a time, at least 2 s apart, backing off on 429 as `Badges.cs` `AskWikipedia` does |
| Commons pictures (`upload.wikimedia.org`) | heavy unauthenticated downloads are throttled; thumbnails should be one of the standard widths | one 250 px thumbnail per man, serial, only for players at clubs |

The User-Agent names the app and nothing about the user (as `BadgeFetcher.Http` does). Sizes for
a whole world, at those rates: about 12,000 club queries, about 3,500 entity batches for some
170,000 club players, about the same number of article batches, and a photo for each man who has
one. That is hours, not minutes, so the tool works **a country at a time**, can be stopped, and
picks up where it stopped. A country of the big five takes minutes.

### The import tool, in the database app

A **Real past** panel in the database app, beside crests and additions. Its runs are like the
crest job (`Api/BadgeJob.cs`): a background job with progress, a log, Stop, and "only what is
missing".

1. **Fetch** (per country, or the whole world). Writes what it found to
   `data/past/<country>.json`, one file per country like `data/additions/`. Nothing goes into the
   database yet. The file can be read, diffed, corrected by hand or by an agent researching what
   the web has that Wikidata lacks (a lower-league man's clubs from his club's site). An entry's
   `source` says where it came from.
2. **Review.** The panel lists, per country: matched, matched by year, uncertain, not found. An
   uncertain match shows both men side by side (club, birth date, nation, the Wikidata
   description) and asks: this one, the other, neither. Decisions are kept in the file.
3. **Import.** Writes the file into the world database (the tables below), in one transaction,
   after a snapshot, as every import does. Running it again replaces that country's past with the
   file's.

The world database is the template that saves are copied from (`Api/SaveStore.cs`), so a career
begun after an import has the past. A save begun before it does not, and is not changed under the
player; whether to offer "bring the real past into this save" is an open question.

Each change lands in `docs/world-changes.md` as one line per country, as the world changes log
asks.

**Photos** are not in the database. They are files in a `players/` folder under the app's data
folder, with an `index.json` holding the source file, author, licence and date, as `badges/` keeps
crests. Unlike `AppPaths.BadgesDir` the folder must come from `ApiOptions`, so a dev host on
scratchpad copies cannot fill the user's real folder (the badges trap is in the project memory).
The folder is not in the repo.

## 2. The schema

All in the world database, schema 66. Saves get them on open, empty, through the usual migration.

```sql
-- one row a stint, in order: youth teams, clubs, loans. A club the database has is linked; one
-- it does not have (abroad in a country not built, defunct, a school side) keeps only its name.
CREATE TABLE player_past (
  player_id INTEGER NOT NULL REFERENCES player(id) ON DELETE CASCADE,
  seq       INTEGER NOT NULL,           -- 0 = the earliest
  kind      TEXT    NOT NULL,           -- youth | senior | loan
  club_id   INTEGER REFERENCES club(id) ON DELETE SET NULL,
  club_name TEXT    NOT NULL,           -- as the source writes it
  nation_id INTEGER,                    -- where that club is, when known
  from_date TEXT,                       -- ISO; a year alone is 'YYYY'
  to_date   TEXT,                       -- null: still there
  apps      INTEGER, goals INTEGER,     -- league numbers per the infobox; null when not given
  fee       INTEGER,                    -- euros, only from a transfer list
  source    TEXT    NOT NULL,           -- wikidata | wikipedia:<lang> | transfers:<page> | hand
  PRIMARY KEY (player_id, seq)
) WITHOUT ROWID;
CREATE INDEX player_past_club ON player_past (club_id);

-- what the past adds up to, worked out on import so the career never reads the stints in a loop
CREATE TABLE player_roots (
  player_id     INTEGER PRIMARY KEY REFERENCES player(id) ON DELETE CASCADE,
  home_club_id  INTEGER REFERENCES club(id) ON DELETE SET NULL,  -- the boyhood club (below)
  home_name     TEXT,
  joined        TEXT,     -- when he joined the club he is at, as the source dates it
  joined_how    TEXT,     -- transfer | loan | free | youth
  joined_fee    INTEGER,
  joined_from   INTEGER REFERENCES club(id) ON DELETE SET NULL,
  apps_before   INTEGER, goals_before INTEGER   -- senior league totals before the career
);
```

**The boyhood club**, worked out on import: the first youth team of his that maps to a club of
the database (a youth side, "Ajax Youth", "La Masia", maps to its parent the way B teams already
do through `club.parent_club_id`); if he has no youth teams, his first senior club. It is a field,
so it can be corrected in the database app. Wikidata has no "boyhood club" property, and the
supporter's club ("grew up supporting…") is in no structured source, so this is the closest
honest reading.

**Injuries** belong to the career, so they go in the save only:

```sql
CREATE TABLE player_injury (
  player_id INTEGER NOT NULL, club_id INTEGER, began TEXT NOT NULL, until TEXT NOT NULL,
  what TEXT NOT NULL, origin TEXT NOT NULL   -- match | training | country
);
CREATE INDEX player_injury_player ON player_injury (player_id, began);
```

Written beside the three places an injury is set today (`CareerGame.Matches.cs:301`,
`CareerGame.Training.cs:101`, `CareerGame.Caps.cs:74`). The world gets a few tens of thousands
a season: small next to `player_match`.

**What he is worth for what he did** is in the save too (part 4):

```sql
CREATE TABLE player_worth (
  player_id INTEGER PRIMARY KEY, factor REAL NOT NULL, season INTEGER NOT NULL
);
```

## 3. What the past changes in the career

### At the start of a career

`RecordRealPast` (`Engine/CareerGame.RealPast.cs`) already writes the real season before as if
the career had played it. It gains two steps:

- **The last real window becomes `transfer` rows.** Every `player_roots.joined` inside the
  window the squads already show (summer 2026 for July-to-June countries, the 2025/26 winter
  for calendar-year ones) is written to `transfer` with its date, clubs and fee (0 when not
  known), marked real. Everything that reads moves then sees them with no change of its own:
  `SettlingSince` (a man who joined in that window cannot go again in it),
  `_soldLately` and the buy-back rule, Transfer Centre's records and biggest spenders, the
  profile's moves. Dates after the career's first day are moved back to it.
  The window's opening day sets whether the protection holds into the next window; the fix for
  "bought on 31 August, sold in January" is the world market's (gaffer item 4) and is left to it.
- **Real loans running now become `loan` rows.** A man the source has on loan at the club he is at,
  with a parent club in the database, gets a `loan` row (owner, end date, option fee and
  obligation where the transfer list says so). He goes back, or is bought, when it ends, as a
  career loan does (`CareerGame.Loans.cs`). Without this, the loan the database already shows him on
  is silently permanent.

Earlier stints are not written into `transfer`: that table is the career's own moves, and
reading 434,000 invented old moves into `FirstClubs` and the market would cost a day's time for
nothing.

### Homecoming

`Homecoming` (`Engine/CareerGame.Wishes.cs:33`) reads `player_roots.home_club_id` first, and falls
back on `FirstClubs` only for a man with no roots. The veteran shelf (`ReadVeterans`,
`WorldMarket.cs:552`) reads the same, so the clubs that reach 8 levels up for a veteran are his
real boyhood clubs from the first window. Nothing in `Wishes.AcceptsMove` changes.

The pull is still the man's to feel: it stays an outcome of his loyalty, age and the club's
situation, as every move is, not a scripted return.

### Comebacks to a former club

A club a man played for before, for long enough to matter (two seasons, or 60 league games, in
`player_past` or in the career), is a **former club**. Small changes, no new values:

- the buy-back rule does not apply to a former club he left more than two years ago;
- a veteran is drawn to a former club less than to his boyhood one (a third grade between
  `Wishes.HisClub` and `Wishes.HisCountry`); whether to add it is an open question.

### News

The news itself (front pages, sagas) is planned in the news-and-stories session. What this plan
gives it is the facts to tell:

- **"Back where it began":** a veteran signing for his boyhood club, any club in the world, under
  the same "would you have heard of him" bar as Around the grounds.
- **Against his old club:** a goal against a former club, a first game back.
- **Debuts made right:** `History.UnplayedBefore` (a real man of 17 or under) stands in for not
  knowing who has played. With `apps_before` known, a man with none is a debutant at any age, and
  one with fifty is not, whatever his age. Records and runs stay "since the career began".
- **Career milestones:** 100, 200, 300 league games, 100 goals, counted from `apps_before` plus
  the career, for players you would have heard of.

## 4. Value from what he did

### The idea

At each season end every man gets a **worth factor** from his season, kept in `player_worth`, and
his value becomes `Economy.Value(level, age, potential) × factor`. It is a number of its own, so
the 49 call sites do not each learn about performance: they go through one `ValueOf(player)` in
`CareerGame`, and `Economy.Value` keeps its shape and its tests.

### What moves it

Read from `player_season` for the season just finished, against men of his line and level in his
league (not against the world, so a Kenyan striker is judged among Kenyan strikers):

- **minutes**: the share of his club's league minutes he played; a regular is worth more than the
  same level on the bench;
- **rating**: his average rating against his line's average in his league;
- **goals and assists** for forwards and attacking midfielders, per 90 minutes, against his line;
  clean sheets for keepers and defenders;
- **what he played in**: a continental competition, a call-up to his country.

The factor stays between 0.6 and 1.6, starts at 1, and moves part of the way each season, so one
season changes a value but does not make it. It decays toward 1 at the next season end if he does
not keep it up.

### What it must not break

[economy.md](economy.md) ties a club's income to its squad's value. If performance moved every
value up, income would rise everywhere. So the factor is **balanced within each league**: its
average over a league's players is 1, and the league's squad value stays where the calibration put
it. A good season moves value from one man to another, not into the league. Budgets and income keep
reading the plain `Economy.Value`; fees, asking prices, release clauses, listings and wages read
`ValueOf`. The wage then follows: a man coming off a big season asks for more when he renews,
which is what real football does. The calibration tests in `FinanceTests` and `CareerTests` must
hold with the factor in.

At the start of a career every factor is 1. Real last-season numbers are not imported (Wikipedia
gives numbers per stint, not per season, and the season tables are hand-written); see open
questions.

## 5. The profile

Two screens show a player: `UI/pages/squad-player.ts` (yours) and `UI/pages/transfers/player.ts`
(anyone else, four tabs on LT / RT). The project's rules apply: gamepad first, one focus at a time,
dense, and a popup plus existing screens rather than new screens.

### What each screen gains

- **Photo** in the header, in place of the initials disc where there is one; the disc stays for
  the others. The credit (author, licence) shows under it on the History popup, as the licence asks.
- **The radar** joins the Abilities card on both screens: the component on `squad.ts:220` moved to
  `UI/shared/`, so the three places draw it the same way.
- **History**, one popup opened from both screens (a button in the actions column of
  `squad-player.ts`, and a key on `transfers/player.ts`). LT / RT walk three pages:
  1. *Clubs*: the line of his clubs, youth first, loans marked, real years, apps and goals; then the
     career's moves from `transfer`, with fees. Real and career rows look the same; a small mark
     says which came before the career.
  2. *Seasons*: one row a season and club from `player_season` (apps, starts, minutes, goals,
     assists, cards, average rating), and a career line that adds `apps_before` and `goals_before`.
  3. *Injuries*: each injury in the career, how long, and days missed a season.
- **Fit**, a second popup from the same places: the positions he can play with his level there
  (the `SlotView.LevelThere` numbers the tactics screen already works out), how well he suits each
  of the 8 manager styles (`ManagerStyles.Fit`, `Engine/Sim/ManagerStyles.cs:44`), and **similar
  players**: the five nearest men in the world by the 26 abilities, same line, level ±3, with club
  and value, each one a link to his page. No roles: FL26's playing styles are per position, and
  roles were left out on purpose (match-day scope).
- **Value** shows the arrow of its last revaluation beside the pill, and the History popup's
  Seasons page says what moved it.

### Screens that need mockups

On the "Squad and Tactics on a pad" canvas, one artboard each, with the next free numbers, built
from `career.scss` and `app.scss`:

1. Your player's page with photo and radar (`squad-player.ts`).
2. Another club's player with photo and radar (`transfers/player.ts`, Abilities tab).
3. History popup: Clubs page.
4. History popup: Seasons page.
5. History popup: Injuries page.
6. Fit popup: positions, styles, similar players.
7. Season-end revaluation: the inbox card listing your squad's risers and fallers.
8. Database app: the Real past panel, a country's run and its review of uncertain matches.

### Left to the other plans

- Protection beyond one window (gaffer item 4) and the world market's own rules: the world-market
  plan. This plan only gives it the real moves.
- How homecomings, sagas and milestones are told (front pages, cards): the news-and-stories plan.
- FL26 faces in the game itself: out of scope. The game sees only the two slot clubs.

## 6. Open questions

These are yours to decide:

1. **Photos at all, and whose?** Commons photos need credit, and many show a man years younger at
   another club. Show them, or keep the initials disc?
2. **The former-club pull.** Add a third homecoming grade for a former club, or keep only the
   boyhood club?
3. **Old saves.** Offer to bring the real past into a save begun before the import, or only new
   careers?
4. **Real last-season form.** Start every worth factor at 1, or research last season's real
   minutes and goals for the top leagues so values start where they really are?
5. **Hand research below Wikidata.** For the lower leagues Wikidata does not reach, should agents
   research the past club by club into `data/past/`, as additions were researched, or are those men
   left with no past?
6. **Revaluation and income.** The plan keeps budgets on the plain value. Should a club whose
   players had a great season earn from it (through squad value), or only through prizes and the
   crowd as now?

## 7. Build order

1. **Schema 66** and the empty tables; `player_injury` written where injuries are set; the
   History popup's Seasons and Injuries pages, which need no outside data. Mockups 3–5 first.
2. **Radar shared and the Fit popup** (positions, styles, similar players). Mockups 1, 2, 6.
3. **Clubs to Wikidata** in the crest fetcher's query; `source_link` for clubs.
4. **The fetch tool** for one country (England), writing `data/past/england.json`; the review
   panel (mockup 8); the import. Measure the match rate against the table in part 1.
5. **Market use:** the last window into `transfer`, real loans into `loan`, `Homecoming` from
   roots. Measure: how many veterans now have a home club, and how many first-window moves are
   stopped by real settling.
6. **History popup's Clubs page** and the debut and milestone facts for the news session.
7. **Worth factor** at season end, `ValueOf`, the inbox card (mockup 7); the finance calibration
   tests run with it.
8. **The rest of the world**, a country a session, and photos last, after question 1.
