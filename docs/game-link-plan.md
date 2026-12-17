# The game link and setup: plan

Status: plan, 2026-12-15. Nothing here is built yet. This plan covers the "Out of scope by design"
items of [gaffer-comparison.md](gaffer-comparison.md) and its item 8 (the tactics only reach the
game in part). Paths are relative to the solution folder. `GL` means `FootballLifeModing.GameLink`
and `FL26CE` means `tools/game-bridge/FL26CE`.

## What the link is today (read before the items)

The Gaffer edits the game's Master League save. This career does not. It runs its own world and
hands one match at a time to the game, and only through two slot clubs. There are two paths in the
code, and only one of them is used.

- **The match runner (the path in use).** The pieces, in order:
  - `GL/RunnerInstaller.cs` records the game folder and the runner folder (`C:\Games\spfl26\FL26CE`).
  - On **Play match**, `MatchExporter.ForRunner` writes `SiderAddons\career\squad.json` (`GL/RunnerSquad.cs`).
  - `MatchRunner` starts `FL26CE/play_career_match.ps1`.
  - With the game **closed**, that script writes the world's tables (`set_formations.ps1`, `set_tactics.ps1`), the crests and the
    Kit Server's `map.txt` (`launch_game.ps1`). It then starts the game and presses through to team selection.
  - The squads go into memory (`native_squad.ps1`), and the user plays.
  - `fl27result.lua` notes full time. `auto_collect_stats.ps1` / `collect_summary.ps1` read the post-match screens by OCR.
  - `deliver_result.ps1` writes `career\results\<fixture>.json`.
  - The script **closes the game** afterwards. The next match launches it from the start.
  - The game is "FL 2027" (`FL_2027`, `FL 2027 start.exe`), in the Mod Studio world `_FL26AppWorld`, at 1600×900 with the Russian UI.
- **The Sider-only path (older, unused).** `GL/SlotInstaller.cs` builds its own two slot clubs in a livecpk root `_FL26Career`.
  `MatchExporter.Export` rewrites their `Team.bin` and `Player.bin` (names only: `NamesOnlyWriter`), and `GL/fl26career.lua` was meant
  to write the result. Its `capture_result()` returns `nil`, so nothing ever comes back this way.

So "writing into the game" happens in three places:
1. the world's tables, before launch;
2. `map.txt` and the crest PNGs, before launch;
3. the running game's memory, at team selection and at the match menu.

The game's own save is never touched.

---

## 1. Finishing result capture

### 1a. `capture_result()` in `fl26career.lua`

**Applies: only if the Sider-only path is kept.** The runner path never uses this function.
`fl27result.lua` already finds full time (`flow\match\matchresult.json` / `MatchEnd`) and logs the
goal minutes from `match.stats()`.

**Design.** Pick one of these (open question Q1):

- **A. Retire the Sider-only path** (recommended). Remove `SlotInstaller`, `fl26career.lua`, the
  `NamesOnlyWriter` / `IPlayerRecordWriter` branch of `MatchExporter.Export`, `/gamelink/install`,
  and its part of `pages/link.ts`. Remove `NextMatchLua` too. `GameLinkConfig.Root` and `TablesDir`
  go with them.

  The runner does everything that path was for, and more. Keeping a second exporter that writes
  only names keeps alive a slot-club layout (`_FL26Career`, 40 men) that differs from the
  runner's (`_FL26AppWorld`, 30 men), and that nobody tests.

  "Enter the score yourself" stays as the manual fallback (`EnterResult`).
- **B. Keep a no-runner mode for players without the runner's preconditions.** In this mode the
  user picks the two slot clubs in Kick Off by hand. `capture_result()` becomes `fl27result.lua`'s
  logic:
  - sample `match.stats()` on `gamepad_input` / `livecpk_make_key`;
  - log each score change as a goal minute;
  - at `MatchEnd` return `{home_score, away_score, pk_home, pk_away, period_reached, events = goals}`;
  - no players.

  The importer already takes a score-only file and the sim fills the rest (`ApplyResult`). Then
  merge the two modules: one `fl26career.lua`, which also writes `bridge\result.json` for the
  runner, so there is only one full-time detector.

**Files.** `GL/fl26career.lua`, `GL/SlotInstaller.cs`, `GL/MatchExporter.cs`,
`Api/GameLinkEndpoints.cs` (`/install`), `UI/pages/link.ts`, `FL26CE/fl27result.lua`.

**Risks / Windows tests.** With B:
- a Kick Off match picked by hand must produce a result file;
- a non-career Kick Off must produce none (the team ids are checked);
- leaving a match early must write nothing;
- a shoot-out must carry `pk_*`.

### 1b. Cards, injuries, ratings, substitution minutes

**Applies.** These drive bans, injuries, form and fitness in the career. What arrives today:

| Detail | Source today | Gap |
|---|---|---|
| Ratings | OCR of the stats list (`auto_collect_stats.ps1`, README "Match rules, ratings…") | Arrives when the stats are read. `APP_INTEGRATION_CONTRACT.md` §3 still says "not available": a stale doc |
| Cards | The post-match timeline, by OCR (`collect_summary.ps1` → `deliver_result.ps1`) | Only when the timeline is read; none otherwise |
| Sub minutes | The timeline. When it can't be read, they are estimated from minutes played (`deliver_result.ps1`) | Estimated when the timeline isn't read |
| Injuries | Nothing | `injured` is always `false` |

**A real bug comes out of this.** When a result has player lines, `CareerGame.FromGame`
(`Engine/CareerGame.Matches.cs`) takes cards and injuries **only** from the game. So in a match
played in FL26 **nobody is ever injured**, and nobody is booked when the timeline wasn't read.
The sim's fitted result (`fitted`) has injuries and cards, but they are thrown away. This should
be fixed first: it is engine-side, and works without any new reading from the game.

**Design.**

1. **Say what was read** (ResultFile v2, still backward compatible). Add an optional
   `read: { cards, injuries, subs, ratings }` (booleans) to `ResultFile` and `GameResult`.
   `deliver_result.ps1` sets each one from what it really got:
   - `cards` and `subs` are true when the timeline was read and matched;
   - `ratings` is true when the stats list gave one for each player;
   - `injuries` stays false for now.

   A v1 file without `read` counts as "players and goals read, the rest not".
2. **Fill what was not read from the fitted sim** in `FromGame`:
   - `cards` false: take the yellows and reds of `fitted` for players who played, both in the
     lines and as events. Bans follow as they do for a simulated match.
   - `injuries` false: take `fitted`'s injuries for players who played. Same injury model, same
     lengths.
   - `subs` false: keep the estimate, but mark the sub events as estimated (no UI change).
   - `ratings` false: as now (fitted rating, or 6.5).
3. **Injury length when the game does report one.** Replace `rng.Next(5, 30)` in `FromGame` with
   the engine's own injury draw (`MatchEngine.InjuryDays`, `Engine/Sim/MatchEngine.cs:889`). That
   way a game injury and a sim injury look alike.
4. **Reading injuries from the game** (Windows discovery, later). Two routes, tried in this order:
   - **OCR.** Check whether the post-match timeline or the player list marks an injury (in the
     PES family, a red-cross icon by the name, or an injury line on the timeline).
     `collect_summary.ps1` already sorts timeline icons into `up/down/ball/yellow/redcard`; add
     `injury` if the icon exists.
   - **Memory.** `fl26bridge.lua` already finds `stats.ptr` and notes that the exe's
     per-player stats check reads near `base+0x25E18`. A read-only dump at full time, compared
     across a match with a known booking and injury, could give cards, injury flags and the
     on/off minutes in one go. That would also free the result from OCR.
5. **Docs.** Bring `APP_INTEGRATION_CONTRACT.md` §3, `README_run_match.md` "A career match" and the
   `GameResult` summary in `Engine/Views.cs` ("none, until the reader … exists") up to date.

**Files.** `GL/ResultFile.cs`, `GL/ResultImporter.cs`, `Engine/Views.cs` (`GameResult`),
`Engine/CareerGame.Matches.cs` (`FromGame`, `ApplyResult`, `AddGameDetail`),
`FL26CE/deliver_result.ps1`, `FL26CE/collect_summary.ps1`, `SiderAddons/modules/fl26bridge.lua`.

**Risks / tests.**
- Unit tests (any OS):
  - a v1 file still imports;
  - a file without cards gets the sim's cards and the bans follow;
  - an injury in the file gives an engine-length injury;
  - `AddGameDetail` behaves the same (it replaces the lines but keeps the earlier injuries and
    bans, which is right).
- Windows: one match with a booking and a substitution played from the app. The import must show
  the booking, the right sub minute and `read.cards = true`.

### 1c. Match length, extra time, penalties, second legs

**Applies.** The current state:
- `MatchPlan` carries `MatchMinutes`, `ExtraTime`, `Penalties`, `Leg` and `Carry`
  (`Engine/CareerGame.GameLink.cs`), and `squad.json.rules` sends them.
- `FL26CE/matchset.lua` sets extra time and penalties from `rules` through
  `set_match_settings`. This has not been seen in a real match.
- `RunnerInstaller`'s warning, "The competition's match length, extra time and penalties aren't set
  in the game", is out of date.
- The second leg's aggregate (`aggregate_carry`) is **not** applied: the game cannot start at a
  score.

**Design.**
- **Length.** Every competition plays 90 minutes, so `minutes` is information only. The game's
  half length is a user setting in its menus (5–45 game minutes), not real minutes, and the
  clock the result reports is match time. Nothing to write. Remove the stale warning, and keep
  `set_match_time` unused.
