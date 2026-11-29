# Collecting per-player match stats from FL26 (entry point for the C# app)

`collect_match_stats.ps1` reads the **post-match "Личные игровые записи" (personal game records) page** of the game for
**both teams** and writes **one JSON file** with every player's stats. It drives the game with keyboard input by itself, so
nobody has to touch the controller. A full run takes **about 35-40 seconds**.

## What must be true when you call it

| Requirement | Why |
|---|---|
| The game shows **either** the stats page **or** the half-time / full-time menu (any tile highlighted). | From the menu the script moves to the second tile ("Личные игровые записи"), checks it, presses Enter, collects, then presses Esc to return to the menu. If it finds neither screen it presses nothing (exit 3). |
| The script runs **elevated (administrator)**. | The game runs as administrator; Windows blocks input from a normal process into an elevated window (UIPI). |
| The game window can be brought to the front (not minimised). | The script focuses it itself. |
| Russian UI, 1280×720 screen. | The reader's digit templates and layout coordinates are for that. |
| Windows OCR English language pack installed. | Player and team names are read with Windows OCR. |

While it runs (about 35-40 s):
* the user's **keyboard and mouse are locked** (`BlockInput`, released automatically when the script ends, also on errors);
* a small black banner at the bottom of the screen says "Collecting player stats - please do not touch the controller";
* the **controller cannot be locked** (Windows has no switch for it). If someone presses it anyway, the script notices
  (every step is checked against the screen, each frame is labelled with the row it actually shows), steps back and carries on;
  the event is listed in `warnings`. After 3 failed recoveries it gives up with exit code 7 and returns no data.

## How to call it

```
powershell -NoProfile -ExecutionPolicy Bypass -File C:\Games\spfl26\FL26CE\collect_match_stats.ps1 -OutJson C:\path\match_stats.json
```

If the caller is not elevated, the script re-launches itself elevated (one UAC prompt). To avoid the prompt, run the C# app as
administrator (`requireAdministrator` in the app manifest) and start the script from it.

The result is always written to `-OutJson` (default `C:\Games\spfl26\FL26CE\match_stats.json`), also on failure, so the app can
just read the file and check `ok`. The file is written atomically (temp file + rename).

### C# example

```csharp
var psi = new ProcessStartInfo("powershell.exe",
    "-NoProfile -ExecutionPolicy Bypass -File \"C:\\Games\\spfl26\\FL26CE\\collect_match_stats.ps1\" -OutJson \"" + outPath + "\"")
{ UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };   // "runas" only needed if the app is not elevated
using var p = Process.Start(psi)!;
p.WaitForExit();                                   // ~40 s
var result = JsonSerializer.Deserialize<MatchStats>(File.ReadAllText(outPath));
if (!result.Ok) throw new Exception($"collector failed ({result.ExitCode}): {result.Error}");
foreach (var w in result.Warnings) log.Warn(w);    // non-empty only if something disturbed the run (data was still re-checked)
```

## Exit codes (also in the JSON as `exit_code` + `error`)

| Code | Meaning |
|---|---|
| 0 | OK, `teams` filled |
| 1 | Game not running, or could not be brought to the front |
| 2 | Not elevated and elevation refused |
| 3 | Neither the stats page nor the post-match menu was found, or the menu tile could not be confirmed (nothing was pressed) |
| 4 | Could not reach the first row of the list |
| 5 | Switching to the other team failed, or the reader returned fewer than 2 teams with 11+ players |
| 6 | Unexpected error |
| 7 | Too much interference (keys not registering or the list kept moving) |
| 8 | The player list scrolls (more players than visible rows, e.g. 5 substitutions): **not supported yet**. The script saves diagnostic frames (`scroll_diag` in the frames folder) and returns no data. |

## JSON format (`schema_version` 1)

```json
{
  "schema_version": 1,
  "ok": true, "exit_code": 0, "error": null,
  "started_at": "2026-10-25T21:14:02+02:00", "finished_at": "2026-10-25T21:14:40+02:00", "duration_s": 38.0,
  "warnings": [],
  "source": "post-match personal records screen (reader)",
  "frames_dir": "C:\\Games\\spfl26\\FL26CE\\shots\\auto_20261025_211402",
  "teams": [
    { "name": "CA Boca Juniors",
      "players": [
        { "row": 10, "name": "Miguel Merentiel", "is_substitute": false,
          "minutes": 90, "goals": 1, "penalty_goals": 0, "setpiece_goals": 0, "assists": 0,
          "shots": 3, "shots_on_target": 2, "passes": 6, "passes_completed": 6, "crosses": 0,
          "fouls": 0, "offsides": 0, "free_kicks": 0, "corners": 0, "interceptions": 0, "touches": 10,
          "dribble_distance_m": 8.2, "avg_speed_kmh": 11.9,
          "tackles": 0, "tackles_won": 0, "clearances": 0,
          "goalkeeper": null, "low_confidence_fields": [] } ] } ]
}
```

