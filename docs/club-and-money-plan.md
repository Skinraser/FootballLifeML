# The club and its money: a plan for the gaps

Status: **items 1–7 built 2026-12-16; item 8 waits for manager wages.** See *As built* just
below for where the build differs from the design. This plan comes from the comparison with
"The Gaffer" ([gaffer-comparison.md](gaffer-comparison.md)). It covers the gaps that document lists
under *Board, fans, money*, *World views* and *Later*. Companion to [economy.md](economy.md),
[board.md](board.md), [fans.md](fans.md), [sponsorship.md](sponsorship.md),
[pre-season.md](pre-season.md) and [the-calendar.md](the-calendar.md).

Paths are relative to the solution folder. `Engine` = `FootballLifeModing.Engine`,
`UI` = `FootballLifeModing.Ui/career/app`, `Schema` = `FootballLifeModing.Data/SchemaSql.cs`
(schema 65 today, `WorldDb.SchemaVersion`).

Left out on purpose:
- **Pre-season tournaments.** The pre-season friendlies ([pre-season.md](pre-season.md)) already
  cover the summer, so nothing is added to them.
- **A back-of-shirt sponsor slot.** The three slots stay as they are.

## As built (2026-12-16)

| Item | Code | Differs from the design |
|---|---|---|
| 1 Where the money goes | `CareerGame.MoneyRule.cs`, `ClubFinance.SplitWindfall` | "Beyond the plan" is measured on takings, not the projected balance (see item 1). |
| 2 Facilities | `Sim/Facilities.cs`, `CareerGame.Facilities.cs`; a page of its own, Club → Facilities (mockup 89–92), with the existing popups | Open question 2 taken the other way: the ground still follows the club, and what you build is **added on top** (`career_ground.built`), so nobody loses gate money. New seats fill only where the old ground would have overflowed. The facility effects are applied at the callers for your club only (growth, training injuries, match and training injury length, recovery); formation learning is not touched (no familiarity yet). No mockup was drawn first. |
| 3 Sponsor exit fees | `Sponsorship.ExitPc/ExitFee/Walks`, `CareerGame.SponsorExit.cs`; A on a deal on Finances → Sponsors | The exit share is read from the deal's shape, not stored per deal; only `career_sponsor.signed_standing` is new. Walk-outs are read on 30 June only, not also on the day a division changes. |
| 4 Crowd report | `CareerGame.CrowdReport.cs`, the `crowd` inbox card | Sent on the 1st for a month with a home match or a mood move of 3 or more. |
| 5 Takeovers | `Sim/Takeover.cs`, `CareerGame.Takeovers.cs` | Backing and loan repayments move monthly (`OwnersMonth`), not through `PlanFinances`. Your new board's confidence is clamped by owner kind (investor 30–60 after −10, consortium 40–70, stripper 30–60 after −5) instead of a full appointing-board reading; there is no separate letter popup — the inbox alert says it. Only clubs in your league make news. **Not calibrated** against a ten-season run. |
| 6 Any club's past | `CareerGame.ClubPast.cs`; *Honours and records* and *Transfers* on a club's page | One popup with four parts (Honours, Seasons, Records, Transfers) instead of two; the buttons open it at Honours or Transfers. Loans are not listed. No mockup was drawn first. |
| 7 Club dates | `CareerGame.ClubDates.cs`, `/club-dates`, the calendar's `club` kind | Board sittings are the halfway review and a review's decision day only. |

## The rules every item keeps

- **Small.** Each item is a popup, a row or a panel on a screen that already exists, or an inbox
  card. No new tab, no new screen, no new player value. Where a screen needs a new popup, the popup
  is drawn first as a numbered artboard on the "Squad and Tactics on a pad" canvas, from
  `career.scss`/`app.scss`.
- **Neutral where nothing changes.** Like the crowd at 60, every new effect is exactly 1 for a club
  that does nothing different. The world's calibrated money, growth and injuries stay where they
  are until somebody acts.
- **Outcomes come from factors.** No dice and no fixed schedules decide anything. A board answers
  from the club's money, its confidence in you and its character. A sponsor leaves when the deal no
  longer pays it to stay. An owner sells when the club costs him money.
- **The board's character is never shown.** It shows only in what a board allows and in its words.
  No "careful board" label and no cap shown as a rule.
- **No manager wages.** Nothing here pays you. The cash reward for beating targets is a hook for later
  (item 8).
- **The world plays.** Every rule that changes money works for all twelve thousand clubs with one
  statement a season, or it is kept to your club and is neutral for the rest.

---

## 1. Where the money goes

**Built 2026-12-16** ([economy.md](economy.md), "Where the money goes"). As built, it differs from the
design below in one respect. "Beyond the plan" is measured on what was **taken**, not on the projected
end balance: the season's takings less the plan's share so far. Spending, signings and wages therefore
never count against a windfall. The state is one table, `career_money_rule`, which holds the shares
and the season's high-water mark. There are no `career_club` columns.

