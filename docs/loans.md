# Loans

Status: 2026-11-09. Code: `FootballLifeModing.Engine/CareerGame.Loans.cs`,
`FootballLifeModing.Engine/CareerGame.LoanRequests.cs`. Schema 37.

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
| **Let a club have him** | A club short in his position comes and asks, says what share of his wages it will pay, and waits a week for your answer. |
| **Say he can go out** | Marks a player as available, which is what turns one request a season into a steady trickle. |

Agreeing a loan — in either direction, and recalling one — needs an open transfer window; saying a
player can go out does not, since it only says what you would do when one opens. Your squad may
never fall below 18 by lending someone out, whoever asked: a club that cannot field a side loses
twenty-nil, and those results decide promotion and relegation.

Loans are shown on **Transfers → Loans**, in two lists: out and in. A player in or out on loan
also carries a line on the squad screen saying so.

## Clubs asking you

Every loan used to start with you. You could go and borrow somebody, or go and find a club to take
one of yours, but **nobody ever came and asked** — so a promising eighteen-year-old sat in the
reserves until you remembered he was there and went looking for a club yourself.

Now, on a Monday of a window, a club may come in for one of your young players:

- **Only for a man who is not in your side** — under 23, and at least four levels below your first
  eleven. A club asking for your best player would be asking for a transfer, not a loan.
- **It offers the most of his wages it can carry**, trying 100%, 80%, 60%, 40% and 25% in turn and
  stopping at the first a club of the right shape can afford. That is the best answer you could
  have got by going and asking yourself.
- **It arrives as something to answer**, with an alert, and waits **seven days**. Ignore it and the
  club takes somebody else and tells you so.

**Saying a player can go out** (`career_loanable`) is what makes it happen often rather than once
a season: a request comes on 50% of a window's Mondays for a player you have offered, against 18%
for the squad at large. He comes off that list when he goes out, is sold, or you say you are
keeping him.

Both are on **Transfers → Loans**, above the two lists of loans themselves.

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

## Arguing about it

A loan is a conversation now, not a threshold ([negotiation.md](negotiation.md)).

**Borrowing**: the share a club wants covered is what it opens with, not a floor. Offer less and
it says what it wants, and that number comes down as you push — a long way for a club that wants
its nineteen-year-old getting a game, hardly at all for one that counts on him. Whether he would
get a game with you is still **his** answer and is settled before any money is discussed.

**A club asking for one of yours**: it has named a share before you said a word, so the first
push has to move it. How far it can go is not a mood but arithmetic — what its **wage budget**
actually has room for. Hull City, with €1.4m spare, went 40% → 48% → 53% → 59% and then looked
elsewhere; VV Noordwijk, with €120 spare, said it would not improve on 40% and meant it.

Either side walking away costs 21 days of silence.

## What is not modelled yet

Loans that end in January, minimum-minutes clauses, loan fees, an option or obligation to buy
argued over rather than named, and the borrower being barred from playing him against his owner.
They are in [roadmap.md](roadmap.md).