- **Extra time and penalties in a single tie.** Keep `matchset.lua`. Add its log line to the
  run's status, so the app can see whether the rules were applied.
- **Second legs** (recommended, Q2). The game plays the second leg as 90 minutes with extra time
  and penalties **off**. The app decides what follows:
  - If the aggregate is level after 90 and the tie needs a winner, the importer runs extra time
    and, if needed, penalties in the career's own engine, from the game's 90-minute score.
    `ApplyResult` already fits the sim to the given score. Add "start from this score at 90" to
    that fit.
  - The match screen says "extra time simulated".
  - The alternative is to find the score in memory and set it at kick-off, the way
    `set_marking.ps1` writes at the match menu. That needs discovery and may be overwritten at
    kick-off. Try it later, only if the user wants extra time played in the game.

  The same rule covers a group's last match or a league decider: none needs extra time.
- **`period_reached`.** It is read and not used. Use it to check that a file claiming a shoot-out
  really reached the shoot-out period.

**Files.** `FL26CE/matchset.lua`, `GL/RunnerInstaller.cs` (warning), `GL/RunnerSquad.cs`
(`rules`), `Engine/CareerGame.Matches.cs` (`RulesFor`, the fit from a 90-minute score),
`GL/ResultImporter.cs`.

**Windows tests.**
- A cup tie level at 90 with extra time on: the game goes to extra time, and `pk_*` arrives after a
  shoot-out.
- A league match level at 90: the game ends at 90.
- A second leg: the game ends at 90, and the app settles the tie on aggregate.
- `bridge\matchset.log` shows the values for each case.

---

## 2. Advanced instructions and shirt numbers into the game

### 2a. The tactics (comparison item 8)

**Applies.** What reaches the game today:
- Both sides' **formation** (`set_formations.ps1` → `TacticsFormation.bin`).
- The **ten team settings** (`set_tactics.ps1` → `Tactics.bin`, bits decoded in
  `HANDOFF_GAME_PLAN.md` §6).
- **Tight marking** (`set_marking.ps1`, memory, Defence1). Its effect in play has not been seen.

What doesn't: the four advanced-instruction slots, which live only in memory, and the
per-phase shapes (Kick-off / In possession / Out of possession) of `UI/pages/tactics.ts`. Those
shapes are display only: nothing stores them.

**Design.**
1. **Advanced instructions through memory** (generalise `set_marking.ps1` into
   `set_instructions.ps1`):
   - It runs at the match menu, where `set_marking.ps1` runs now, and writes all four slots
     `{instruction, target}` for **both** sides:
     - the user's side through its own tactic record;
     - the opponent's through the record 0x248 further on;
     - both of the game's copies.
   - Slot order: the user's chosen tight marking takes Defence1. `advanced.defence` fills what is
     left, then `advanced.attack` goes into Attack1 and Attack2.
   - `counter_target` gets a target automatically: the side's most advanced forward, by
     formation place. So it is no longer skipped.
   - A key whose number is unknown is skipped and logged.

   **Discovery first (Windows):** the instruction numbers. Known so far: off 0, swarm box 11,
   deep line 12, tight marking 14, low flanks 16. To find the rest:
   - set each instruction on the menu and read the slot with `discover_marking.ps1`;
   - check the opponent's offset (0x248) on the menu with the pad given to the away side;
   - check that the values survive kick-off: read memory again at 1 minute.
2. **Per-phase shapes: don't write them.** The game has no in/out-of-possession shapes. A tactic
   record has three formation versions (33 bytes each). In the PES family those are the three
   presets A/B/C, not phases. Writing three different shapes would only arm the in-game preset
   switch. Two options (Q3): either remove the phase tabs from Tactics, or say plainly on that
   screen that the phases are for the app's own engine.
3. **`GamePlan.Of` stays the one translator.** Update its key list to the game's own lists
   (`HANDOFF_GAME_PLAN.md` §6: `swarm_box` and `counter_target` are defensive, there is no
   `swarm_ball`). Fill `false_9`, `hug_touchline`, `tight_marking` from the career's settings only
   where an instruction already implies them. No new career instructions (match-day scope).

**Files.** `GL/GamePlan.cs`, `GL/RunnerSquad.cs` (`game_plan`, `mark`), `FL26CE/set_marking.ps1`
→ `set_instructions.ps1`, `FL26CE/run_match.ps1` (the call at the match menu),
`FL26CE/discover_marking.ps1`, `UI/pages/tactics.ts`, `HANDOFF_GAME_PLAN.md`.

**Risks.**
- The memory addresses move between launches, so the script must find the records by the
  formation bytes, as `set_marking.ps1` does.
- The game may rebuild the records at kick-off.
- The opponent's AI may ignore some instructions.

**Windows tests.** Read back on the advanced-instructions menu, with the pad on each side. Then a
whole match from the app with a gegenpress style opponent, re-reading memory at 1 minute.
Watching the effect in play is a judgement call and is left to the user.

