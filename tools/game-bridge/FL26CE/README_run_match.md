# run_match.ps1 - one action for the external app (FL27)

**Full contract (input squad json, output json, exit codes, preconditions): `APP_INTEGRATION_CONTRACT.md`.** This file is the short version.

## A career match (the app)

In the app: on **FL26** give the game folder and press **Use the match runner**, then on match day press **Play match**. By hand:
the app's export writes `<FL folder>\SiderAddons\career\squad.json`. Then:

    powershell -NoProfile -ExecutionPolicy Bypass -File play_career_match.ps1 -Squad <FL folder>\SiderAddons\career\squad.json -GameDir <FL folder>

With `-GameDir` (the app passes it) and one administrator prompt, `launch_game.ps1` first checks that the world `_FL26AppWorld` is
active, gives the slot clubs the crests and kits of the two clubs when the game is closed (the crest pngs go into that world's files,
the kits into the Kit Server's `map.txt`), starts Sider and the game, and presses through to team selection. The squads are written
through Cheat Engine if its bridge is running, otherwise directly (`native_squad.ps1`). Without `-GameDir` the game must be at its
main menu already, with Cheat Engine running.

It then runs `run_match.ps1` (`-RunnerDir`, the game folder's copy) with that file and `deliver_result.ps1` writes
`career\results\<fixture>.json`, which the app imports by itself. Player ids are the app's slot ids all the way through. If the stats
can't be read, the score alone is delivered. Not delivered: cards, injuries, ratings, goal minutes; substitution minutes are estimated.
The app's match length, extra time and penalty rules aren't applied by the runner. The game starts fixed slots of the test clubs in
its own 3-5-2, so the export puts your eleven into those slots (`RunnerSquad.Arrange`; not yet seen in a match).
Run once in the game (2026-11-30, by hand, not from the app): start to full time worked and the score was delivered; reading the
player stats failed part way (the highlighted row was lost). Crests showed in the game on the second try.

Team selection (2026-12-01): the lists are sorted by name, so the runner selects the placeholder clubs ("App Test Clubs 01/02") first,
pressing the remembered number of Down keys in one call (`selection_cache.json`, defaults league 18, home club 1, away club 2) and
checking once by OCR; it scans row by row only when that misses. Then `native_squad.ps1 -Names` writes the real club names and 3-letter
codes into the club records (found by the placeholder name and checked by their squad list; the code only if the field holds a
3-letter code). Not yet seen in the game: whether the scoreboard and line-up screens then show the new names.
Input lock (2026-12-04, not yet run in a match): `probe_keys.ps1` locks the keyboard and mouse while it sends keys; for the app's
matches the squad write and the whole selection are one locked call (`-WriteSquad`). `pad_mute.ps1` makes the controllers read as
idle inside the game's memory from its start until kick-off, and again from full time until the stats are read (no files or devices change; watchdog 420 s; `-Off` or closing the
game undoes it). Never switch gamepad devices off instead: a handheld's built-in pad can't be switched back on without a reboot.

Abilities: `RunnerSquad.OurAbilityInSlot` maps our 25 abilities into the game's memory slots. Verified 2026-12-02: the 60 real players
dumped from the game (real_squads.lua) against the same players in the real world database (world_snapshot\world.fl26db) match on
59/60 for each of the 25 slots. A career built on a database with real abilities therefore gives the game the real ratings; the
generated test career has one value for every ability of a player, which is why its ratings looked wrong.

Call (the script elevates itself with one UAC prompt, or start the app as administrator; start it detached):
    powershell -NoProfile -ExecutionPolicy Bypass -File C:\Games\spfl26\FL26CE\run_match.ps1 [-SquadJson <file>] [-Status <file>] [-Out <file>]
        [-SquadSpec <lua>] [-SkipSquads] [-NoCollect] [-MatchTimeoutMin 0] [-NoReturnToMenu]
        [-HomeLeague <regex> -HomeClub <regex> -AwayLeague <regex> -AwayClub <regex> -HomeName <text> -AwayName <text> -ExpectHomeId <id> -ExpectAwayId <id>]
        [-AtLeagueScreen] [-AtMatchMenu] [-AttachToFinished]

Preconditions: FL27 running (elevated) at the MAIN MENU; Cheat Engine running with fl26_ce_bridge.lua loaded (only for the squad write);
Sider module fl27result.lua loaded (it is in sider.ini). Do NOT launch it from inside Cheat Engine's os.execute (that blocks CE's bridge;
use `start "" powershell ...`).

