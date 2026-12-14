# FL26 Career Mode

A manager career for Football Life 2026, written in C#. The whole world lives in one database
that you can edit as a sandbox. There are two apps on it: the **database** and the
**career**, each with its own window and UI. The plan is in [docs/career-mode-plan.md](docs/career-mode-plan.md),
the data in [docs/data-model.md](docs/data-model.md), and what is still to build in
[docs/roadmap.md](docs/roadmap.md).

## Projects

| Project | What it is |
|---|---|
| `FootballLifeModing.Domain` | What both apps are built on: entity schemas (every editable field, declared once), league structures and their checks, the match calendar |
| `FootballLifeModing.Engine` | The career itself: starting one, the day loop, fixtures, the minute-by-minute match engine (`Sim/MatchEngine.cs`), the table, squad, tactics and instructions, transfers, money and the board (`CareerGame`) |
| `FootballLifeModing.Data` | The SQLite database: schema, list queries, logged edits with undo, snapshots |
| `FootballLifeModing.Import` | The NewLife importer ([docs/import-newlife.md](docs/import-newlife.md)) |
| `FootballLifeModing.GameLink` | The link to FL26: the two slot clubs in the app's own livecpk root, exporting your match into them (`MatchExporter`), the `fl26career` Sider module, and taking result files back (`ResultImporter`) |
| `FootballLifeModing.Api` | The local HTTP API the UIs talk to (ASP.NET Core minimal API), and the built UI; the database's endpoints or the career's (`CareerEndpoints`), and the crests and flags (`Badges.cs`) |
| `FootballLifeModing.Ui` | The UIs: Angular 21 with Angular Material, built for a gamepad first. `src/` is the database (`fl26-database`), `career/` the career (`fl26-career`), which reuses the database's pad, lists and messages as `@ui/...` |
| `FootballLifeModing.Shell` | What both apps share: the native window (Photino), the API in the background, and the gamepad (SDL) |
| `FootballLifeModing.DatabaseDesktop` | The database app (port 5170) |
| `FootballLifeModing.CareerDesktop` | The career app (port 5180) |
| `FootballLifeModing.Core` | FL26's own files: `.bin` tables, CPK archives, `sider.ini` and Mod Studio's modules |
| `FootballLifeModing.Tests` | Model, database, importer, structure and API tests |

## Running it

Node.js (22.12 or newer) is needed for the UI. In Rider, run the `FootballLifeModing.DatabaseDesktop`
configuration for the database or `FootballLifeModing.CareerDesktop` for the career: building
either also builds its Angular UI (only when its files changed), so the window always shows the
current UI. Both can run at the same time on the same database. From a terminal:

```bash
dotnet run --project FootballLifeModing.DatabaseDesktop
```

```bash
dotnet run --project FootballLifeModing.CareerDesktop
```

