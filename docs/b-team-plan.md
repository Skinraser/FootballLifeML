# B teams: one club, two sides

Built 2026-12-18 (see *Where it lives* at the end). Before it, a club's reserve side (Barcelona Atlètic, Jong Ajax, Bayern München II,
Spartak-2) is in the world as **a club of its own** that happens to carry `club.parent_club_id`.
The pyramid already respects it (`ReserveTeams.Settle`, `CareerGame.Reserves.cs`: never in its
parent's league or above, no cups, no promotion places), and it takes no academy intake of its own.
Everything else treated it as a stranger: its squad is its own, it signs players on the world market
with its own budget, its wages are its own, and if you manage Benfica you have nothing to do with
Benfica B.

This plan makes the first team and its lower sides **one club** that you manage together.

## How it is done in real life

- **The players are the club's.** A B team player has a contract with the club, not with "the B
  team". Moving him up or down is not a transfer: no fee, no new contract, often no window.
- **An age rule decides who may go back and forth.** Spain: players under 23 (under 25 on a
  professional B contract) may play for both sides. The Netherlands: Jong teams are 23 and under,
  with a handful of over-age exceptions, and a man with many first-team games is no longer
  eligible. Germany: a few non-U23 players at most on a II team's sheet, and a senior player who
  drops down has to sit out a few matches first. Portugal's B teams in Liga 2 follow similar
  usage rules. The numbers differ by country, but each country has an age limit, an over-age
  allowance and some protection against a stacked side.
- **No double-dipping in a weekend.** A man who played for the first team is kept out of the B
  team's match in the same round (the Dutch rule is "started, or played over 45 minutes").
- **The B team sits apart in the pyramid.** It is never promoted into its parent's league and
  plays no national cup. Already built.
- **What clubs use it for:** minutes for the 18–22-year-olds who are not yet good enough
  for the first team. Match fitness for a man back from injury. A place to send a senior player who
  is out of favour (Bayern's and Spartak's "second team" exiles). A first step for a coach: Zidane,
  Guardiola and Arbeloa ran Castilla or Barça B before the first team.
- **It costs money and earns almost none.** Wages come from the club's budget, and games are played
  at the training ground. Clubs open and close B teams over this (several Bundesliga clubs closed
  their II teams; the Premier League has none in the pyramid).

Sources: [Real Madrid Castilla](https://en.wikipedia.com/wiki/Real_Madrid_Castilla),
[Spanish B teams and their eligibility](https://sportskeeda.com/football/spanish-b-teams-and-their-eligibility),
[German reserve football teams](https://en.wikipedia.com/wiki/German_reserve_football_teams),
[DFB: where second teams may play](https://www.dfb.de/news/detail/wo-duerfen-zweite-mannschaften-spielen-das-ist-zu-beachten-144294),
[KNVB: beloftenteams in de voetbalpiramide](https://www.knvb.nl/competities/competitiezaken/competitiemodel/beloftenteams-in-de-voetbalpiramide),
[Jong PSV](https://www.wikipedia.com/wiki/Jong_PSV),
[KNVB play-off rules 2025/26](https://www.knvb.nl/downloads/bestand/29580/reglement-play-off-promotie-degradatie-2025-26),
[Record: Liga aprova redução de vagas para equipas B](https://www.record.pt/futebol/futebol-nacional/detalhe/liga-aprova-reducao-do-numero-de-vagas-para-equipas-b-na-2-liga).
The exact per-country numbers were not all found in primary texts. The game uses one rule for
every country instead (see 2).

In the world file: **167 linked lower sides** in 30 countries. Spain has 24 (including Real Madrid C
and Atlético Madrid C under their B sides), Russia 17, Germany 21, Switzerland 12, Czechia 10, and
Portugal 8. England, Italy and Scotland have none.

## The parts

### 1. One club family (engine, world-wide)

*Decided 2026-12-18: world-wide, not only for your club. Every lower side shares its first team's
money from season one.*

A club and the sides below it (`ReserveTeams.Root`/`Depth`) are one **family**:

- **One wallet.** A lower side's wages and running cost are paid by its first team, and its small
  gate goes to the first team. Its `career_club` row keeps only what the table and the
  fixture list need. In your Finances, the B team appears as one line under wages.
- **One market.** A lower side never buys or borrows for itself on the world market. Its parent's
  plan sees the B squad as part of its own (a young CB in the B team counts as cover), and so does
  its sell floor. The market already keeps reserve sides from bidding for your players
  (`CareerGame.Market.cs`). This extends that rule to every deal.
- **Squad floor.** The floor of 20 (`MinSquad`) holds for each side, filled from the family first
  (youth from the B team, then generated boys), so a B team is never topped up with made-up men
  while its parent has twenty spare.

### 2. Who may play where (one rule everywhere)

*Decided 2026-12-18: one rule for every country, not per-country rules in the structure files.*

- **Under 23** (on 1 January of the season): moves freely between the sides, and can be picked
  for either.
- **Three over-age men** at most in a lower side's match.
- **Same round:** a man who started for the first team, or played more than 45 minutes, sits out
  the lower side's match in the same round.

The rule lives in `ReserveTeams` as constants. There is no first-team-games cap and no wait after
being sent down.

### 3. Moving players (your club)

- **Send to the B team** and **Call up to the first team** are added to the player actions popup.
  This is a club move: no fee, same contract. A man under the age limit moves on any day. An
  over-age man moves only in a window, as loans do. It counts as a loan-like registration, and the
  "deals any day, moves in the window" rule applies.
- **Pick without moving.** In the match-day squad, the first team can name any lower-side player
  who is eligible under the age rule, without moving him. This is how a Castilla player sits on
  Madrid's bench on Saturday and plays for Castilla on Sunday. In the pick list he is marked **B**.
- **Which team is on show:** the switch the Team and Season pages already have (your club or the
  country you manage) gains the B team (and a C team when there is one): *Benfica | Benfica B*.
  Squad then shows the same table and player card for the B squad, with a *1st* column for
  first-team games and flags for the over-age men and those the first team has picked.
- **Moves are a popup:** *To the B team* in the first team's card, and *Call up* in the B team's, open
  one popup with the facts (when he moves, his contract, the over-age count) and the B coach's word.
- **Academy promotion** (`Promote`) asks one more question: first-team contract or B team
  contract. A B contract has a lower first wage on the same three years.

### 4. Playing the B team's matches: a switch

**B team matches**, a ◀ ▶ at the top of Fixtures with the B team on show: *the coach plays them* or *you play them* (default **the coach**, decided 2026-12-18).

- **Off:** the B team coach picks the side and the match is simulated with the world's
  matches. Results appear in Fixtures with the B team on show, each row saying who played it, and in the
  weekly inbox summary. You still decide who is in which squad.
- **On:** the lower side is added to `MySides`, so its matches stop the career like your own:
  match-day screen, line-up, FL26 through GameLink (the same two slot clubs). This is the same way
  the national job adds a second side today.
- **A day both sides play:** with the switch on you play both, the first team's match first and
  then the B team's (changed 2026-12-21: most B leagues share the first team's match days, so a
  coach-takes-the-clash rule left the switch with almost nothing to play). The same-round rule still
  keeps a man who started or played over 45 minutes for the first team out of the B match.

### 5. The world's clubs do the same

The family logic moves players for every club, on the day the world market runs:

- Under the age limit and **outside the first team's top 20 by level**: in the B team. A boy
  close to the first team stays up, because he is picked without moving (3).
- **Injury cover:** when the first team cannot name eighteen fit men, the best eligible B player
  is picked, without a move.
- **Over-age men** who have not made a first-team squad in two months (and are not sold or lent) go
  down, up to the overage count. That is the exile case, and it feeds the player's own wish to
  leave (`Asking`, the market) instead of inventing a new rule.

Growth already reads the minutes a man actually plays, everywhere. Once 1 and 5 are in, a
20-year-old at Benfica B grows from his Liga 2 minutes. Today he is a different club's player.

### 6. Effects through systems that already exist

- **Playing time and morale.** B team minutes count as games for a man under the age limit.
  He does not ask to leave for lack of football, and a loan club asking for him (the "fewer than
  five starts" rule in `LoanRequests`) sees a B regular as playing. For an over-age man
  they do not count: being sent down is being dropped. That gives the "drop him to the reserves"
  answer to a player on strike (squad-and-staff-plan 4.x) a real place to send him.
- **Back from injury:** a man returning from a long injury can play a B match first. This uses the
  fitness the sim already has. No new sharpness value.
- **Renewals.** A B contract player who becomes a first-team regular (the existing playing-time
  reading in `Asking`) asks for a first-team deal at his next renewal talk, not on a new screen.

## More from real life

*Decided 2026-12-18: 1 and 2 are part of this plan; 3 and 4 wait for later.*

1. **The B team coach is a person.** A made-up manager (as in managers.md) runs the B team when you
   do not. Each month he sends one inbox card: his read of who is ready to step up and who is
   struggling. This is the assistant's own read, with no +/− marks (as in conversations.md). In the
   world, the B coach is the first name on his club's shortlist when the first-team job opens
   (Zidane, Guardiola, Arbeloa). If you are sacked, he is often your successor.
2. **The board and the B team.** One optional line in the season objectives: "Keep the B team up"
   or "Give three academy boys first-team games". This applies only at clubs where it means
   something, such as a B team one level below the first team. It uses the board plan's existing
   objective list.
3. **Later: opening or closing a B team.** A club without one can ask the board to enter one at the
   lowest level, and a club with one can close it to save money. This is a board request with the
   money shown. It is the largest item here and the one most worth leaving for later.
4. **Later: feeder or partner clubs** (roadmap: multi-club ownership). A club abroad that takes your loans
   first. This is a separate plan, not part of this one.

## What changes on screen

Only existing screens and one popup line each:

| Where | What |
|---|---|
| Team / Season page bar | the B team in the existing club/country switch |
| Squad | the B squad in the same table; *1st* column, over-age and first-team flags |
| Player card actions | *To the B team* / *Call up*, each a popup |
| Today's XI | eligible B players listed under the first team's, marked **B** |
| Fixtures | the B team's fixtures; the *B team matches* ◀ ▶ at the top |
| Finances | B team wages as one line |
| Academy promote popup | first-team or B contract |

Mockups 119–122 on the "Squad and Tactics on a pad" canvas: the B squad, sending a player down,
Today's XI with B players, and the B team's Fixtures with the switch.

## Order of work

1. Family: one wallet, one market, the squad floor (world-wide; a 10-season run to check B squads'
   ages and the world's money stay where they were).
2. The one rule plus the move and eligibility checks (`ReserveTeams`).
3. Your moves and pick-without-moving (UI after mockups).
4. The *Play B team matches* switch: `MySides`, the clash rule.
5. World families moving players (5) and the effects in 6.
6. The B team coach as a person (1) and the board objective (2).

Tests: `ReserveTeamsTests` for eligibility and the same-round rule; a family test that a B team
never signs on its own; the 10-season run reports B team average age and minutes for under-23s.

## Where it lives

- `ReserveTeams` (Domain): the one rule — under 23 on the season's 1 January, three over-age men a
  match, and a man who started or played over 45 minutes for a side above sits out the same round.
- `CareerGame.Family.cs`: the family lookups; `SweepFamilies` (one wallet, daily); `WithFamilies`
  (who may play for which side on a match day, B men covering a short first team);
  `KeepFamilyLines` (`career_family_played`); `FamilyMoves` (the world's clubs, Mondays); your
  moves (`SideMove`/`MoveSide`), the switch (`career_lower_side.you_play`, `SidesYouPlay`),
  `CoachesRead` (his note on the 1st) and the B team rows for the Squad screen.
- `PlanFinances` folds a B team's plan into its first team's; `MoveMoney` and the wage bill go to
  the root; the world market, world loans and your league's market skip lower sides; scouting,
  the player card and Asking treat the family as one club; `EnsurePeople` writes contracts for a
  league club's B team too.
- `FillJob` (Contest): the B coach first for the first-team job. `BoardAsks`: *Keep the B team up*
  (`ObjectiveKinds.Reserves`).
- API `/sides`, `/sides/{id}/play`, `/players/{id}/side`. UI: the side switch (`Side` 'reserve'),
  Squad (*1st* column, 23+ and 1ST flags), the *Call up* / *To the B team* popup
  (`SideMoveDialog`), **B** in Today's XI, the Fixtures *B team matches* chooser, the B wages on
  Finances.
- Tests: `BTeamTests`.

Not built: the academy's B-contract choice; your own XI for a B match you play (its coach's best
XI plays); the B team's own gate (its first team's crowd model has none for it); over-age moves
outside a window are refused rather than booked for the window.