### What is there now

- The budgets are set once, on 30 June, from what the club took last season
  (`Engine/CareerGame.Finances.cs:34-195`, `PlanFinances`). The formula is in
  `Engine/Sim/ClubFinance.cs:316-338` (`WageBudget`, `TransferBudget`).
- In the season, the gate, the television money, the sponsors and the prize money all go to the bank
  balance only (`PayMatchday` `:340`, `PayMonthly` `:334`, `PayLeaguePrize` `:467`).
- Half of every sale fee goes to the transfer budget, a fixed share (`MoveMoney` `:490-506`).
- You can move money between the two budgets, or ask for more, through *Talk to the board*
  (`Engine/CareerGame.BoardAsk.cs`, [board.md](board.md) part 3). The board weighs a year of wages
  against a lump of transfer money.

So a European run or a cup final makes the bank richer, and the money reaches the budgets only next
summer, through `balance × 40%` and `savings × 10%`.

### Design

You set one standing rule, **where the money goes**: what share of any money the club takes *beyond
its plan* goes to the transfer budget, what share goes to the wage budget, and what stays in the bank.
The same rule also sets the share of a sale fee that reaches the budgets, so the fixed half in
`MoveMoney` becomes your choice.

**"Beyond its plan"** is read from the money itself, not from a list of streams. On 30 June the plan
fixes what the club's balance should be at the season's end. That is the end point
`FinanceOutlook` already works out (`Engine/CareerGame.FinanceOutlook.cs:33-102`). On the 1st of every
month, the projected end balance is worked out again. If the new projection is higher than the
highest one already shared out, the difference is the windfall: a prize, a cup run, a crowd above
the plan, a European night. The rule then splits it. A month that falls behind the plan takes
nothing back, because budgets that shrink mid-window would break deals already agreed. The shortfall
is felt next summer, through the balance.

- **To transfers:** the share goes straight into `transfer_budget`.
- **To wages:** the share is weighed at a year of wages, as the board already weighs it. So €5.2m
  adds €100k a week to `wage_budget`.
- **Kept:** stays in the bank and feeds next summer through the existing formula.

A sale fee is split by the same rule on the day of the sale. A club in debt pays its debt first,
whatever the rule: nothing reaches a budget while the balance is below zero. That matches
`TransferBudget`, which already takes debt off the top.

**What the board allows comes from its character, and the character is not shown.** The stepper does
not go past what the board will accept. When you reach that point, the board's words appear
instead of a number:

