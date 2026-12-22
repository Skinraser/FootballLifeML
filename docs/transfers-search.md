# Transfers → Search: filters, squad needs, fit and cost

Status: 2026-12-22. Code: `FootballLifeModing.Engine/CareerGame.TransferSearch.cs`; the "would join"
score is `Wishes.MoveScore` (`Sim/Wishes.cs`), the same rule an offer meets. Screens:
`career/app/pages/transfers.ts` (Search tab), `shared/search-filters.ts`, `shared/transfer-fit.ts`.
API: `POST /transfers/find`, `GET /transfers/options`, `GET /transfers/clubs/{league}`, `GET /transfers/needs`, `GET /transfers/fit/{id}`,
`GET|POST /transfers/saved`, `DELETE /transfers/saved/{id}`. Saved searches live in
`career_saved_search` (a career table, made on every open). Tests: `TransferSearchTests`.

## What you see, and what is a fact

The search reads the world **as you see it** (docs/scouting.md): the level is what your scouts reckon,
potential appears only once a man is watched enough (`Scouting.EnoughForPotential`), and so does a
personality. Everything else is something anyone could find out and is filtered on as it stands:
where he plays, his contract and wage, whether his club has listed him, his foot, height and skills.

## The filters

| Section | Filters |
|---|---|
| Name | part of a name; saved searches (the same name again replaces one) |
| Position | any of the positions picked on the pitch; *natural* (his own, or one he plays as well — an A) or *can play there* (a B) |
| Age and ability | age from–to; level at least (as reckoned); potential at least (top of the range your staff give; a man they cannot judge yet is left out) |
| Money | fee up to; wage up to; *affordable now* — the fee his club would want inside your transfer budget, and his wage inside your wage room; worth from–to, as your scouts read him |
| Availability | anyone, listed, up for loan, contract ending inside six months, free agents; would consider joining us; hide injured; hide league rivals |
| Where | confederation; countries (his club's, or his own for a free agent); league; one club, picked from its league (your scouts' view of its whole squad); nationality; his club against yours (stronger / similar / weaker, ±3 of strength) |
| Profile | stronger foot, height, a skill, a personality |
| Scouting | known well (70+), partly (20–69), not scouted; shortlist only |

**Fee** is the club's listing price for a listed man, the fee his contract leaves (`FeeValue`) for
anyone else, nothing for a free agent. **Wage** is what he is paid now — his contract, or what his
place in his squad pays (`Uncontracted`) — and for a free agent what a man of his standing in your
squad would be paid.

**Would join** is `Wishes.MoveScore` at the wage he is on: keen at 1 or more, open from 0, unlikely
below. It is the rule an offer meets, so a man the list calls unlikely is the man who turns you down.

## Up for loan

The men their clubs would lend (`LoanMen`): a reason to lend by the rule the world's clubs trade loans
on (`LoanTerms.Why`: a young man well below the side and not playing, a man the club's plan has no
place for, a club short of money), and none of the reasons his club would give for keeping him (`Lends`):
what is left to argue is the share of his wages. A man on loan, with a move agreed or signed in the open window is left
out, and so are the men of your own lower sides.

On this list a row shows the share of his wages his club opens at instead of a fee, *affordable* is that
share inside your wage room, the fee filter is not applied, and *would join* is the one thing he asks of
a loan: two better men of yours in his position and he says no. **Loan him** is the first button beside
the list.

## Sorting

Best fit for us (default), level, potential, value, wage, age, contract ends. *Best fit* is the gap to
the best man you have in his position, plus keen (+2) or unlikely (−10), −10 when you cannot afford
him, −1.5 a year past 29, and a little for the room a young man has to grow. A page is 100 men; the
search reads the strongest 5,000 that pass the SQL filters before it applies the ones that depend on
what you know, and says so when it hit that limit.

## Where your squad is short

Read off the side you put out (`LineupOf`), worst first, five at most: a position the formation needs
more natural players for than you have, one with nobody behind the starters, a starter whose contract
ends inside six months, a starter of 32 or more, and a starter four or more below the eleven's
average. Clicking one searches that position for men who would come and whom you can afford.

## Fit and cost (beside the card)

The man he would be measured against is the weakest you play in his position, or in another he plays
as well as his own; with neither in your formation it says so. Six ability groups compare them (his as
your scouts read them). Then the fee his club would want, the wage he would ask (`Terms`), how much of
the budget the fee is, whether the wage fits, whether he would come and, once known, his personality.

## Not modelled

Playing styles have no names in the data, so there is no style filter. Nationality limits on foreigners are not applied anywhere.

## The screens (made for the pad)

Transfers is a run of screens rather than one crowded one (docs/mockups/transfers-gamepad.html,
`FootballLifeModing.Ui/career/app/pages/transfers/`). Each asks one thing; A goes a step deeper, B
comes back a step (keeping the row you were on), X is the step's main action, Y its second, and the
budget and wage room stand in the bar over all of them.

| Route | Screen | Buttons |
|---|---|---|
| `/transfers` | Home: Search, Shortlist, Bids, Selling, Loans tiles; the squad's gaps on the Search tile | A open |
| `/transfers/search` | Where to start: a gap (fills the filters), a saved search, free agents, listed, expiring, or build your own; each with its count | A start · Y name |
| `/transfers/refine` | The filters as seven rows; A opens one group beside them; numbers are steppers (◀ ▶) | X see the players · Y save |
| `/transfers/results` | Seven columns and a preview of where he would play for you | A profile · X shortlist · Y filters · LT/RT page |
| `/transfers/player/:id` | The player on his own screen, four tabs: For us, Abilities, Cost and contract, Scouting | X offer · Y shortlist · LT/RT tabs |
| `/transfers/offer/:id` | The offer one figure at a time: fee, wage, seasons, send; their answer sends you back to the step it is about. `?kind=loan` is one step, the wage share | A next · B back a step |
| `/transfers/bids` | One bid at a time, soonest deadline first, three answers | LT/RT next bid |
| `/transfers/selling` | Your squad by line; A names a price on a stepper | X take off |
| `/transfers/loans` | Asking / Out / In lanes; letting a player go starts from the squad | — |

The old links still land: `/transfers?player=12` opens his profile, `/transfers?tab=offers` the bids.

## The fee is the club's, the value is yours

A row's **Fee** is what his club would ask (`AskingFor`): his *true* value for the time left on his
deal, a tenth on top or half again for one of its three best, or its listing price when it has listed
him. The profile, an offer and the list all use this one rule, so they never disagree; the Affordable
and Fee-up-to filters and the "Fee, lowest first" sort read it too. A row's **value** is your scouts'
read (`ValueAsRead`), priced off the middle of their range: for a man nobody has watched it can be
several times out (an 81 read as 80–88 priced at €90m against the €38m his club asks), which is why
the list no longer shows it. It stays on the profile as "Worth, as you see him".
