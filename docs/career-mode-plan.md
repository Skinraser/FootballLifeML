# FL26 Career Mode: plan

The original plan of 2026-10-26, kept with a dated status entry appended as each piece landed.
The newest entries are at the end of the phase list; the plan above them is not revised, so read
a phase as what was intended then and its status lines as what was built. Last entry: 2026-11-05.

## The idea

A manager career that lives entirely in this app. The app owns the world: the calendar, every
competition, every other match, transfers, contracts, finances, player growth and the job market.
Football Life 2026 is used only to play **your own** matches. Before each one, the app writes
both clubs, with their squads, lineups and formations, into the game. You start the match in
FL26 and play it. A Sider Lua module reports the result back, and the app carries on.

```
 ┌───────────── Career app (desktop) ─────────────┐        ┌──────── Football Life 2026 ────────┐
 │ world + career database (SQLite), the app       │        │                                    │
 │ season engine: calendar, AI matches, tables    │ export │ SiderAddons\livecpk\_FL26Career\   │
 │ squad / tactics / transfers / finances         ├───────►│   common\etc\pesdb\Team.bin, Player │
 │                                                │        │   PlayerAssignment.bin ...          │
 │ next-match file (teams, settings)              ├───────►│ modules\fl26career.lua              │
 │                                                │        │   reads the next match, sets        │
 │ result importer (FileSystemWatcher)            │◄───────┤   time/stadium; writes the result    │
 └────────────────────────────────────────────────┘ result └────────────────────────────────────┘
```

## What Sider gives us (checked against Sider 7's scripting docs)

Football Life runs on the PES 2021 engine, so Sider 7 applies.

| Need | Sider 7 | Consequence |
|---|---|---|
| Know which teams are playing | `set_teams(ctx, home, away)` event, also `ctx.home_team`/`ctx.away_team` | The module can check that you picked the right fixture. |
| **Choose** the teams | Not possible: `set_teams` only reports them, it can't return new ones | You pick the two clubs in Kick Off yourself, and the app tells you which. A later option is to write them into memory. |
| Match length, stadium, extra time, penalties, substitutions | `set_match_time`, `set_stadium_choice` / `set_stadium`, `set_match_settings` can all return new values | The app's competition rules (extra time, penalties, 5 subs) are applied automatically. |
| Score | `match.stats()` gives `home_score`, `away_score`, the penalty shootout score, `period` and the clock. It needs `match-stats.enabled = 1` in `sider.ini`, and the docs call it experimental | We get the score and how the match was decided (90 min / extra time / penalties). |
| Scorers, cards, injuries, ratings | Not exposed | We either decode them from memory (research) or the app generates believable detail that matches the real score. |
| File I/O from Lua | `io` and `os` are available | The module can read the next-match file and write the result file. |
| Squads, players, formations | Not in the Lua API; they come from the `pesdb` tables, which `livecpk` serves when the game loads | The app writes `Team`/`Player`/`PlayerAssignment` with `FootballLifeModing.Core`. Starting XI = the first 11 in squad order. |

**The main technical risk:** the game probably reads the `pesdb` tables only once, at startup. If
so, a squad change (a transfer, a new lineup) only reaches the game after a restart. Ways out,
from simplest to hardest:

1. **Restart per session.** Export the whole matchday before launching FL26. This is fine if you play a few matches per sitting, but lineup changes made between matches need a restart.
2. **Write in-memory records** from the Lua module (`memory.write`) on `set_teams`, using the table addresses Mod Studio already knows (`fl26caps` moves them). This gives instant lineups and transfers without a restart.
3. Set the lineup in the game's Game Plan screen each time, which is a manual step.

Phase 0 decides between 1 and 2.

## Architecture