| What the club is like | The most that may go to the budgets |
|---|---|
| Careful (bank under three months of wages) | 30%, and nothing to wages while the bill is over 60% of income |
| Backed (bank beyond a season's income) | 100% |
| Develops and sells (money-from-sales ask) | 50% of sale fees, 100% of other windfalls |
| Everyone else | 70% |

These numbers are the bounds the code uses. The screen shows only the board's line, for example
*"The board want most of it kept: the bank is three months from empty"*. Breaking a standing demand
such as *sell before you buy* is not possible through this rule, because money only moves after it
has arrived.

**The world's clubs** keep half of each sale fee for transfers, as now. Their windfalls already
reach next season through the balance. Giving every AI board a rule would change nothing that
can be measured.

### Factors it reads

The projected end balance (`FinanceOutlook`), the balance and the debt, the wage bill against
income, and the board's leanings (`career_board`). The money-from-sales ask and the *sell before
you buy* demand (`Engine/CareerGame.BoardAsks.cs`, `Engine/CareerGame.BoardDemands.cs`) are also read.

### Schema

No version bump; the tables are created on open like the board tables.

- `career_money_rule (club_id PRIMARY KEY, to_transfers INTEGER, to_wages INTEGER, sale_to_budgets INTEGER)`:
  percentages. The defaults are 0 / 0 / 50, so the club behaves as it does today until you change them.
- `career_club.planned_end INTEGER` and `career_club.shared_end INTEGER`: the plan's end balance from
  30 June, and the highest projection already shared out. They are added by the open-time column
  additions (the list at `Schema:74-80`).

### Files

- `Engine/CareerGame.FinanceOutlook.cs`: take the projection out into
  `ProjectedEnd(club)` so the monthly step can use it.
- `Engine/CareerGame.Finances.cs`: write `planned_end` in `PlanFinances`. In `MoveMoney`, read the
  seller's rule for your club instead of `fee / 2`.
- A new `Engine/CareerGame.MoneyRule.cs`: `ShareWindfall(day)`, run on the 1st next to
  `ReviewSponsorsMonthly` (`Engine/CareerGame.cs:777`). Also `SetMoneyRule(...)` and
  `MoneyRuleBounds()`, which return the board's line.
- `Engine/Sim/ClubFinance.cs`: `WindfallSplit(amount, rule, bounds)`, a pure function with tests.

### UI

**Club → Finances → Overview** (`UI/pages/club-finances.ts`) gets one row under the budgets:
*Money beyond the plan*, with three ◀ ▶ steppers in steps of 10% and *Sale fees* below them. A on the
row opens a small popup with the steppers. It also shows what this season has shared out so far
and the board's line. The monthly finance message says what was shared: *"€3.1m beyond the plan
this month: €2.2m to transfers, the rest kept."*

### Calibration

- With the default rule, a save must play exactly as before. `FinanceTests` should pin that: the
  same budgets on 30 June, to the euro.
- Across a season of the real world file, for your club at the 70% bound, measure how much budget
  arrived mid-season against the summer's budget. A UEFA group run for a mid-table club should add
  roughly 20–40% to the January budget. If it adds more than 60%, the bound is too loose.
- Check that the club never ends a season in debt because of the rule alone. The only way it could
  is through a wage share that is spent, so the wage share is capped at what `WageBudget`'s
  break-even line still allows (`ClubFinance.cs:316-322`).

---

## 2. Facilities beyond the academy

### What is there now

- The academy has a rating that drifts each summer. It moves towards the club's standing, plus what
  money and the head of youth add (`Engine/Sim/Intake.cs:120-163`, `Move`, `MoneyLift`, `AiSpend`;
  `Engine/CareerGame.Intake.cs:41-90`, `MoveAcademies`). You set a spend on the Academy screen
  (`Engine/CareerGame.Academy.cs:113-127`).
- Training, recovery, training injuries and injury length come only from staff
  (`Engine/Sim/Training.cs:119-148`).
- The ground's capacity is worked out again every 30 June from the squad's value
  (`ClubFinance.Capacity`, `ClubFinance.cs:270`). Nothing can be built. The Supporters screen says
  so in so many words (`UI/pages/club-support.ts:289`).

### Design: two ratings that work like the academy

There are two new facilities, each a 0–100 rating:

- **Training ground**
- **Medical and sports science** (one facility; staff already split the jobs)

Both move each summer with the academy's rule, `Intake.Move`:

- each year they move a fifth of the way towards *standing + money lift*;
- they move at most 3 points a season;
- they never go more than 15 points above standing.

With nothing spent and the club in debt, the rating slides towards 5 points below standing. You set
each spend on the same row as the academy's. AI clubs are not stored: their facilities sit at their
standing, which is neutral (below).

**The effect is measured from the club's standing, so it is neutral for every club that does nothing
different.** The lift is `d = clamp((rating − standing) / 15, −1, 1)`. A club's staff already
follow its standing (`TrainingRules.Derived`), so a facility only adds what is beyond the ordinary,
like `headLift` for the academy.

| Facility | What it changes | At d = +1 | At d = −1 |
|---|---|---|---|
| Training ground | `GrowthFactor` | × 1.04 | × 0.97 |
| Training ground | how fast a new formation is learnt, once formation familiarity is built (match-day scope) | × 1.10 | × 0.95 |
| Medical | `InjuryChance` (training) | × 0.85 | × 1.10 |
| Medical | `Treated` days (every injury) | × 0.90 | × 1.07 |
| Medical | `Recovery` (fitness a day) | × 1.03 | × 0.98 |

The effects are lopsided on purpose. Neglect hurts less than investment helps, as with `MoneyLift`.
None of them beats a good coach: the staff range for growth is 0.80–1.20.

### Design: building the ground

The ground becomes something you build. The one decision is whether to ask the board to expand.

- **Seats and demand are split.** The capacity worked out from the squad's value stays as the
  *demand*: how many people this club draws on an ordinary day. The *ground* is what has been
  built. Who comes is `min(ground, demand × fill)`, using the fill formula that is in
  [fans.md](fans.md) today. So new seats bring money only to a club that fills its ground. That is
  the real argument for building, and the crowd at 60 stays exactly what it was.
- **For your club, the ground stops growing by itself.** It is fixed at its size the day you take the
  job, and only building moves it. Demand still follows the club. (Open question 2: the other choice
  is to let the ground follow demand as now and let building only add on top.)
- **The ask.** The ground row on Supporters → *The club behind the team* takes A, which opens
  *Expand the ground* with three sizes: about +10%, +25% and +50% of the seats, capped at 90,000.
  Each size shows its cost, how long it takes, and what the last season's sell-outs say it would
  bring in.
- **Cost:** `seats × going rate × 19 home matches × 8`, about eight seasons of a full seat's takings.
  A €60 ticket comes to about €9k a seat; a €10 ticket to about €1.5k.
- **Time:** works start the next 1 June. A +10% stand opens the next 1 July; +25% and +50% open a
  season later. While the works are on, a stand is closed: the ground loses 10% of its seats.
- **Payment:** the cost is paid in equal parts on the 1st of each month of the works.
- **The board answers from factors**, the same way as *Talk to the board* (`Engine/CareerGame.BoardAsk.cs`):
  - The case: how often last season's home league matches were sold out, from `career_attendance`
    against `stadium`. Fewer than a third full is no case at all.
  - The bank: after the cost, the balance must stay above two months of wages.
  - The board's confidence in you.
  - Its character, through its words: a careful board says yes only to the smallest size with a
    strong case; a backed one finds the money; a developing one asks which matters more, this or the
    academy.
  - A yes can carry a condition, as board asks already do: *"once you have sold for €4m"*.

  A refused ask is remembered for six weeks, as other refused asks are.
- **What else it touches:** the job market reads standing, and that is unchanged. Sponsors are
  unchanged. Crowd records get bigger naturally.

The world's clubs keep the capacity worked out from squad value. Nobody models their crowds.

### Factors it reads

Standing (`AcademyOf`, the 0–100 scale), the balance and debt, the spend you set, and staff (as a
neutral point only). For the ground: sell-outs (`career_attendance`), the going rate
(`GoingRate`, `Engine/CareerGame.Fans.cs:199`), the bank, confidence and the board's leanings.

### Schema

All tables are created on open; no version bump.

- `career_facility (club_id, kind TEXT, rating REAL, spend INTEGER, PRIMARY KEY (club_id, kind))`.
  `kind` is `training` or `medical`. Only your club has rows. A missing row reads as standing.
- `career_ground (club_id PRIMARY KEY, seats INTEGER, building INTEGER, opens TEXT, cost_left INTEGER, monthly INTEGER)`:
  the ground as built, and any works in progress.

### Files

- `Engine/Sim/Training.cs`: `GrowthFactor`, `InjuryChance`, `Treated` and `Recovery` each take a
  `Facilities` record (default neutral). Callers in `Engine/CareerGame.Training.cs`.
- `Engine/Sim/Intake.cs`: `Move` and `MoneyLift` are reused as they are. Add `Facility.Lift(rating, standing)`.
- A new `Engine/CareerGame.Facilities.cs`: move the facilities each summer next to `MoveAcademies`
  (`Engine/CareerGame.Intake.cs:21`), pay the spend, `SetFacilitySpend`, `AskToExpand`, monthly
  payments for the works, and stands opening.
- `Engine/CareerGame.Fans.cs`: `GateFor` (`:228`) and `HomeCrowdFor` (`:259`) take
  `min(ground, demand)`. The going rate stays tied to demand.
- `Engine/CareerGame.Finances.cs`: `PlanFinances` writes `stadium` from `career_ground` for your club.
- `Engine/CareerGame.Academy.cs`: the academy plan row reads the facilities beside the academy.

### UI

- **Club → Supporters → The club behind the team** (`UI/pages/club-support.ts:289-300`). The note
  that says there are no levels is replaced by three rows under the staff: *Training ground*,
  *Medical and sports science* and *The ground*. Each row shows the rating against what a club of
  this standing has (the same bar and mark as the staff jobs on Staff) and what it does, in the
  Staff screen's words: *"injuries heal a tenth faster than at a club your size"*. A on a facility
  opens a spend stepper in a popup, like the academy plan. A on the ground opens *Expand the ground*.
- **Club → Finances → In and out:** the spend and the works appear under running costs.
- A mockup comes first: the three rows, the spend popup and the expansion popup, as the next
  numbered artboards.

### Calibration

- **Neutral:** a save in which you never touch a facility must produce the same growth, injuries and
  gate over a season as today. `TrainingTests` should pin the factors at `d = 0`.
- **Spend:** reuse `MoneyLift`'s scale (a tenth of running costs is ordinary). Check that the most a
  club can sensibly spend, a third of running costs, takes a facility from standing to +15 in about
  five seasons, as the academy does.
- **Effects:** over ten seasons, a club that keeps both facilities at +15 should develop about 3–4%
  more growth points and lose about 10% fewer days to injury than an identical club at standing.
  Effects any bigger would make facilities a must-buy.
- **The ground:** measure gate per season against the cost for the three sizes at a club that sells
  out 80% of its matches. The +10% stand should pay for itself in 8–12 seasons; it should never pay
  for itself at a club that sells out under a third of its matches. Check it against real
  expansions: Anfield's Main Stand (8,500 seats, about £114m); a lower-league stand of 2–3,000 seats
  at €3–6m.

---

## 3. Sponsors: exit fees

### What is there now

- Three slots: shirt 55%, kit 30%, sleeve 15% (`Engine/Sim/Sponsorship.cs:24-29`).
- Deals come in three shapes (flat, bonus and short), with a division clause and a monthly review
  (`Engine/CareerGame.Sponsors.cs`; `career_sponsor` and `career_sponsor_offer` at `Schema:588-630`).
- A signed deal cannot be ended. It falls in on 30 June of its last season. A sponsor never walks
  away ([sponsorship.md](sponsorship.md), *What is not modelled*).

### Design: exit fees

Every deal now carries an **exit fee**, written into it when it is signed and shown on the offer. It
works both ways.

- **You can buy a deal out.** The fee is a share of the guaranteed money still to come:
  - flat (safe) deal: 40% — the sponsor paid for certainty;
  - bonus (gamble) deal: 25%;
  - short deal: none — it is one year.

  A sponsor that wants to stay with a rising club asks more. The share rises by up to 10 points for a
  club whose standing has grown since signing. The slot opens with three offers on the next 1st,
  priced from the club as it is now.

  The popup sets the decision out as numbers: what this deal pays, what a slot like this is offered
  today (from `SlotValue` with today's appeal and `Fans.Commercial`), and what leaving costs. The
  assistant reads it in words. A buy-out of a gamble deal also gives up that season's bonus.
- **A sponsor can walk out.** Read on 30 June and the day a division changes. A sponsor leaves, paying
  its fee to the club, when staying costs it more than leaving: when what the deal pays is more
  than 1.5 × what the slot is worth today plus the fee. That happens after a fall of two divisions or
  a collapse in standing. It is factor-led, with no chance involved. A safe deal has no division
  clause, so it is the shape most exposed to this, which gives the safe deal its real risk. The inbox
  says so at *stop* level, with the fee received.

The world's clubs follow both rules in the same 30 June statement. Their boards never buy out; only
sponsors walk.

### Factors it reads

`SlotValue`, standing (`appeal`), `Fans.Commercial`, the division clause (`Payable`), the years left,
the deal's shape, and standing at signing against standing now.

### Schema

Columns are added on open; no version bump.

- `career_sponsor.exit_pc INTEGER NOT NULL DEFAULT 0` and `career_sponsor.signed_standing INTEGER`.
- `career_sponsor_offer.exit_pc INTEGER NOT NULL DEFAULT 0`.
- An exit fee is booked against `in_commercial`: positive when a sponsor pays it, negative when you
  pay it. That way the commercial line stays net and next summer's budget reads it correctly.

### Files

- `Engine/Sim/Sponsorship.cs`: `ExitPc(shape, standingNow, standingThen)`,
  `ExitFee(...)`, `SponsorWalks(...)`.
- `Engine/CareerGame.Sponsors.cs`: `BuyOutSponsor(slot)`,
  sponsors walking in `SignSponsorships` and in `TellAboutDivisionClauses` (`:580`).
- `Schema:588-630`: the columns.

### UI

**Club → Finances → Sponsors** (`UI/pages/club-finances.ts:280-310`):

- each deal shows *Leaving costs €x*;
- Y on a deal opens *End this deal*: a confirmation popup with the three figures and the assistant's
  read.

Offers show their exit fee in the terms column.

### Calibration

- With no buy-outs and no sponsor walking out, the world file's commercial income must be unchanged.
- Over five seasons of the real world file, sponsors walking out should affect only clubs that fell
  two divisions or lost about 15 points of standing: no more than about 1% of deals a season.
- A buy-out should be worth it only when a club's slot has grown by about 40% or more since signing.
  Test this with Hull-like and Palace-like clubs: the popup's figures should show a net gain over the
  years left only past that line.

---

## 4. A monthly crowd report

### What is there now

The mood, its log, the gates, the favourites, the players the crowd is on, and what the supporters
want are all kept (`Engine/CareerGame.Fans.cs`, `career_fans_log`, `career_attendance`,
`career_fan_player`). They show only on Club → Supporters. The inbox hears about single events: a
player turned on, a player forgiven, the ticket price.

### Design

On the 1st of each month, after the sponsor review, there is one inbox message: *The supporters, in
November*. Its importance is `normal`, so it never stops the calendar. It is written as your
assistant's read, in words, with no ± marks ([conversations.md](conversations.md)):

- **The mood now, against a month ago,** in the fans' words (*restless → behind you*), and the two or
  three things from `career_fans_log` that moved it most: a derby won, a home defeat to a side
  below, the ticket price.
- **The crowds:** the month's home matches, the average crowd and fill against the ground, the best
  crowd, and the gate against the plan (`gate_match`). With item 2 built, it also says how many
  matches were sold out.
- **The players:** a favourite who has risen or slipped in their eyes, and anyone they are on.
- **What they want** (`Wants`, `:387`), each with where it stands now.

It is sent only for a month with a home match in it, or one in which the mood moved by 3 or more.
That leaves out the summer, when nothing happens.

### Factors it reads

Only what is kept: `career_fans_log`, `career_attendance`, `Confidence`, `Wants`, `career_fan_player`,
and `Fans.Love` for the favourites.

### Schema

None.

### Files

- A new `CrowdReport(day)` in `Engine/CareerGame.Fans.cs`, called on the 1st beside
  `ReviewSponsorsMonthly` (`Engine/CareerGame.cs:777`).
- `UI/shared/more-cards.ts`: a `crowd` card with a link to Club → Supporters, through
  `core/message-link.ts`.

### UI

An inbox card only: a header line, the mood's two words with an arrow, a small row of the month's
crowds, and the three lists. A on the card opens Supporters.

### Calibration

Over a season, there should be 8–10 reports, never one in the summer. Every cause it names should be
in the log with that date. Read a dozen reports by hand: none should use a number where the
Supporters screen uses words.

---

## 5. Club takeovers

### What is there now

Owners exist only as country-wide money: `ClubFinance.OwnerMoney`, which gives the top divisions of
seven countries a fixed backing (`ClubFinance.cs:259-267`). The board's *Backed* leaning reads money
in the bank beyond a season's income ([board.md](board.md)). No club is ever sold.

### Design

Once a season, on each club's 30 June, every club of the world in a top or second division (not
Oceania) is looked at. A takeover happens when **an owner wants out and a buyer wants in**. Both
come from facts about the club.

**An owner wants out** when at least one of these is true:

- the club has lost money two seasons running (`career_club_finance`: income below costs);
- it is in debt above a quarter of a season's income;
- it has just been relegated.

How much he wants out, 0–1, comes from how deep and how long the losses are.

**A buyer wants in** when the club is worth more to him than it costs. Appeal, 0–1, comes from:

- how big its country's football is (the country's pull);
- its city: a capital or a city with more than one club, from `Domain/cities.tsv` and `Places`;
- the gap between its standing and its league's typical standing — an under-achiever in a rich
  league is the classic buy;
