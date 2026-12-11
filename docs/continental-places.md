# Continental places: from the files, for every country

Status: **built 2026-11-18**. Builds what [continental-competitions.md](continental-competitions.md)
§2 "Qualification: slot sources" sketched and never built. Rules per confederation are in
[continental/](continental/). The plan below is kept for its reasoning; what was actually built,
and where it differs from the plan, is next.

## What was built

| Piece | Where |
|---|---|
| Model: `PlaceSource`, `PlaceRule`, `CountryContinental`, `SlotDef`, `CapRule`, the kinds | `Domain/Structures/ContinentalPlaces.cs`; `BodyStructure.Slots / PassDown / Exclude / Caps`, `HolderEntry.PassesDown`, `CountryStructure.Continental`, `Playoff.Id / Best`, `StageSource.Best` |
| Checks | `Domain/Structures/ContinentalCheck.cs`: `OfBody` (in `BodyCheck`), `OfCountry` (in `StructureCheck`), `AgainstBodies` (the country endpoint) |
| Settling a country, the source kinds, caps, a continental play-off's field | `Engine/CareerGame.Places.cs` |
| Entering an edition from the settled places | `CareerGame.Continental.cs`, `BeginEdition` (`ClubForSlot` is gone) |
| Table marks and labels from the same sources | `CareerGame.Qualification.cs` (`Meaning`, `SlotLabel`, `Describe`), `CareerGame.TablePlaces.cs` (a best-clubs play-off's band) |
| A season's outcome before the draw | `CareerGame.SeasonOutcome.cs`: the country's places settled as they stand, with why |
| Continental play-offs kept out of movement | `StructureRules.Movement`, `CareerGame.Movement`, `SettleCountryIfDone` (the country does not wait for one) |
| Stored places | `career_cont_place` (schema 58) |
| Structures tab | country: **Continental places** (`continental-editor.ts`, with `place-source.ts`); league editor: **Play-offs for a continental place**; round editor: *Played for* and *The best clubs not yet in*; confederation: **Place names**, pass-down, exclusions, caps; competition: a holder's *passes down* |
| API | `ContinentalInfo.cs`: every place a body can give the country, at any rank, with the ones it gets now marked |
| Tests | `ContinentalPlacesTests` (each source kind, caps, holders, overrides, the play-off's field and a full season with one, and two sweeps over the repo's files) |

Where it differs from the plan:

- **Every place is named in the country's own file**, for every body (2026-11-19). A body still
  decides how many places a country gets and what each is called — UEFA's ranking, the AFC's and
  the CAF's as much as CONMEBOL's and CONCACAF's member rows — but which club takes each name is
  the country's to say, and its file says it for every name the body can hand it at any rank
  (`BodyPlaces.SlotsFor`). The body's slot defaults and the old reading of a name in code are
  still there, as what the engine falls back on, but no file relies on them: a place a country
  leaves undescribed is reported by the check (`AgainstBodies` with the country's code) and by
  the sweep `Every_place_every_confederation_can_give_is_named_in_the_countrys_own_file`. That
  replaces the earlier rule, under which a ranked body's places meant what the body said and a
  country's section for one was ignored. A domestic play-off for one of those places still says
  `"takes": "last"`: its winner takes the last place the ranking gives off the table, whatever
  that is at the country's rank (the Netherlands' 4th at 7th, Austria's 3rd at 17th), and the
  table stops marking that place.
- **Fill order is the body's**, not the order of the country's `places` list: the senior
  competition first, each in its access row's order. Every real regulation in the references
  reads that way, so the country only says what each name *means*.
- **Settling happens when it is needed**, not on the country's last match day: when the body's
  edition draws its first stage (`SettleEdition`, stored), when a continental play-off draws
  (`ContinentalField`, up to the play-off's own place), and for the screens (`ProjectedPlaces`).
  The inputs are all stored results, so the three agree.
- **A table place already taken passes down the same table** when neither the country nor the
  body says otherwise (`N3` taken → the next club below 3rd), and any other place goes to the
  best club not yet in. That is exactly what `ClubForSlot` did, so a country without rules is
  unchanged.
- **`seasons_before`** (not in the plan): Mexico's Apertura 2025 and Clausura 2026 feed the
  2027 Champions Cup, so its season lags two years, not one.
- **The editor shows what each place means, not which club it would go to.** The database app
  has no career to read results from; the career's season outcome shows the clubs.
- **FIFA's club competitions** take confederations' winners, not countries' places, and are
  left out of the sweep.
- `USOC` and `CC` (CONCACAF) now mean the U.S. Open Cup's and the Canadian Championship's
  winners; before, they fell to the best club not yet in.

What the files now say, country by country, with a **verify** where the rule is not confirmed:
all ten CONMEBOL countries, and Mexico, the United States and Canada in CONCACAF, in their
`continental` sections; and, with no section, the play-offs for UEFA's last place off the
table of the Netherlands (European play-offs, the best four not yet in), Austria (Championship
group 5th v Relegation group winner) and Denmark (**verify**). Belgium (from 2026/27)
and Finland (from 2026) have no European play-off any more; their places come off the table.
Liechtenstein, which has no league, has a file with one cup of named clubs (`CupEntry.Clubs`, `CareerGame.Guests.cs`):
its winner takes the cup-winner place, and its clubs count as Liechtenstein's, not Switzerland's.

## The problem

A continental place goes through two files and one piece of code:

| Step | Where it is today | Editable in the Structures tab |
|---|---|---|
| The competition's format: stages, legs, groups, flows | body file (`confederations/*.json`, `CompetitionDef.Stages`) | yes |
| How many places a country gets, under which names, at which stage | body file (`Entry.Rows`: by rank or by member) | yes |
| **Which club fills each named place** | `ClubForSlot` in `CareerGame.Continental.cs`: `CH` = 1st, `Nk` = k-th, a number = that position, `CW` = first knockout cup, `LC` = second, anything else = best club not yet in | **no** |
| **A play-off for a continental place** | not possible: `Playoff.For` is `promotion` or `relegation` only | **no** |

So none of these can be described today:

- Argentina: Apertura champion, Clausura champion, cup winner, then the best 3 not yet in on the aggregate table.
- Colombia, Paraguay: champions of each tournament.
- Brazil from 2027: cup winner into the group stage, cup **runner-up** into the 2nd stage.
- Chile 2027: a Libertadores play-off whose loser becomes Sudamericana Chile 4.
- Netherlands, Austria, Denmark, Finland (**verify** each): a European play-off whose field is "the next clubs not yet qualified", so it moves when the cup winner finishes high.
- Paraguay 2026: the cup winner was relegated, so the cup runner-up took the place.
- CAF: a cup winner already in passes the place to the cup runner-up, not to the league.

There's also a smaller fault in the same step. `BeginEdition` reads the country's **current** season, not the season that feeds the edition. That is wrong for calendar-year countries feeding a calendar-year edition (the 2027 Libertadores is fed by the 2026 season).

## The design in one picture

```
 body file (unchanged in shape)          country file (new "continental" section)
 ─────────────────────────────           ───────────────────────────────────────
 access rows: by rank | by member  ──►   a source for each place name the body uses
 → "BRA gets 1..7 + S1..S6"               "1" ← cup winner, "2" ← table 1st, …
 holders, extra places, caps              continental play-offs (Playoff.For = "continental")
             │                                         │
             └──────────────►  settle  ◄───────────────┘
                     at the end of the country's season
                     → career_cont_place (season, country, body, slot, club, how)
                                │
                     edition start: holders, caps, cross-country passes
                                │
                          career_cont_entry (as today)
```

A place keeps its name end to end. The **body** decides how many places a country gets and what each is called. The **country** decides which club each name means. Code keeps only the parts that are algorithms: the pass-down cascade, caps and rebalancing.

## 1. Body side: how many places and what they're called

The shape stays as it is. The three ways a country gets places are already in the data:

| Way | Who uses it | In the file |
|---|---|---|
| **By rank** | UEFA, AFC (per region), CAF | `rows[].ranks` against `entry.ranking`, read off the live ranking |
| **Fixed per country** | CONMEBOL, CONCACAF | `rows[].members` |
| **Fixed by the country itself** (sandbox, or a country the body lists nowhere) | new | `continental.override` in the country file (§2.4) |

Additions to the body file:

- **`slots`: the body's vocabulary of place names**, each with a label and a **default source** (§2.2). For example, UEFA: `CH` Champions → table 1st, `N2`…`N6` → table k-th, `CW` Cup winners → the country's main cup winner. The engine's hard-coded meanings move into this list. A country that doesn't map a slot gets the default, so every file that works today keeps working unchanged.
- **`passDown`: what happens to a place whose club is already in** (UEFA: the next club on the table; CONMEBOL: the best club not yet in; CAF: the cup runner-up, then the league). This is the default for every country of the body. A country can override it per place.
- **`eligibility`:** whether a club relegated in the feeding season can enter (CONMEBOL: no), and whether reserve teams can (nobody). Today these aren't checked.
- **A vacated holder's place** (since 2026-12-11, `HolderEntry.VacatedFrom`, `vacated_from` in the
  file). A holder's place on top of the association's (`adds`) whose holder is in through its league
  anyway is left empty. With `vacated_from` — a list of qualifying stages — the club entering one of
  them with the best club coefficient as the edition began moves up into it, never past a club of
  its own association entering a later round (UEFA: the Champions Path for the Champions League's
  holder, both paths for the Europa League's, the main path for the Conference League holder's
  Europa League place). Without it the place goes to the best club not yet in of the best-ranked
  association, which is what gave England seven Champions League clubs in 2030/31. The club
  coefficient is kept live like the association ranking (`CareerGame.ClubCoefficients`: the
  file's seasons, by the database's club names, then one for every edition played) and is shown
  on the career's World → Club coefficients tab.
- **`caps`:** at most N clubs per association per competition, or across the body (AFC 6, ACLE 5; CAF 2 including the holder). This is a small rule run after holders, the one place where the body overrules what a country has filled.
- **Which ranking, and how it rolls** (since 2026-11-26, `CareerGame.Coefficients`). The rank
  that hands out places is the career's live ranking: the file's published seasons, then a season
  for every edition the career plays, each column weighted as the file weights its place (AFC
  0.3…1, CAF 1…5; `LiveDef`). Two settings on the ranking say the rest:
  - **`delay`**: how many seasons on its places are. UEFA and the AFC are **2**: the 2025/26
    ranking sets 2027/28, so the career fills an edition from the ranking without the season just
    played. CAF is **1** (null is 1). The rankings screen shows the ranking as it stands, with the
    places each rank is worth; the league tables mark the places of the next edition, from the
    delayed one.
  - **`split`**: the competitions that each get a column every season, in the table's order. CAF
    is `["cl", "cc"]`: 5 seasons are 10 columns, and a season the career plays scores each club by
    the round it reached (`cl_winner`, `cc_group_third` … from the ranking's `points`), summed
    over an association's clubs. Without it, a season is one column for all the club competitions.
  Both are in the Structures tab's ranking editor, and the check flags a delay under 1, a split
  naming no club competition of the body, and columns that aren't seasons × split.
- **Feeding season:** no new field. The rule is "the country's latest season finished before the edition's first stage". A transition year (Japan 2026/27, MLS 2027/28) gets an explicit `feeds` on the country (§2.5).

## 2. Country side: the `continental` section

One section per country file, keyed by body (a country belongs to one confederation, but FIFA competitions and guest entries such as the Leagues Cup are bodies too).

```jsonc
"continental": {
  "conmebol": {
    "places": [
      { "slots": ["1"],             "source": { "kind": "tournament", "league": "arg-1", "tournament": "Apertura", "result": "champion" } },
      { "slots": ["2"],             "source": { "kind": "tournament", "league": "arg-1", "tournament": "Clausura", "result": "champion" } },
      { "slots": ["3"],             "source": { "kind": "cup", "cup": "arg-copa", "result": "winner" } },
      { "slots": ["4", "5", "6"],   "source": { "kind": "best", "league": "arg-1", "table": "aggregate" } },
      { "slots": ["S1", "…", "S6"], "source": { "kind": "best", "league": "arg-1", "table": "aggregate" } }
    ],
    "passDown": { "kind": "best", "league": "arg-1", "table": "aggregate" },
    "verify": []
  }
}
```

### 2.1 Order

`places` are filled **in the order written**, and a club can be taken only once. That order is the priority, and it is how every real regulation reads: "1 Apertura champion, 2 Clausura champion… a club already qualified passes its place to…". A `best` source written after a cup source takes the best club the cup didn't take. The body's competitions are still filled senior first (Libertadores before Sudamericana), as today.

### 2.2 Source kinds

| `kind` | Picks | Options |
|---|---|---|
| `table` | position k of a table | `league`, `table` (`final`, `aggregate`, a tournament, a group: same names as `TablePlaces`), `place` |
| `champion` | the league's champion, whatever decides it (a single table, a split's championship group, a champion play-off) | `league` |
| `tournament` | the champion of one tournament of a split season (Apertura / Clausura / Finalización) | `league`, `tournament`, `result`: `champion` or `runner_up` |
| `cup` | a domestic cup's finalist | `cup` (a cup id, not "the first knockout cup"), `result`: `winner` or `runner_up` |
| `playoff` | the result of a continental play-off (§3) | `playoff` (its id), `result`: `winner`, `loser`, or `place` k |
| `best` | the best club not yet in | `league`, `table` |
| `competition` | a club that qualified through another competition's stage (Leagues Cup, Central American Cup → Champions Cup). Mostly covered today by stage flows into the next edition; kept so a country's place list can name it | `body/competition`, `stage`, `result` |

Each place can also carry:
- `ifTaken`: a source to use when its own club is already in, overriding the body's `passDown`. Brazil: a cup finalist already in → the Série A table.
- `ifIneligible`: a source to use when the club can't enter. Paraguay 2026: the cup winner was relegated → the cup runner-up.

### 2.3 Defaults, so nothing breaks

A slot the country doesn't mention falls back on the body's default source for that name (§1), but no file in the repo leaves one out: every country describes every place its confederation can give it, and the check and the sweep say so. That is the "hard-coded" option, now written in the body file rather than in C#. `ClubForSlot` becomes "look up the country's source, else the body's default", and its switch statement goes away.

### 2.4 `override`: places the country gives itself

For the sandbox, or a country the body has no row for: `override` replaces the body's rows for this country with a fixed list (`slot`, `competition`, `stage`, `count`). The check warns, because the competition's stage sizes no longer balance. That is the same warning a body edit gives today.

### 2.5 `feeds`: transition seasons

`"feeds": [{ "edition": "2027/28", "season": 2026 }]`, only where the default rule (the latest finished season) picks the wrong one.

## 3. Continental play-offs

`Playoff.For` gains **`"continental"`**. Everything else about a play-off stays: stages, legs, seeding, byes, the `final` date, and kept as cup ties so your own tie is a match of your season. What changes:

- **`id`**, so a place source can name it.
- **Entrants that aren't fixed positions.** A European play-off's field is "the next clubs not yet qualified". A new entrant run, `{ "best": 4, "table": "final" }`, takes the next four clubs **after the places listed before the play-off's own place in `places`** are filled. Cup and tournament entrants (`{ "cup": "chi-copa-liga", "result": "winner" }`) are possible too, for Chile's 2027 play-off. Fixed positions (`places: [5, 8]`) still work where the field really is fixed.
- **Outcomes** come from the bracket the career already plays: winner, loser, and the place of each club knocked out. A place source reads them (`{ "kind": "playoff", "playoff": "chi-lib-po", "result": "loser" }` → Sudamericana Chile 4).
- **Timing:** a play-off is drawn when its entrants are known, meaning the league's last day and, if it has a cup entrant, the cup final. The file's `final` date must fall before the first stage of every competition its result feeds. The check says so, the same way `PlayoffDatesSweepTests` already holds promotion play-offs to the calendar.
- `Movement` ignores a continental play-off (it moves nobody between divisions), and `TablePlaces` bands its places as **"Europe play-off"** (or the body's name for it).

## 4. Settling, then entering

Today the whole field is chosen when an edition's first stage comes round. That's too late for a play-off whose field depends on the places before it, and too early to know a calendar-year country's season. It splits into two steps:

1. **Settle a country** when its season is over: the last league match, every cup and play-off that a `places` source names, and every play-off finished. Fill `places` in order into a new table, `career_cont_place (season, country, body, competition, slot, club_id, source, note)`. Continental play-offs are drawn during this step, at the point in the order where their entrants are known, and the step finishes when they are played.
2. **Enter an edition** (`BeginEdition`): for each country, read its settled places for the feeding season. Then apply what only the body knows: holders (in or out of the association's places), extra places, caps, and the cross-country check that a club already in (as holder, or via another competition's flow) passes its place on with the country's `passDown`. Write `career_cont_entry` as today.

What it gives besides correctness:
- **One record of who qualified and why.** The country's "who goes where" view, the board objective "qualify for Europe", the inbox, and a finished season's table marks (which today are replayed from the season outcome) all read `career_cont_place`.
- **Projections** reuse step 1 against the live tables, so a running season's table shows the places it would give today. `QualificationPlaces` becomes "settle against the table as it stands", not a second copy of the access-list reading.

## 5. Structures tab

- **Country page → new "Continental" panel.** For each body the country belongs to, it lists every slot name the country can get at any rank the body gives (for UEFA, the union over the ranks it could plausibly reach). Each row has a source picker (kind, then league, table, cup or play-off from this file), `ifTaken` and `ifIneligible`. The order can be dragged. A row with no source shows the body's default in grey.
- **"If the season ended today"** preview beside it, from the last finished season or a synthetic table. It shows which club each place goes to and why ("Apertura champion", "passed down: cup winner already in").
- **Play-off editor:** a "For" choice of promotion, relegation or continental. Continental adds the `id` field and the "next clubs not yet qualified" entrant run.
- **Body page:** the `slots` list (name, label, default source), `passDown`, `eligibility` and `caps` join the existing competition and access-list editors.
- **Checks** (`StructureCheck` for countries, `BodyCheck` for bodies):
  - every source points at a league, tournament, cup or play-off that exists;
  - no slot is mapped twice;
  - every slot the body can give the country has a source or a default;
  - a continental play-off ends before the stages it feeds;
  - a `best` source isn't written before a source that should outrank it (a warning only).

## 6. Files: a folder per confederation, a file per competition

**Built 2026-11-18.** Each body used to be one file (`uefa.json` alone was 8,200 lines). It is now a folder:

```
data/structures/confederations/
  uefa/
    body.json        id, name, kind, regions, rankings, slots, passDown, eligibility, caps,
                     verify, and "competitions": ["ucl", "uel", "uecl", "usc"] (the order)
    ucl.json         one CompetitionDef: entry, stages, movements, verify
    uel.json
    uecl.json
    usc.json
  conmebol/
    body.json  lib.json  sud.json  recopa.json  copa-america.json  conmebol-wcq.json
  afc/  caf/  concacaf/  ofc/  fifa/
```

- **File name = competition id.** References such as `uefa/ucl` then read as a path. Renaming a competition in the app renames its file, removing one deletes its file, and adding one creates it.
- **Order lives in `body.json`.** It matters: the senior competition is filled first. A file in the folder that the list doesn't name is a check error, not silently skipped.
- **Rankings stay in `body.json`** for now. If the club rankings make it unwieldy (UEFA's has 415 rows), they can move to `rankings/<id>.json` the same way, later.
- **`BodyStore` loads and saves a folder.** `LoadAll` reads each sub-folder into one `BodyStructure`, so the model and the engine don't change. `Save` writes `body.json` plus each competition file, each through a temporary copy as now, and deletes the files of competitions that were removed. Only the files whose content changed are rewritten, so a one-stage edit is a one-file diff.
- **`StructureCache`** watches the sub-folders' files, not just the top level's `*.json`.
- **Tests** that write `confederations/test.json` write a `test/` folder through `BodyStore.Save` instead.
- **Migration:** done as a one-off split of the seven files, in the same JSON style they were written in. Each folder rebuilt its old file byte for byte, and a one-off test checked every body loaded identically from its folder before the old files were deleted.

## 7. Build order

Each step ends green on Windows and keeps every existing country working.

0. ~~**Split the body files** into folders (§6).~~ **Built 2026-11-18.** There's no model change, so this goes first and keeps every later diff small.
1. ~~**Model and defaults.**~~ **Built.**
   - Add the body's `slots`, `passDown`, `eligibility` and `caps`, and the country's `continental`.
   - Move `ClubForSlot`'s meanings into the body files' `slots` defaults. The behaviour must not change: a sweep test enters every competition of every body for a fixed synthetic world before and after, and the entry lists must be identical.
2. ~~**`career_cont_place` and settling.**~~ **Built.**
   - Split `BeginEdition` into settle and enter.
   - Fix the feeding season.
   - Point `QualificationPlaces`, `TablePlaces` and the season outcome at the settled places.
   - Tests: a calendar-year country feeding the 2027 Libertadores reads its 2026 season; a holder already in passes its country's place down.
3. ~~**Every source kind except play-offs.**~~ **Built.**
   - Tests, on synthetic tables:
     - Argentina, with the same club winning Apertura and Clausura, so place 2 passes to the aggregate table;
     - Brazil 2027, with the cup runner-up already in;
     - Paraguay, with a relegated cup winner;
     - CAF, with the cup winner already in, so the place goes to the runner-up.
4. ~~**Continental play-offs.**~~ **Built.** `For = "continental"`, ids, dynamic entrants, settling draws and plays them, date check.
   - Tests:
     - Netherlands: the cup winner finishes 4th, so the play-off field moves down one;
     - Chile 2027: the play-off loser goes to the Sudamericana.
5. ~~**The country files.**~~ **Built** (Belgium and Finland still to do).
   - All ten CONMEBOL countries, from [conmebol.md](continental/conmebol.md#places).
   - UEFA countries with a European play-off or an unusual cup place.
   - CONCACAF's `LMX`, `MLS` and `CPL` names, replacing "next free".
   - AFC and CAF, wherever the cup place differs from `CW`.
   - Every row cites its source, or is marked **verify**.
6. ~~**Structures tab:**~~ **Built** (without the club preview). the country panel, the preview, and the play-off and body editors (built against the API after step 1, so the screens can land alongside steps 3–5).
7. ~~**Sweep:**~~ **Built** (`Every_place_of_every_club_competition_has_a_meaning_in_the_files`). ten simulated seasons. Every place in every competition is filled by a country source or a body default, never by the generic `Spare()`. The exception is a country with no top-league structure, which [continental-competitions.md](continental-competitions.md) still has as a decision needed.

## Decisions needed

1. **Rule changes between editions** (Brazil 2026 vs 2027, Chile 2026 vs 2027). Recommended: write only the rules in force from the career's first edition of each competition (2026/27 for UEFA, 2027 for CONMEBOL), and add per-edition versions together with the body-level versioning that continental-competitions.md already lists as undecided.
2. **Settle-then-enter vs computing everything at edition start.** Recommended: settle (§4). Continental play-offs need it, and it is what makes one record of who qualified possible.
3. **Countries without a structure for their top league.** Unchanged from continental-competitions.md: their places either go to the best club by strength or are vacated and rebalanced.