### 2b. Shirt numbers

**Applies.**
- The game shows shirt numbers on the line-up screen, the scoreboard and the kit.
- The career has none: `MatchSquadPlayer.Shirt` is the order in the export (`i + 1`, in
  `CareerGame.GameLink.cs`), and `squad.json` doesn't even send it.
- The game's shirt is the low 10 bits of each `PlayerAssignment.bin` entry. The high bits are the
  line-up order that `RunnerSquad.StartSlots` relies on (`SlotInstaller.Pack`).

**Design.**
1. **The career's number.** Each squad man has a `shirt` (1–99, unique in the club):
   - It is given when he joins: his old number if free, otherwise the first free number by
     position (1 for a keeper, 2–5 for defenders, and so on).
   - It is kept until he leaves.
   - National squads take the numbers 1–23/26 at each call-up.
   - It can be changed on the Squad screen (◀ ▶ on the focused row, no new screen). The UI belongs to
     whoever plans the squad screens: see the hand-over note.
   - Leave world clubs' numbers out unless the export needs them: the export only ever needs the
     two clubs of your match. Number those clubs' men at export if they have no numbers.
2. **Into the game.** `squad.json` players get `shirt`. A new `set_shirts.ps1` runs from
   `launch_game.ps1` next to `set_formations.ps1`, with the game closed. It rewrites the low 10 bits
   of the slot clubs' entries in `_FL26AppWorld`'s `PlayerAssignment.bin`, keeping the order bits.
   It keeps `.original` the way the other table scripts do. Stand-ins ("Reserve") get the numbers
   left over.
3. **Check whether the kit's back number follows.** The Kit Server draws numbers from the kit's
   font, using the assignment's shirt. Confirm this on the line-up screen and in a replay.