- its ground: demand against the ground, with item 2;
- the club's price: squad value plus debt, against the country's money.

A club whose *wants out × appeal* passes a threshold is sold. Each country sells at most one club per
division in a season. Without that limit, a whole league in debt would be bought up at once. The
number sold is not fixed; it comes from how many clubs pass the threshold. The world's seed breaks
ties only.

**What kind of owner arrives** also comes from the club:

| Owner | Who he buys | What he does, through existing values only |
|---|---|---|
| **The investor** | an appealing club in a rich country, not deep in debt | clears the debt and puts in 0.5–1.5 seasons' income now, then a backing of 10–25% of income each season for five seasons (paid like `OwnerMoney`, as television). The bank rises, so the board leans *Backed* by itself. |
| **The consortium** | a local club in trouble, with a strong local squad share | clears half the debt and adds nothing more. Running costs fall 10%, and the academy and facilities get the AI's ordinary spend even in debt. The board leans *Local* and *Develops*. |
| **The asset-stripper** | a distressed club with little appeal and valuable players | clears the debt by loading it onto the club as a loan, repaid weekly as operating cost over five seasons. The wage budget falls, because it is read from the balance. The board leans *Careful*, and the club sells. |

**None of these sets a board's character directly.** The money moves, and the character, which is
read from facts, follows. That is what keeps the character hidden and honest
(`Engine/CareerGame.BoardCharacter.cs`).