| Project | Responsibility |
|---|---|
| `FootballLifeModing.Core` (exists) | Game files: `.bin` tables, record layouts, CPK, `sider.ini`, module install |
| `FootballLifeModing.Domain` (exists) | The model the database and the career share: entity schemas, league structures and their checks |
| `FootballLifeModing.Engine` (exists) | The career's domain and engine, with no UI and no I/O to the game: fixtures, match sim, squad and tactics, transfers, finances, the board, season rollover. Deterministic given a seed, so it can be tested |
| `FootballLifeModing.GameLink` (new) | The bridge: the initial world import from game tables, exporting the career's clubs and squads to a `livecpk` root, the next-match file, the result importer, and the `fl26career.lua` module (shipped as content) |
| `FootballLifeModing.Api` | The local HTTP API over the database and structures |
| `FootballLifeModing.Ui` | The gamepad-native UI: Angular 21 + Angular Material (see "UI" below) |
| `FootballLifeModing.Shell` | Both apps' window: Photino showing the UI, the API in the background, and the SDL2 gamepad layer. It runs on macOS for development and on Windows for play |
| `FootballLifeModing.DatabaseDesktop` / `.CareerDesktop` | The database app and the career app |
| `FootballLifeModing.Tests` | Engine tests (seeded seasons), table round-trips, result parsing |