**Files.** The schema (a `shirt` column on the career's squad rows, via `SchemaSql.cs`),
`Engine/CareerGame.GameLink.cs`, the signing and loan paths that add a man to a squad,
`GL/RunnerSquad.cs`, new `FL26CE/set_shirts.ps1`, `FL26CE/launch_game.ps1`, `FL26CE/wesys.ps1` (reuse).

**Risks.**
- `PlayerAssignment.bin` also holds the order that `StartSlots` depends on. A wrong mask breaks
  the XI.
- The memory squad write (`native_squad.ps1`) may also carry a number (`+0x12E`, "maybe shirt
  no" in `FL26Inject/NOTES.md`) that overrides the table. Check it.

**Windows tests.** Line-up screen and scoreboard show the career's numbers. The XI is still the
one picked. Run once with a number above 40.

### 2c. Fitness into the game (asked by the fitness session, 2026-12-17)

**Applies.** `MatchSquadPlayer` sends no fitness, so in a match played in FL27 a man the app has at
68 walks out fresh. Playing the same eleven every time then costs nothing on the pitch. No
condition, fatigue or starting-stamina field is known in the game's memory.

**Design (recommended to the fitness session, which owns the change).**
- Send each player's fitness, for both sides.
- In `RunnerSquad.Abilities`, take fitness off **after** `CalibratedOutfield`, or the calibration
  lifts it back:
  - `FitnessRules.General(fitness)` off every slot;
  - `FitnessRules.Legs(fitness)` more off Speed, Acceleration, Jump and PhysicalContact;
  - Stamina only by `General`, because the game's own drain already reads it;
  - floor 40.
- The game's line-up screen then shows a tired man lower.
- The drain during the match still comes from the minutes played, afterwards (`FitnessRules.Drain`).

**Later (Windows discovery).** Look for a starting-stamina value in the match copy of the player
object (around `+0xE18`, `FL26Inject/NOTES.md`). If one is found, write fitness there and keep
only the `General` cut. Also check whether Kick Off gives random condition arrows.

---

## 3. Writing only at the main menu

**Applies in a different form.** The runner already writes the tables, crests and `map.txt` only
while the game is **closed**, and closes the game after every match. Memory writes happen at the
screens meant for them. The gaps:

- `launch_game.ps1` skips all the table writes **silently** when the game is already running
  (`if (-not … Get-Process …)`). The match is then played with the previous match's formations,
  plans, crests and kits. Worse, `RunnerSquad.Arrange` has put the men in the slots of a formation
  the game doesn't have.
- `play_career_match.ps1` without `-GameDir` needs the game at the main menu and writes no tables
  at all.
- `SlotInstaller` (if kept) writes the tables whenever asked.
- Mod Studio rewrites `map.txt` on every world switch or build, so a kit line can be lost between
  matches (`set_kits.ps1` header).

**Design.**
1. **The rule: files are written only while the game is closed.** In `launch_game.ps1`, when the
   game is already running and a squad is given:
   - if it is at the main or title screen and nothing is in progress, close it the same way
     `play_career_match.ps1` does (`CloseMainWindow`, then kill after 15 s), write, and launch;
   - otherwise stop with a new exit code (5, "the game is open in a match or menu: close it") and a
     status message the app shows.

   No silent stale match. Closing an open game is a choice the user makes once (Q4). Default:
   ask on the match-day screen before **Play match**, with "Close it and play" and "Cancel".
2. **The app checks before it starts the runner.** `/gamelink/play` looks for the `FL_2027`
   process and returns that state, so the UI can ask the question before the UAC prompt, not
   after it.
3. **`map.txt` after Mod Studio.** `set_kits.ps1` already writes it before each launch, so a
   rebuild between matches is harmless. Nothing to add beyond the one rule above.
4. **`SlotInstaller`**, if it is kept (1a B), refuses while `FL_2027` runs.

**Files.** `FL26CE/launch_game.ps1`, `FL26CE/play_career_match.ps1`, `GL/MatchRunner.cs` (exit code
→ message), `Api/GameLinkEndpoints.cs`, `UI/pages/match-day.ts`.

**Windows tests.**
- Play match with the game open at the main menu: it closes and relaunches.
- Play match with the game open mid-match: refused with a message, and nothing written.
- Mod Studio rebuild between two matches: both matches get the right kits.

---

## 4. Backups of game files, with a count to keep

**Applies.** What the link writes into the game's folder, and how it is backed up today:

| File | Written by | Backup today |
|---|---|---|
| `_FL26AppWorld\…\pesdb\TacticsFormation.bin`, `Tactics.bin` | `set_formations.ps1`, `set_tactics.ps1` | `.original`, once |
| `…\render\symbol\flag\e_<team>_r*.png` | `launch_game.ps1` | `.original`, once |
| `content\kits\map.txt` | `set_kits.ps1` | a dated copy **every match**, never pruned (`FL26CE\backups`) |
| the competition name, logo, scoreboard, ball, stadium | `world_link\apply_match_link.ps1` (only in the runner folder, **not in the checkout**) | unknown |
| `PlayerAssignment.bin` (shirts, 2b) | `set_shirts.ps1` | — |
| `sider.ini`, `modules\fl26career.lua` and the `_FL26Career` root | `SlotInstaller` | none |

**Design.**
1. **One backup helper for every script that writes a game file:** `FL26CE/backup_lib.ps1`
   (dot-sourced), with `Backup-GameFile <path>`.
   - The first time it sees a file, it keeps it as `<file>.original`. That copy is the baseline
     and is never pruned.
   - On every write it also copies the file into `<runner>\backups\<yyyyMMdd-HHmmss>\<relative path>`.
     One folder per match run, so a run can be undone as a whole.
   - It then prunes to the newest **N** run folders. N comes from `squad.json.backups_keep`, which
     the app sends; the default is 10.

   `set_kits.ps1`'s own dated copies move into this scheme.
2. **Restore.** `restore_game_files.ps1 [-Run <stamp> | -Original]` copies a run's files, or the
   `.original`s, back. It only runs with the game closed (§3). The app gets **FL26 → Restore the
   game's files** (a popup listing the runs, plus "as installed").
3. **The app's own side.**
   - The keep count is a link setting in `GameLinkConfig` (`BackupsKeep`), shown on the FL26 page.
   - World snapshots (`WorldDb.Snapshot`, `Api/ApiHost.cs` `/snapshot` and before deleting
     leagues) are never pruned either. Give them the same keep-N, but never prune the
     "before deleting leagues" ones automatically.
4. **Bring `world_link\apply_match_link.ps1` into the checkout** (`tools/game-bridge/FL26CE/world_link`).
   Everything the app runs must be in the repository (see §6), and it writes game files that
   need the same backups.

**Files.** New `FL26CE/backup_lib.ps1`, `FL26CE/restore_game_files.ps1`; `set_formations.ps1`,
`set_tactics.ps1`, `set_kits.ps1`, `launch_game.ps1` (crests), `world_link/*`; `GL/GameLinkConfig.cs`,
`GL/RunnerSquad.cs`, `Data/WorldDb.cs` (`Snapshot` prune), `Api/GameLinkEndpoints.cs`, `UI/pages/link.ts`.

**Windows tests.**
- Twelve matches with N = 10: exactly ten run folders, and the `.original`s are untouched.
- Restore a run, then restore "as installed": the game starts and shows the stock slot clubs.
- A failed write leaves the previous file in place. The scripts already write `.new` and move it.

---

## 5. "Report a problem" bundle

**Applies.** The app keeps no log file of its own: there is no file logger in `Shell`, the
`CareerDesktop` or the API. Everything a match run leaves is spread over the game folder, the
runner folder and `%TEMP%`.

**Design.** **FL26 → Report a problem** (and the same button on the Saves screen) makes one zip in
the user's Documents. Nothing is uploaded. The user sends it themselves, so no one else's address
appears anywhere.

The zip holds:
- `versions.txt`:
  - the app version (Velopack; "not installed" from a checkout) and the database schema version;
  - the world release tag (world-updates);
  - the game exe's file version;
  - Sider's version and the `cpk.root` / `lua.module` lines of `sider.ini`;
  - a hash of each runner script in the runner folder next to the same script in the app. That
    says whether the copies have drifted (§6).
- From the app's exchange folder:
  - `squad.json`, `run_status.json`, `run_output.log`;
  - the last 5 `runs\<stamp>\` folders;
  - the last 5 `results\imported\` files and any file still waiting.
- From the runner folder: `set_marking.log`, `selection_cache.json`, its other logs (not the `discover` folders), and the
  last run's screenshots from `%TEMP%\fl26-launch`.
- From Sider: `sider.log`, `bridge\result.json`, `bridge\matchset.log`.
- A new **app log**. The API host writes exceptions, game-link calls and runner exits to
  `%APPDATA%\FL26Database\logs\career-<date>.log`, kept 14 days. This is the one new piece of
  infrastructure, and the bundle is most useful with it.
- **The career save, optional.** A tick-box, off by default, because saves are large. It is copied
  with `VACUUM INTO` (as `SaveStore.CopyTo` does) together with its `.structures` folder.

Paths in the text files have the user's profile folder replaced by `%USERPROFILE%`.

**Files.** New `Api/ProblemReport.cs` and an endpoint `/career/report`, `Shell` (the file logger),
`UI/pages/link.ts`, `UI/pages/saves.ts`.

**Tests.** A unit test builds a bundle from a fake game folder (any OS). Windows: one bundle after a
real run, opened by hand: the logs are there and the paths are anonymised.

---

## 6. The user's own database and setup (FL26 sizes, FL2027, PES2021)

**Doesn't apply as The Gaffer means it.** The Gaffer has to adapt to the size of a Master League
save. Here the game only ever sees two slot clubs. Their squads are rewritten in memory every
match, so the size of the game's database doesn't matter beyond the Player.bin cap that
`SlotInstaller` already warns about. The world comes from NewLife plus the published world, not
from the game (`docs/import-newlife.md`: game ids are deliberately not imported).

- **FL2027** is already the game the runner drives (`FL_2027`, `FL 2027 start.exe`). The names
  "FL26" in the app and docs are historical.
- **PES2021** would need every memory offset, every table layout and every OCR screen found
  again. It does not apply.

**What does apply: the runner only works on one machine's setup.** This is the real equivalent of
"adapting to the user's install":

- Hard-coded paths: `C:\Games\spfl26\FL26CE` in `RunnerInstaller` and `launch_game.ps1`;
  `C:\Games\SP Football Life 2027\SiderAddons\content\kits` in `set_kits.ps1`; the default
  team ids in `RunnerInstaller`.
- 1600×900 and the Russian UI (the OCR reads Russian labels).
- **An installed app cannot find the runner scripts.** `RunnerInstaller.FindScript` looks for a
  checkout, and the release (`.github/workflows/release.yml`) does not ship `tools/game-bridge`.
- The runner folder is a hand-made copy of `FL26CE`, which "nothing copies automatically"
  (`HANDOFF_GAME_PLAN.md` §2), so it drifts.

**Design.**
1. **Ship the runner with the app.** The release copies `tools/game-bridge/FL26CE`,
   `FL26Reader` and the Sider modules into the publish folder (`game-bridge\`).
   `RunnerInstaller.FindScript` looks there first. **FL26 → Use the match runner** installs and
   updates the runner folder from that copy, after backing up what it replaces (§4). The runner
   folder is then a copy the app owns, not a second source.
2. **Paths come from the link, not constants.**
   - `set_kits.ps1` takes `-GameDir`.
   - `launch_game.ps1` and `play_career_match.ps1` pass it on.
   - The runner folder defaults to `<GameDir>\FL26CE` for a new install, not `C:\Games\spfl26`.
3. **A setup check:** **FL26 → Check the game**, also run before **Play match**. Read-only, a list
   of ✓/✗ with the fix for each:
   - the game folder and exe;
   - `_FL26AppWorld` active in `sider.ini`;
   - `fl27result`, `matchset` and the Kit Server registered;
   - the slot clubs found in `leaguebuilder-plan.json` (`RunnerInstaller.FromWorld`);
   - the runner scripts up to date;
   - the screen resolution;
   - the game's UI language, read from its settings file (location to find);
   - Player.bin within the cap.
4. **Other languages and resolutions** (later, Q5). The OCR is already scaled to 1280 wide
   (`Read-Region`), so other 16:9 resolutions may just work: test 1920×1080. An English UI
   means a second label table for every Russian regex. Gather them into one `labels.ps1` per
   language now, so a second language is a file to fill, not an edit all over the scripts.

**Files.** `.github/workflows/release.yml`, `GL/RunnerInstaller.cs`, `FL26CE/launch_game.ps1`,
`set_kits.ps1`, `play_career_match.ps1`, the OCR scripts (`labels.ps1`), `Api/GameLinkEndpoints.cs`
(`/check`), `UI/pages/link.ts`.

**Windows tests.**
- An installed build on a clean folder sets up the runner and plays a match.
- Check the game reports each ✗ correctly: rename `sider.ini`'s root, unregister `matchset`.
- One match at 1920×1080.

---

## 7. Tying careers to game saves

**Doesn't apply.** The game holds nothing of the career:
- the slot clubs are rewritten for every match;
- the game is closed after it;
- no Master League save is used.

Loading an older game save changes nothing here.

**What the user wants from it does apply:** going back to before a bad moment, such as a match
imported wrongly, a crash mid-import, or a decision regretted. The career has no restore points.
`SaveStore` can create, rename and delete, but keeps no history.

**Design: the career's own restore points.**
- `SaveStore.Backup(save, reason)` writes `saves/<name>.backups/<yyyyMMdd-HHmmss> <reason>.fl26db`
  (via `VACUUM INTO`) and a copy of `<name>.structures/` beside it. A save is only whole with its
  structures (world-sync.md).
- It is taken automatically:
  - before each **Play match** / export;
  - on 1 July (the turn of the year);
  - before the career takes a world update.
- It keeps the newest **N** (a setting, default 5). A point the user names by hand is never pruned.
- **Saves → Restore** is a popup listing the points, with date, game date and reason. Restoring
  makes the current state a point of its own first, so a restore can be undone.
- `Rename` and `Delete` move or remove the `.backups` folder with the save, as they do
  `.structures`.
- A result file still waiting after a restore is imported only if its fixture is unplayed in the
  restored save. `ResultImporter` already refuses a fixture that is not the last export.

**Files.** `Api/SaveStore.cs`, the career endpoints for saves, `UI/pages/saves.ts`,
`Api/GameLinkEndpoints.cs` (point before play).

**Tests.** Unit tests on any OS:
- create, prune and restore, including the `.structures` copy;
- rename and delete carry the folder.

Windows: restore after a match was imported, then play the match again from the app.

---

## 8. Bundled Sider modules (economy, registration, injuries) and the regen fix

**Superseded, doesn't apply.** The Gaffer's modules patch the Master League's own economy,
registration, injury and regen behaviour, because the game runs its career. Here every one of
those lives in the career's engine:
- money: `docs/economy.md`, `sponsorship.md`;
- injuries: `MatchEngine`, plus 1b for injuries from the game;
- youth: `FillThinSquads`, the academy, `youth-and-potential.md`;
- registration: §10 below.

The game only plays a single Kick Off match.

The modules this link does need are all its own:
- `fl27result.lua` (full time and score);
- `matchset.lua` (extra time and penalties);
- the Kit Server's `kits.lua`;
- the probe `fl26bridge.lua`.

`fl26career.lua` goes or merges (1a). The work is housekeeping:
- ship all of them with the app (§6);
- have the setup check verify they are registered;
- keep `fl26bridge.lua` as a probe, off unless debugging.

One piece is worth borrowing in spirit: **an in-match injury from the game must count**. That is
1b, not a module.

---

## 9. A custom sponsor logo on the in-game kit

**Applies in principle; recommend parking it** (Q6). The career has shirt, kit, stadium and sleeve
sponsors (`career_sponsor`, `docs/sponsorship.md`) with names and trades, but no pictures. The game
kit is a folder of `.ftex` textures from the Megapack, with the real sponsor painted into the
texture (`docs/kits.md`). Neither the Kit Server's `config.txt` nor the kit format has a separate
sponsor layer.

**What it would take.**
1. A logo for each sponsor, generated from its name and trade (a word-mark PNG in the club's kit
   colours). It would be kept by sponsor id beside the crests (`data/badges`-style; note the
   badges folder can't be redirected: badges-dir memory).
2. For each kit folder and its p1 to p3 parts:
   - find the chest area in the texture's UV layout, which differs from kit to kit and needs a
     template or a hand-set rectangle;
   - paint over the real sponsor with the shirt colour;
   - composite the logo;
   - write a new `.ftex` into an app-owned kit folder `_FL26Career\<club>`;
   - map the slot club to it in `map.txt`.
3. Re-do the kit at each sponsor change.

The cost is high (an ftex writer, a per-kit layout, colour matching) and the result is fragile.
The benefit is cosmetic and only for the user's club. A cheaper middle step: show the sponsor's
word-mark in the app's own kit drawings (`home_kit` colours) and leave the game kit as it is.

---

## 10. Squad registration rules (roadmap §6)

**Applies, engine-side only.** The game needs nothing: the export already sends only the men who
can play. The rules belong in the structure files (structures-control memory), with no
hard-coded country rules. They must be small, and must not touch rules the confederation
reviewers own.

**Design.**
1. **The rules in the files.** An optional `registration` block in a country's structure file:
   ```json
   "registration": { "squad": 25, "homegrown": 8, "club_trained": 4, "under": 21,
                     "foreign": { "max": 5, "on_pitch": null, "exempt": ["EU"] }, "deadline": "window_close" }
   ```
   - A continental competition's file may carry its own `registration` (an A list, `"cup_tied":
     true`), but **add it only where the reviewers of that confederation agree**
     (confederations-reviewed-elsewhere).
   - Missing block = no limits, which keeps every country as it is today.
   - The Structures tab shows and edits the block.
2. **The state.** A `registration` row per club, season, competition and player, written at each
   window's close. Home-grown means three seasons at a club of the country before 21. That comes
   from the `transfer` table and the academy, so it is known only for time inside the career.
   Players from before the career count as home-grown at their own club if their nationality is
   the club's (open question Q7).
3. **Your club.** At the window close (and on day one of a career), if the squad breaks a rule, a
   **popup** lists the squad with ticks, the counts against the limits, and A to confirm (keep-features-small:
   a popup, no new screen). The Squad screen marks the men left off. Left-off men can't be picked
   (`BestXi`, the match-day screen, `MatchSquads`) until the next window. An injured player can
   be swapped out where the rules allow it (later).
4. **World clubs.** They register automatically, by level, keeping the quotas and leaving out the
   weakest. Their market (`WorldMarket`) counts the quota as a need: a club at its foreign limit
   doesn't sign a foreigner to sit out.
5. **Under-21s** don't need registering under `"under"`, which helps the thin-squad clubs.

**Files.** The structure model in `Domain` (country and competition files) and the Structures tab;
the schema (`registration`); `Engine/CareerGame.*` (the window close, `MatchSquads`, `BestXi` in
`CareerGame.Matches.cs`, `Engine/Sim/Squads.cs`); `WorldMarket.cs` (quota as need); the UI's Squad page
and a popup. Mockup first on the Design canvas (gamepad-first screens).

**Risks.**
- An AI that can't meet its quota leaves an unfillable squad. It must fall back to under-21s,
  then to ignoring the rule, with a log line.
- Real clubs from before the career have no home-grown history (Q7).
- Performance: one pass over ~12,000 clubs per window.

**Tests.** Engine unit tests, on Windows as usual:
- quota enforcement;
- AI registration keeps the best XI;
- a cup-tied player is refused;
- a country with no block plays as today.

---

## Open questions (the user's to decide)

1. **The Sider-only path:** retire it (recommended), or keep a no-runner mode with
   `capture_result()` filled in (1a)?
2. **Second legs:** extra time and penalties after a level aggregate simulated by the app from the
   game's 90 minutes (recommended), or a memory route that starts the game at the aggregate (1c)?
3. **Tactics phase tabs:** remove them, or keep them labelled as the app's engine only (2a)?
4. **An open game at Play match:** ask each time, always close it, or always refuse (3)?
5. **Other UI languages and resolutions:** only Russian at 1600×900 for now, or plan English and
   1080p (6)?
6. **The in-game sponsor logo:** park it, do the app-only word-mark, or build the kit texture
   pipeline (9)?
7. **Registration, players from before the career:** home-grown by nationality at their club, or
   home-grown only from what the career sees (10)?
8. **Keep counts:** 10 runs of game-file backups, 5 career restore points. Do these suit, and
   should world snapshots be pruned too (4, 7)?

## Build order

1. **Injuries and cards from the fitted sim** when the game didn't give them, the `read` flags,
   and the engine's injury length (1b, steps 1–3). This fixes a live bug (no injuries in FL26
   matches) and is engine-only.
2. **Ship the runner with the app, paths from the link, setup check** (6). Every later script
   change then reaches the user's machine reliably.
3. **Files only while the game is closed** (3), and the **backup helper with keep-N** plus
   bringing `world_link` into the checkout (4).
4. **Career restore points** (7).
5. **Report a problem**, with the app log (5).
6. **Retire or finish the Sider-only path** (1a, after Q1).
7. **Match rules:** check `matchset.lua` live, settle second legs in the app (1c).
8. **Shirt numbers** (2b), then **advanced instructions through memory** (2a, discovery first).
9. **Reading injuries, cards and sub minutes from the game** (1b step 4, discovery).
10. **Registration rules** (10): mockup first, then the engine.
11. The **sponsor logo** only if Q6 says build.

Steps 1, 4, 5 and 10 are C# and can be unit-tested anywhere; their tests still run on Windows.
Steps 2, 3, 6–9 need the game on Windows. After any UI change, rebuild the UI before restarting the
app.