**At your club:**

- *The club has been sold* is an `alert`.
- The new board reads you as an appointing board does (`Engine/CareerGame.JobCase.cs`, the contest).
  Its confidence in you is set to what that reading gives, between 30 and 70. An investor who wanted a
  bigger name than you can mean the board's patience starts short. That is the existing patience,
  not a new sacking rule.
- The new owner's first letter is a popup over the inbox: what he has put in or taken out, and what
  he will ask next season, in the board's words.
- The current season's objectives stand. The next season's meeting is the new board's.
- A promise the old board made to you (`career_board_promise`) is kept by an investor or a
  consortium and broken by an asset-stripper. A broken promise works as it does today: +5
  confidence, no sacking for 90 days, and you may walk out free.

**News:** a world news line for each takeover. It is a *stop* message only when the club is in your
league.

### Factors it reads

`career_club_finance` (losses, debt), standing, the country's pull, city, the share of the squad from
the club's own country, squad value, and the division it moved to (`career_division_move`).

### Schema

Created on open; no version bump.

- `career_owner (club_id PRIMARY KEY, since TEXT, kind TEXT, name TEXT, backing INTEGER, backing_until INTEGER, loan_left INTEGER, loan_weekly INTEGER)`.
  The name is made up, as sponsors' names are: *a consortium of local businessmen*, *an American
  investment group*. Real names are never used.