- **Cross-platform UI:** you develop on the Mac and play on Windows, so the UI must run on both (now Angular in a Photino window; see "UI").
- **One database:** a single SQLite file holds the world, your edits and the career (there's only one career). It's editable as a sandbox at any time, and snapshots replace save slots. See [data-model.md](data-model.md).
- **App ↔ game protocol:** plain files in `SiderAddons\career\`:
  - `next_match.lua`: a Lua table the module loads with `dofile`. It holds the fixture id, home/away club ids, match length, extra time and penalties.
  - `results\<fixture>.json`: written by the module at the final whistle; see the result file contract under Decisions. The app watches the folder and refuses a result whose teams don't match the fixture.

## UI: gamepad-native, many menus

Decided 2026-10-26: the whole app must be usable with a gamepad alone, designed for it first, not adapted from a mouse UI. It also has many menus (squad, tactics, transfers, scouting, finances, calendar, every league's tables and stats, inbox, job market), so moving between them has to be quick.

Design rules:
- **Two-level navigation that never goes deep:** LB/RB switch the top sections (Home, Squad, Tactics, Transfers, Club, World, Inbox), and LT/RT switch the sub-tabs inside a section. Every screen is at most one press of A away from a list.
- **One focus model:** every element can be reached with the D-pad or left stick, with a clearly visible focus (scale + highlight). Focus is remembered for each screen, so B always takes you back to exactly where you were.
- **Fixed button meanings everywhere,** with a hint bar at the bottom of every screen:
  - A: open/confirm.
  - B: back.
  - X: a context action, such as shortlist or offer.
  - Y: the details or player card.
  - Menu: the global menu (snapshot, database, settings, continue).
  - View: a quick-jump palette, a radial or grid menu that reaches any screen in two presses.
- **Lists are the main surface:** large virtualized tables (players, fixtures, stats) with the right stick for fast scrolling. Sort/filter are on a button that opens a side panel, not tiny column headers.
- **"Continue" is always one button away** (Start), because advancing time is the most common action.
- **Text entry is rare:** names and searches use an on-screen keyboard. Filters and pickers are preferred to typing.
- **Readable from a sofa:** large type, high contrast, everything sized for a 10-foot TV view as well as a monitor. Mouse and keyboard still work, but nothing depends on them.
- **The app ignores the gamepad while it isn't the focused window,** because FL26 uses the same pad.

**Two separate apps (decided 2026-10-26):** what's built now is the **database**: the
world, its leagues, clubs and players, and the league structures. The **career mode** will be a
separate app with its own UI, reading the same database. The database has a calm editing-tool
look (dark surfaces, rating colours, a positions pitch, skill chips). The career's look is
decided when it's built.

UI technology (decided 2026-10-26, changed the same day): **Angular in a native window.** The
first version was Avalonia; it was replaced because the user didn't like the result.
- **Window:** Photino.NET opens a native window with the system web view (WebKit on macOS, WebView2
  on Windows) and shows the Angular app, which the API serves.
- **UI:** Angular 21 (standalone components, signals) with Angular Material, dark theme.
- **Input:** the shell reads the pad with SDL2 and streams presses to the page (server-sent events).
  The page turns them into keyboard behaviour: arrows for the focused control, A = Enter, B = Escape.
  Otherwise focus moves to the nearest control in that direction. The page ignores presses while its
  window isn't active.
- **Tooling:** everything runs and debugs in Rider. The .NET build builds the UI. For live reload,
  `npm run start:database` runs alongside the app.

## The world and club identity

The world (every country, its leagues, clubs, players and managers) comes **from outside the
game**: a file you provide, or data gathered from the internet. Each source has a re-runnable
importer that writes into the one database, with a review of every conflict with your edits.
There are no generated clubs or leagues. The whole database is editable as a sandbox, before and
during the career. See [data-model.md](data-model.md).

Most clubs won't exist in FL26, so playing a match in FL26 uses **two reserved slot clubs**,
`Career Home` and `Career Away`. Before each match the app writes that fixture's two clubs,
squads and lineups into them, and in Kick Off you always pick those two. Crests, kits and faces
are generic at first. Nothing else in the database is linked to the game: no career club or
player is matched to FL26's own clubs or players.

## Phases

**Phase 0: spikes (on Windows, before any real code)**
- S1 Result capture: a minimal `fl26career.lua` that logs `set_teams`, polls `match.stats()` in `display_frame` / `overlay_on`, and writes a result file when the match ends. Check normal time, extra time, penalties, and quitting mid-match.
- S2 Slot clubs: add the two `Career Home`/`Career Away` clubs with ~40 reserved players each through `livecpk` tables, start FL26, and check they appear in Kick Off with the written squads, lineups and attributes.
- S3 Hot reload: change the tables while the game runs and see whether a new Kick Off picks it up. If not, try the in-memory write from the module.
- S4 Match settings: force the match length, extra time, penalties and stadium from the module.

**Phase 1: foundation**
- Gamepad-native app shell (sections, tabs, focus, hint bar, quick-jump).
- The database (schema, migrations, in-memory load, batched writes, snapshots).
- The first importer (from the source you provide): the conversion profile to the PES ability set, derived values, source links, and the re-import review with three-way conflicts.
- The database: browse and edit every entity, bulk edits, the change log with undo.
- Starting the career: pick your manager and a club (or start unemployed); the season calendar is built from the database.
- *Status 2026-10-26: the first version of the database is built.* It has the database, the NewLife import
  (first import only), browsing and editing nations, leagues, clubs and players, the league
  structure editor, the change log with undo, snapshots, and gamepad navigation. Still to do:
  re-import with the conflict review, bulk edits, starting the career.

- *Status 2026-10-27: the career app is scaffolded* (`FootballLifeModing.Engine`,
  `FootballLifeModing.CareerDesktop`, the `fl26-career` UI, schema 4). It plays one league: the
  club's own, as a double round-robin on weekend dates, with a placeholder sim (Poisson goals from
  XI strength, scorers and assists by position and finishing). Working: starting a career, Continue
  to the next matchday, simulating your match or entering its FL26 score, the table and scorers,
  the XI and formation on a pitch, searching the world for players, shortlist, offers that a club
  accepts, counters or rejects, releasing players, weekly wages and gate money, board confidence
  and its target, the inbox, season end and the next season. Placeholders that only list what's
  planned: training, youth, staff, and parts of club, tactics and manager.
- *Status 2026-10-27, later (schema 5):* **contracts** (wage, length, release clause, squad status;
  generated for every player at the league's clubs, then kept), personal terms on transfers,
  renewals, paying off a released player, contracts running out on 30 June (other clubs keep most
  of the players they rely on); **growth** on 1 January and 30 June towards a hidden potential
  (shown to you as a range), faster the more a player plays (squad status stands in for minutes),
  decline from about 30, retirement; the **AI market**: each Monday of a window some of the league's
  clubs sign a player where their first team is thin (from anywhere in the world, free agents
  too) and now and then bid for one of yours, which you accept or reject. Growth and the market
  only cover the career's league for now; the rest of the world ages but doesn't change.

- *Status 2026-10-27, schema 6:* **match detail** for every match: line-ups, substitutions
  (injuries first, then up to 5), minutes, goals and assists, yellow and red cards, injuries with a
  length, and a rating for every player; stored as `player_match` and `match_event` in the result
  file's shape. **Player state**: fitness (a match takes up to about a quarter, 8 a day back),
  form from recent ratings, injuries, bans (a red is one match, five yellows one match). Tired,
  injured and banned players are left out or rotated by the AI; your XI is filled around them.
  Growth now uses each player's share of his club's minutes. **Awards**: player of the month,
  player and young player of the season, top scorer, team of the season.
- *Status 2026-10-27, schema 8:* **the match engine** (`Sim/MatchEngine.cs`) replaces the two
  Poisson draws of the old sim. A match is played minute by minute: each side's strength in each
  third of the pitch (`TeamRatings`, from where every player stands in the formation) and the
  manager's **instructions** (`TeamPlan`: mentality, pressing, defensive line, tempo, width,
  passing, counter-attack) decide how many chances each side makes, how good they are, and who
  keeps the ball; players tire as they go, which drags their level down late on; fouls, cards,
  injuries and substitutions follow. Each chance is kept with its quality, so a score that is
  already known (FL26) is fitted by choosing which chances went in. Every match now stores
  **statistics** (`match_stats`: possession, shots, on target, corners, fouls, expected goals).
  Calibrated against real football by the tests in `CareerTests`: about 1.6–1.3 goals, 3.7
  yellows and 0.11 reds a match, with home winning around 45% of level matches.
  **Watching a match** (`CareerGame.Live.cs`, `match_live`): the engine plays a few minutes at a
  time and keeps the match as JSON between calls, so you can pause, make substitutions and change
  the instructions from the next minute, and it waits for you at half-time and at the end. Each
  minute has its own randomness (`Seeded.Rng(seed, 20 + minute, fixtureId)`), so a match played in
  pieces comes out the same as one played at once.
- *Status 2026-10-27:* **crests, league logos and flags** (`FootballLifeModing.Api/Badges.cs`),
  kept in the repository under `data/badges` as one PNG per our own id (`clubs/145.png`), with
  `index.json` saying what each one is and where it came from — so they can also be put into FL26
  later. Club and league logos come from [football-logos.cc](https://football-logos.cc)'s image
  sitemap, which is saved whole as `data/badges/football-logos.json`; whatever it hasn't got is
  looked up as the lead picture of the club's Wikipedia article (forty titles a request, in the
  country's own language before English, and only when the file name or the article says it is a
  crest); country flags from flagcdn. Each club is tried under several names, because FL26 writes
  them its own way — its own, the one in `aliases.json`, the shortened one ("Sportverein Wörgl" →
  "SV Wörgl"), and the name without its prefix, with an initial matching the right club ("R.
  Madrid" is Real Madrid, not Atlético). The clubs FL26 renames outright ("Real Hispalis" is Real
  Betis) are named by hand in `aliases.json`, and `unmatched.json` keeps the list still to do.
  Nothing has to be found: a club without a picture is drawn from its initials. About 1,350 of
  the world's clubs end up that way — a third-tier side nobody has photographed, a reserve team —
  so a crest can also be **put on by hand**: open the club, the league or the country in the
  database app and the record's header carries its crest with "Crest…" and "Remove" beside it.
  The picture must be a PNG under a megabyte (the folder is PNGs by name, and a JPEG saved under
  a `.png` is a lie that works until something else opens it), and it is filed under the name the
  database has for that id, so a later re-import can still tell whether the id has come to mean
  another club and drop the crest if it has. "Remove" takes file and index entry both: a wrong
  crest is worse than none, because the initials never claim to be somebody else. Starting a career
  now picks the **country, then one of its leagues, then a club**, and the FL26 screen has a
  background run over every league in the database (`BadgeJob`), which can be stopped and started
  again.
- *The game link (FootballLifeModing.GameLink):* set-up (two slot clubs of 40 players cloned from
  a shipped squad into `livecpk\_FL26Career`, first in sider.ini, plus the `fl26career` module),
  export (both squads into the slots in order: XI, bench, rest; `career\next_match.lua`; the
  slot-to-player map in `game_link_player`), and import (the result file contract below, checked
  against the slot clubs and the export, applied as your result, then moved to `results\imported`).
  The API checks the results folder every 3 seconds. **Left for the user's game-data work:**
  `capture_result()` in the module (the score from the game, and S5's player stats), and an
  `IPlayerRecordWriter` that knows Player.bin's ability, position and skill fields (until then
  only names are written, and the slots keep the copied club's abilities).

**Phase 2: season engine**
- Calendar and fixture generation per league, AI lineup and substitution choices, the event-based match sim with full player-level output (see decision 1), tables, player and league stats, form.
- A sim calibration harness: run thousands of seasons and compare against real-football distributions (goals per match, home win rate, top-scorer totals, cards and injuries per club).
- Advance day by day; stop at your fixtures.

**Phase 3: game link (the first playable loop)**
- Export the matchday squads → you play in FL26 → the result is imported → the season continues.
- Scorer/card detail generated to match the real score until (or unless) memory decoding exists.

**Phase 4: squad management**
- Lineup, formation, captain, set-piece takers, all exported to the game.
- Fitness, injuries and suspensions (generated for AI matches and for yours).

**Phase 5: transfers, contracts and finances**
- Scouting, offers, AI transfer market, contract renewals, wages, budget, board expectations.

**Phase 6: player lifecycle**
- Growth and decline by age, potential and minutes played; retirement; youth intake (regens with generated faces, as Mod Studio does).

**Phase 7: the wider world**
- Season rollover, promotion and relegation, domestic cups, continental competitions, national teams (optional), job offers and sackings.
- **All of it is built.** Continental competitions and the confederations' rankings:
  [continental-competitions.md](continental-competitions.md). National teams, which turned out not
  to be optional: [national-teams.md](national-teams.md). The manager market — jobs falling open,
  applying, being approached, resigning and being sacked, and managing a country beside a club:
  [manager-market.md](manager-market.md). Promotion and relegation across parallel leagues:
  [split-level-promotion.md](split-level-promotion.md).

## Decisions (2026-10-26)

1. **World scope: every country in the world, with full player-level data for every match.** Every AI match produces the same kind of record as one you play: lineups chosen by the AI manager, substitutions, minutes, goals with scorer and assist, cards, injuries and a match rating for every player. That data drives player growth, form, value, transfers, awards and league stats across the whole world, not only at your club.
   - *How the sim works is to be discussed later. The notes below are placeholders, not decisions.*
   - The match sim is an event model, not a full 3D sim. It works in short time slices. In each slice, possession and chance creation come from the two lineups' attributes and tactics. Each chance goes to a player, weighted by position and attributes, with an assist candidate. Cards, injuries and fatigue come from rates per player. Ratings come from each player's actions in the match.
   - Budget: with every country, a season has roughly 80–120k matches. At ~1 ms per match and run in parallel, a whole season is around a minute of CPU spread over the days it's played. A busy weekend (~3–5k matches) takes a second or two.
   - Your own matches use the real FL26 player stats (S5, which the user is working on separately). Until that's ready, the same sim fills in the details to fit the real score.
3. **Player growth also comes from how they play in your matches.** So per-player stats from FL26 matches (minutes, goals, assists, rating if one can be found) become a real requirement. This makes memory decoding of the match's player stats a Phase 0 spike (S5), not an optional extra.
4. **Job career:** offers, sackings and board expectations. The manager is an entity of their own, separate from any club, with a reputation that drives offers.
5. **Real dates:** a real calendar with transfer windows, international breaks and contract dates. The engine advances day by day.

**Phase 0 addition:**
- S5 Player match stats: **being done separately by the user** (reading the in-memory match record: scorers, assists, cards, substitutions, minutes, ratings). This app doesn't depend on how it's read. It only depends on the result file below, so either side can change without the other. Until S5 lands, the module writes the score-only part, and the sim fills in the player detail.

### Result file contract (`SiderAddons\career\results\<fixture>.json`)

```json
{
  "version": 1,
  "fixture": "2026-08-15-epl-0004",
  "home_team": 101, "away_team": 117,
  "home_score": 2, "away_score": 1,
  "pk_home": null, "pk_away": null,
  "period_reached": 2,
  "finished_at": "2026-10-26T19:04:11Z",
  "players": [
    { "player": 34512, "team": 101, "started": true, "minute_on": 0, "minute_off": 90,
      "goals": 1, "assists": 0, "yellow": 0, "red": 0, "injured": false, "rating": 7.5 }
  ],
  "events": [
    { "minute": 23, "type": "goal", "team": 101, "player": 34512, "assist": 34101 },
    { "minute": 61, "type": "yellow", "team": 117, "player": 40021 },
    { "minute": 70, "type": "sub", "team": 101, "player_off": 34588, "player_on": 34601 }
  ]
}
```

- `players` and `events` may be missing or empty: score-only mode.
- `player` and `team` are the game's own ids (the ones the app exported).
- Any extra fields are kept and ignored, so S5 can add more (shots, passes, distance) without breaking the importer.

- *Status 2026-11-04, schema 23 and 24:* **club finances** ([economy.md](economy.md)) and
  **loans** ([loans.md](loans.md)). Every club in the world now earns from its gate, its
  broadcasters, its sponsors and owner, from prize money and from European nights, pays its wages
  and what it costs to run every Monday, and gets next season's budgets from what it earned this
  one — so a club that is relegated has less to spend and one that wins has more, and the world's
  money is no longer frozen at what it was on day one. Loans move a player to the club he plays
  for and keep who owns him, when he goes back and what share of his wages each club pays; you can
  borrow, send one out and recall him, and the world's clubs lend their surplus youngsters out
  wherever they trade. What is still to do is in [roadmap.md](roadmap.md).

- *Status 2026-11-04, schema 25:* **training and staff**
  ([training-and-staff.md](training-and-staff.md)). A club's coaching is a number read off its
  standing everywhere in the world, and real people — an assistant, up to four coaches, a
  goalkeeping coach, a fitness coach, a physio and a head of youth — at the club you manage, made
  at the quality its standing says it has had all along the moment you walk in. You hire and sack
  them from a market of men out of work, and their wages are part of the club's bill. The squad
  trains at one of five things, at one of three intensities, and each player may work on something
  of his own: it decides how fast players come on and which abilities rise, how much fitness they
  get back each day, how often one is hurt in training and how long he is out, how good the youth
  a club brings through are, and how sure you can be of what a player will become.

- *Status 2026-11-05:* **the career runs on its own clock.** There is no "next season" to press:
  Continue is the only button, and the season that has ended is begun again by the press that
  would have started it, landing you on 1 July with the summer window open. The career stops where
  there is something to read or to do — the end of a season, which opens the league's own screen
  with the final table and who went up and down, and the day a transfer window opens — and running
  on to a day you choose now crosses a season's end rather than refusing at it.

- *Status 2026-11-09:* **the other dugouts** ([managers.md](managers.md)). Every club in the world
  is managed by somebody with a style of his own — possession, gegenpress, counter-attack, a low
  block, direct, wing play, a youth project, or no strong opinion — drawn from the career's seed, so
  nothing is stored and the same man is in that dugout all career. It decides the shape his side
  plays, the instructions the match engine plays it with, which places his squad is short of, and
  which of two players of the same level he signs: the youth project's nineteen-year-old against the
  low block's thirty-three-year-old, the counter-attacker's pace against the possession manager's
  passing. It replaced the club's id modulo three for a formation and modulo six for a plan, which
  gave every league the same three shapes in the same order for no reason at all.

## Saved careers (built 2026-10-29)

A save is a database of its own: a copy of the world taken when the career began, in
`<data>/saves/<name>.fl26db` (Api.SaveStore). The world file stays a clean template that the
database app owns and no career ever writes to, so careers cannot tread on each other and a
broken one can be deleted without touching anything else.

- The career app opens the save played most recently, or the world itself when there are none.
- **The new-career page reads the world, not the open save** (fixed 2026-11-05). A new career is
  the world copied, so the chooser has to offer what the world holds: a save is the world as it
  was when *that* career began, and reading it offered leagues whose divisions had since moved and
  hid ones the world has gained since (Moldova's Liga 1, still split into its two source groups of
  six, and Liga 2, which the save predated). `World.RunOn` opens the world **to read only**, so
  showing it never migrates or writes the template the database app owns; a world that cannot be
  read that way falls back to the open database, which is what used to be read in every case.
- **Saved careers** (`/saves`) lists them with their manager, club and date: load, rename, delete.
  The open save cannot be deleted.
- A career begun before saves existed lives in the world file. The first time the career app opens
  such a database it is moved into a save named after the club, and the world gives the career up.
  That happens once, and nobody loses the season they were in.
- Copies are made with SQLite's own `VACUUM INTO`, which is consistent even while the world is
  open, and compact: a fresh save is about 155 MB, a season played about 245 MB.