* `teams` has two entries in the order the game shows them (it depends on which page was open when the script started). The
  script does **not** know which one is home/away: **match by `name`** against the teams you injected (names come from OCR and
  can have small errors such as `Säo Paulo FC`, so compare loosely).
* `players` are in the game's list order: `row` 0 is the goalkeeper, rows 0-10 the starters (formation order), rows 11+ the
  substitutes who played (`is_substitute: true`). Substitutes' `minutes` are their own minutes.
* Only the goalkeeper (row 0, or any keeper who faced a shot) has a `goalkeeper` object:
  `{ "shots_on_target_against": 3, "shots_on_target_against_saved": 2, "saves": 1 }`: these are the numbers exactly as the
  game's keeper panel shows them ("3 (2)" and "Сейвы 1"). Their meaning is the game's; they do not always equal the opponents'
  shots on target, so do not derive anything from them.
* `shots` / `shots_on_target`, `passes` / `passes_completed`, `tackles` / `tackles_won`, `fouls` / `offsides` mirror the game's
  "a (b)" cells. `dribble_distance_m` is "Дистанция дриблинга", `avg_speed_kmh` the average speed.
* `low_confidence_fields`: names of cells the digit reader was not sure about (usually empty). `warnings`: anything that
  disturbed the run (a key that did not register, the list moving by itself, controller activity); data was re-checked after it.

## How reliable is it (what was actually measured)

* Same match read 6 times with different timing, from the page and from the menu, with and without simulated interference:
  **0 differing numbers in 408 fields** (24 players × 17 stats) between the runs.
* Every frame was checked for internal consistency (completed ≤ attempts, on target ≤ shots, minutes in range, speed/distance
  plausible): 0 violations.
* All digit glyphs of one match (932) were scored against the templates: median margin 53, 29 low-margin glyphs, which are
  the same stable "0" / ")" shapes every time; the ones that looked risky (a touches "8", a passes "7 (6)" and "5 (5)") were
  compared with the screenshots by eye and were right.
* Errors found and fixed along the way: a 3 read as 8 in the goalkeeper panel and a 3 read as 0 in one passes cell (templates
  added); a false "jump" caused by red crowd pixels behind the list (selection detector replaced); a page-switch check that
  could never fail (fixed).
* **Not guaranteed:** other digit confusions (3/8, 2/8) are possible on data it has not seen; names are OCR text; Windows OCR
  was tried as a second independent reader but it misses most digits on this page, so there is no automatic second opinion.
  If exact numbers matter for the career, show the values to the user once for review.

## Known limits

* Touches are also available from game memory (`rec+0x50` of the match record), but they differ from the screen by 1-2 for a
  few players, so the screen is the source of truth. The other 16 stats are not stored in memory in a readable form.
* A different language or resolution needs new digit templates (`FL26Reader\train_glyphs.ps1`).
* Never send the `B` key to the game on the full-time screen: it toggles the "change view" overlay and hides the menu.

## Files

* `collect_match_stats.ps1`: this entry point (elevation, error handling, output format).
* `auto_collect_stats.ps1` (v3; `auto_collect_stats.ps1.bak-v2` is the previous slower version): the collector (focus the game,
  menu navigation, keyboard navigation, screenshots, reader) and `banner.ps1` (the on-screen notice).
* `..\FL26Reader\fl26_reader.ps1`, `glyph_templates.json` (`.bak-before-keeper` is the copy from before the keeper templates).
* Keyboard recipe (found by testing): `SendInput` with `wVk` + `wScan` + `KEYEVENTF_EXTENDEDKEY` (no `KEYEVENTF_SCANCODE`), key held
  50 ms: Down 0x28/0x50, Up 0x26/0x48, Left 0x25/0x4B, Right 0x27/0x4D; `E` (0x45/0x12) switches the team page; Esc (0x1B/0x01)
  goes back to the menu; Enter (0x0D/0x1C) confirms. The list wraps around.
