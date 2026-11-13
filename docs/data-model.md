# FL26 Career Mode: data model

Status: draft, 2026-10-26. Companion to [career-mode-plan.md](career-mode-plan.md).

## Principles

1. **The world comes from outside the game.** The world covers every country, so it comes from
   external data: a file you provide, or data gathered from the internet. It doesn't come from
   FL26's tables. FL26 is only where your own matches are played.
2. **One database: the world is the career.** There's a single long-lived database. It starts as
   the imported world, you edit it as a sandbox, and the career runs directly on it: ageing,
   transfers and results change the same records you edit. Every edit, made at any time, is
   immediately part of the career. There's only one career, so there's no separate "world pack"
   and "save".
3. **Imports are repeatable, not one-off.** A source can be imported again at any time to bring in
   updates. Each record remembers where it came from. A re-import updates what changed at the
   source and asks you about every conflict (see "Importing").
4. **Only real clubs and leagues.** Nothing is invented: every nation, league and club exists
   because a source or you created it. Leagues are only as deep as your data.
5. **Our own ids, not game ids.** Every entity has its own id. Game ids only exist at export time
   (see "Mapping to the game").
6. **The game's attribute set is the canonical one.** Player abilities, skills, positions and
   playing styles are the PES/FL26 ones, on the same scales (40–99 abilities, 0–2 position
   ratings, …). Importers convert whatever their source uses into this set. Export to FL26 is then
   lossless, and the sim reads the same numbers the game plays with.
7. **Derived values are filled in, then they're yours.** Where a source lacks a per-record field the
   career needs (potential, wage, contract end, personality, club finances), the importer
   derives it from what is known. It's marked as derived, shown in the database and editable like
   anything else. A later import that brings a real value for it replaces it without asking.
8. **The model is plain C# data,** with no ORM types in it, in `FootballLifeModing.Domain`. The rules
   live in services and the engine, not in the entities. The database and the career use the same
   model and the same validation.

## Scale (every country)

These are rough targets to size the engine and the save against. The real numbers depend on the source:

| | approx. |
|---|---|
| Nations | ~210 (all FIFA members) |
| Leagues (all divisions) | 400–600 |
| Clubs | 8,000–12,000 |
| Players | 200,000–300,000 |
| Matches per season | 80,000–120,000 |

This is about 5× the FL26-sized world assumed before. It changes the sim budget and the save
size. Both are noted in the sections concerned.

## The database (sandbox)

- **Everything is editable:** nations, competitions and their formats, clubs, players, managers,
  contracts, finances, calendars and season dates. You can add or delete records, and move a
  player or a manager to another club.
- **Before and during the career:** there's one database, so the same database app works on it before the
  career starts and at any point while it runs. An edit during the career takes effect at once,
  for example a corrected ability is used in the next simulated match.
- **Checked like the game checks:** the database uses the same rules as the career. A league needs a
  valid club count, and a player needs a valid position set. Squads that become too big or too
  small get a warning, not a block.
- **Bulk edits:** a filter plus a change applied to everything it matches. For example "all
  players of club X: stamina +3", or "move league Y one level down".
- **Change log:** every edit is recorded (`EditLog`: date, who (you / import / career), record, field,
  old value, new value), so you can see what you changed and undo it.
- The database follows the same gamepad-first UI as the rest of the app. Typing values with a pad is
  slow, so keyboard and mouse are fully supported here too.

## Importing

An **importer** per source turns its data into our entities. It's re-runnable and produces an
**import review** before anything is written.

