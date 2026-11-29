# Transfers → Search: filters, squad needs, fit and cost

Status: 2026-11-28. Code: `FootballLifeModing.Engine/CareerGame.TransferSearch.cs`; the "would join"
score is `Wishes.MoveScore` (`Sim/Wishes.cs`), the same rule an offer meets. Screens:
`career/app/pages/transfers.ts` (Search tab), `shared/search-filters.ts`, `shared/transfer-fit.ts`.
API: `POST /transfers/find`, `GET /transfers/options`, `GET /transfers/needs`, `GET /transfers/fit/{id}`,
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
| Money | fee up to; wage up to; *affordable now* — the fee his club would want inside your transfer budget, and his wage inside your wage room |
| Availability | anyone, listed, contract ending inside six months, free agents; would consider joining us; hide injured; hide league rivals |
| Where | confederation; countries (his club's, or his own for a free agent); league; nationality; his club against yours (stronger / similar / weaker, ±3 of strength) |
| Profile | stronger foot, height, a skill, a personality |
| Scouting | known well (70+), partly (20–69), not scouted; shortlist only |

**Fee** is the club's listing price for a listed man, the fee his contract leaves (`FeeValue`) for
anyone else, nothing for a free agent. **Wage** is what he is paid now — his contract, or what his
place in his squad pays (`Uncontracted`) — and for a free agent what a man of his standing in your
squad would be paid.

**Would join** is `Wishes.MoveScore` at the wage he is on: keen at 1 or more, open from 0, unlikely
below. It is the rule an offer meets, so a man the list calls unlikely is the man who turns you down.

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

Playing styles have no names in the data, so there is no style filter. Other clubs do not list men for
loan, so there is no loan-listed filter. Nationality limits on foreigners are not applied anywhere.
