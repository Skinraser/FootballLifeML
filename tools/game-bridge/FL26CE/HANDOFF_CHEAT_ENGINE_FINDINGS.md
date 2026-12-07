# FL26 Cheat Engine findings: handoff for a new agent (2026-10-24)

## HARD RULES FROM THE USER (repeated many times)
- **NO D-pad / controller / keyboard navigation of the game's stats screens. NO screen reading. NO screenshots.** Read everything from memory/code with Cheat Engine. Do not propose "press Down for each player", the screen reader or a virtual controller as the main route.
- Back up any existing file before editing it (new files are fine). Backups live in `SiderAddons\ModStudio\backups\claude-20261022-112502\`.
- Never run long full-memory scans on the game thread without a cancel switch (`SiderAddons\bridge\cancel.txt`) and a time estimate. A previous scan froze the game for 20+ minutes.
- Scope: FL26 only, offline only, no morale, no new teams. Goal: external C#/Angular career manager that overwrites 2 team slots, launches a Kick Off through Sider, then gets the final result, full team stats and per-player stats back after the match.
- The game runs elevated (admin). The PC is a ROG Ally, 1280x720, controller only, Russian UI. The user will run live matches when asked (game window in front, Sider overlay hidden with Space).

## Tools in place
- Sider 7.3.3 Lua module `SiderAddons\modules\fl26bridge.lua` (registered in `sider.ini`). Lua is LuaJIT with `ffi`, `io.open` works, **no `pcall`**. `key_down` only arrives while the overlay is on, so use the trigger files. It writes `SiderAddons\bridge\result*.json`.
  - Reliable: score, clock, period, full-time detection (`livecpk_data_ready` for `common\script\flow\Match\MatchEnd.json`).
  - `match.stats()` gives the pointer to the scoreline object: `+0x120` home, `+0x124` away, `+0x12C` minutes, `+0x130` seconds, `+0x134` period.
  - Trigger files poll in `make_key`: `trigger.txt` (find the match object), `near_trigger.txt` plus `near.txt` (searches).
- Cheat Engine 7.7 file bridge in `FL26CE\`: `fl26_ce_bridge.lua` and `fl26_auto.lua` (CE timer). Write Lua to `FL26CE\cmd.lua`, read the result in `FL26CE\out.txt`, liveness in `alive.txt`. Works: memory read, disassemble, native `AOBScan`, `debugProcess(1)`, `debug_setBreakpoint`, `debugger_onBreakpoint`.
  - **Copy any breakpoint-time data inside the callback.** `RDX` structs are short-lived.
  - `fl26_auto.lua` has a one-shot execute breakpoint pipeline at `0x140A83030` (done=true now). Backup `fl26_auto.lua.bak-v1`.
- Scripts: `FL26CE\match_team_fields.ps1` (team record vs screen numbers), `analyze_rec2.ps1` and `series_rec2.ps1` (rising-field analysis of player snapshots in `FL26CE\rec2\`).
- Currently the CE debugger is detached and the game (pid 20132) is still on the post-match flow. A stats object for the São Paulo 1-0 Boca match may still be alive in memory.

## Engine facts (FL_2026.exe, image base 0x140000000, file offset = rva - 0xA00)
- **Live match object** (0xEAE28-byte block, refcount u32 at block+0, object at block+8). The constructor writes dword 2 at `obj+0x249D8` and qword 0xFF at `obj+0x249DC`.
  - Find it natively with `AOBScan("02 00 00 00 FF 00 00 00 00 00 00 00", "+W-C", 0, "4")`: `obj = hit - 0x249D8`, verify `readInteger(obj-8)==1`.
  - Or take `R8` of the AI routine at `0x140A83030` (R8 = live match object).
- **Stats object** `A = obj + 0x25E18` (the class is called VariousDataPlayer; the index is split as side = idx/11, slot = idx%11, via a multiply by 0xBA2E8BA3).
  - Team records of 0x68 bytes: home at `A+0xB4`, away at `A+0x11C`.
  - Score bytes at `A+0x194` (home at `+0x197`, away at `+0x198`).
  - Bit-flag words at `A + 2*(kind*5+team)`.
  - Per record: 11-byte per-player-slot array at `rec+0x50`, u16 fields from `rec+0x00`, and u16×5 at `rec+0x3E`.
- **Team record fields verified against the full-time team screen** (São Paulo 1-0 Boca, home/away):

  | Field | Stat | Home / Away |
  |---|---|---|
  | `+0x08` | saves | 2 / 1 |
  | `+0x0A` | shots on target | 1 / 2 |
  | `+0x0C` (also `+0x10`) | crosses | 3 / 0 |
  | `+0x18` | fouls | 2 / 0 |

  - Not found as simple u16 pairs: shots 5/6, passes 60/81, passes ok 40/59, interceptions 16/13, tackles 6/6, possession 52/48.
  - Record dumps for that match: home `0C 00 03 00 03 00 06 00 02 00 01 00 03 00 ...`, `+0x50` array `03 09 04 04 05 06 0F 03 02 03 05`; away `0D 00 04 00 0A 00 00 00 01 00 02 00 ...`, `+0x50` array `03 05 09 02 00 08 0E 0C 0F 0E 01`. Full hex is embedded in `match_team_fields.ps1`.
  - **Candidate, unverified:** the `+0x50` array sums to 59 / 83 against screen passes 60 / 81, so it may be per-player passes. The user said the team numbers on the screen were correct.
  - Verify without D-pad. Take a match whose per-player numbers are already known (`SiderAddons\bridge\ground_truth_villarreal.txt`, 14 Villarreal players with all 17 stats, or whatever else you have captured) and compare with the record dump from that same match. If no dump exists, play one match, dump the records at full time (Sider `MatchEnd` hook or CE) and compare with player numbers read from memory.
- **Player entities:** `[RDX+0x40+idx*8]` at `0x140A83030` gives 22 live player-object pointers, 0x3F40 bytes apart. Position floats are at `+0x55C` / `+0x564`, attribute bytes around `+0x84`.
  - These hold live state only: the "rising" fields were event timestamps and coordinates/headings. **Distance, speed, touches, passes and the other totals are NOT stored in them.**
- Other leads: registry singleton `*(0x1436F3DC8)` with 40-byte-slot tables, world/menu chain `*(0x143705E10)+0x50`, stat-name strings, functions `0x141464830`, `0x1414649F0`, `0x1414642A0`, accessors around `0x140A82xxx`, the stats-screen data source (where the "personal game records" UI reads from).
- Ground truth of the 17 per-player stats (Villarreal match, 10/22): goals, pens, set-piece goals, assists, shots, shots on target, passes, passes ok, crosses, fouls, offsides, free kicks, corners, interceptions, minutes, touches, distance m, speed km/h, tackles, tackles ok, clearances.

## Suggested next steps (no D-pad)
1. Verify the `+0x50` array as per-player passes using `ground_truth_villarreal.txt` and its match's record dump (`SiderAddons\bridge\result_MatchEnd_12000.json` is tiny; check whether the records were saved elsewhere).
2. Neighbouring arrays: look for sibling 11-byte or 22-byte arrays near `A+0xB4..A+0x194` and beyond (each stat is likely one array indexed by slot). Use a **write breakpoint** on a candidate byte and check the writing function. Passes should be written when a pass is completed, which the stats screen and the record both use.
3. Trace the stats UI: put a read breakpoint on the `+0x50` array or the record, then open the screen only if the user does it, once. Better: find the function that formats the "personal game records" values via the stat-name strings and follow its pointer chain back to the data. Distance and speed are probably stored as floats or u16 in a different array family.
4. Name the remaining team fields: use possession, tackles, passes and interceptions values from the team screen above.
5. Wire the result into `fl26bridge.lua` (JSON) once the layout is confirmed.