| Entity | Required from the source | Derived if the source lacks it (principle 7) |
|---|---|---|
| `Nation` | name, ISO/FIFA code, confederation | reputation |
| `Competition` | name, nation or confederation, kind, level, format, clubs | promotion/relegation links, qualification links, season dates, prize money |
| `Club` | name, nation, league | short name, reputation, stadium capacity, finances |
| `Player` | name, birth date, nationality, club, positions | the 26 abilities (from the source's ratings via a conversion profile), skills, playing style, potential, personality, contract end, wage, value |
| `Manager` | name, nationality, club | attributes, reputation, preferred formation |

- **Identity:** each record keeps `(Source, SourceId)` links, and one record can be linked to
  several sources. Records are matched by those links. On a first import, if there's no link,
  matching is by name + nation (+ birth date for people), and you confirm uncertain matches.
- **Conflicts:** for each field, the database keeps the **last imported value** next to the
  current one. On re-import, a field is checked three ways (last imported value, current value,
  new source value):
  - If the source didn't change the field, nothing happens. Your edit or the career's change stays.
  - If the source changed it and you (or the career) never touched it, it's updated automatically.
  - If the source changed it **and** the current value differs from the last import, because you
    edited it or the career changed it (a transfer, ageing), it's a **conflict**. The review lists
    it with all three values, and you pick per field. Bulk choices are allowed ("keep mine for
    all of this club", "take the source for all heights").
- **New and missing records:** new clubs and players are listed for you to accept. A record
  missing from a new import is never deleted automatically. It's listed as "gone from source",
  and you decide.
- **During a running career:** a re-import goes through the same review. Accepted changes are
  applied between days, never in the middle of a match day.
- **Abilities from other rating systems:** a **conversion profile** maps the source's ratings
  (e.g. FIFA/FC-style face stats and sub-stats) to the 26 PES abilities, position ratings and skills.
  Profiles are data, so they can be tuned without code changes.

## Entities

### World and people

**Nation** — `Id, Code, Name, Confederation, Reputation`

**Club** — `Id, Name, ShortName, NationId, Reputation (0–100), StadiumCapacity, Facilities (training, youth), Finances, Board, ManagerId?, CurrentLeagueId`
- `Finances`: `Balance, TransferBudget, WageBudget` plus a transaction ledger (below).
- `Board`: `Confidence (0–100), Expectations (league position, cup round, finances, youth)` for the current season.
  Built as `career_objective`, a row a competition, written once and judged as written
  ([objectives.md](objectives.md)); league position, cup round and finances are there, youth is not.

**Player** — `Id, Names (full, shirt, short), BirthDate, NationId, HeightCm, WeightKg, StrongerFoot, WeakFootUsage, WeakFootAccuracy, InjuryResistance, RegisteredPosition, PositionRatings[13], PlayingStyle, Abilities, Skills, Potential, Personality, Retired`
- `Abilities`: the 26 PES abilities (40–99), stored as a fixed struct, not a dictionary.
- `Skills`: one bit set (the ~45 PES skills).
- `Potential`: hidden 40–99 cap, plus a growth curve type (early or late developer).
- `Personality`: a few traits (professionalism, ambition, temperament, loyalty) that drive growth, discipline, transfer wishes and morale.

**PlayerState** (changes daily, kept apart from the player so it's cheap to save) —
`PlayerId, Fitness (0–100), Sharpness, Morale, Form (0–7, the game's scale), InjuryId?, SuspensionMatches per competition, YellowCardsAccumulated per competition`

**Manager** (the user and every AI manager) — `Id, Name, NationId, BirthDate, IsUser, Reputation, Attributes (tactics, motivation, youth, discipline, transfers), PreferredFormation, PreferredStyle, ClubId?, Unemployed since`
- There is one manager — you. `career.reputation` is the number, 0–100 on the same scale a club's
  standing is read on, and `career_reputation` is every move it has made with the working behind
  it ([reputation.md](reputation.md)). The attributes above are not built.

**Staff** (later phase) — assistants, coaches, scouts, physios: `Id, Name, Role, Attributes, ClubId, Contract`.

### Contracts and transfers

**Contract** — `Id, PersonId, PersonKind (Player | Manager | Staff), ClubId, Start, End, Wage (per week), SigningBonus, ReleaseClause?, Bonuses (appearance, goal, promotion), SquadStatus (key, regular, rotation, backup, youth), IsLoan, ParentClubId?`
- A player has at most one active employment contract. A loan is a second contract with `IsLoan` that points to the parent club's contract.
- Managers are sacked by ending their contract early, which writes a compensation transaction.

**TransferOffer** — `Id, PlayerId, FromClubId, ToClubId, Kind (transfer | loan | free), Fee, Instalments, SellOn %, Status (pending, accepted, rejected, countered, withdrawn), CreatedOn, ExpiresOn` plus the offered **ContractOffer** for the player once the clubs agree.

**TransferRecord** (history) — `PlayerId, From, To, Date, Fee, Kind`.

**Shortlist / ScoutReport** — `ClubId, PlayerId, KnownAbility (range), Notes, Date`. A user can see a player's real numbers only to the level their scouting knows them.

### Competitions

Competition **definitions** (the rules) are separate from **editions** (one season of them).

**Competition** — `Id, Name, Kind (league | cup | continental | super cup | international), NationId? / Confederation?, Level (division), Format, PrizeMoney, Calendar rules`
- `Format`: a list of **stages**: league (clubs, legs, tiebreakers), group stage (groups, size, legs, who goes through), knockout (rounds, legs, extra time, penalties, away goals), league phase (Swiss).
- League links: `PromotesTo`, `RelegatesTo`, number of clubs up and down, play-offs.
- Qualification links: e.g. "league A positions 1–4 → continental C".

**CompetitionEdition** — `Id, CompetitionId, Season (e.g. 2026/27), Participants (clubs and seeds), Status`

**Stage → Group / Round → Fixture**

**Fixture** — `Id, EditionId, StageId, GroupOrRound, Leg, Date, KickOffTime, HomeClubId, AwayClubId, Venue, Status (scheduled, played, postponed), PlayMode (simulated | played in FL26), ResultId?`

**Standing** — computed from results, with a cached table per group kept for speed: `ClubId, P, W, D, L, GF, GA, Pts, Form`.

### Matches

**MatchResult** — `FixtureId, HomeScore, AwayScore, PkHome?, PkAway?, DecidedBy (normal, extra time, penalties), Attendance, Source (sim | FL26 | FL26 score only + sim detail)`

**PlayerMatchStats** — `FixtureId, PlayerId, ClubId, Started, MinuteOn, MinuteOff, Position, Goals, Assists, Yellow, Red, Injured, Rating` plus the optional extra fields from FL26 (shots, passes, …).

**MatchEvent** — `FixtureId, Minute, Type (goal, own goal, penalty, yellow, red, sub, injury), ClubId, PlayerId, SecondPlayerId?`

**MatchLineup** — the 11 + bench + formation each club used, so the history can show it and the sim can learn the AI's preferences.

This is the same shape as the FL26 result file in the plan, so an imported match and a simulated one are stored identically.

### Calendar

**GameDate** — the career's current date. Time moves one day at a time.

**CalendarEvent** — `Date, Kind, Scope (world, nation, competition, club)`. Kinds: transfer window opens/closes, international break, season start/end, draw, board meeting, contract expiry, end-of-season awards, youth intake day, preseason.

Each nation has a **season template** with real dates: the league start and end, winter break, transfer windows (e.g. England: summer from mid-June to 1 September, January 1–31). Fixtures are placed on real weekend/midweek slots, with clashes and international breaks avoided.

### Season stats and history

**PlayerSeasonStats** — `PlayerId, Season, ClubId, CompetitionId, Apps, Starts, Minutes, Goals, Assists, Yellow, Red, AvgRating`. Updated after every match, so leaderboards don't scan match rows.

**History** — final tables, winners, awards (player and manager of the season, top scorer, team of the season), records, club honours, manager career history (clubs, dates, trophies, sacked or resigned).

### Inbox

**Message** — `Id, Date, Kind (news, offer, board, injury, scout report, job offer, …), Subject, Body, Links (player, club, fixture, offer), Read, ActionRequired`

### Import and edit bookkeeping

**SourceLink** — `EntityKind, EntityId, Source, SourceId`

**ImportedValue** — `EntityKind, EntityId, Field, Source, Value, ImportedOn`, the last imported value of each field, used for the three-way check on re-import.

**EditLog** — `Id, Date, Origin (editor | import | career), EntityKind, EntityId, Field, OldValue, NewValue`. Career changes are logged only for the fields the import checks (so it can tell "the career changed this"), not for daily state like fitness.

### Finances

**Transaction** — `ClubId, Date, Kind (wages, transfer fee, prize money, gate receipts, TV money, sponsorship, compensation, bonus), Amount, Reference`. Club balance = the sum of its transactions. Monthly wages and match-day income are written as one transaction each per club, so the ledger doesn't explode.

## The database file

- **One SQLite file** (`world.fl26db`) holds the world, your edits, the career state, the import
  links and the edit log. A `Meta` table records the schema version, app version, career start
  date, the user's manager id and the random seed.
- **While playing, the whole world is in memory.** About 300k players, 12k clubs and ~120k
  fixtures a season is a few hundred MB of RAM, which is fine for a desktop app, and the day loop
  and the sim never wait on the database. Changes are written back in batches, in one transaction,
  on a background thread. Database changes are written at once.
- **Snapshots instead of save slots:** there's no clean "start state" (principle 2), so the app
  takes **snapshots**, which are full copies of the file. It takes one automatically before every
  re-import, before every bulk edit, and on a schedule (e.g. weekly in game time). You can also
  take one by hand. Restoring a snapshot replaces the current database, after taking a snapshot
  of the current one first. Old automatic snapshots are pruned.
- **Safe writes:** SQLite in WAL mode. Snapshots use SQLite's online backup, so they're consistent
  while the app runs.
- **Schema migrations:** numbered SQL migrations applied on open, with a snapshot taken first. A
  file from a newer app version is refused, not opened.
- **Data access:** Dapper with hand-written SQL and bulk inserts, not EF Core change tracking.
- **Growth over time:** per-match rows (`PlayerMatchStats`, `MatchEvent`) are about 5 million a
  season at this scale. They're kept for the current season and the previous one. Older seasons
  keep only `PlayerSeasonStats`, history and the user's own matches in full. That keeps the file
  to around 1 GB after 20 seasons. Per-match detail for minor leagues may later be kept for the
  current season only.

## Mapping to the game (export)

Most career clubs and players won't exist in FL26 at all, so the export doesn't map to the
game's own clubs. It uses **two reserved slot clubs** that the app owns:

- `Career Home` and `Career Away`: two club records in `Team.bin`, plus a reserved block of
  `Player.bin` records (about 2 × 40 players), written into a `livecpk` root the app owns.
- Before each match you play in FL26, the app writes the two clubs of that fixture into the
  slots: name, short name, manager, players (names, abilities, positions, skills, age, form,
  height and weight), squad order (the first 11 = the chosen XI) and shirt numbers.
- In FL26 you always pick `Career Home` vs `Career Away` in Kick Off, so there's nothing to look up.
  The Lua module checks the slots hold the expected fixture before it lets the match count.
- Our player ids are mapped to slot positions for the match, and the result import maps the stats back.
- **Not covered by this:** crests, kits, stadiums and player faces. Players get generic faces, and
  the slot clubs get generic kits. Writing kits and crests per match through Kit Server /
  livecpk is a later phase.
- **No other link to the game (decided 2026-10-26):** the two slot clubs are the only place the
  game sees the career, and their squads are replaced completely before every match. No career
  club or player is matched to a real FL26 club or player, so the database keeps no FL26 ids
  (schema 2 dropped `club.in_game`, `club.game_team_id` and `player.game_player_id`).

## Implemented so far (checked against schema 28, 2026-11-09)

- Tables `nation`, `competition`, `club` and `player` are generated from the field schemas in
  `FootballLifeModing.Domain/Schema`. Every column is one editable field. Player abilities,
  positions and skills are one column each.
- `player.level` is a rough sorting number (`PlayerLevel`): the mean of the ten best outfield
  abilities, or a keeper's mean goalkeeping ability minus 8. It stays only until the career has
  position ratings.
- `source_link`, `edit_log` and `import_issue` exist. `ImportedValue` (the three-way re-import
  check) doesn't exist yet, so a database refuses a second NewLife import.
- League structures are still JSON files in `data/structures/`, not tables.
- **What a match leaves behind is tiered** ([match-detail.md](match-detail.md)): every league
  keeps the headline numbers per player per match (`player_match` — goals, assists, cards,
  minutes, rating), and only the club you manage keeps the rest (`player_match_detail` — shots,
  passes, key passes, dribbles, tackles, duels, saves). The world writes about 222,000 of the
  first a month and 40 of the second.
- Everything from the career itself is in `career_*` tables on the same file, about fifty of them:
  the career row, fixtures, cup ties (`career_cup_tie`), continental matches (`career_cont_match`),
  jobs, loans, staff, national squads and the rest. The entity shapes above are the plan's names;
  the tables are the real ones.

## Open decisions

1. ~~**Ability growth granularity**~~ — **settled: yes.** `player_growth.fraction` (REAL) carries the part of a level a player has earned but not yet shown, so small gains add up while only the whole number is shown and exported.
2. ~~**National teams**~~ — **settled: in scope, and built.** See [national-teams.md](national-teams.md): `career_national_squad`, `career_international`, and a national job held beside a club one.
3. **History depth:** is the retention above (full match detail for 2 seasons, totals forever) enough?
4. **Unknown abilities:** should scouting hide other clubs' players' real numbers (as above), or show everything?
