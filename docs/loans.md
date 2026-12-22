# Loans

Status: 2026-12-17. Code: `FootballLifeModing.Engine/CareerGame.Loans.cs`,
`FootballLifeModing.Engine/CareerGame.LoanRequests.cs`, `CareerGame.LoanOptions.cs`, `CareerGame.Agreed.cs`.
Plan: [world-market-plan.md](world-market-plan.md), items 1, 3, 7 and 13.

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
| **Borrow a player** | You send the request and the answer comes some days later (docs/negotiation.md). His club answers first, then he does. A club will not lend a man who is in its side or one it has no cover for. It lends for its own reasons, as the world's clubs do: a young man outside its side to play; an older one only when its plan has no place for him or it needs the money — there is no age limit, so a man of 28 a club wants off its bill can be had. It wants a share of his wages covered: for a boy, the more the better he is; for a man it wants off its bill, most of it (80%). Then he answers: he goes out on loan **to play**, so he turns down a club where he would not get a game. |
| **Send one of yours out** | A club of the world that is short of players, has nobody better in his position and can pay its share of his wages takes him. If nobody will, you are told so rather than left guessing. |
| **Recall him** | While a window is open, one of your players comes back early. |
| **Let a club have him** | A club short in his position comes and asks, says what share of his wages it will pay, and waits a week for your answer. |
| **Say he can go out** | Marks a player as available, which is what turns one request a season into a steady trickle. |

A loan can be **agreed on any day**, in either direction. Out of a window it is written down with
everything settled (`transfer_agreed`) and he moves on the day the next window opens, running to the
end of the season that follows; he plays on for his club until then. Recalling one still needs an
open window. A man who moved in the window that is open stays where he went until the next one, for
a loan as for a transfer. Your squad may
never fall below 18 by lending someone out, whoever asked: a club that cannot field a side loses
twenty-nil, and those results decide promotion and relegation.

Loans are shown on **Transfers → Loans**, in two lists: out and in. A player in or out on loan
also carries a line on the squad screen saying so.

## Clubs asking you

Every loan used to start with you. You could go and borrow somebody, or go and find a club to take
one of yours, but **nobody ever came and asked** — so a promising eighteen-year-old sat in the
reserves until you remembered he was there and went looking for a club yourself.

Now, on a Monday of a window, a club short in his position comes in for one of your young players
who is not getting a game (fewer than five starts over the season) or one you have offered. There is
no roll: if a club wants him, it asks, once a window.

- **Only for a man who is not in your side** — under 23, and at least four levels below your first
  eleven. A club asking for your best player would be asking for a transfer, not a loan.
- **It offers the most of his wages it can carry**, trying 100%, 80%, 60%, 40% and 25% in turn and
  stopping at the first a club of the right shape can afford. That is the best answer you could
  have got by going and asking yourself.
- **It arrives as something to answer**, with an alert, and waits **seven days**. Ignore it and the
  club takes somebody else and tells you so.

**Saying a player can go out** (`career_loanable`) puts him in front of clubs even when he has been
playing. He comes off that list when he goes out, is sold, or you say you are keeping him.

Both are on **Transfers → Loans**, above the two lists of loans themselves.

## Wages

A loan splits a wage. `wage_share` is the percentage the borrowing club pays; the owner pays the
rest and keeps paying it all season. Both clubs' wage bills move when the loan is agreed, when it
ends, and again when the summer works every club's money out from scratch
([economy.md](economy.md)).

## The rest of the world

Clubs everywhere lend as well as buy (`CareerGame.WorldLoans`, docs/world-market-plan.md item 3). A
day of a window ends with one pass over every country that traded that day, your league's clubs
included:

- **Who a club lends**, each for a reason (`Sim/LoanTerms.cs`), never one of the men it starts, one
  it cannot spare from his line, or one that would take it below its floor:
  - a young man (23 or under) its plan has no place for, or one well below its side who is not
    getting a game (fewer than five starts): out **to play**;
  - an older man its plan has no place for: out **to be off its bill**;
  - any man it has listed to cover money it is short of: out **to raise money**.
- **Who borrows**: a club with something still on its window plan after the day's buying (a line
  short, too few keepers, a starter going, one playing poorly, too few senior men), room on its
  first team, and room in its wage budget. It borrows as many as it has reasons.
- **Who takes him**: the club he fits best — where he would start or be first cover, the line it is
  short of first, the side nearest his level, at home before abroad (the less so the bigger the
  club) and in his own confederation before another. Nobody is sent to a side he is far above.
- **The terms**, by the reason: the borrower pays a share of his wages (for a boy by how good he is,
  80% for a man lent to be off the bill); a fee for a man worth having (8% of his worth if he starts,
  4% if he is cover), none for a boy lent to play, paid on the day through the books with no
  transfer row; an option to buy when the lender has no place for him and he would start; an
  obligation when the lender needs the money. A club of the world takes up its option when he
  starts for it, the fee is no more than he is worth, and he will sign.

## When a loan ends
## When a loan ends

Every loan runs to 30 June, and they all end there, before anything counts a squad for the new
season: the player goes back to the club that owns him. A loan with an **obligation** to buy
becomes a transfer at its option fee instead.

**An option to buy** is argued over as part of the loan (talk kind `loanoption`, the owner's opening
price what he is worth plus a little for what he may become). A month before the loan ends you are
asked (`OptionsDue`): take it up, and he agrees his contract with you then — the fee must fit your
transfer budget and his wage your wage budget, and if he will not come he goes back; let it go, or
say nothing, and he goes back. A club of the world takes its option when the fee fits its budget, is
no more than he is worth, and he would start for it.

Every loan that ends is kept (`loan_past`: who, where, when, and how it ended — returned, recalled,
option or obligation), so the Transfer Centre still counts it in the window it began and a man's
moves list it.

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

Loans that end in January, minimum-minutes clauses, a fee on the loans you agree yourself, an
obligation agreed because the borrower cannot pay the fee until the next window, and the borrower
being barred from playing him against his owner.
They are in [roadmap.md](roadmap.md).
