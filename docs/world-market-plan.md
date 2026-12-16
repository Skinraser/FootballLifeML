# The world's transfer market: a plan for what is missing

Status: 2026-12-15, a plan only — nothing here is built. It answers the gaps found in
[gaffer-comparison.md](gaffer-comparison.md): items 1–4 and 12 under *may not work as wanted*, and
the *World market* list. Paths are relative to the solution folder; `Engine` =
`FootballLifeModing.Engine`, `UI` = `FootballLifeModing.Ui/career/app`.

The rules every item keeps (project memory):

- **Outcomes from factors, not dice.** A club moves because of its situation (a line short, a man
  gone, money, age, its manager). A seeded random number may break a tie or pick among equals, never
  decide whether something happens. Today's `WorldBuyChance = 0.25` and `LendChance = 0.22` are
  exactly the kind of roll this plan removes.
- **Signings mostly local:** 60–70% of the world's signings from the club's own country, measured
  after every change below.
- **The world market runs a country at a time** (`TradeIn`), off squads read in a few queries per
  country.
- **Fix causes, not sizes:** if squads grow or shrink, the cause is fixed (who is listed, who is
  bought), never a step that trims squads to a number.

Each item has: cause or design, change (with files), how to measure it on the real world file,
performance cost, open questions. The build order is at the end; **the option-to-buy fix is the
first, small piece.**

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

- **The lender names the option price; you take it or not.** When a club agrees a loan it says
  whether it would sell him at the end and for what: nothing for a man its plan still counts on
  (`SquadPlan.Needed`), otherwise `FeeValue` of what he is worth now, raised for a young man with
  reach above his level (the club is selling his future) and for one of its key players
  (`TransferRules`, ×1.5 as the listing does). It is not haggled in this first piece (open question).
- **An option is the borrower's choice when the loan ends.** Before `ReturnLoans` (30 June, or
  31 December for a calendar-year borrower, `LoanEnd(d, borrower)`), the borrower decides:
  - **you:** an inbox item that waits seven days, the way a loan request does
    (`Engine/CareerGame.LoanRequests.cs`), from 1 June (1 December), with the price, his season
    with you and his wage ask (`Asks`); taking it is a `Move` at the option fee if he agrees
    (`Goes`). Ignored, he goes back.
  - **an AI borrower:** takes it when he would start for it next season
    (`LineCover.WouldStart`), the fee is within its transfer budget, and the fee is no more than
    what he is worth now (`FeeValue`) — a man who grew on loan is a bargain, one who flopped is not.
- **An obligation** is a fee agreed now and paid at the end; the AI uses it in item 3.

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

**Open.**
- Should the option price be haggled like the wage share, or named and fixed? (Plan: fixed first.)
- When the player refuses the move at option time (wants more money), does the option lapse, or
  does a wage talk open (`negotiation.md`)?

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

**Design: a window plan for each club, from its situation.**

On the first trading day of a window each club works out what it means to do this window — not a
number drawn, a list of reasons, each worth one move in:

| Reason | Source |
|---|---|
| each line short of starters for its shape | `LineCover.Short` / `ShortLines` |
| fewer than two keepers fit for the first team | `Cover(club).Keepers` |
| each starter gone since the window opened and not replaced (item 9) | `transfer`, `loan` |
| each starter going: deal ending, request granted, suitor | `ReadGoing`, `Successor` |
| an old side (item 10) | `SquadAges` |
| fewer senior players than `WorldShortSquad` (one per missing man) | `held` |
| a new manager whose shape the squad does not fit | `Needs`, `style.Fit`, the appointment (`CareerGame.Jobs`) |
| promoted: the step up (one per line below the new league's level) | `career_division_move` |
| money to spend well above the squad's worth (big clubs, item 12): an upgrade, or a talent | budgets, `Talents` |

and the same for **moves out**: its listed men (`career_world_listed`), its loan-outs (item 3), its
forced sales (item 5). Summer gets more reasons than January because contracts end, managers change
and clubs are promoted in the summer; January has mostly departures, injuries (when the engine has
them), sacked managers and clubs that are failing. That is what makes January quieter — the
situation, not a smaller chance.

Each trading day, a club with reasons left is in the market. It works through them in order of
urgency (keeper, short line, departed starter, going starter, age, manager, upgrade). How many it
tries in one day follows its pace: reasons left ÷ trading days left, at least one, so a club that has
fallen behind does more near deadline day — the deadline rush comes out of the arithmetic. A reason
is crossed off when a man is signed for it, or when the club looked for it on enough days that it
gives up (it found nobody it could have); it does not reroll.

**Spread the trading over the week.** Each country trades on one fixed weekday of a window
(Monday–Friday, by country), and on deadline day every country trades. A country's day costs a
fifth of today's Monday, so the plan can afford **two trading days a week per country** — more turns
for the pace above without a heavier day. The day's shared work (`_abroad`, the shelves,
`_settling`, `_soldLately`, `ReadVeterans`, `ReadGoing`) is read once a day as now; listings are still
priced once a week (`ListingWeek`). Your own league trades on its own day in `Market` as now.

