# FL26 post-match player stats reader

Reads the **"personal game records"** screen (the per-player stats the game shows after a match) into JSON,
by looking at the screen. It needs no memory access and does not touch the game.

## What it returns (per player, one JSON object)
`row` (position in the on-screen list), `name` (OCR, may have small errors), and `stats`:
goals, penalty_goals, setpiece_goals, assists, shots {value, ok = on target}, passes {value, ok = successful}, crosses,
fouls {value, ok = offsides}, free_kicks, corners, interceptions, minutes, touches, dribble_m, speed_kmh,
tackles {value, ok = successful}, clearances; `goalkeeper` {shots_on_target_against {value, ok = saved}, saves};
`heatmap_rows_top_to_bottom` (15 rows x 10 columns, 0-9); `low_confidence` (cells the reader is not sure about).

## Use
```
# test on saved 1280x720 screenshots
powershell -ExecutionPolicy Bypass -File read_player_stats.ps1 -Png shot1.png,shot2.png -Out result.json

# live: the game window must be in front (or run this from an ELEVATED PowerShell, because the game runs elevated)
powershell -ExecutionPolicy Bypass -File read_player_stats.ps1 -Live              # you press Down in the game; each new player page is captured
powershell -ExecutionPolicy Bypass -File read_player_stats.ps1 -Live -Navigate    # the script presses Down for you
```
Default output: `SiderAddons\bridge\player_stats.json`. Open the stats screen on the **first** player before starting.

## Measured accuracy (14 labelled pages of one team, 17 cells each)
* each page held out of training: 237 / 238 cells correct (the one miss: `88` read as `08`, no other 8 in the training data then)
* three independent screenshots with different backgrounds: 51 / 51
* selected-player detection: 14 / 14 pages; keeper panel: correct on the one keeper page available

## Known limits (be honest about these)
* **Tested only with the Russian UI at 1280x720.** Digits are read by template matching and are language-independent, but the
  unit glyphs after the distance/speed numbers (`м`, `км/ч`) were learned in Russian; an English UI (`m`, `km/h`) needs a
  few labelled screenshots (run `train_glyphs.ps1` after adding them to its table).
* Other resolutions are rescaled to 1280x720 before reading (not tested).
* **Live capture is untested end to end**: from a non-elevated shell Windows refuses to restore the (elevated) game window.
  Capturing already-saved screenshots is fully tested.
* Page 2/2 (the other team, LB/RB) is not navigated; the reader would read it if it is on screen, but the key is unknown.
* Player ratings (the small figures in the list) and the goalkeeper panel on other keepers' pages are not validated.
* Names are OCR text: match them to your squad fuzzily (the squad of each match is available from the Sider bridge).

## Files
`read_player_stats.ps1` command line · `fl26_reader.ps1` page reader · `glyphs.ps1` + `glyph_templates.json` digit reader ·
`ocr_lib.ps1` Windows OCR helpers · `train_glyphs.ps1` re-train / measure accuracy · `validate_reader.ps1` full check.