- `career_takeover (season, club_id, kind, cleared INTEGER, put_in INTEGER)`: the history, for the club's
  page and the news.

### Files

- A new `Engine/CareerGame.Takeovers.cs`: `Takeovers(day)`, run in the season turn before
  `PlanFinances` (`Engine/CareerGame.SeasonTurn.cs:97`), so that the new money is in this summer's
  budgets.
- `Engine/Sim/ClubFinance.cs`: `TakeoverAppeal`, `WantsOut`, and `OwnerKind`, all pure.
- `Engine/CareerGame.Finances.cs`: `PlanFinances` adds `career_owner.backing` to `Tv` next to
  `Backing`, and the asset-stripper's loan to `operating`.
- `Engine/CareerGame.WorldNews.cs`: the news line. `Engine/CareerGame.Board*.cs` needs no change.

### UI

- The inbox alert and the new owner's letter: one popup, drawn as a mockup first.
- The club's page shows *Owner*, with since when and what kind, in words, in the honours popup's
  history (item 6).
- The Board screen's text reads the new owner in the board's wording. There is no owner panel.

### Calibration

- **How many:** the target is about 2–3% of top- and second-division clubs a season across the
  world. In England, 2–4 takeovers a season across the top two divisions, which is the recent real
  rate. Measure it over ten seasons of the real world file, by country.
