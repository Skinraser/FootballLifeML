# External app <-> FL27 : integration contract (v2, 2026-11-24)

One call = one match: **squads in -> match played in the game -> result + per-player stats out.**
Verified end to end on 2026-11-17 (real Chornomorets / Polissia data on the placeholder clubs, 0:1, 13+14 players, ok=true).
Supersedes the match-start parts of `HANDOFF_EXTERNAL_APP_MATCH_DATA.md` (that file still documents the stats collector in detail).

## 1. The call

```
powershell -NoProfile -ExecutionPolicy Bypass -File C:\Games\spfl26\FL26CE\run_match.ps1
    -SquadJson <squad.json> [-Out <result.json>] [-Status <status.json>] [-MatchTimeoutMin 0] [-NoReturnToMenu]
```
* Start it **detached** (do not wait on it from a thread that must stay responsive; a match takes as long as the user plays).
* It elevates itself (one UAC prompt) unless the app already runs as administrator. The game runs as administrator, so input into it
  is only possible from an elevated process.
* Poll `-Status` (JSON, rewritten at every step): `state` = starting | to_team_selection | writing_squads | selecting_teams |
  formation | game_plan | kickoff | waiting_match | collecting | done | failed, plus `message`, `updated_at`, `started_at`.
* `game_plan`: each side of `squad.json` has a `game_plan` object (fields and values: `HANDOFF_GAME_PLAN.md`, sections 3, 5 and 6).
  **Applied only while `menu_game_plan.flag` exists in the runner folder (off by default).**
  Only the pad side's is applied; the advanced instructions are not applied yet. Messages: `setting the game plan: …`, then
  `game plan set in N s` or `game plan not set, the game plays its own: <why> (N s)`. The match kicks off either way. If the
  kick-off tile cannot be found afterwards, `state` = kickoff asks the user to press it.
* When `state` is `done` or `failed`, read `-Out` (always written, also on failure).

### Preconditions (the app must make sure, the script checks what it can)
1. FL27 is running (started through Mod Studio / the launcher, as administrator), world `_FL26AppWorld` active, game at the **main menu**.
2. Cheat Engine is running with `fl26_ce_bridge.lua` loaded (squads are written through it; `alive.txt` must be fresher than 15 s).
   -> exit 4 with a clear message if not.
3. Sider module `fl27result.lua` is registered in `sider.ini` (it is).
4. Screen 1600x900, Russian UI. The keyboard is used (the user should not type during team selection / stats reading).
5. The user plays the match (or skips it) to full time **without leaving it**. Results of other matches are ignored (team ids are checked).

## 2. Input: squad json

```json
{ "home": { "name": "Chornomorets Odesa",
            "players": [ { "id": 190324, "name": "Chijioke Aniagboso", "short": "ANIAGBOSO", "pos": 0,
                           "abil": [43,50,74,45,50,45,42,53,57,48,48,55,47,47,71,72,75,77,56,74,54,71,55,68,55] } ] },
  "away": { "name": "...", "players": [ ... ] } }
```
* Up to 30 players per side, **in squad order** (slot i of the list is written to placeholder player i; the game chooses the starting XI by
  position and ability). `id` is the app's own id (returned in the result for matched players; not written to the game).
* `name` is written as the player's full name, `short` as the short name (default: upper-cased name; UTF-8, accents are fine).
* `pos` (registered position): 0 GK, 1 CB, 2 LB, 3 RB, 4 DMF, 5 CMF, 6 LMF, 7 RMF, 8 AMF, 9 LWF, 10 RWF, 11 SS, 12 CF.
  Keep at least 2 goalkeepers per squad.
* `abil` = exactly 25 integers 0-99 = the game's 25 ability slots in their internal order (7 bits each, `ABIL` table in `two_clubs.lua`).
  **The slot -> ability-name mapping is NOT verified yet** (goalkeepers show 70+ in slots 15-18 and 40 in the rest of the "skill" slots,
  outfield players the opposite, which fits goalkeeping-type slots 3,15,16,17,18 (1-based 3,15..18)). The safe way today is to use the raw
  values exported from the game (`real_squads.lua` / `squad_example.json`) as the reference, or to give uniform values per player
  (e.g. all 70 for a "70 overall" player: goalkeepers get that value in the goalkeeping slots and 40 elsewhere automatically only in the
  old `strength` mode; with `abil` you must set them yourself). Mapping the 25 slots to names is a small task: compare the exported values
  of known players with their in-game card.
* `home.name` / `away.name` are only labels for the result file; the clubs in the game stay "App Test Clubs 01/02" (team ids 71581/71582)
  with crests copied into the world files (see section 6).
* Example file generated from the game's real squads: `squad_example.json` (`real_squads_to_json.ps1` makes it from `real_squads.lua`).

## 3. Output: `-Out` json

