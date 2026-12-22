# The world's transfer market: a plan for what is missing

Status: 2026-12-17, being built. Done in the engine, with tests: 0 (market report,
`Tests/MarketReportRunTests.cs`), 1 (option to buy, `CareerGame.LoanOptions.cs`), 2 with 9 and 10
(each club's window plan, no rolls, two trading weekdays per country, `CareerGame.WindowPlan.cs`),
3 (`CareerGame.WorldLoans.cs`, `Sim/LoanTerms.cs`; measured below, home share of purchases to
watch), 4, 5 (`ToCover`, `Listing.Shortfall`), 6 (`career_world_collapse`, `Overspending`,
`CareerGame.Collapses.cs`), 7 (`loan_past`), 8 (`PlayerMoves`, `ClubMarket`, endpoints), 12 in part
(`Sim/Stature.cs`: talent held and the key-man premium by size) and 13 (`CareerGame.Agreed.cs`).
Item 11 (wing-backs) is dropped (2026-12-18). The screens for 1, 6, 8 and 13 are built from artboards 100–110 on the
"Squad and Tactics on a pad" canvas: the Option step in the loan popup and the option popup on
Transfers → Loans (`shared/offer-dialog.ts`, `shared/loan-dialogs.ts`); agreed deals in the offer
answer, on his page and card, and on Loans and Bids (`/transfers/agreed`, `PlayerCard.Agreed`); the
Transfer Centre's "Fell through" filter and popup, and the club popup's Overspending flag and window
picker with "All time" (`shared/transfer-detail.ts`); a man's moves in a History popup on both
profiles (`shared/player-history-dialog.ts`). His clubs from before the career, and its Seasons and
Injuries pages, wait for the player-past work.

Item 3 measured 2026-12-18 on the real world file, 12 countries, July 2026 to July 2027 (38 min,
was 29): summer 2026 loans 11 → 1,596 to 702 clubs (most 16, mostly B teams), 18% abroad (January
42%, summer 2027 22%), 96% under 24 with 61 older men lent off the bill (fee and option), 68% of
the summer's loanees started half their borrower's matches. Home share of bought signings, loans
apart: 72% summer 2026, 73% January, 61% summer 2027 — the first season a little over 70%.

Home share fixed 2026-12-21. The lists of men for sale were drawn up only on a window's first
Monday, and a club looking abroad buys off them: on 1–3 July (and from 1 May and 1 December) nobody
anywhere was listed, so every club that looked abroad bought at home, and the day's loans then
filled the gaps it would have bought abroad for. The lists are now drawn up on the first day anybody
trades for a window (`WorldMarket`). Re-measured, July 2026 to July 2027 (40 min): bought from home
67% summer 2026, 65% January, 62% summer 2027; summer loans 1,436, 14% abroad (January 32%, summer
2027 21%) — the career's first summer is under the 20–35% for loans abroad.

Measured on the real world file, 12 countries, July 2026 to January 2027 (item 0's report, before →
after): summer signings 2,452 → 2,840 (2.0 a club), from home 58% → 63%; January 1,210 → 1,904,
from home 69% → 69%; deals spread over the weekdays instead of all on Mondays. Still wrong: the
world's clubs made 11 loans in a summer (item 3 is not done), and the stretch took 29 minutes to
play against 12.

It answers the gaps found in
[gaffer-comparison.md](gaffer-comparison.md): items 1–4 and 12 under *may not work as wanted*, and
the *World market* list. Paths are relative to the solution folder; `Engine` =
`FootballLifeModing.Engine`, `UI` = `FootballLifeModing.Ui/career/app`.

The rules every item keeps (project memory):

- **Outcomes from factors, not dice.** A club moves because of its situation (a line short, a man
  gone, money, age, its manager). A seeded random number may break a tie or pick among equals, never
  decide whether something happens. Today's `WorldBuyChance = 0.25`, `ListedBidChance = 0.45`,
  `LendChance = 0.22` and the loan-request chances are exactly the rolls this plan removes
  (item 2).
- **Signings mostly local — a guide, not a hard rule:** about 60–70% of the world's signings come
  from the club's own country and the rest from abroad, measured after every change below. No club
  is held to an exact share, but the market must never produce a first-division Ukrainian side
  signing thirty men from all over the world in a window: `AbroadShare` and `ForeignTarget` keep each
  club near what clubs of its level do, and item 0 flags any club far outside it.
- **The world market runs a country at a time** (`TradeIn`), off squads read in a few queries per
  country.
- **Fix causes, not sizes:** if squads grow or shrink, the cause is fixed (who is listed, who is
  bought), never a step that trims squads to a number.

Each item has: cause or design, change (with files), how to measure it on the real world file,
performance cost, open questions. The build order is at the end; **the option-to-buy fix is the
first, small piece.**

## Key points

**Decided with the user (2026-12-16/17):**

- **No rolls.** Whether a club signs, lends, bids for a listed man or asks you for a loan is never a
  chance (`WorldBuyChance`, `ListedBidChance`, `LendChance`, `LoanAskChance` all go).
- **An assistant's plan for every club, every window** (item 2): where it is short, who performs
  poorly (season ratings), who is getting old, whose contract is running out, who left — each a move
  in, most with a man to move out.
- **No limit on how many a club signs:** its needs decide. The 4–5 a summer is what the world should
  average, counting transfers, loans in and free signings — a target to measure, never a cap.
- **Pace by the days left:** a deal takes trading days (bid, answer, terms), and a collapsed one
  starts over with the next man. January is quieter only because its window is shorter (about 8–9
  trading days against 26); unmet items are dropped and the next plan starts fresh.
- **Trading spread over the week:** each country on two fixed weekdays, everyone on deadline day; still
  one country at a time.
- **Deals all year, moves in a window** (item 13): offers, loan talks both ways and answers to bids
  work any day; an agreed deal (fee held from the budget) moves on the window's opening day. Loans
  too.
- **Free agents join any day**, for you and the AI.
- **The AI agrees deals before a window too**, from 1 May and 1 December, so bids for your players can
  come early.
- **Emergency goalkeeper loans:** left out for now.
- **Signing protection** (item 4): a man who moved cannot move again in the same window; in the next
  window he can, as in real life — today's rule for the world, now also for loans and your own deals.
- **Fire sales** (item 5): how far under his worth a club sells depends on how deep its debt is.
- **Big and small clubs** (item 12): no fixed reference figures; behaviour follows each club's budget.
- **Option to buy** (item 1): as in real life — the option fee is negotiated with the loan, and the
  player agrees his terms when it is taken up; if he refuses, he goes back. An obligation has its
  terms agreed with the loan.

**The rest of the plan, in one line each:**

- 0 — a market report on the real world file: moves per club, home share, loans, squad sizes, why
  deals fail, time per day. Run after every step.
- 1 — **loan option to buy (first):** the option fee is negotiated with the loan, the borrower decides
  at the loan's end and the player agrees his terms; the AI takes it when the man would start and is
  worth the fee.
- 3 — AI loans by reason (development, wage relief, money trouble), any age, abroad too, several per
  club, with fees, options and obligations.
- 4 — a new signing stays at least to the end of the window he moved in; the rule now covers loans
  and your own deals too.
- 5 — a club in money trouble works out its shortfall and lists men to cover it, cheapest loss first;
  its best man only when nothing else covers it.
- 6 — deals that fell through are logged with the reason; clubs spending past their means are
  flagged in the Transfer Centre.
- 7 — ended loans are kept, so past windows keep their loans.
- 8 — every move of a player on his profile, and a club's all-time moves in the Transfer Centre.
- 9 — a starter who left and was not replaced is a reason to buy.
- 10 — an old side as a whole is a reason to buy younger.
- 11 — dropped: wing-backs as a line of their own.
- 12 — big and small clubs behave differently on purpose, from a hidden stature.

**Still waiting on the user:** nothing at the moment.

---

## 0. A market report on the real world file (needed by every item)

There is no single run today that says how the market behaves. The numbers in
[contracts.md](contracts.md) part 3 and [transfer-centre.md](transfer-centre.md) "Size" were taken
by hand on different saves.

**Change.** A test gated on an environment variable, in the style of `RealStartRunTests`
(`FootballLifeModing.Tests/RealStartRunTests.cs`: `FL26_WORLD`, `FL26_UNTIL`):
`FootballLifeModing.Tests/MarketReportTests.cs`, `FL26_MARKET=<report path>`. It starts a career on
the real world file, plays a summer window and the next January (and with `FL26_SEASONS=n`, n
seasons), and writes, per window:

| Figure | Split by |
|---|---|
| moves in per club (mean, median, 90th percentile, share of clubs with none) | club stature band (item 12), division tier, summer / January |
| transfers, free signings, loans in — separately | same |
| home share of signings (target 60–70%) | eleven level band, as contracts.md part 3 does |
| loans: count, abroad share, age, wage share, fee, option / obligation, exercised | lender band |
| the buy funnel: clubs that went shopping → found someone → wage fits → seller agreed → player agreed → signed | reason the club was in the market |
| senior squad size: mean and spread, start vs end of window and season on season | band |
| first-team age (best 18) by band | band |
| clubs in debt, over wage budget, forced sales | country |
| wall time of each window trading day (`WorldMarket`, `ListingWeek`, `LoansIn` apart) | — |

The funnel needs counters in `Sign` (`Engine/CareerGame.WorldMarket.cs:586-793`) and
`BidsForWorldListed` (`Engine/CareerGame.Listing.cs:299-394`): an `internal MarketTally` the
report reads and the game never shows. Item 6's collapse log can later feed the same counts.

**Measure.** First run = the baseline every later item is compared with. Tests run on Windows
(memory); the report is a text file like `FL26_REALSTART`'s.

**Cost.** Counters only: nothing measurable. The run itself is minutes, off the game.

**Open.** None.

---

## 1. Loan option to buy (first, small)

**Cause.** Three breaks in one chain:

1. The UI never sends an option: `askLoan` (`UI/shared/offer-dialog.ts:327-331`) and `loan()`
   (`UI/shared/negotiation-dialog.ts:486-488`) call `api.borrow(id, share)`; `career-api.ts:343`
   accepts `optionFee` and the endpoint passes it (`Api/CareerEndpoints.cs:235`).
2. If it were sent, the lender would never weigh it: `Borrow` hands `optionFee` straight to `Lend`
   (`Engine/CareerGame.Loans.cs:115`) — any fee, even €1, would be written.
3. Nobody ever takes an option: `ReturnLoans` buys only when `Obligation != 0`
   (`Loans.cs:257`), and every loan is written with `obligation: false` (`Loans.cs:115,146`, `LoansIn`
   `:308`).

**Design.**

- **The option fee is negotiated with the loan, as in real life** (decided 2026-12-17). You may ask
  for an option in the loan talk; the lender answers like a club asked for a fee (`TransferRules`,
  `Haggling`): no option at all for a man its plan still counts on (`SquadPlan.Needed`), otherwise it
  opens at `FeeValue` of what he is worth, raised for a young man with reach above his level (it is
  selling his future) and for one of its key players (×1.5, as the listing does), and comes down as
  you push like any fee. The wage share and the option are one talk.
- **An option is the borrower's choice when the loan ends.** Before `ReturnLoans` (30 June, or
  31 December for a calendar-year borrower, `LoanEnd(d, borrower)`), the borrower decides:
  - **you:** an inbox item that waits seven days, the way a loan request does
    (`Engine/CareerGame.LoanRequests.cs`), from 1 June (1 December), with the price, his season
    with you and his wage ask (`Asks`). Taking it opens his terms, as a signing does: he agrees a
    contract (`Goes`, the wage talk) and moves at the option fee, or he refuses and goes back —
    the option lapses, as it does in real life when a player will not agree terms. Ignored, he goes
    back.
  - **an AI borrower:** takes it when he would start for it next season
    (`LineCover.WouldStart`), the fee is within its transfer budget, and the fee is no more than
    what he is worth now (`FeeValue`) — a man who grew on loan is a bargain, one who flopped is not.
  An AI borrower's player answers the same way (`Goes`); a refusal is a collapse (item 6).