- **Effect:** over the three seasons after a takeover, an investor's club should gain about 5–10
  points of standing on average. An asset-stripper's should lose about 5. A consortium's should hold.
- **Health of the world:** the number of clubs in debt after ten seasons should fall a little, not
  sharply, against a run without takeovers (economy.md's table is the baseline). Takeovers rescue
  some clubs and do not abolish debt.
- **No runaway:** after ten seasons, no league should have more than a third of its clubs
  investor-owned.

---

## 6. Other clubs' honours, records and transfers

### What is there now

- **Trophies** shows your own honours (`Engine/CareerGame.Trophies.cs:20`).
- **Club records** shows only the clubs you have managed (`UI/pages/trophies.ts:82-100,361`). The
  engine's `ClubRecords(club)` (`Engine/CareerGame.History.cs:255-262`) and `ClubResults` (`:41`) work
  for any club, because the world's matches are `fixture` rows (`CareerGame.WorldSeason.cs`).
- The data for every club's honours is there: `career_league_final`, `career_cup_won`,
  `career_cont_won`, and the real past from the competitions' `before` / `past_winners`
  (`Engine/CareerGame.RealPast.cs`).
- Every move is in `transfer` (`Schema:235-241`, indexed by player only). Loans are in `loan`, but
  are deleted when they end (`Engine/CareerGame.Loans.cs:260,276`).
- The club page (`UI/pages/team.ts`) has a hero, the squad, a player card, the manager and the
  matches.

### Design

There are two popups from the club page, for any club including your own.

**Honours and records**

- **Honours:** titles grouped by competition, with the seasons won — league, domestic cup, Super Cup,
  continental, world — and runners-up where kept. The real past comes first, marked as before the
  career.
- **Seasons:** one line per season since the career began: the league and place, promoted or
  relegated, the furthest round in the cup and in Europe, and the manager that season
  (`career_manager_spell`). Owners and takeovers appear here with item 5.
- **Records:** the same list as your club's (`Records`): biggest win and defeat, runs, top scorer,
  most appearances. The record crowd appears only where crowds are counted, which is your ground.

**Transfers**

- Window by window, newest first: in and out, with the fee, the player, where from or where to, and
  his level at the time (`transfer.level`). Loans are included once their history is kept (see the
  hand-over below).
- At the top: spent and received over each window and over the career, the record signing and
  the record sale, and the club's net spend.

### Factors it reads

Kept data only. Nothing new is worked out.

### Schema

- `CREATE INDEX transfer_from ON transfer (from_club_id, date)` and `transfer_to ON transfer (to_club_id, date)`.
  Without them, a club's page would read every move in the world. Created on open.
- **Loan history depends on the world-market plan.** If that plan keeps ended loans (a `loan` row
  marked ended rather than deleted), the transfers popup reads them. If not, loans are left out.
  This plan does not change `loan`.

### Files

- A new `Engine/CareerGame.ClubPast.cs`: `ClubHonours(clubId)`, `ClubSeasons(clubId)` and
  `ClubTransfers(clubId)`. They read what `Trophies` already joins for your club, keyed by club.
  `ClubRecords(clubId)` is reused as it is.
- `FootballLifeModing.Api`: three GET endpoints next to the team endpoint.
- `UI/pages/team.ts`: two buttons in the hero. `UI/pages/trophies.ts`: the records panel's club
  list can also open any club's popup.

### UI

From **a club's page**, in the hero: *Honours* (Y) and *Transfers* (X). Each opens a popup with LT/RT
between its parts: Honours · Seasons · Records, and By window · Totals. The popups use dense tables,
not cards. The same popups open from a club's crest anywhere a club page opens. A mockup comes first
(two artboards).

### Calibration

None for the numbers; they are counts. Check speed instead: a club of the real world file
after ten seasons should open its transfers in under 200 ms with the indexes. Check the honours
of five clubs by hand against the competitions' `past_winners`.

---

## 7. Club events on the calendar

### What is there now

The calendar (`UI/pages/calendar.ts:13-19`) shows key dates of five kinds: window, season, growth,
contract and cup. The calendar's stops come from message importance, not from dates
([the-calendar.md](the-calendar.md)). Club events — the board's sitting, the January review,
sponsor offers closing, academy intake — happen without being on it.

### Design

A sixth kind, **club**: dates the club already has, read from where they are kept. Nothing new
happens on these days; the calendar simply shows what is coming:

| Event | From |
|---|---|
| The board sits (from, until your first league match) | `career_meeting` |
| The halfway review (forecast: the first Monday after half the league is played) | the fixture list, as `BoardDemands` reckons it |
| The board checks its demands (the 1st) | `career_demand` — shown only while one is close to breaking |
| Sponsor offers close / a deal ends on 30 June | `career_sponsor_offer.closes`, `career_sponsor.until` |
| Friendlies to choose by | `career_friendlies` |
| The academy intake and the summer's academy and facility move | the intake day (`CareerGame.Intake.cs`) |
| A new stand opens / works payments (item 2) | `career_ground` |
| A promise falls due: money at the window's opening, time running out | `career_board_promise`, `JobPromises` |

Each date links to where it is handled: Board, Finances → Sponsors, Supporters. It uses the same link
rule as the inbox (`core/message-link.ts`).

**Board meetings beyond the season's meeting** are not added. The halfway review is the second
meeting in a season, and it is on the calendar now. A monthly meeting would be a new mechanic with
nothing to say (open question 6).

### Schema

None.

### Files

- A new `ClubDates(from, to)` in `Engine/CareerGame.BoardMeeting.cs` or a small
  `Engine/CareerGame.ClubDates.cs`: one list of (date, label, link).
- `UI/pages/calendar.ts`: the `club` kind in `KeyDate`, a colour from `career.scss`, and the dates
  listed in *Coming*.

### UI

On the calendar's month grid there is a dot for each club date, and the date's line in the *Coming*
panel. No new panel.

### Calibration

Not needed. Check that the halfway review's forecast lands on the day `BoardDemands` actually holds
it in a run of three seasons, or is corrected the Monday it moves.

---

## 8. The cash reward for beating board targets (a later hook)

There are no manager wages yet, so nothing is paid now and nothing is built now.

**Where it will hang:** an objective is judged at the write-up or the day a run ends
(`Engine/CareerGame.Objectives.cs:549`, `JudgeObjectives`; `:722`, `JudgeLateObjectives`). When wages
arrive, that judging records how far an objective was beaten (places above the target, the round
beyond it) in a `career_objective.beaten_by` column. The contracts plan's *bonus objective*
([manager-contracts.md](manager-contracts.md), marked *(with wages)*) turns that into money on your
side of the ledger.

**What this plan does not do:** it does not pay the club for your success. A club already earns more
by finishing higher (prize money, sponsors' reviews, item 1's windfall), and the board's confidence
already moves. A second club-side reward would count the same success twice.

---

## Open questions (the user's to decide)

1. **Where the money goes:** is a share to *wages* wanted at all? The board already moves money
   between budgets on request. The rule could be transfers-or-bank only, which is simpler.
2. **The ground:** should your club's ground stop growing on its own from the day you arrive, so
   that building is the only way up (recommended)? Or should it keep growing with the squad's value,
   with building on top? The first makes a promoted club's gate capped by its seats until it builds.
   That is realistic, but it cuts some gate that today's model gives a rising club.
3. **Sponsors walking out:** should a sponsor leaving pay its exit fee to you (recommended, as
   contracts usually say), or just leave?
4. **Takeovers at your club:** can an investor who wanted a bigger name sack you, through the
   existing patience starting short? Or should a takeover never put your job at risk in its first
   season?
5. **Board meetings:** is the halfway review on the calendar enough? Or do you want another sitting,
   for example in the January window with the money question?
6. **Facilities for the world's clubs:** keep them neutral (recommended, not stored)? Or store and
   move them for every club, so a rich club's training ground shows on its page? That costs a
   statement a summer and moves world growth slightly.

## Order of building

Each step stands alone and can ship on its own.

1. **The monthly crowd report** (item 4). Data that exists, an inbox card, no schema.
2. **Club events on the calendar** (item 7). Reads only.
3. **Other clubs' honours, records and transfers** (item 6). Two indexes, three reads, two popups,
   mockup first.
4. **Where the money goes** (item 1). Neutral by default; tests first, pinning that the defaults
   change nothing.
5. **Sponsor exit fees** (item 3). Two columns, and the walk-out rule
   measured over five seasons.
6. **Training ground and medical** (item 2a), then **the ground** (item 2b), after open question 2.
   Mockup first.
7. **Takeovers** (item 5). The biggest piece and the one most in need of a ten-season world run;
   last because it reads item 2's ground and item 6's club page.
8. **The reward hook** (item 8). Only with manager wages.

## Hand-over to the other plans

- **Squad and staff plan:** the medical facility multiplies the physio and fitness coach's effects
  in `Sim/Training.cs`. If that plan changes those formulas, the facility multiplier stays outside
  them, applied to their result.
- **World market plan:** the per-club transfers popup (item 6) reads ended loans if that plan keeps
  them. It needs nothing else.
- **News plan:** takeovers (item 5) give one news line each. A newspaper can lead with them.