```json
{ "schema_version": 1, "ok": true, "exit_code": 0, "error": null, "started_at": "...", "finished_at": "...",
  "home_club": "Chornomorets Odesa", "away_club": "Polissia Zhytomyr",
  "result": { "reason": "MatchEnd",
              "context": { "home": 71581, "away": 71582, "tournament_id": 65535, "match_id": 65535, "match_info": 55 },
              "stats": { "home_score": 0, "away_score": 1, "clock_minutes": 90, "clock_seconds": 0, "period": 3,
                         "pk_home_score": 0, "pk_away_score": 0 } },
  "stats": [ { "name": "<in-game club name, OCR>", "players": [ { "row": 0, "name": "Chijioke Aniagboso", "name_raw": "...",
              "player_id": 190324, "name_match_score": 1, "is_substitute": false, "minutes": 90, "goals": 0, "penalty_goals": 0,
              "setpiece_goals": 0, "assists": 0, "shots": 0, "shots_on_target": 0, "passes": 5, "passes_completed": 3, "crosses": 0,
              "fouls": 0, "offsides": 0, "free_kicks": 0, "corners": 0, "interceptions": 2, "touches": 5, "dribble_distance_m": 0,
              "avg_speed_kmh": 0, "tackles": 0, "tackles_won": 0, "clearances": 0,
              "goalkeeper": { "shots_on_target_against": 1, "shots_on_target_against_saved": 1, "saves": 1 },
              "low_confidence_fields": [] } ] }, { ...away... } ],
  "collector": { "ok": true, "exit_code": 0, "duration_s": 40.1, "warnings": [] } }
```
* `stats[0]` = home, `stats[1]` = away (same order as the squad json). Use `home_club` / `away_club` for names, not `stats[i].name`
  (OCR reads "App Test Clubs 02" as "OZ").
* **Names:** `name` is the squad name when the OCR text matched a squad player (`player_id` set, `name_match_score` 0-1);
  `name_raw` is the OCR text. A row with `player_id: null` could not be matched (rare, e.g. a completely unreadable name) -
  identify it by minutes / position in the list. Only players who played appear (bench players with 0 minutes have no row).
* Goals, assists, shots, passes ... are per player; team totals = sums. Not available: possession, goal minutes, cards, ratings
  (ignored on purpose). `avg_speed_kmh` / `dribble_distance_m` often read 0 (unreliable at 1600x900): ignore for now.
* Exit codes: 0 ok | 1 game not running | 2 not elevated | 3 not at main menu / menu navigation failed | 4 squad write or squad json
  failed | 5 team selection failed | 6 no result within the timeout | 7 stats collection failed (result is still in `result`) |
  9 unexpected.
* After a successful run the script returns the game to the **main menu** (unless `-NoReturnToMenu`), so the next run can start.

## 4. Validation the app should do

* `ok`; 2 teams; home score == sum of home `goals` (an own goal can break this: flag, do not fail).
* `passes_completed <= passes`, `shots_on_target <= shots`, `tackles_won <= tackles`, `minutes` 0-120.
* If `low_confidence_fields` or `warnings` are non-empty, show them to the user once.
* `result.context.home/away` must be 71581/71582 (otherwise the wrong match: the script already refuses those).

## 5. What the user must do per match

Click Yes on the UAC prompt when the game is started (~2 min limit; start the game only when the user is at the screen), play or skip
the match to full time, keep the match open (do not exit to the menu). Nothing else.

## 6. Known gaps / decisions open

* **Kits:** the real kit files exist in `SiderAddons\content\kits\_FL26Megapack\<league>\<club>` (Kit Server format). The Kit Server maps a team id
  to such a folder in `content\kits\map.txt` (`71581, "_FL26Megapack\Ukrainian Premier League\Chornomorets Odesa"`). `set_kits.ps1` writes
  those two lines for the placeholders (backup first, `-Restore` to undo). Mod Studio rewrites `map.txt` on every world switch/build, so run
  `set_kits.ps1` afterwards. NOT TESTED IN GAME yet (the game was not running when written); needs a game restart or the Kit Server
  reload key. Until tested the clubs wear the borrowed Man Utd / Arsenal kits.
* **Native squad writer (no Cheat Engine):** `native_squad.ps1` (+ `run_match.ps1 -NativeWrite -SquadJson ...`) implements the same memory
  writes with ReadProcessMemory/WriteProcessMemory from an elevated process. It compiles but is NOT TESTED against a running game: first run
  `native_squad.ps1 -ReadOnly` and compare with the Cheat Engine path. Crests are real (copied pngs, see below).
* Crest files: `SiderAddons\livecpk\_FL26AppWorld\common\render\symbol\flag\e_071581_r*.png` and `e_071582_r*.png` (128/256/512 px).
  The app can overwrite these before starting the game to show any crest. Needs a game restart to take effect.
* Squads are written through Cheat Engine (memory only; a game restart reverts them, which is fine since every run rewrites them).
* Half-time / pause need no handling for the script. A match left early is never reported (the script keeps waiting).
* Several full-time results in a row, extra time and penalty shootouts are untested.
* If the player list of a team shows more than 13 rows the collector now handles up to ~18; beyond that exit 8.