Sequence: Kick Off menu -> write both squads (before team selection) -> select the clubs by reading the highlighted name with OCR
(default "App Test Clubs 01/02", team ids 71581/71582; any club works with -HomeClub/-AwayClub, then use -SkipSquads and set -Expect*Id)
-> kick off -> wait for Sider bridge\result.json (reason MatchEnd, newer than kick-off, team ids equal -ExpectHomeId/-ExpectAwayId when known)
-> collect_match_stats.ps1 (retries while the post-match screen is not ready) -> clean the names against the squad -> back to the main
menu -> write -Out.

Status file (-Status, default run_match_status.json): {state, message, updated_at, started_at}; states: starting, to_team_selection,
writing_squads, selecting_teams, kickoff, waiting_match, collecting, done, failed.
Result file (-Out, default run_match_result.json): see the contract.
Exit codes: 0 ok | 1 game not running | 2 not elevated | 3 not at main menu | 4 squad write / squad json failed | 5 team selection failed |
6 no result within the timeout | 7 stats collection failed | 9 unexpected.

New (2026-11-24, untested in game): -NativeWrite (squads without Cheat Engine, native_squad.ps1); set_kits.ps1 (real kits through the Kit Server map).
Tested offline only: squad json -> Lua spec conversion, name cleanup (names_lib.ps1, 25/26 names matched on the last real result), set_kits logic on a copy.

Test helpers (not for production): -AtLeagueScreen / -AtMatchMenu start from a later screen; -AttachToFinished only runs the collector on a
match that has already ended; halftime_watch.ps1 presses Enter twice at half time (the user wants no half-time handling in production).
Squad sources: squad json (app) -> squad_from_json.lua (generated); or -SquadSpec two_clubs_spec_app.lua (generated players Alpha/Beta) or
two_clubs_spec_real.lua (real Chornomorets/Polissia squads from real_squads.lua; player ids 186535-186564 = club 01, 186565-186594 = club 02).
Known gaps: avg speed / dribble distance are often unreadable at 1600x900 (reported as 0 with low_confidence_fields); result context ids
are only filled when the Sider module was loaded before team selection (normal start); kits are borrowed; see the contract section 6.

## League data switch (per match)
The app's squad file carries competition (id, 
ame, kind league|cup|continental, code). Before the game is started,
play_career_match.ps1 calls <runner>\world_link\apply_match_link.ps1 -SquadJson <squad.json>, which writes the scoreboard, referee,
ball, sleeve badge and stadium lines for that competition and, while the game is closed, patches its name and logo
(set_league_name.ps1). A missing script or squad field only logs a line; the match goes on with the game's data as it is.
With the game already running the name is not changed (the game reads it at its start).
## Match rules, ratings and run end (2026-12-07)
- The squad file has `rules` (minutes, extra_time, penalties, leg, aggregate_carry) from the app. `modules\matchset.lua` (Sider's
  `set_match_settings`) reads it for Kick Off matches (tournament 65535) when the export is under 3 hours old and sets the game's
  extra time and penalties from it; what it set is in `bridge\matchset.log`. `set_match_time` exists too (not used: cups are 90).
  Untested in a real match. The second leg's starting score and the formation (positions) are NOT done: Sider has no formation
  event, and the formation field in the game's memory is not found yet.
- Ratings: `auto_collect_stats.ps1` reads the game's rating (the number at the right of each row of the list) with Windows OCR on the
  enlarged cell and puts it in each player (`rating`); `deliver_result.ps1` passes it on, the importer uses it instead of the sim's.