The career needs a world first: import NewLife in the database, then start a career (a league and a
club). To play your matches in FL26, set up the link once on **FL26** (the game folder and the
game's unpacked tables); then on **Fixtures** export each match, play Career Home v Career Away,
and the result comes back from `SiderAddons\career\results\` (or enter the score yourself).
Reading the match from the game (`capture_result()` in `fl26career.lua`) and writing abilities
into the slot players (`IPlayerRecordWriter`) are still to be filled in.

The database is `~/Library/Application Support/FL26Database/world.fl26db` on macOS and
`%APPDATA%\FL26Database\world.fl26db` on Windows; snapshots go in `snapshots` next to it. The
folder was called `FL26CareerMode` before, which said the career when it meant the database; one
of that name is still used as it is, so rename it only with both apps closed. On a
fresh start it's empty: on **Database**, press **Import** (the checkout's `NewLife-1.5b7` folder
is filled in). League structures are JSON files in `data/structures/`.

### Working on the UI with live reload

1. Run `npm run start:database` (the database, port 4200) or `npm run start:career` (the career, port 4300) in `FootballLifeModing.Ui`
   (Rider: right-click `package.json` → Show npm Scripts).
2. Run the app with the environment variable `FL26_UI_URL=http://localhost:4200` (or `4300`) (Rider: Edit Configurations → Environment variables).
   The window then shows the dev server, and saving a `.ts`, `.html` or `.scss` file reloads it.
3. To debug TypeScript, run the app with `--no-window` and open http://localhost:4200 from a Rider
   *JavaScript Debug* configuration; breakpoints in the `.ts` files work there.

Other settings: `FL26_DB` (another database file), `FL26_API_URL` (default `http://127.0.0.1:5170`, the career `5180`).
`SkipUiBuild=true` (an MSBuild property) leaves the UI out of the .NET build.

## Controls

| Pad | Keyboard | What it does |
|---|---|---|
| LB / RB | Ctrl+Shift+Tab / Ctrl+Tab | previous / next section |
| D-pad, left stick | arrows | move in a list or between fields |
| A | Enter | open: from a list into its editor, or into a record |
| B | Escape | back: close a drop-down, or return to the list |
| X | Ctrl+S | save (undo in Changes); in the career, the screen's main action |
| Start | | save in the database; **Continue** in the career |
| Y | Ctrl+F | search |
| LT / RT, right stick | Page Up / Page Down | page through long lists |
| View | | the section tabs |
| LT / RT on Structures | | the league editor's tabs |

The desktop shell reads the pad (SDL2) and streams presses to the page; the page ignores them
while its window isn't the active one, so FL26 can use the pad at the same time. Without a pad,
`POST /api/pad/press/{button}` (e.g. `RB`, `A`, `Down`) sends a press as if from one.

### Designing a screen for the pad

Every career screen has to work from a controller, but a pad screen is not a screen of big
buttons:

- **No big button blocks for choosing.** A choice between a few options is a compact list, a
  row of options you step through with ◀ ▶, or a popup list — never a row of large cards or
  tiles, each one an option, filling the screen.
- **Selection is shown by focus, not by size.** The focused row or cell is outlined in the
  accent colour; everything else stays the same size it would be with a mouse.
- **The screen is for reading.** Most of the space shows information: tables, figures, dates,
  names, comparisons. What the focused row means is shown beside it in full, so A is for doing
  something, not for opening a page to look at it.
- **Normal density.** Text and rows at the size of a sports game's menus on a TV, not enlarged
  for touch. Mockups on a 1920×1080 frame use the 1280-wide design scaled 1.2×, not more.
- Keep the app's own look, from
  [FootballLifeModing.Ui/career/career.scss](FootballLifeModing.Ui/career/career.scss): the top
  bar with the six sections and the gold Continue, the page row under it, rounded navy cards with
  a coloured dot in the head, Inter for text and Barlow Semi Condensed for names and figures.
  Mockups use it too; making a screen compact never means changing the style.

## Crests, league logos and flags

They live in the repository, under `data/badges`, one PNG per our own id:

```
data/badges/clubs/145.png          data/badges/competitions/1.png      data/badges/nations/204.png
data/badges/index.json             what each picture is, where it came from, and the name it matched
data/badges/football-logos.json    the whole football-logos.cc catalogue, so matching needs no network
data/badges/aliases.json           the real name of a club FL26 renamed — edit this one
data/badges/unmatched.json         everything no source had a picture for
```

**Getting them.** The FL26 screen in the career has *Download every crest*: it walks every league
in the database in the background, can be stopped and started again, and only fetches what is
missing. Starting a career also fetches the country and league you are looking at. The career app
serves them at `/api/badges/{clubs|competitions|nations}/{id}`.

A full run over the world takes about an hour and brings in roughly two thirds of the clubs: all
of England, Spain, Italy, Germany, France, Japan and most of Europe, thinning out through the
regional and African leagues, where no source has the crests.

**Where they come from**, in order:

1. [football-logos.cc](https://football-logos.cc) — its image sitemap is one file covering the
   whole catalogue, saved as `football-logos.json`, so matching costs nothing after the first run.
2. [Wikipedia](https://www.wikipedia.org) — the lead picture of the club's article, asked for
   forty titles at a time, in the country's own language before English (an Austrian regional club
   has a German article and no English one). A picture is only taken when its file name says it is
   a crest, or the article says it is about a football club.
3. Country flags come from [flagcdn](https://flagcdn.com).

Each club is looked for under several names, because FL26 writes them its own way: its own name,
the one in `aliases.json`, the shortened one ("Sportverein Wörgl" → "SV Wörgl"), and the name
without its prefix. An initial matches the right club ("R. Madrid" finds Real Madrid, not
Atlético).

**What it can't do.** FL26 invents names for clubs it has no licence for — Real Betis is "Real
Hispalis", Osasuna is "Atlético Pamplona" — and no source knows those. Put the real name in
`aliases.json` and run it again; a club whose alias has changed is fetched again even if it
already has a picture. `unmatched.json` is the list to work from.

A picture is only kept while its id still stands for the same club: `index.json` records the name
each one was saved for, so importing the world again (which moves ids about) drops the ones that
no longer fit, and the next run fetches the right ones. A club with no picture is drawn
from its initials, so nothing here has to succeed. The marks belong to the clubs; keeping a local
copy by id is also what lets them be put into FL26 later.

## Releases and updates

Pushing a tag releases both apps for Windows:

```bash
git tag v0.2.0
```

```bash
git push origin v0.2.0
```

The **Release** workflow (`.github/workflows/release.yml`) builds them with that version, packs
each with [Velopack](https://velopack.io) on a channel of its own (`career`, `database`) and
uploads them to a GitHub release of that tag, with the commit subjects since the tag before as its
notes. The first time on a machine, run `FL26Career-career-Setup.exe` (and
`FL26Database-database-Setup.exe`) from the release's files.

An installed app looks for a newer release a few seconds after it opens and every three hours,
downloads it in the background, and then shows **Update ready** with what changed: *Update and
restart* closes it and opens the new version; *Later* installs it when you close the app. In the
career it waits until no day is being played. A copy run from Rider or a checkout isn't installed
and never updates itself (`/api/update` says `installed: false`).

An installed app has no checkout, so its structures, additions and `nations.csv` live in its data
folder (`%APPDATA%\FL26Database`); the first run copies them there from the ones it was released
with. `FL26_UPDATE_REPO` points the updater at another repository, and `FL26_UPDATE_TOKEN` gives it
a read token for a private one.

The **world** updates the same way, from the machine where it is edited: **Database → Publish the
world** sends the database, the structures, additions, nation names and crests to the repository's
`world` release (it needs the GitHub CLI and a token of an account that can write to the repository, pasted once in the panel). Installed apps download it in the background,
offer it in the same popup, and install it as they start, keeping the world they had as a
snapshot; careers take it at their own moments. See [docs/world-updates.md](docs/world-updates.md).

## Tests

```bash
dotnet test
```

The structure test also imports the real Europe data when `NewLife-1.5b7/` is in the checkout.