**Change.**

- `Engine/CareerGame.cs:733-768`: call `WorldMarket(d)` every weekday of a window with the
  countries whose day it is; `ListingWeek` stays on Monday.
- `Engine/CareerGame.WorldMarket.cs`:
  - new `WindowPlan` per club (reasons in, reasons out), built on its first trading day of the window
    and kept in a table `career_world_plan (club_id, window, reason, line, done)` so a save reloaded
    mid-window keeps it;
  - `TradeIn` loops over a club's reasons by pace instead of the `WorldBuyChance` roll; `Sign` is
    given the reason (`forLine`, `replacing`, `talent`, `upgradesOnly` already are its parameters);
  - `Trader` gets mutable `Transfer`, `Bill` (a class, as `Bidder` already is), reduced on each
    signing, so two deals in a day are both paid for;
  - the header comment says what is true.
- `Engine/CareerGame.Listing.cs`: `Bidder.Signed` becomes "has reasons left in its plan" instead of
  one a week.
- [contracts.md](contracts.md) part 3 and [transfer-centre.md](transfer-centre.md) "Size" updated
  with the new figures.

**Measure (item 0's report).**
- Moves in per club: summer mean 4–5 (all kinds counted), January about 1.5–2; clubs with no move in
  a summer under 15%.
- Home share of signings stays 60–70% overall and in every level band — each extra signing goes
  through the same `AbroadShare` / `ForeignTarget` gate, but more deals in a band where home has
  nobody left pushes abroad: check per band.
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

**Open (the user's).**
- Does 4–5 a summer count loans in and free signings, or transfers only? (Plan: all moves in.)
- Trading days: one fixed weekday per country, or two? Deadline day for everybody?
- January target: is ~1.5–2 per club right, or a ratio to summer?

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
on 31 August can be sold on 1 January. `LoansIn` only excludes today's movers (`sold`), so a man
bought last Monday can be loaned out next Monday. Your league's AI clubs read the same rule
(`CareerGame.Market.cs:260-262`); your own bids and loans (`Offer`, `Borrow`) do not check it.

**Design.** A man who has moved is settling **through the window he moved in and the next one** —
about a season. The doc comment on `SettlingSince` warns of the old 180-day rule holding a late
August signing through January; here that is the intended outcome. A settling man can still go
when, and only when, a factor says so:

- his new club's plan has no place for him (`SquadPlan`: he flopped or the manager changed);
- his club is in money trouble (item 5);
- a buyer pays his release clause;
- a young man bought for what he will be (`talent`) is loaned out to play — a big club buying a
  boy and lending him straight out is real (item 12).

**Change.** `SettlingSince` → `Settling(player, d)` reading the previous window's opening;
`_settling` built the same way; the exceptions checked in `Sign`, `BidsForWorldListed`, the new
`WorldLoans`; and your `Offer` / `Borrow` get the club's answer "he has only just joined us" unless
an exception holds.

**Measure.** Men moving twice within 12 months (excluding exceptions): near zero. Men moving twice
with an exception: listed with the reason in item 0's report.

**Cost.** None: the same set, a longer date range.

**Open (the user's).** One more window (recommended), or a fixed span (e.g. 12 months from the
move)?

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
rest would not cover the shortfall. They are listed with a new reason `money`, at a lower opening
(need already does this in `Listing.Asking`), and none of the seller's protections in `Sign`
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

**Open (the user's).**
- Does a club ever sell below what a man is worth to raise money fast (fire sale), or only list at a
  lower opening?
- Should money trouble ever reach administration / points deduction? (Not planned.)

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

## 11. Wing-backs as a line of their own

**Cause.** FL26 has no wing-back position. The shapes use **LMF/RMF** as wing-backs in 3-5-2 and
**LB/RB** in 5-3-2 (`Engine/Sim/Formations.cs:42-45`). `LineCover.Of` (`Engine/Sim/LineCover.cs`)
puts LMF/RMF in *Wide* with the wingers (LWF/RWF), so a 3-5-2 with two wingers counts its wing-back
slots as covered and plays wingers there; a 5-3-2 counts any full-back, defensive or not.

**Design.** In a shape with three centre-backs, the two wide slots are a **WingBack** line. A man
counts for it if his registered position is LB, RB, LMF or RMF *and* he can play both halves of
the job: the source's position ratings (`pos_lb`, `pos_rb`, `pos_lmf`, `pos_rmf`, 0–2,
`Domain/Schema/Schemas.cs:132`) show him at least fair in a defensive and an attacking wide
position, or his playing style is an attacking full-back. Four-back shapes keep FullBack and Wide as
now.

**Change.** `LineCover`: `Of(position, shape, fit)` overload and a `WingBack` line; `Wanted(shape)`
returns it for 3-CB shapes; `PositionsOf(WingBack)` = LB, RB, LMF, RMF filtered by the fit. The
market's squad queries read the four `pos_` columns (`TradeIn`, `_abroad`, `Bidders`) and
`SquadPlayer`/`Known` carry a wing-back flag. `SquadPlan` and `ListedPlace` use the same line.
Selection (`Engine/Sim/Squads.cs`) is out of this plan's scope; note it for the match-day planner.

**Measure.** In clubs playing 3-5-2/5-3-2: share of wing-back slots filled by men who qualify, at
start and after three seasons; signings for the WingBack line.

**Cost.** Four small integer columns in the country queries; a flag per player. Small.

**Open (the user's).** Is the fit read from position ratings and playing style acceptable, or should
wing-back be only "LB/RB/LMF/RMF in a three-back shape" (simpler, cruder)?

---

## 12. Big and small clubs behave differently on purpose

**Cause.** Differences today are emergent: `KnownAbroad`, `AbroadShare`, `ForeignTarget`, stars
move only up, `WorldFullSquad` upgrades, bankrolled veteran reach. The result: giants buy almost
nothing and bank their money; small clubs behave like big ones with less money.

**Design.** One continuous **stature** per club, read from factors already in the career: its
income against the world's (`career_club`, [economy.md](economy.md)), its eleven, continental
football, and its standing in its league (coordinate with [reputation.md](reputation.md) /
manager-standing if a club reputation exists). Not a label shown anywhere; it scales rules:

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

**Open (the user's).** Reference figures for "how much a big club / small club moves" — real
windows (e.g. a Premier League giant ~5–8 senior arrivals and many loans out; a lower-league side
~8–12 arrivals, mostly free and loan)? The plan uses those as rough targets unless you give others.

---

## Build order

1. **Option to buy (item 1)** — small, first: lender names the price, the UI sends it, the borrower
   decides at the end, AI too. Mockup of the loan step and the end-of-loan item first.
2. **Market report (item 0)** — baseline numbers on the real world file before anything else moves.
3. **Loan history (item 7)** — tiny, and items 1, 3, 8 need it.
4. **Signing protection (item 4)** — small; changes the baseline, so before item 5's measuring.
5. **Window plan and weekday trading (item 2)**, with **departures (item 9)** and **the age check
   (item 10)** as its first reasons. Re-measure: moves, home share, squad sizes, time.
6. **AI loans (item 3)** — the out side of the plan; re-measure squad sizes and home share.
7. **Forced sales (item 5)** — with the plan-club-money session.
8. **Collapse log and overspend flag (item 6)** — UI after a mockup.
9. **Transfer history (item 8)** — UI after a mockup; with the plan-player-past session.
10. **Wing-backs (item 11)**.
11. **Big and small clubs (item 12)** — last, because it tunes constants items 2, 3 and 5 introduce;
    final measurement of everything, home share included.

After each step the report (item 0) is run on the real world file and the figures go into the doc
the step changed; a step that moves the home share outside 60–70% is not done.

## Decisions waiting on the user

- Item 2: does the 4–5 count loans and free signings; one or two trading days a week per country;
  the January target.
- Item 4: protected through the next window, or a fixed span.
- Item 5: fire sales below worth; administration (not planned).
- Item 11: wing-back fit from ratings and style, or by slot only.
- Item 12: reference figures for big vs small clubs.
- Item 1: option price fixed or haggled; what happens when the player refuses at option time.