- `run_match.ps1` ends the run when the game process (FL_2027) is gone for ~10 s before full time, so the app is not left "in progress".
- The stats page opens on the user's own team: `run_match.ps1` matches each page to the squad it fits best (home/away swapped when needed).
- `collect_match_stats.ps1` tries the page read once more after exit 7 (keys lost or doubled).

## Formation (2026-12-11)

The career's formation is the rule for **both sides**, written into the game's files before it starts; nothing is set in the menus.

- `squad.json` carries `formation {name, row: 0, career, places}` per side: `places` is 11 of `[position, depth, width]`, place 0 the keeper (`RunnerSquad.PlacesOf`).
- `launch_game.ps1` calls `set_formations.ps1`, which writes them into both tactics of each slot club in the app world's `TacticsFormation.bin` (the first original is kept as `.original`). A failure is logged and the match goes on.
- Which squad slot takes which place is the club's lineup order in `PlayerAssignment.bin` (`RunnerSquad.StartSlots`, `BenchSlots`); `Arrange` puts each man in the slot of his place.
- All the career's formations are written as they are (a flat 4-4-2 too).
- Proved on the lineup screen with a hand-written 5-3-2 (2026-12-10); `set_formations.ps1` itself is checked on copies of the files only.
- The old menu route (`select_formation.ps1`, row > 0) is no longer used by the app.
## Tactics (2026-12-11)

`launch_game.ps1` calls `set_tactics.ps1`, which writes both sides' `game_plan` into the app world's `Tactics.bin`
(the first original is kept as `.original`; a null setting gets the world's own value back). No menu steps. The
advanced instructions are not applied. The menu route below stays off unless `menu_game_plan.flag` exists.
## Tight marking (2026-12-11)

The match day screen picks one of the opponent's outfield starters; `squad.json` then has `mark {place, name}` on the
user's side. `run_match.ps1` holds the kick-off key, runs `set_marking.ps1` at the match menu (it writes Defence1 =
tight marking on that place into the running game; log `set_marking.log`), then kicks off. A failure never stops the
match. Checked on saved game memory only: not yet run in the game, and its effect in play has not been seen.

## Game plan (2026-12-10)

**Switched off.** The menu step runs only while `menu_game_plan.flag` exists in the runner folder. Without it the match
starts as before and the game plays its own tactics. The faster route, writing `Tactics.bin`, is being worked out
(`HANDOFF_GAME_PLAN.md`, section 6).

- `squad.json` carries `game_plan` per side, translated from the career's instructions (`HANDOFF_GAME_PLAN.md`, section 5). After the formation, `select_game_plan.ps1` sets the pad side's ten settings in "Действия при атаке" and "Действия при защите" (screens: section 6), reading every value back. A `null` is skipped. Anything unrecognised is reported in the run state (`game_plan`) and the match still kicks off.
- The menus leave the focus on "План игры", so `Set-KickOffFocus` moves to "Розыгрыш мяча" and checks it before the kick-off Enter (also after the formation step).
- Not applied: the advanced instructions, and the opponent's tactics.
- `test_select_game_plan.ps1` (elevated, game at the match menu) tries it on its own, without kicking off.
- Run live once with the pad on the away side: set and kicked off, but it took 181 s (the aim is under 60). The home side has not been tried.

## Kits
A club's kit is the folder of the kit library (SiderAddons\content\kits\_FL26Megapack\<league>\<club>) named like the club (spelling variants and a leading FC/NC/SC are tolerated). A club with no such folder (Dynamo Kyiv, Shakhtar Donetsk) wears the world's placeholder kit. To choose a kit yourself, add a line Club name = League\Kit folder to kit_overrides.txt in the runner folder (see kit_overrides.example.txt); it wins over the automatic choice. A new kit is a folder with g1, p1, p2, p3 (each a config.txt and .ftex files), as the existing ones have.
