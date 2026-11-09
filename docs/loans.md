# Loans

Status: 2026-11-04. Code: `FootballLifeModing.Engine/CareerGame.Loans.cs`. Schema 24.

A loan moves `player.club_id` to the club he will play for, exactly as a transfer does. So squads,
line-ups, fixtures, growth, the match engine, the tables and the stats need to know nothing about
loans at all: a loaned player simply turns out for his new club. What the `loan` row adds is the
four things a transfer does not say — **who still owns him**, **when he goes back**, **what share
of his wages each club pays**, and **what he may be bought for at the end**.

His contract stays with the club that owns him, because he is still their player. That is why
`ContractOf` and `ContractsAt` look for the owner rather than the club he is turning out for.

## What you can do

| | |
|---|---|
| **Borrow a player** | His club answers first, then he does. A club will not lend a man who is in its side, one it has no cover for, or one who is over 23 — a loan is for a young man's football. It also wants a share of his wages covered, the more the better he is. Then he answers: he goes out on loan **to play**, so he turns down a club where he would not get a game. |
| **Send one of yours out** | A club of the world that is short of players, has nobody better in his position and can pay its share of his wages takes him. If nobody will, you are told so rather than left guessing. |
| **Recall him** | While a window is open, one of your players comes back early. |

All three need an open transfer window, and your squad may never fall below 18 by lending
someone out — a club that cannot field a side loses twenty-nil, and those results decide
promotion and relegation.

Loans are shown on **Transfers → Loans**, in two lists: out and in. A player in or out on loan
also carries a line on the squad screen saying so.

## Wages

A loan splits a wage. `wage_share` is the percentage the borrowing club pays; the owner pays the
rest and keeps paying it all season. Both clubs' wage bills move when the loan is agreed, when it
ends, and again when the summer works every club's money out from scratch
([economy.md](economy.md)).

## The rest of the world

Clubs everywhere lend as well as buy. On each day of a window that a country trades
(`CareerGame.WorldMarket.TradeIn`), a club with a youngster who is well below its first eleven
sends him to a club of the same country that is short of players and has nobody better in his
position. It runs off the squads the market has already read, so a country's loans cost no
queries of their own beyond the deals made.

A club takes one player on loan at a time, which keeps the world's loans spread about rather than
pooled at a few clubs.

## When a loan ends

Every loan runs to 30 June, and they all end there, before anything counts a squad for the new
season: the player goes back to the club that owns him. A loan with an **obligation** to buy
becomes a transfer at its option fee instead. Obligations are in the model and the AI does not
agree to them yet; see [roadmap.md](roadmap.md).

## What is not modelled yet

Loan offers you negotiate rather than one-shot answers, a club asking *you* for one of your
players, loans that end in January, minimum-minutes clauses, loan fees, and the borrower being
barred from playing him against his owner. They are in [roadmap.md](roadmap.md).
