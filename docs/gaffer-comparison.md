# The Gaffer, compared with this career

Status: 2026-12-15. "The Gaffer" is another FL26 Master League companion app whose public
description was read feature by feature against this solution's code (not only the docs —
[roadmap.md](roadmap.md) is out of date in places). Each claim is marked **have**, **partial**
or **missing**, with where it lives. Paths are relative to the solution folder;
`Engine` = `FootballLifeModing.Engine`, `UI` = `FootballLifeModing.Ui/career/app`.

The architectures differ: The Gaffer edits the Master League save itself; this career runs its
own world and exports each of your matches into FL26 through two slot clubs. Some of its
features therefore have no direct equivalent here (see *Out of scope by design*).

## Summary

The world simulation is mostly here. The gaps are the deal-and-story layer (add-ons, agents,
medicals, rumours, a newspaper, storylines, players' real past) and the plumbing into the
game's own save.

## Out of scope by design (save-editing features)

- **Import of the user's database / save size** (FL26 sizes, FL2027, PES2021): missing. Only the
  NewLife CSV is imported (`FootballLifeModing.Import/NewLifeImporter.cs`). The game link only
  reads the game's Team/Player tables to set up two 40-man slot clubs
  (`FootballLifeModing.GameLink/SlotInstaller.cs:13-28`).
- **Going back to an older game save rewinds the app**: missing. Careers are separate save
  databases (`FootballLifeModing.Api/SaveStore.cs`, `UI/pages/saves.ts`), not tied to game saves.
- **Writes only at the game's main menu, game-save backups with a count, "Report a problem"
  bundle**: missing. Snapshots exist only for the world database (`Api/ApiHost.cs:174-220`).
- **Bundled Sider realism modules (economy, registration, injuries) and the regen fix**: missing.
  The only module is the match bridge `GameLink/fl26career.lua`, whose `capture_result()` is
  still a stub. Results come back through the Windows screen-reading runner
  (`tools/game-bridge`, `deliver_result.ps1`, `Api/GameLinkEndpoints.cs:104-145`), which delivers
  no cards, injuries, ratings or exact substitution minutes, and only the score if stats reading
  fails. Registration rules are absent from the engine too (roadmap §6).
- **Custom sponsor with own logo on the in-game kit**: missing; nothing about sponsors reaches the
  kit ([kits.md](kits.md) only maps clubs to kit folders).

## Exists, but may not work as the description wants

1. **AI moves per club per window.** At most one buy attempt per club per window Monday, at
   `WorldBuyChance = 0.25` unless short/needy/losing a starter (`Engine/CareerGame.WorldMarket.cs:21,336-341`).
   The world market runs only on window Mondays (`Engine/CareerGame.cs:768`), every country each
   Monday, although the file's header says "a few countries go each day". Measured ≈10,000 moves a
   window over ≈12,000 clubs ([transfer-centre.md](transfer-centre.md) "Size",
   [contracts.md](contracts.md) part 3) — **under one per club**, not 4–5. January is quieter only
   because it is shorter (window 1 Jun–1 Sep and January, `Engine/Sim/Board.cs:60`).
2. **AI loans are narrow.** Same country only, under-23s at least 4 levels below the lender's XI,
   0.22 a Monday, one borrowed man per club, no fees or obligations
   (`Engine/CareerGame.Loans.cs:20-28,308`). Clubs in your own league never lend to each other.
3. **Loan option to buy is dead.** `optionFee` is stored, but the UI never sends it
   (`UI/shared/offer-dialog.ts:330`, `UI/shared/negotiation-dialog.ts:488` call
   `api.borrow(id, share)`), `obligation` is always false (`Engine/CareerGame.Loans.cs:115,146`), and a
   buy happens only on an obligation (`Loans.cs:257,291`).
4. **New-signing protection lasts one window.** A man who moved since the window opened cannot
   move again in it (`SettlingSince`, `WorldMarket.cs:78,241,673`), but one bought on 31 August
   can go in January. `LoansIn` excludes only today's moves.
5. **Homecoming has no real boyhood club.** Veterans 30+ are pulled toward their "first club"
   (`Engine/CareerGame.Wishes.cs:33,70`, `Engine/Sim/Wishes.cs:92`; clubs reach up to 8 levels above
   their band for them, `WorldMarket.cs:528-583`), but the first club is the first one he left
   *during the career*, read from `transfer`. No news story either.
6. **AI managers only change shape.** `ReviewShapes` (`Engine/CareerGame.Shapes.cs:50-92`): after 6
   league matches more than 0.7 pts/game below expectation, switch to the best-fitting formation;
   instructions unchanged. No deeper-when-conceding, attack-when-not-scoring, push-higher-when-flying
   ([managers.md](managers.md): "A style never bends").
7. **AI selection has no match importance.** `BestXi` (`Engine/CareerGame.Matches.cs:109`) picks by
   level minus fatigue plus form/morale (`Engine/Sim/Squads.cs:25,59`); fatigue rotates men as a side
   effect. No strongest XI for big games, no youngsters in dead rubbers or against weak sides. A
   signing starts only if better on level; fee is ignored. `BestEleven` never uses the style's `Fit`
   although the docs say "best fit eleven".
8. **Tactics phases are display only.** Kick-off / In possession / Out of possession tabs
   (`UI/pages/tactics.ts:31-35,547-560`) move the same eleven on screen; no per-phase shape is
   stored or sent. `GamePlan.Of` maps the 7 instructions to the game's, but `set_tactics.ps1:5`
   says where those are stored is not known, so they are not written.
9. **Your bids are answered instantly** inside `Offer`; only clubs' bids for your players wait
   7 days (`Engine/CareerGame.Market.cs:24`).
10. **Value ignores performance.** `Economy.Value(level, age, potential)` (`Engine/Sim/Economy.cs:53`);
    minutes only affect growth (`Engine/CareerGame.WorldGrowth.cs:47-49`). No season-end revaluation.
11. **Insulting bids** don't end talks at once; only two in a row with a reluctant club do
    (`Engine/Sim/Haggling.cs:72,191,197`).
12. **Forced sales in money trouble**: a club in need only grants a star's transfer request
    (need ≥ 0.3, `Engine/Sim/Wishes.cs:48`), drops prices faster and releases unsold listed men; it
    never has to sell its best player. Clubs in debt just stop buying.

## Missing, by area

**Transfers (yours)**
- Add-ons, appearance/goal bonuses, sell-on clauses buying or selling, instalments. `Offer(playerId,
  fee, wage, years)` is the whole interface (`UI/core/career-api.ts:252`).
- Setting a release clause (you can only pay one, `Engine/CareerGame.Club.cs:423`; your signings get
  null, `:509`); squad role as a term (computed, `StatusIn`, `Engine/CareerGame.People.cs:118`).
- Agents and agent fees; transfer medicals that can fail.
- Stalling, agents dragging talks out, deadline-day collapse. (Rival hijack exists: 16% per push,
  `Engine/CareerGame.Bargaining.cs:423-470`.)
- Pre-contracts / Bosman (only the suitor mechanism, `Engine/CareerGame.Suitors.cs:26-90`).
- A loan list; a filter by one club; a value filter (max fee stands in)
  (`Engine/CareerGame.TransferSearch.cs:454-460`).
- Bidding war for your players, leaking a bid to the press, your own sell-on.
- Deadline-day screen with late offers (only an inbox message, `Engine/CareerGame.cs:720-722`);
  rumour mill and journalists of varying reliability.
- Signing ceremony, contract paper, unveiling, record-signing show (a signing is an inbox
  `MoveCard("signed")`, `Club.cs:513-514`).

**Contracts and agents**
- No player agents at all: no in-form raise calls, no free-agent clients, no agent pressure in
  renewals. Expiring-contract reminders come from the club (`People.cs:186-215`).
- A star refusing to renew because big clubs circle happens only after you turned a bid down.

**World market**
- Collapsed deals not logged; overspending clubs not flagged; loan history deleted when a loan
  ends (`Loans.cs:260,276`); no per-club or per-player all-time transfer history on the profile
  (the `transfer` table keeps every move; Transfer Centre shows windows).
- "A player just left" is not a need trigger by itself (only via a now-short line); no
  squad-wide age check. Wing-backs are not a line of their own in `LineCover`.
- Big vs small clubs differ only emergently (`KnownAbroad`, `AbroadShare`, `ForeignTarget`,
  stars move only up).

**Players**
- Real pre-career history (youth clubs, clubs, loans, last real transfers) and photos: missing;
  [history.md](history.md) says nothing before the career is known.
- Profile lacks injury history, per-season/career stats (`player_season` exists but isn't shown),
  similar players, role suitability, the radar (only on the squad page, `UI/pages/squad.ts:220`).

**Managers and match day**
- One-match formation change when injuries leave a line short (gaps are filled out of position,
  `Engine/Sim/Squads.cs:51-56`).
- Editable shirt numbers (export uses squad order, `Engine/CareerGame.GameLink.cs:83`).
- Player roles / individual instructions (roles left out on purpose, see match-day scope).
- Post-match debrief (match report has score, events, stats, ratings only).
- Opposition report ignores their injuries and suspensions and head-to-head
  ([opposition.md](opposition.md) "What is not modelled").

**Scouting, training, youth**
- Scout assignments to a country, region or free agents, with age/rating/value criteria (only one
  player or one competition, `Engine/Sim/Scouting.cs:238,258`). Scout wages come from the wage
  budget, not the transfer budget.
- Assistant's squad review exists as `SquadNeeds` (`TransferSearch.cs:289-326`) but is not voiced
  as the assistant.
- Per-player training plans beyond one focus; an in-app explanation of development.
- Browsing other clubs' youngsters/regens other than through search filters.

**Dressing room**
- Starting a talk yourself to praise or warn (you answer topics players raise, plus team talks).
- Players who stop training after a broken promise (broken promises are remembered,
  `Engine/CareerGame.Conversations.cs:417-423`).

**Board, fans, money**
- Cash reward for beating targets (waits on manager wages).
- Choosing which budget gate or prize money goes to (formula on 30 June; half a sale fee to
  transfers, `Engine/CareerGame.Finances.cs:489-500`).
- Facilities beyond the academy: training ground, medical/sports science, stadium expansion.
- Back-of-shirt sponsor slot; exit fees.
- Fans reacting to signings; extra anger at a favourite sold to a rival; a monthly crowd report
  in the inbox.

**News and story**
- A newspaper: front pages, breaking news, ticker, edition archive (news is inbox items under
  Media, `UI/pages/inbox.ts:25`).
- Rumours and sagas, the big game of the week, homecomings as news, your press quotes quoted back.
- Free-text press answers; press conferences after each match (at most one question a week).
- Storylines: title race, wonderkid, hot seat, return to a former club, revenge match.
- Season-end stories: final-day title, great escape, goal of the season, retiring veterans
  (only a list, `Engine/CareerGame.People.cs:476`).
- Manager's diary/journal with monthly summaries.
- Awards: Team of the Week, Manager of the Month, Ballon d'Or; Player of the Month only for your
  league (`Engine/CareerGame.Awards.cs:33-64`).

**World views**
- Other clubs' trophies and records (club records only for clubs you managed); a per-club
  transfer history page; pre-season tournaments; club events (board meetings) on the calendar.

**Later**
- An assistant / director of football to hand renewals, sales, loans to.
- Club takeovers.

## Already at or beyond the description

- AI clubs buy, sell and loan among themselves, from need (weak line, keepers, starter leaving,
  ageing starter without cover; `WorldMarket.cs:489-617`) and for the manager's formation
  (`ShapeOf`, `Needs`, `style.Fit`, `RefitAfterSignings`).
- Budget and wage room checked (`WorldMarket.cs:594,743,755-773`); summer spending leaves less for
  January (budgets reset 30 June).
- No buy-back for two years with sensible exceptions (`WorldMarket.cs:171-187`).
- Every club and country has a named manager with one of 8 styles
  (`Engine/Sim/ManagerStyles.cs`); sackings and appointments (`Engine/CareerGame.Jobs.cs:160-205`),
  with style and formation in the news (`Engine/CareerGame.ManagerViews.cs:394-415`).
- Moving or being sacked keeps the career history and introduces the new board
  (`Jobs.cs:525-590,675-700`).
- National job alongside a club job with its own tactics (`Engine/CareerGame.NationTactics.cs`).
- Both sides' formation, XI and plan exported to the game (`GameLink/RunnerSquad.cs:146-205`,
  `set_formations.ps1`); result imported automatically on the runner path.
- Opposition reports read through scouting ([opposition.md](opposition.md)).
- Haggling with stances, patience, deadline squeeze, walk-away freeze
  ([negotiation.md](negotiation.md)); selling with list price and counters; loans out with clubs
  asking.
- Scouts with quality and ranges that narrow; academy with intake; training emphasis and staff.
- Morale, promises (playing time, sale, contract), players asking to leave.
- Board objectives per competition, confidence ledger, meetings, demands
  ([board.md](board.md)); fans with mood, favourites, jeers, gate money ([fans.md](fans.md));
  sponsors in three shapes with division clause and review ([sponsorship.md](sponsorship.md)).
- Season awards, Team of the Season, club records, season review ([history.md](history.md)).
- Several careers; run to a chosen date with stops on alerts; world tables, brackets, top scorers;
  Transfer Centre with records and biggest spenders; club friendlies.