- **An obligation** is a fee agreed now and paid at the end, with the player's terms agreed with the
  loan, so he moves when it ends; the AI uses it in item 3.

**Change.**

- `Engine/CareerGame.Loans.cs`: `Borrow` takes the lender's option (new `OptionOffered(owner,
  player, d)`), writes it only if you asked for one; `ReturnLoans` splits `End(bought: …)` into
  obligation (always), option-taken (the decision above), returned.
- `Engine/CareerGame.LoanRequests.cs` (or a sibling partial): the "take the option?" item and its
  answer endpoint, beside the existing loan-request answer.
- `UI/shared/offer-dialog.ts`, `UI/shared/negotiation-dialog.ts`: the loan step shows the option
  price the club named and a yes/no for including it — one more line in the existing step, not a
  new screen (gamepad-first: one focus). **Mockup first**: one artboard on the "Squad and Tactics on
  a pad" canvas for the loan step with the option line, and one for the end-of-loan inbox item.
- [loans.md](loans.md): "What you can do" and "When a loan ends".

**Measure.** A unit test: borrow with an option, play to the season's end, take it → one
`transfer` row at the option fee, the loan gone, wage bills right. A test that an AI borrower takes
an option for a man who would start and leaves one for a man who would not. On the real world file
after item 3: options agreed and taken per season.

**Cost.** One query per ended loan; nothing per day.

**Open.** None (option fee haggled with the loan; terms at the time it is taken, a refusal sends
him back: decided 2026-12-17).

---

## 2. Moves per club per window

**Cause.** Under one move a club a window (≈10,000 moves over ≈12,000 clubs) against a target of
roughly 4–5 in the summer and fewer in January. What makes it low, from the code:

1. **One go a Monday, at a quarter's chance.** `TradeIn` gives each club one `Sign` call a day, and
   a club with nothing pressing goes only one Monday in four (`WorldMarket.cs:332-347`). The summer
   window has 13 Mondays, January 4–5 (`Engine/Sim/Board.cs:44-66`), so a club at ease makes ~3
   attempts a summer and ~1 a January.
2. **Only Mondays.** `WorldMarket` and `ListingWeek` run inside `if (d.DayOfWeek == Monday)`
   (`Engine/CareerGame.cs:733-768`), every country on the same day. The file header still says "a
   few countries go each day".
3. **Attempts fail more than they succeed, and nobody knows why.** An attempt ends silently when no
   candidate is in the band, when the wage does not fit, when the man will not come (`Goes`), when
   the seller refuses (`Turned`) or the fee is over the budget (`WorldMarket.cs:712-775`). There is
   no count of which.
4. **A full first team buys only a man who starts** (`upgradesOnly`, `WorldFullSquad = 24`), and
   for a giant such a man rarely exists: Real Madrid and PSG bank €840–880m over three seasons
   ([economy.md](economy.md), 2026-11-19).
5. **One buy a week off the lists** (`Bidder.Signed`, `Listing.cs:449`), however many the club
   wants.
6. **A club cannot make two deals a day even if it wanted:** `Trader` is a record whose `Transfer`,
   `Bill` and `Wage` are read once a country a day and never reduced (`WorldMarket.cs:61,274-287`).
7. **What leaves is not planned with what comes.** A club buys against a need, but nobody asks how
   many men it means to move this window, so departures (expiring deals, sales, releases) do not set
   off the same number of arrivals.

**Decided (2026-12-16).** No roll decides whether a club signs: the plan below replaces every
chance. Clubs work through it at a pace set by the days left. January is quieter because its window
is shorter, not because it is winter. Trading is spread over the weekdays by country.

**Design: the assistant's plan for each club, from its situation.**

On its first trading day of a window each club's assistant draws up the plan — what a real
assistant would put on the manager's desk: where the squad is short, who is not performing, who is
getting old, whose contract is running out. Each item is a reason for one move in, and most also
name a man to move out:

| Reason | In | Out | Source |
|---|---|---|---|
| a line short of starters for its shape | a starter for it | — | `LineCover.Short` / `ShortLines` |
| fewer than two keepers fit for the first team | a keeper | — | `Cover(club).Keepers` |
| a starter performing poorly | a better man for his line | he goes on the list once replaced | `player_season` rating (`rating_sum / rated`) and starts against what his level should give, and against his line's team-mates |
| a starter getting old | a younger man for his line (`Successor`, today 33+/35+ keepers) | he is listed or left to run down his deal | ages, `SquadAges` (item 10 for the whole side) |
| a starter whose contract ends within a year and who has not signed (or a request granted, a suitor) | a successor | he is listed if he refused (as today, `ListRefusers`) | `ReadGoing`, `career_renewal` |
| a starter gone since the window opened and not replaced (item 9) | a replacement | — | `transfer`, `loan` |
| fewer senior players than `WorldShortSquad` | one per missing man | — | `held` |
| a new manager whose shape the squad does not fit | men for his shape | the men it has no place for (`SquadPlan`) | `Needs`, `style.Fit`, the appointment (`CareerGame.Jobs`) |
| promoted: the step up | one per line below the new league's level | — | `career_division_move` |
| money well above the squad's worth (big clubs, item 12) | an upgrade, or a talent | — | budgets, `Talents` |

The **out** side — listed men (`career_world_listed`), loans out (item 3), forced sales (item 5) —
is part of the same plan, so what comes in and what goes out are planned together.

Poor performance is new to the market: ratings are recorded per player and season (`player_season`,
`Data/SchemaSql.cs:294-301`) but nothing reads them for transfers. A starter is under-performing when,
over enough rated matches, his average is clearly below what his level gives in his league and below
his line's team-mates. In January the half season counts; in summer the whole one.

**No limit, and why January is quieter.** There is no cap on how many men a club signs, in a window
or in a day (decided 2026-12-17): its plan decides, and a club with eight needs works on eight. The
4–5 a summer is what the world should average — transfers, loans in and free signings all counted —
a figure to measure, never a limit.

Each trading day a club works on every open item, the most urgent first (keeper, short line,
departed starter, poor performer, going starter, old starter, manager, upgrade), as far as its money
goes. A deal takes trading days: the bid, the selling club's answer, the player's terms, each on the
country's next trading day. One that collapses (item 6) starts over with the next man on the
club's list. The summer window (1 June – 1 September) has about 26 trading days with two a week per
country; January about 8–9. So in summer a club has time to get through its plan, collapses and
all; in January an item that collapses once or twice, or waits on a man coming onto a list, runs
out of days — January is quieter because the window is smaller. Items not met by the deadline are
dropped; the next window's plan is drawn up again from the squad as it then is. An item is crossed
off when a man is signed for it, or when the club has looked on several trading days and found
nobody it could have; it is never rerolled. Deals agreed before the window (item 13) count.

**Every roll goes.** The chances that decide *whether* a club acts are replaced by reasons:

| Roll today | Replaced by |
|---|---|
| `WorldBuyChance = 0.25` (`WorldMarket.cs:21,341`) | the plan above |
| `WorldListedBidChance` = `ListedBidChance = 0.45` (`Listing.cs:281,331`, `Selling.cs:22`): whether a club comes for a listed man — the world's and yours | a club comes when the listed man meets an item of its plan (`ListedPlace` already tests the place) |
| `LendChance = 0.22` (`Loans.cs:28`) | item 3: a club lends because its plan has no place for a man |
| `LoanAskChance = 0.18`, `LoanAskWhenOffered = 0.5` (`LoanRequests.cs:20,23`): clubs asking for your young players | a club asks when a short line of its plan matches him |

A seeded random number still picks among equal candidates and adds the fee's spread; it never
decides whether something happens.

**Spread the trading over the week.** Each country trades on two fixed weekdays of a window, set by
country so every weekday carries a similar share of the world, and on deadline day every country
trades. The day's shared work (`_abroad`, the shelves, `_settling`, `_soldLately`, `ReadVeterans`,
`ReadGoing`) is read once a day as now; listings are still priced once a week (`ListingWeek`). Your
own league trades in `Market` on its own day as now.

**Change.**

- `Engine/CareerGame.cs:733-768`: call `WorldMarket(d)` every weekday of a window with the
  countries whose day it is; `ListingWeek` stays on Monday.
- `Engine/CareerGame.WorldMarket.cs`:
  - new `WindowPlan` per club (reasons in, reasons out), built on its first trading day of the window
    and kept in a table `career_world_plan (club_id, window, reason, line, done)` so a save reloaded
    mid-window keeps it, with each item's deal in progress (the man, the stage it has reached);
  - `TradeIn` loops over a club's plan items by pace; `WorldBuyChance` goes; `Sign` is
    given the item (`forLine`, `replacing`, `talent`, `upgradesOnly` already are its parameters);
  - `Trader` gets mutable `Transfer`, `Bill` (a class, as `Bidder` already is), reduced on each
    signing, so two deals in a day are both paid for;
  - the header comment says what is true.
- `Engine/CareerGame.Listing.cs`: `Bidder.Signed` becomes "has items left in its plan" instead of
  one a week; `WorldListedBidChance` goes, and `BidsForWorldListed` asks, for each listed man, the
  clubs whose plan he meets.
- `Engine/CareerGame.Selling.cs` (`ListedBidChance`) and `Engine/CareerGame.LoanRequests.cs`
  (`LoanAskChance`, `LoanAskWhenOffered`): the same for your listed and loanable players.
- A pure `Sim/Performance.cs` (`UnderPerforming(ratings, rated, starts, level, league, lineMates)`)
  with unit tests.
- [contracts.md](contracts.md) part 3 and [transfer-centre.md](transfer-centre.md) "Size" updated
  with the new figures.

**Measure (item 0's report).**
- Moves in per club: summer mean 4–5 (transfers, loans in, free signings), January lower in
  proportion to its shorter window; clubs with no move in a summer under 15%.
- Plan items met, by kind and window; poor performers replaced within a window or two.
- Bids for your listed players and loan requests to you: about as many as before the rolls went,
  now from clubs that need the man.
- Home share of signings stays around 60–70% overall and in every level band — each extra signing
  goes through the same `AbroadShare` / `ForeignTarget` gate, but more deals in a band where home has
  nobody left pushes abroad: check per band.
- No outliers: the clubs with the most signings in a window, and the clubs with the most from
  abroad, listed with their reasons. A small club signing a whole squad from abroad, or anyone
  signing far more than its needs explain, is a cause to find (a reason that never gets crossed
  off, a list that never empties), never a cap to add.
- Senior squad size flat across three seasons (fix causes, not sizes): if it grows, it is the out
  side of the plan (listing, loans out) that is wrong.
- The funnel: share of reasons met, and why the rest were not.
- Your own league's clubs (`Market`) and the world's comparable clubs move about as often.

**Cost.** Today's Monday does every country's `TradeIn` and every listed man's bid once a week. With
countries split over five days and two days a country, a trading day does about two fifths of
today's Monday's country work plus the day's shared reads (shelves, abroad set, veterans), which
are the larger part (the `Shelf` comment: "half of what a window Monday cost") and now run on five
days instead of one. Expect the window's total market time to rise 2–3×, each day to be lighter
than today's Monday. Item 0 measures it; if the shared reads dominate, they can be kept across the
week and only patched by the day's moves (the `Forget` calls already know what changed).

**Open.**
- How poor is "poor performance": fit to the real world file's ratings once a season has been played
  (the plan proposes a threshold, the report checks it).

---

## 3. AI loans, broadened

**Cause.** `LoansIn` (`Engine/CareerGame.Loans.cs:280-330`) and the rules for your borrowing
(`Lends`, `:186-195`) are narrow by constant, not by situation:

- same country only (it runs inside `TradeIn` over that country's traders);
- 23 or under (`LoanAge`), at least 4 levels below the lender's XI (`SurplusBelow`);
- a 22% roll a day (`LendChance`);
- one borrowed man per club at a time (`borrowed`);
- no fee, no option, no obligation;
- the borrower is the first club in the list that fits (`FirstOrDefault`), not the best fit;
- your league's AI clubs never lend to each other (`TradeIn` drops the own league before `LoansIn`).

**Design.**

- **Why a club lends** (each a factor): a young man its plan has no place for who needs minutes
  (development); any man its plan has no place for whose wage it wants off its bill (relief — a
  man of 27 on big wages goes out with the borrower paying most of it); money trouble (item 5:
  a loan with an obligation is a sale with the fee next summer). No age limit: the age decides the
  reason, not whether.
- **Why a club borrows:** a line short or a starter gone (item 2's reasons) when it cannot pay a
  fee, or the man it wants is not for sale; a small club with more need than money borrows rather
  than buys (item 12). It borrows as many as it has reasons, up to `BorrowFull` first-team men.
- **Where.** A day's **loan shelf** for the world, built like `_foreignShelf`: every man whose
  club would lend him, with his lender. A borrower looks at home or abroad by the same `AbroadShare`
  and `ForeignTarget` as a signing, abroad mostly in its own confederation (`FarAwayChance`). Big
  clubs lend abroad more (item 12).
- **Who takes him:** the club where he would start or be first cover (`ListedPlace`), best fit
  first (his level against the line it would put him in), not the first in the list.
- **Fee:** a lender asks a fee for a man worth having — a share of his value by how much he plays
  for the borrower and how much the lender gives up; none for a boy it wants playing. Paid on
  agreement through the books (`MoveMoney`-like, no transfer row).
- **Option / obligation:**
  - option when the lender's plan has no place for him and the borrower would want him to stay (he
    would start; young with reach) — price as item 1;
  - obligation when the lender needs the money (item 5) or the borrower cannot afford the fee this
    window but will next.
- **Your own borrowing** follows the same rules: `Lends` drops the 23 limit and answers by the
  lender's reasons (a young surplus man to play, a surplus earner to save wages), so you can borrow
  a 28-year-old a club wants off its bill.

**Change.**

- `Engine/CareerGame.Loans.cs`: `LoansIn` replaced by a day-level pass `WorldLoans(d)` after the
  countries trade (like `BidsForWorldListed`), reading the day's lenders once; `Lends`, `LoanAge`,
  `LendChance`, the one-per-club `borrowed` set go. `Lend` takes a fee. Your league's AI clubs
  included.
- Schema: `loan.fee INTEGER` (and item 7's history table). `Data/SchemaSql.cs`, migration in
  `Data/WorldDb.cs`.
- `Engine/CareerGame.Finances.cs`: the loan fee in `in_transfers`/`out_transfers`.
- [loans.md](loans.md) "The rest of the world" rewritten; "What is not modelled yet" trimmed.

**Measure.**
- Loans a window and per club by band; share abroad (expect 20–35%, more from big clubs);
  ages (most under 23, some older relief loans); fees, options, obligations, options taken.
- **Loanees play:** a loan is for minutes. Share of loanees who started half the borrower's league
  matches (`player_season`). Below ~60% means the "who takes him" rule is wrong.
- Home share of signings unchanged (loans are counted apart).

**Cost.** One shelf of lendable men a day (thousands, not the 16,000 of the main shelf), and a
lookup per borrower reason. Smaller than one country's `TradeIn`.

**Open.**
- Is there a limit on loans in per club (some leagues have one), or only squad space?
- Do loans end in January (half-season loans)? [loans.md](loans.md) lists it as not modelled; not
  needed for the above.

---

## 4. How long a new signing is protected

**Cause.** `SettlingSince(d)` is the day the open window opened (`WorldMarket.cs:78`): a man bought
on 31 August can be sold on 1 January, which is right. The gaps are elsewhere: `LoansIn` only excludes today's movers (`sold`), so a man
bought last Monday can be loaned out next Monday. Your league's AI clubs read the same rule
(`CareerGame.Market.cs:260-262`); your own bids and loans (`Offer`, `Borrow`) do not check it.

**Decided (2026-12-17): as in real life.** A man who has moved is settling until the next window:
he cannot move again in the window he moved in, and in the next one he can, like a summer signing
loaned out or sold in January. That is today's rule for the world's clubs (`SettlingSince`); what is
wrong is where it is not applied.

**Change.** The same `_settling` set (`SettlingSince`) is checked in the loans (`LoansIn` today
excludes only the day's movers; the new `WorldLoans`, item 3) and in your own `Offer` and
`Borrow`, which answer "he has only just joined us" for a man who moved in this window. A deal
agreed before a window (item 13) counts from the day he moves. The doc comment on `SettlingSince`
stays as it is.

**Measure.** Men moving twice in one window: none. Men moving in consecutive windows: listed in item
0's report with their reasons (flopped, surplus, money), to see they are explained.

**Cost.** None.

**Open.** None.

---

## 5. Forced sales when a club is in money trouble

**Cause.** Money trouble today changes prices and patience, never the squad: `Listing.Need`
(`Engine/Sim/Listing.cs:32-38`) makes listed men cheaper faster and allows releases of the unsold
(`Listing.Releases`); `Wishes.ClubLetsGo` (`Engine/Sim/Wishes.cs:48` area) grants a star's request
at need ≥ 0.3; debt comes off the transfer budget, so the club stops buying
([economy.md](economy.md)). A club deep in debt never has to sell its best man, and stays in debt
for seasons (68 clubs still in debt after three seasons of ten countries).

**Design.** At window open (`ReviewListings`) a club works out its **shortfall**: what it needs to
bring its balance back to nothing over the coming season, and its wage bill under its wage budget.
If there is one, it lists men to cover it, the ones that cost its side least for the money they
bring first: by fee they would fetch (`FeeValue`) per level the eleven would lose without them (a
surplus earner first, then cover, then a starter with cover, then its best). A key man goes when the
rest would not cover the shortfall. They are listed with a new reason `money`.

**How far under his worth, by the depth of the debt** (decided 2026-12-17). The deeper the club's
hole — the shortfall against a season's income — the lower it opens and the further it comes down,
and the sooner: a club a few weeks short lists at his worth and waits for a fair fee; one owing
half a season's income or more takes well under his worth to have the money this window; one that
cannot pay next month's wages takes the best offer there is. `Listing.Asking` already lowers price
and floor by `need`; the shortfall's depth replaces that 0–1 need as the measure, so the same curve
reaches further down for a deeper hole. Sold at a loss is a consequence, never a rule.

They are listed and none of the seller's protections in `Sign`
apply (a listed man has none). The stars-move-up rule still holds for who can buy him. Once the
shortfall is covered by sales made, the rest come off the list. Loans out with an obligation (item 3)
and relief loans count towards it.

Your own club: the board already makes demands ([board.md](board.md), `WatchDemands`); a board in
trouble telling you to raise a sum is the same shortfall voiced as a demand. Coordinate with the
**plan-club-money** session, which plans club finances.

**Change.** `Engine/CareerGame.Listing.cs` `ReviewListings` (it already reads squads, money and
contracts per batch of clubs), `ListingReasons.Money`; `Engine/Sim/Listing.cs` a pure
`Shortfall(balance, income, wageBudget, wageBill)` and `SellOrder(...)` with unit tests.

**Measure.** Clubs in debt after 1, 2, 3 seasons on the real world file (economy.md's table: 188,
101, 68) — the count after three seasons should fall and clubs should come out of debt within a
season or two; forced sales per window; share including a club's best man (rare, only deep
trouble); no club sold under its floor (`WorldSellFloor`).

**Cost.** Per club in trouble, at window open, on data `ReviewListings` already has: negligible.

**Open.** Administration / points deductions are not planned.

---

## 6. Collapsed deals logged; overspending clubs flagged

**Cause.** A deal that falls through leaves no trace: `Sign` and `BidsForWorldListed` just
`return`/`continue` (`WorldMarket.cs:743-773`, `Listing.cs:378-384`). Only a turned-down move the
player wanted is remembered (`Turned`, `career_suitor`). There is no flag for a club spending past
its means; the Transfer Centre shows spent/received/net only.

**Design.**
- **A collapse** is logged once a club has picked a man and the deal then fails, with the stage
  and reason: the seller refused (`OfferAnswer`), asked more than the buyer had, the man would not
  come (`Wishes.StepDown`, `LessMoney`, `Stays`), the wage did not fit, the buy-back rule. A club that
  found nobody is not a collapse (that is item 0's funnel).
- **Overspending** is read, not stored: a club whose net spend this window is over its transfer
  budget at the window's opening (fees received count), whose wage bill is over its wage budget, or
  whose balance has gone below nothing. The budget at the window's opening is the one number that
  must be kept.

**Change.**
- Table `career_world_collapse (date, player_id, from_club_id, to_club_id, fee, wage, stage, reason)`,
  written from `Sign`, `BidsForWorldListed`, `WorldLoans`; kept for the current and previous season,
  pruned in `Summer`.
- `career_club.window_budget` set at window open.
- `Engine/CareerGame.TransferCentre.cs`: a fourth kind of move, **Fell through**, in the Deals
  table's kind filter, with the reason in the deal popup; a flag column on the Clubs page and in the
  club popup ("spent €x of €y"). No new page (keep features small). Mockup first: the Deals table
  with the filter and one collapsed row, and the club popup with the flag.
- The **plan-news-stories** session may want collapses as rumour/story material; share the table.

**Measure.** Collapses per window by stage; the share where the man would not come should fall when
item 12 makes clubs aim at men who would come. Flagged clubs vs clubs in debt a season later (the
flag should predict it).

**Cost.** One insert per collapse — on the order of the number of signings or a few times it, a
few thousand a window, batched per country. Rows pruned yearly.

**Open.** Log every club's collapses, or only for clubs in top divisions and men above a level, to
keep the table small? (Plan: all, pruned after a season.)

---

## 7. Loan history kept

**Cause.** `End` deletes the `loan` row (`Loans.cs:260,276`). Ended loans vanish from the player's
past and from past windows in the Transfer Centre (which shows a loan only "while still running",
[transfer-centre.md](transfer-centre.md) "What counts as a deal") — a past window's totals change
when its loans end.

**Change.** Table `loan_past (player_id, owner_club_id, club_id, started, ended, wage_share, fee,
option_fee, obligation, outcome)` with outcome `returned | recalled | option | obligation`;
written in `End` (`Loans.cs:241-278`) in the same transaction as the delete. The Transfer Centre
counts a loan from `loan` ∪ `loan_past` by its start date. Schema bump and migration.

**Measure.** Rows equal ended loans; a past window's loan count is the same before and after 30 June.

**Cost.** One insert per ended loan.

**Open.** None.

---

## 8. All-time transfer history per club and per player

**Cause.** The `transfer` table keeps every move (with item 7, every loan too), but no screen shows
more than one window (Transfer Centre) and the player profile has no moves.

**Design.**
- **Player:** a *Moves* list on the player profile — date, from, to, fee / free / loan (until,
  outcome). Before the career, the **plan-player-past** session plans real pre-career clubs and
  transfers; this list must take those rows first and the career's after them. Coordinate: one list,
  one source of truth.
- **Club:** in the Transfer Centre club popup, the window picker gets **All time**: every man in and
  out since the career began, the club's record buy and sale, net spend by season. No new page.

**Change.** Indexes on `transfer(to_club_id, date)` and `transfer(from_club_id, date)` (the player
index exists); `Engine/CareerGame.TransferCentre.cs` `ClubDeals(club, window: all)`;
an engine `PlayerMoves(id)`; endpoints beside `/transfer-centre/clubs/{id}`; `UI/shared/
transfer-detail.ts` and the profile. Mockup first (two artboards: profile moves, club popup all
time).

**Measure.** Query time for a club and a player on a ten-season save (target under 50 ms each);
rows match the `transfer` and `loan_past` counts.

**Cost.** Indexes add a little to each insert; reads are paged.

**Open (the user's).** Which profile tab holds the list (the plan-player-past session may have
decided)?

---

## 9. "A player just left" as a reason to buy

**Cause.** A club reacts to a departure only through a line now counted short (`ShortLines`), and
`LineCover.StarterBelow = 6` means a line still "has" a starter six levels below the man who went.
A club that sells its 80-rated striker and keeps a 74 is not short and does not replace him.
`Successor` (`WorldMarket.cs:504-517`) looks ahead at men going, not at men gone.

**Design.** A starter gone since the window opened — sold, released, loaned out, contract ended,
retired — whose line's best remaining man is more than `SuccessorBelow` (3) below him and who has not
been replaced, is a reason in the club's window plan (item 2), with `replacing = Going(line,
level)` as `Successor` uses today. Whether he was a starter is read from his level at the move
(`transfer.level`) against the club's eleven. The fee received (half to the transfer budget,
`MoveMoney`) is what pays for it.

**Change.** `WorldMarket.cs`: one query a day, `transfer` and `loan` rows since the window opened by
from-club, read into `_gone`; a `Departed(club)` beside `Successor`; feeds `WindowPlan`.

**Measure.** Of clubs that lost a starter in a window, the share that signed in his line in the
same window, and the level gap left. Target: most, where money allows; the rest show up in the
funnel with the reason.

**Cost.** One query a day, in-memory per club.

**Open.** Should a man sold *in the last window* still count in this one (a January replacement for
a summer sale)?

---

## 10. A squad-wide age check

**Cause.** Age is weighed when ranking candidates (`SquadAges.Lean`, `AgeWeight`) and when one
starter ages (`Successor`, 33+/35+), but a side whose whole eleven is past 30 is never a reason to
go shopping in itself.

**Design.** An old side is a reason in the window plan: the first team's (`SquadAges.FirstTeam`)
share in the "going on" band well over its 20% (`SquadAges.Bands`), or the young bands well under
theirs, makes the club look for a man under 26 for the line with its oldest starter, even when its
first team is full (`upgradesOnly` would otherwise block it), and its plan lists its oldest surplus
man. A side far too young does the reverse (a leader past 28).

**Change.** `Engine/Sim/SquadAges.cs` a pure `Imbalance(squad)` with tests; `WorldMarket.cs`
feeds it into `WindowPlan`; `Engine/Sim/SquadPlan.cs` may list an old surplus man earlier.

**Measure.** First-team age bands by stature band over ten seasons stay near the bands; world
average age 26.5–27 (memory: accepted; no drift either way); number of age-driven signings.

**Cost.** Per club, on the squad already in hand: negligible.

**Open.** Thresholds (going-on share above which a side is "old"): fit to the real world file's
start, as `ForeignTarget` was.

---

## 11. Wing-backs as a line of their own — dropped

Dropped 2026-12-18: not worth doing. The wide slots of a three-back shape stay counted as they are
(LMF/RMF with the wide men, LB/RB with the full-backs).

## 12. Big and small clubs behave differently on purpose

**Cause.** Differences today are emergent: `KnownAbroad`, `AbroadShare`, `ForeignTarget`, stars
move only up, `WorldFullSquad` upgrades, bankrolled veteran reach. The result: giants buy almost
nothing and bank their money; small clubs behave like big ones with less money.

**Design.** No fixed figures for how much a big or a small club moves (decided 2026-12-17): what a
club does follows from its **budget**. One continuous **stature** per club is read first of all from
its transfer and wage budgets against the world's (`career_club`, [economy.md](economy.md)), with its
eleven and continental football after them. Not a label shown anywhere; it scales rules:

| Rule | Big club | Small club |
|---|---|---|
| Moves a window (item 2) | fewer reasons from shortage, more from upgrade and talent | more from shortage, departures and loans |
| What it buys | starters who walk in; young talent above its need (`TalentsHeld` grows with stature) | men at the end of contracts, free agents, listed bargains, veterans |
| Selling | holds its key men; sells only up (as now) | sells its best when a much bigger club comes: the key-player premium in `TransferRules.Answer` shrinks as the gap in stature grows |
| Loans | lends many, abroad too, with options to recall value; borrows rarely | borrows to fill lines, lends little |
| Abroad | as now (`AbroadShare`), plus reach for talent abroad | home first |
| Money | spends to its budget: no banking €800m while a line could be better | spends what it has, sells to cover |

**Change.** `Engine/Sim/` a pure `Stature` with tests; the constants named above become functions of
stature in `WorldMarket.cs`, `Listing.cs`, `Loans.cs`, `TransferRules`. No new table: computed at
window open with the plan.

**Measure.** By stature band: moves in/out, average fee, age of signings, loans in/out, net spend,
balance growth. Giants' bank balances should stop climbing without limit; small clubs' best men
should move up more often; home share still 60–70%.

**Cost.** One number per club a window.

**Open.** None: the budget decides; item 0 reports what each budget band does, to check it reads
like football.

---

## 13. Deals agreed outside the window, moves made inside it

**Cause.** Today every deal of yours is refused out of a window, not only the move: `Offer`
(`Engine/CareerGame.Club.cs:408`), `Borrow`, `SendOut` and `Recall` (`Engine/CareerGame.Loans.cs:60,132,157`)
throw "the transfer window is closed", and answering a club's bid for your player does too
(`OpenOffer`, `Engine/CareerGame.Market.cs:472`); a bid still open when the window shuts lapses
(`ExpireOffers`, `:526-532`). The shortlist has no window check in the engine
(`setShortlisted`) or the UI; if adding to it failed outside a window, that is a different fault to
find. The user's rule (2026-12-16): **a manager can negotiate, agree, shortlist and scout all year;
only the move itself waits for a window.**

**How real football does it.** Registration happens only in a registration period (FIFA RSTP art.
6), and a loan is a registration too, so a loan **moves** only in a window, like a transfer. Deals are
agreed before a window opens all the time ("he joins on 1 July"). The exceptions that associations
allow — a player out of contract can be registered at any time in many countries, and an emergency
loan of a goalkeeper when a club has none fit — are open questions below.

**Design.**

- **Talks any day.** `Offer`, `Borrow`, `SendOut`, the answer to a club's bid for your man, and the
  loan requests clubs make of you work out of a window exactly as in one. Haggling, cool-offs and
  the player's answer are unchanged.
- **An agreed deal waits.** Agreed out of a window, the deal is written as **agreed** with
  everything settled — fee, wage, years, release clause, wage share, option — and the day it moves:
  the next window's opening (1 June / 1 January; the borrower's season for a loan to a
  calendar-year country). Until then the player stays where he is and plays for his club.
- **Free agents join at once, any day of the year** (decided 2026-12-17). A man without a club is
  not a transfer: signing him is a `Move` the day he agrees, in or out of a window. That goes for
  you and for the AI clubs: a club whose plan (item 2) has a short line out of a window may fill it
  from the free agents, which is also how a club replaces a man injured or gone in the autumn.
- **On the opening day** every agreed deal is made with the code that makes it today (`Move`,
  `Lend`), before the clubs' first trading.
- **Money.** The fee is held from the buyer's transfer budget the day it is agreed (so it cannot be
  spent twice) and paid on the move; the wage bill changes on the move.
- **What can undo it**, from the situation, not a roll: the player retires or is released; for a
  loan, his club's plan needs him again (a club does not recall a deal it agreed — it stands); the
  buyer can no longer pay (budget gone below the held fee is impossible by the hold; a club gone
  bust out of money trouble, item 5, is the open case). An undone deal is in the collapse log
  (item 6).
- **The AI does the same** (decided 2026-12-17). Clubs of the world agree their plan's deals (item 2) in the weeks before
  a window — the AI's plan is drawn up from **1 May** and **1 December**, so a club that knows what it
  needs gets its man agreed early, and bids for your players can arrive then too. This also spreads
  the market's work out of the window's first days.
- **Deadline.** A deal agreed on deadline day moves that day, as now; one agreed the day after
  waits for the next window.

Emergency goalkeeper loans out of a window are **left out for now** (decided 2026-12-17).

**Change.**

- Table `transfer_agreed (player_id, from_club_id, to_club_id, kind, fee, wage, years, status,
  release_clause, wage_share, option_fee, obligation, agreed_on, moves_on)`; `Data/SchemaSql.cs`,
  migration in `Data/WorldDb.cs`.
- `Engine/CareerGame.Club.cs` `Offer`, `Engine/CareerGame.Loans.cs` `Borrow`/`SendOut`,
  `Engine/CareerGame.Market.cs` `OpenOffer`/`ExpireOffers`: the window check moves from the talk to
  the move — out of a window the last step writes `transfer_agreed` instead of calling `Move`/`Lend`;
  a bid lapses by its days, not by the window shutting.
- `Engine/CareerGame.cs`: on the first day of a window, `CompleteAgreed(d)` before `RenewalTalks`.
- `Engine/CareerGame.Finances.cs`: the held fee (a `transfer_held` column on `career_club`, or the
  sum of agreed fees read when the budget is shown).
- Views: an agreed player shows "joins {club} on 1 June" on his card and the squad screen, and the
  Transfers **Offers** and **Loans** lists show agreed deals with their date — lines in existing
  lists, no new screen. **Mockup first**: the player card and one list with an agreed deal.
- `Recall` stays a window action (a recall clause is used in a window); out of one it can be
  agreed for the next window's opening.
- [transfer-centre.md](transfer-centre.md): an agreed deal is a deal of the window it moves in.
- [loans.md](loans.md), [negotiation.md](negotiation.md), [selling.md](selling.md): the window rule.

**Measure.** Tests: an offer agreed in March moves on 1 June, the fee held in March and paid in
June, the player playing for his old club in between; a loan agreed in October moves on 1 January.
On the real world file: share of each window's deals agreed before it opened (real summers: a large
share of big deals are announced before 1 June / 1 July); the market's first trading days no longer
the heaviest.

**Cost.** One small table; the opening day makes every agreed deal at once (hundreds to a few
thousand moves, the size of one of today's Mondays). AI planning from 1 May / 1 December adds
trading days out of the window — the same per-day cost as item 2's days.

**Notes.**
- Loans follow the real rule: agreed any time, moved in a window.
- Pre-contracts with a man in his last six months are the **plan-transfer-deals** session's
  (Bosman); this item only moves agreed deals to the window.

---

## Build order

1. **Option to buy (item 1)** — small, first: lender names the price, the UI sends it, the borrower
   decides at the end, AI too. Mockup of the loan step and the end-of-loan item first.
2. **Deals agreed outside the window (item 13)** — your own talks first (offers, loans, answering
   bids), with a mockup of the agreed deal on the card and in the lists; the AI agreeing early comes
   with item 2.
3. **Market report (item 0)** — baseline numbers on the real world file before anything else moves.
4. **Loan history (item 7)** — tiny, and items 1, 3, 8 need it.
5. **Signing protection (item 4)** — small: the same rule applied to loans and your own deals.
6. **Window plan and weekday trading (item 2)**, with **departures (item 9)** and **the age check
   (item 10)** as its first reasons. Re-measure: moves, home share, squad sizes, time.
7. **AI loans (item 3)** — the out side of the plan; re-measure squad sizes and home share.
8. **Forced sales (item 5)** — with the plan-club-money session.
9. **Collapse log and overspend flag (item 6)** — UI after a mockup.
10. **Transfer history (item 8)** — UI after a mockup; with the plan-player-past session.
11. ~~Wing-backs (item 11)~~ — dropped.
12. **Big and small clubs (item 12)** — last, because it tunes constants items 2, 3 and 5 introduce;
    final measurement of everything, home share included.

After each step the report (item 0) is run on the real world file and the figures go into the doc
the step changed; a step that moves the home share outside 60–70% is not done.

## Decisions

All taken (2026-12-16/17):

- Item 1: option fee negotiated with the loan; terms agreed when it is taken up; a refusal sends him
  back. An obligation's terms are agreed with the loan.
- Item 2: no rolls; no limit on signings — needs decide; the 4–5 counts transfers, loans in and free
  signings; pace by the days left; January quieter by its size; weekday trading.
- Item 4: as in real life — no second move in the same window, free to move in the next.
- Item 5: how far under his worth a club sells depends on how deep its debt is.
- Item 11: dropped (2026-12-18).
- Item 12: no reference figures; behaviour follows the budget.
- Item 13: talks and agreement all year, the move only in a window; free agents join any day;
  the AI agrees deals before a window too; emergency goalkeeper loans left out for now.
- Home share: 60–70% from home is a guide, not a rule per club — but no club signs a squad from
  abroad.
