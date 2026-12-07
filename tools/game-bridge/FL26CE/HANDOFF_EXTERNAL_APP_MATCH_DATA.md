# FL26 match data for the external app: what exists, how to get it, how to call it (handoff, 2026-10-26)

Goal of the later external app (C#/Angular career manager): overwrite 2 team slots, launch a Kick Off through Sider, then get the
**result and per-player stats** back after the match. This file covers the "get back" half. Everything below was built and tested
in the CE/Claude sessions; items marked UNTESTED were not verified.

## 1. Data you can take at full time

| Data | Source | Automatic? | Status |
|---|---|---|---|
| Final score, penalty-shootout score, clock, period, home/away team ids, match_id, tournament_id | Sider module (FL26: `fl26bridge.lua`; FL27: the minimal read-only `fl27result.lua`, installed 2026-11-14) writes `SiderAddons\bridge\result_MatchEnd_<mmss>.json` and `result.json` at `MatchEnd` | yes, no input | verified on earlier matches (last sample 24 Oct); re-check after Sider/game updates |
| Per-player stats of **both teams incl. used substitutes**: name, list position, is_substitute, minutes, goals, penalty goals, set-piece goals, assists, shots, shots on target, passes, passes completed, crosses, fouls, offsides, free kicks, corners, interceptions, touches, dribble distance (m), average speed (km/h), tackles, tackles won, clearances; goalkeeper: shots on target against (+saved), saves | `FL26CE\collect_match_stats.ps1` (reads the post-match "Личные игровые записи" page) | yes, about 40 s, needs the full-time menu showing | verified on the last match (24 players, 408 numbers identical over 6 runs) |
| Team totals (goals, shots, passes, tackles...) | sum of the player numbers | computed by the app | exact if substitutes are included |

Not collected (decided to ignore for now): player ratings, player of the match, position labels, heat maps, shirt numbers.
Not available: possession %, goal minutes/timeline, cards, injuries (not on that page). Touches also exist in game memory
(`rec+0x50` of the match record) but differ from the screen by 1-2 for some players, so the screen is the source of truth.

## 2. Recommended sequence in the app

1. Before the match: inject the 2 teams and start the Kick Off (Sider; separate part of the project).
2. **Wait for the Sider `MatchEnd` result** (`result_MatchEnd_*.json`, a new file or newer timestamp). Read score, ids, clock, period.
3. The game now shows replays/the full-time menu for a few seconds. **Run the collector and retry on exit code 3** (screen not ready)
   every ~3 s for up to ~60 s.
4. Read the collector JSON. Validate (see section 5). Map teams and players (section 6). Store.
5. The collector returns the game to the full-time menu (Esc) when it opened the page itself, so the app can continue
   (rematch / main menu) afterwards.

## 3. Calling the collector

```
powershell -NoProfile -ExecutionPolicy Bypass -File C:\Games\spfl26\FL26CE\collect_match_stats.ps1 -OutJson <path>
```
* Must run **elevated** (the game runs as administrator, Windows blocks input into it otherwise). Run the C# app as administrator, or
  start the script with `Verb = "runas"` (one UAC prompt).
* ~35-40 s. During the run the keyboard/mouse are locked, a small banner is shown, the controller must not be touched (a stray
  press is detected and corrected, listed in `warnings`; 3 failed corrections give exit code 7 and no data).
* The result is always written to `-OutJson` (also on failure): `ok`, `exit_code`, `error`, `duration_s`, `warnings`, `teams`.
* Exit codes: 0 ok, 1 game missing/not focusable, 2 not elevated, 3 neither stats page nor menu found (nothing pressed), 4 first row not
  reached, 5 team switch or reader failure, 6 unexpected error, 7 too much interference, 8 player list scrolls (>13 players on a page;
  not supported yet, diagnostic frames saved, no data).
* Full format, C# example and file list: `README_collect_match_stats.md` (same folder). Output player fields: `row`, `name`,
  `is_substitute`, `minutes`, `goals`, `penalty_goals`, `setpiece_goals`, `assists`, `shots`, `shots_on_target`, `passes`,
  `passes_completed`, `crosses`, `fouls`, `offsides`, `free_kicks`, `corners`, `interceptions`, `touches`, `dribble_distance_m`,
  `avg_speed_kmh`, `tackles`, `tackles_won`, `clearances`, `goalkeeper` (only keepers), `low_confidence_fields`.

## 4. Suggested combined record the app should store per match (its own design)

```json
{ "match_id": 23245, "home_team_id": 71933, "away_team_id": 71938,
  "score": { "home": 1, "away": 2, "pk_home": 0, "pk_away": 0 }, "clock": "90:00", "period": 3,
  "teams": [ { "side": "home", "name": "Säo Paulo FC", "players": [ { "...": "fields from the collector" } ],
               "totals": { "goals": 2, "shots": 3, "passes": 0 } } ],
  "collector": { "ok": true, "duration_s": 38.0, "warnings": [] } }
```
The collector does **not** say which team is home/away: assign by comparing its team names with the names of the teams you
injected (compare loosely: OCR gives `Säo Paulo FC`).

## 5. Validation the app should do on every match

* `collector.ok == true` and 2 teams with 11+ players each.
* Sum of `goals` per team equals the Sider score for that side (an own goal can break this; flag, do not fail).
* For every player: `passes_completed <= passes`, `shots_on_target <= shots`, `tackles_won <= tackles`, `minutes` 0-120.
* If `low_confidence_fields` is non-empty or `warnings` has entries, show the values to the user once for review.

## 6. Matching names to your players

Player names are OCR text from the screen (`Rafael T016i` for Rafael Tolói, `Damiån Bobadilla`). Normalise accents/case, drop
trailing noise words, and match against the squad you injected by edit distance (and by position/order: row 0 is the goalkeeper,
rows 0-10 starters in formation order, rows 11+ substitutes who played). Do not rely on exact string equality.

## 7. Requirements and environment

* Windows 11, Windows PowerShell 5.1, .NET Framework (System.Drawing), Windows OCR with the English (en-US) language pack.
* Game window 1280x720, **Russian UI** (digit templates and layout are for that). Other language/resolution = new templates
  (`FL26Reader\train_glyphs.ps1`).
* The game runs elevated; Sider 7.3.3 with `fl26bridge.lua` (FL26) or `fl27result.lua` (FL27) registered in `sider.ini`; `FL26Reader\` with `glyph_templates.json`.
* Cheat Engine is **not** needed for the collector (it was only used to launch it elevated while developing).

## 8. Known limits and UNTESTED items (be honest with the user)

* Only one real match went through the final collector many times; rare cells (cards-type events, free kicks, corners, penalties,
  3-digit distances, extra-time minutes) have few or no real samples. Digit confusions 3/8 and 2/8 are the likeliest errors.
  There is no independent second reader (Windows OCR misses most digits on this page).
* UNTESTED: half-time menu (4 tiles; navigation logic written for any tile count), extra time / penalty shootout screens,
  lists with more than 13 players on a page (5+ substitutions): exit 8, diagnostic frames in `scroll_diag`.
* The controller cannot be locked by Windows; interference is detected and corrected instead.
* Keys that matter (found by testing; only this form reaches the game): `SendInput` with VK + scancode + `KEYEVENTF_EXTENDEDKEY`
  for arrows, key held 50 ms. Esc = back, Enter = confirm, `E` = other team's page, **never `B`** (toggles the "change view"
  overlay and hides the menu).
* Goalkeeper panel values ("3 (2)", "Сейвы 1") are shown exactly as the game shows them; their meaning is the game's own and
  they do not always match the opponent's shots on target. Do not derive anything from them.

## 9. Where things are

* `C:\Games\spfl26\FL26CE\collect_match_stats.ps1` entry point; `auto_collect_stats.ps1` collector (v3; `.bak-v2` = old);
  `banner.ps1`; `README_collect_match_stats.md`; this file.
* `C:\Games\spfl26\FL26Reader\` reader (`fl26_reader.ps1`, `read_player_stats.ps1`, `glyph_templates.json` +
  `.bak-before-keeper`).
* `C:\Games\spfl26\SiderAddons\modules\fl26bridge.lua` and `SiderAddons\bridge\result_MatchEnd_*.json` (Sider side, FL26).
* FL27: `C:\Games\SP Football Life 2027\SiderAddons\modules\fl27result.lua` (source copy `FL26CE\fl27result.lua`), output in
  `C:\Games\SP Football Life 2027\SiderAddons\bridge\`.
* FL27 match setup (permanent clubs "App Test Clubs 01/02", team ids 71581/71582, squad writing, keyboard path to kick-off):
  see the project memory note `fl26-two-fixed-clubs` and `FL26CE\two_clubs.lua`.
* Earlier reverse-engineering findings (engine stat record layout, event handlers, why per-player stats are not readable from
  memory): `HANDOFF_CHEAT_ENGINE_FINDINGS.md` and the project memory notes.
