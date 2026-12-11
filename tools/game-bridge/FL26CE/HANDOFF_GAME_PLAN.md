# Handoff: the career's tactics into FL26's game plan (2026-12-10)

For the agent working on the Windows machine, in the FL26 deployment paths. Read this whole file before
touching the game; `README_run_match.md` and `APP_INTEGRATION_CONTRACT.md` are the background.

## 1. Why

The career app has tactics for every team, but the game sees almost none of them. Today a match played in
FL26 gets the squads, the abilities, the kits and crests, the match rules and **one tactical thing: the
formation of the side the pad is given to** (`select_formation.ps1`). Everything else is used only by the
app's own match engine:

- **The user's instructions**, seven of them: mentality, pressing, defensive line, tempo, width, passing and
  a counter-attack switch.
- **The opposing manager's style**, one of eight: Possession, Gegenpress, Counter-attack, Low block, Direct,
  Wing play, Youth project, Pragmatist. Each comes with a formation and its own set of the seven
  instructions. In the game the opponent plays its default 4-3-3 with the game's default plan.

**Goal:** the match played in FL26 should look like the match the app would have simulated. That means the
user's side plays their instructions, and the opponent plays its manager's formation and plan.

## 2. Where things are

| What | Path |
|---|---|
| The game | `C:\Games\SP Football Life 2027` (the app calls it `GameDir`; check the user's actual folder) |
| The runner's scripts, as deployed | `C:\Games\spfl26\FL26CE` (`RunnerDir`: `run_match.ps1`, `select_formation.ps1`, `probe_keys.ps1`, `pad_mute.ps1`, `native_squad.ps1`, the `discover_*` scripts) |
| What the app hands over per match | `<GameDir>\SiderAddons\career\squad.json` (with `run_status.json` and `results\` beside it) |
| The app's world in the game | `<GameDir>\SiderAddons\livecpk\_FL26AppWorld` (its `leaguebuilder-plan.json`, `fl26playerids.json`) |
| The scripts' source of truth | `tools\game-bridge\FL26CE` in the app's checkout: `play_career_match.ps1` runs from there, and runs `run_match.ps1` from `RunnerDir` |

**Every script you change or add goes into both places:** the checkout's `tools\game-bridge\FL26CE`, which is
committed, and the copy in `C:\Games\spfl26\FL26CE`. Nothing copies one to the other automatically.

## 3. What the app will send (the contract to build against)

Each side of `squad.json` gets a `game_plan` object next to `formation`. The app does all the translating,
so the runner only applies values. **Writing it in the app is your job too** (4.0). `null` means "leave the game's setting alone": skip it
and save the menu time.

```json
"home": {
  "formation": { "name": "4-2-3-1", "row": 1, "career": "4-2-3-1" },
  "game_plan": {
    "source": "user",
    "style": null,
    "attacking_style": "possession",
    "build_up": "short",
    "attacking_area": "wide",
    "positioning": "maintain",
    "support_range": 4,
    "defensive_style": "frontline_pressure",
    "containment_area": null,
    "pressuring": "aggressive",
    "defensive_line": 8,
    "compactness": 6,
    "advanced": { "attack": ["tiki_taka"], "defence": ["gegenpress"] }
  }
}
```

- `source` is `user` (the side with the pad) or `manager` (the AI's side; `style` then names the manager's style).
- Values:
  - `attacking_style`: `counter` | `possession`
  - `build_up`: `long` | `short`
  - `attacking_area`: `wide` | `centre`
  - `positioning`: `maintain` | `flexible`
  - `defensive_style`: `frontline_pressure` | `all_out_defence`
  - `containment_area`: `middle` | `wings`
  - `pressuring`: `aggressive` | `conservative`
  - `support_range`, `defensive_line`, `compactness`: integers 1–10
  - `advanced`: up to two attacking and two defensive instruction keys (see 4.4)

**Until the app writes this** (4.0), edit a real `squad.json` by hand (a copy, not the one the app is waiting on)
and test with that. If the game's settings turn out to be named or scaled differently from the list above,
**the game wins**: write down what the game really has (section 6), and the contract gets changed to match.

## 4. The work, in order

### 4.0 The app side: write `game_plan` into squad.json

Also yours. In the checkout:
- Carry the plan with each side of the match: `MatchSquad` / `MatchPlan` in
  `FootballLifeModing.Engine/CareerGame.GameLink.cs`.
  - The user's side takes `MyPlan()` (`CareerGame.Tactics.cs`), or `NationPlan()` for a national-team match.
  - The other side takes `StyleOf(clubId).Plan` (`CareerGame.Managers.cs`, styles in `Engine/Sim/ManagerStyles.cs`).
- Translate it with the table in section 5, in one place, e.g. `FootballLifeModing.GameLink/GamePlan.cs`.
- Write it into `squad.json` in `RunnerSquad.Write` (`FootballLifeModing.GameLink/RunnerSquad.cs`).
- Test the translation in `FootballLifeModing.Tests`, one case per manager style.
- Build the Mac/Windows app as usual: the career app serves the prebuilt UI, but this change is C# only.

Change the section 5 table if section 6's findings say the game wants something else.

### 4.1 Survey the Game plan screen (read only)

`select_formation.ps1` already gets to `План игры` (Game plan) from the match menu, then into `Готовые
тактики` (preset tactics) and its first row, `Смена тактической схемы` (change tactical scheme). The screen
has other tiles beside `Готовые тактики`.

Photograph every tile and sub-screen the way `discover_scheme_walk.ps1` photographs the formation list. Make
a `discover_game_plan_walk.ps1` that saves `discover\game_plan\*.png` and an OCR text dump of each. For each
setting, record:

- its Russian label exactly as the OCR reads it;
- the screen and row it is on;
- what kind of control it is (two-way toggle, 1–10 slider, list) and which keys change it;
- its default value for the slot clubs;
- whether it is saved per tactic set (A/B/C) or per team.

The game descends from PES 2021, so expect a team-strategy page and an advanced-instructions page. The labels
below are **guesses to check, not facts**:

- `Стиль атаки` (Контратака / Владение мячом)
- `Построение атаки` (Длинный пас / Короткий пас)
- `Зона атаки` (Фланги / Центр)
- `Расстановка/Позиционирование` (Сохранять / Гибкая)
- `Зона поддержки` (1–10)
- `Стиль обороны` (Прессинг на передней линии / Глухая оборона)
- `Зона сдерживания` (Центр / Фланги)
- `Прессинг` (Агрессивный / Сдержанный)
- `Линия обороны` (1–10)
- `Компактность` (1–10)
- Advanced instructions, two attacking and two defensive slots: Tiki-taka, Wing rotation, False 9, Hug the
  touchline, Counter target, Gegenpress, Tight marking, Deep defensive line, Swarm the box…

Deliverable: section 6 of this file filled in, and the screenshots kept in `discover\game_plan`.

### 4.2 Apply the user side's plan through the menus

Write `select_game_plan.ps1` in the style of `select_formation.ps1`:

- dot-sourced by `run_match.ps1`, using its `Send-Keys` and `Read-Region`;
- starts at the **match menu** and returns there;
- `Set-GamePlan -Side home|away -Plan <the game_plan object>` returns `''` when everything was set, otherwise
  what went wrong.

Rules (the same as the formation's):

- **Check every change by OCR.** Read the value after setting it. A slider is set by going to one end, then
  stepping N times, then reading it back. Never trust a key count alone.
- **On anything unrecognised, back out** (Esc until the match menu) and return the reason. The match must
  **always** still kick off: a failed game plan is logged, never fatal.
- **Skip `null` settings.** If the whole plan is `null`, don't open the screen at all.
- **Fit inside the formation step.** In `run_match.ps1` the key burst already stops before kick-off when the
  formation needs setting. Make it stop when the formation **or** the game plan needs setting. Run
  `Select-GameFormation` first, then `Set-GamePlan`, then the kick-off key.
- **Keep the input locks** (`probe_keys.ps1`'s keyboard/mouse lock and `pad_mute.ps1`) for the whole stop at
  the match menu. Watch the 420 s watchdog of `pad_mute.ps1`: if the menus take long, restart it. Never
  switch the controllers off as devices (see `README_run_match.md`).
- **Report through the status file:** `Set-State 'game_plan' 'setting the game plan: …'`, and on failure
  `'game plan not set, the game plays its own: <why>'`.
- **Time:** measure it. The formation takes about 25 s. Aim for the whole game plan in under 60 s, and say so
  in the README if it takes longer.

Test it with `test_select_game_plan.ps1` (elevated, game at the match menu, like `test_select_formation.ps1`).
Then run a whole match from the app (**Play match**) with a hand-edited `squad.json`, both with the pad on the
home side and on the away side.

### 4.3 The opponent's formation and plan (investigation first)

Only the side the pad is given to can be edited in the menus, so the opponent needs another route. Try these
in order and **report before building**:

1. **The game's database.** PES-family games keep each team's formation and AI game plan in their database
   (a team-tactics table next to the team table). The app's world is a `livecpk` folder. If the slot clubs'
   tactics rows can be written there **while the game is closed** (`launch_game.ps1` already patches crests
   at that moment), the AI would play them from the start. Find out:
   - whether FL26 has such a table;
   - where `_FL26AppWorld` overrides it;
   - the row layout for the slot clubs' team ids (`leaguebuilder-plan.json`; the defaults are 71583 and
     71584).

   The catch: the game is often already running between matches, so this only works on a fresh launch. Say
   whether a restart per match is acceptable, measured in seconds.
2. **Memory, before kick-off.** `FL26Inject\NOTES.md` points at a formation/lineup list after the club
   record (around club+0x298). Use `discover_formation.ps1` and `discover_memdiff.ps1` (snapshots across
   changes made by hand) to find the formation field and the game-plan fields of a club. Find them for the
   side **without** the pad by making the change on that club while it has the pad, in a test run. Then
   write them the way `native_squad.ps1` writes names, after team selection and before kick-off.
3. **Giving the pad to the opponent for a moment.** At the controller screen, could the pad be moved to the
   other side, its plan set through 4.2, and the pad moved back? It is fragile, so only try it if 1 and 2
   fail. Never leave the user controlling the wrong team.

Whichever route works also carries the opponent's **formation** (the app already sends it in
`away.formation` / `home.formation`; today it is ignored for the side without the pad).

### 4.4 Advanced instructions (last)

Only after 4.2 works. The app will send keys like:

- attacking: `tiki_taka`, `wing_rotation`, `false_9`, `hug_touchline`, `counter_target`, `swarm_box`
- defensive: `gegenpress`, `tight_marking`, `deep_line`, `swarm_ball`

Map each key to the game's own label (section 6). A key the game doesn't have is skipped and logged. An
instruction that needs a chosen player (`counter_target`, `tight_marking`) is skipped for now.

## 5. How the app translates (implemented in 4.0)

The career's levels, lowest first:

- mentality: 0 very defensive … 2 balanced … 4 very attacking
- pressing, line, tempo, width: 0 low / deep / slow / narrow, 1 normal, 2 high / fast / wide
- passing: 0 short, 1 mixed, 2 direct
- counter: true or false

| Game setting | From the career's instructions |
|---|---|
| attacking_style | `counter` if counter is on, or passing is direct and mentality is at most balanced; otherwise `possession` |
| build_up | short → `short`; direct → `long`; mixed → `short` with possession, `long` with counter |
| attacking_area | wide → `wide`; narrow → `centre`; normal → `null` |
| positioning | very attacking, or attacking with a fast tempo → `flexible`; otherwise `null` |
| support_range | short 3, mixed 5, direct 7; wide +1, narrow −1 |
| defensive_style | high press or high line → `frontline_pressure`; low press or deep line → `all_out_defence`; otherwise `null` |
| containment_area | narrow → `middle`; wide → `wings`; normal → `null` |
| pressuring | high → `aggressive`; low → `conservative`; standard → `null` |
| defensive_line | deep 3, normal 5, high 8; very defensive −1, very attacking +1 |
| compactness | narrow 8, normal 5, wide 3; high press +1 |
| advanced | counter → `counter_target`; high press + high line + attacking or more → `gegenpress`; short passing + slow tempo → `tiki_taka`; wide + attacking or more → `wing_rotation`; deep line + defensive or less → `deep_line` |

The eight manager styles go through the same table using their own instructions. For example, Low block plays
5-3-2 with defensive mentality, standard press, deep line, slow tempo, narrow width and mixed passing.

## 6. Findings (fill in)

Surveyed 2026-12-10 at the match menu of a career match, pad on the **away** side (screenshots and
`ocr_dump.txt` in `discover\game_plan`). The defaults are what that away slot club showed.

**Getting there.** Match menu tile `План игры` (right of `Розыгрыш мяча`) → Enter → tile `Готовые тактики`
(the first of five: also `Состав и тактическая схема команды/Изменить позицию`, `Параметры футболиста`,
`Параметры поддержки`, `Управление данными`) → Enter → list: `Смена тактической схемы`, `Действия при атаке`,
`Действия при защите`, `Дополнительные стили игры`. The list keeps its cursor between visits. Esc goes back one
screen. Coming back to the match menu, the focus stays on `План игры`, **not** on kick-off.

The pad side's panel is the right half for the away side. The home side's left half is inferred from the
headings and has **not been seen** on these screens.

| Setting | Russian label (OCR) | Screen / row | Control and keys | Values in the game | Default | Per tactic set? |
|---|---|---|---|---|---|---|
| attacking_style | Стиль атаки | attack / 1 | two-way, Right/Left | Игра на контратаках, Контроль мяча | counter | not checked |
| build_up | Наращивание | attack / 2 | two-way, Right/Left | Длинный пас, Короткий пас | short | not checked |
| attacking_area | Зона атаки | attack / 3 | two-way, Right/Left | Широта атаки, По центру | centre | not checked |
| positioning | Выбор позиции | attack / 4 | two-way, Right/Left | По позициям, Гибкая | flexible | not checked |
| support_range | Расст. между игрок. | attack / 5 | 10-segment bar | stepping not tried | 5 | not checked |
| defensive_style | Стиль обороны | defence / 1 | two-way, Right/Left | Высокий прессинг, Тотальная оборона | frontline pressure | not checked |
| containment_area | Зона сдерживания | defence / 2 | two-way, Right/Left | По центру, Широта атаки | middle | not checked |
| pressuring | Прессинг | defence / 3 | two-way, Right/Left | Агрессивно, Осторожно | aggressive | not checked |
| defensive_line | Линия защиты | defence / 4 | 10-segment bar | stepping not tried | 8 | not checked |
| compactness | Компактность | defence / 5 | 10-segment bar | stepping not tried | 8 | not checked |

Four rows show at a time; neither list wraps round.

**Settings bytes, all decoded** (test of 2026-12-11, four launches plus the unchanged 0x50ad6747):

| Bits | Setting | Meaning |
|---|---|---|
| 0-3, 4-7, 8-11 | compactness, support_range, defensive_line | value - 1 |
| 23 | positioning | 1 = flexible |
| 25 | attacking_style | 1 = possession |
| 26 | pressuring | 1 = conservative |
| 27 | containment_area | 1 = wings |
| 28 | attacking_area | 1 = centre |
| 29 | defensive_style | 1 = all-out defence |
| 30 | build_up | 1 = short |

`set_tactics.ps1` writes both sides' `game_plan` this way before the game starts; the menu route below is not needed
for these ten. Where the advanced instructions are stored is not known, so they are not applied.

**Advanced instructions in the running game's memory** (found 2026-12-11 with `discover_marking.ps1`; the pad side,
at the match menu). The game's tables do not hold them.

- A tactic record starts with the formation (three versions of 33 bytes: 11 roles, then 11 depth/width pairs) and
  is 0xA0 bytes; three records a team, and the game keeps a second copy of them. In the record, slots are pairs of
  u32 {instruction, target}: Defence1 at +0x7C, Defence2 at +0x84 (Attack1 +0x6C and Attack2 +0x74 by the same
  spacing, not checked). Settings from +0x8C. The away side's records are 0x248 after the home side's (read from the
  memory copy, not checked on the menu).
- Instruction numbers seen: off 0, swarm box 11, deep line 12, tight marking 14, low flanks 16.
- Target of tight marking: the opponent's formation place 0-10 (read 10 for their centre forward, 8 for a winger).
- Writing {14, 10} into Defence2 showed on the menu as tight marking.
- Not known yet: whether it acts in play, whether the match takes another copy at kick-off. Addresses move between
  launches: `set_marking.ps1` finds the records by the formation bytes the app wrote (and writes Defence1).

**Advanced instructions** (`Дополнительные стили игры`): slots `Атака1`, `Атака2`, `Защита1`, `Защита2`, all
`Выкл.`; Enter on a slot opens its list. The first visit shows a three-page help overlay (Enter each).

- Attack list, in order: Выкл., Ограничение смещений, Псевдовингер, Акцент на оборону, По самой бровке
  (`hug_touchline`), Атакующие задние защитники, Карусель на фланге (`wing_rotation`), Тики-така
  (`tiki_taka`), Ложная «девятка» (`false_9`), Стягивание в центр, Ложные защитники.
- Defence list, in order: Выкл., Низке фланги (as the game spells it), Плотная опека (`tight_marking`),
  Низкая линия защиты (`deep_line`), Скопление в штрафной (`swarm_box`), Неучастие в пресс-ге
  (`counter_target`, going by its label), Контрпрессинг (`gegenpress`).

So `counter_target` and `swarm_box` are **defensive** in this game, and there is no `swarm_ball`.

Opponent route: **the database** (route 1), being proved. The menus show only the pad side's tactics.
`_FL26AppWorld\common\etc\pesdb` has both tables (WESYS-wrapped, 12-byte records), and the game closes after
every match, so each match is a fresh launch anyway.

- `Tactics.bin`: tactic id (u32), team id (u32), 4 bytes of settings. Two records a team; the slot clubs'
  tactic ids are 34383/34384 (71583) and 34385/34386 (71584).
- Settings (u32): bits 0-3, 4-7, 8-11 are bars stored as value-1 (bits 4-7 fits `support_range`; the other two
  are the line and compactness, order unknown). Bit 24 is the record's number. Bits 12, 13, 14, 15, 16, 18, 23,
  25-30 vary between clubs: the two-way settings are among them (not told apart yet).
- `TacticsFormation.bin`: tactic id (u32), role, 3 zero bytes, depth, width, slot (high nibble 0/1/2 = three
  versions of the formation, low nibble 0-10 = player), 0. 33 records a tactic.
- **The game obeys the files** (2026-12-10): with a 5-3-2 written for both slot clubs, both showed 5-3-2 on
  the Game plan screen, the opponent included. The players take the slots by slot number, so the app must
  arrange each side's squad for the formation written.
- `discover_tactics_bits.ps1` settles which bit is which. Its first run missed the settings screens (the five
  Game plan tiles wrap round); the walk now reads the captions and headings.

Timings measured: first live run 2026-12-10, a career match with the pad on the away side: **181 s** (target 60),
about 50 key calls at 3.5 s each. Possession, short passing, support range 5, defensive line 5 (from 8) and
compactness 5 (from 8) were set and read back, the `null` settings stayed at the game's own, and the match kicked
off. Screenshots: `discover\game_plan\verified`. So bar stepping works; the home side has still not been run.

Contract changes made (and why): `counter_target` moved from `advanced.attack` to the end of
`advanced.defence`, because the game lists it there. Last, because it needs a chosen player and must not take
a slot from an instruction the runner can set.

## 7. Done means

- The app writes `game_plan` for both sides (4.0), with tests.
- Section 6 is filled in from the real screens.
- With the pad on either side, the user's game plan is set before kick-off and checked by OCR. A failure
  always backs out to the match menu, and the match still kicks off.
- An answer for the opponent (4.3): working, or the reason none of the three routes works, with what was
  measured.
- `README_run_match.md` and `APP_INTEGRATION_CONTRACT.md` describe the new step, the `game_plan` fields, the
  new status messages and the timings.
- Everything is in the checkout's `tools\game-bridge\FL26CE`, committed, and copied to
  `C:\Games\spfl26\FL26CE`.
- At least one real match played from the app with a non-default plan. Its screenshots (game plan screen
  before kick-off) are in `discover\game_plan\verified\`.
