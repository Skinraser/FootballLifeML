# Kits

Status: 2026-12-08.

A club's **game kit** is a folder of the game's kit library, the Megapack of Mod Studio
(`SiderAddons\content\kits\_FL26Megapack\{League}\{Club}`, with `g1`, `p1`, `p2` and `p3` in it). The
choice lives in the world database, on the club, so it is edited and kept like every other field.

## In the world

- `club.kit_folder` (schema 63), shown as **Game kit (library folder)** in the club editor, written
  `League\Club` exactly as the folder is named in the library.
- `home_kit` / `away_kit` are different: they are the colours the app draws a kit with. They are untouched.
- **Clubs → Assign kits** reads the library and gives each club the folder named like it. The order of
  matching is: the exact name, the name without accents and "FC/FK/NC…", letters only, and last the
  club's name starting with the folder's name (only inside a league that fits). Two folders of one name
  are told apart by the league; if that does not settle it the club is left alone and counted as
  "unclear".
- A kit already chosen, by hand or by an earlier run, and still in the library is kept. A kit whose
  folder has gone from the library is chosen again. Every change is in the change log (origin `kits`).
- **Show → Without a game kit** lists what is left for hand work: type the folder into the club's field.
- The library is looked for at the game folder given to the call (`library=`), the `FL26_GAME_DIR`
  environment variable, then `C:\Games\SP Football Life 2027`.
- A career takes the field with the rest of the club's details when the world is synced into it
  (`CareerGame.WorldSync`).

## The library in the world data

**Clubs → Extract kits** (`POST /api/kits/extract`) copies the game's whole kit library, every complete folder with all of
its files (`config.txt` and the `.ftex` pictures of `g1`, `p1`, `p2`, `p3`), into the world data:
`data/kits/_FL26Megapack\{League}\{Club}` in a checkout, `kits` beside the database in an installed app (`AppPaths.KitsDir`).

- The copy has the game's own layout, so it reads exactly like the library: **Assign kits** uses the game's library when the game
  is on the machine and otherwise this copy, which is how kits are assigned on a Mac with no game.
- A second run copies only files that are new or changed (size, modified time); nothing is ever deleted from the copy.
- `data/kits/` is not committed (like `data/badges/`): it is large and is rebuilt from the game. It is part of the published
  world instead: **Publish the world** packs it as `kits-<hash>-1.zip`, `-2.zip`, … (only when it changed): the library is about
  3 GB and a release file must stay under 2 GB, so it is cut into parts of about 1 GB between kit folders, and a part still
  over the limit leaves the whole library out, with a note in the log. A device installing the world writes every part installing the world writes it into its own `kits` folder
  into its own `kits` folder (docs/world-updates.md). Nothing copies it back into a game folder.
- Not tested in the game's real library (the extraction was written without the game or a .NET build at hand).

## In a match

`RunnerSquad` writes `kit` (the club's `kit_folder`) next to `crest` for each side of `squad.json`.
`launch_game.ps1` of the match runner then chooses a kit for each slot club in this order:

1. the squad file's `kit`, when it is a complete folder in the library;
2. `kit_overrides.txt` of the runner folder (a hand-written `Club name = League\Kit folder`);
3. a guess from the club's name, as before.

The choice is written into the kit server's `map.txt` by `set_kits.ps1`. The runner folder
(`C:\Games\spfl26\FL26CE`) is a copy of `tools/game-bridge/FL26CE`: copy `launch_game.ps1` there to use it.
