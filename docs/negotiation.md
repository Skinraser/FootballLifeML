# Haggling

Status: 2026-12-22. Code: `FootballLifeModing.Engine/Sim/Haggling.cs`,
`FootballLifeModing.Engine/CareerGame.Bargaining.cs`, `CareerGame.Replies.cs`. Schema 39.
Screens: the negotiation dialog, from **Transfers**, **Squad** and a player's card.

## What this replaced

Every number the world named was its last word.

A club wanted 1.1× a player's value — 1.5× for one of its three best — and would take not one euro
less. A player wanted a wage and an offer a euro under it was refused out of hand, with an error
message. A club lending you a youngster wanted 60% of his wages covered and 59% was a flat no.

Nothing anywhere asked whether the other side actually **wanted** the deal. A club about to lose a
man on a free in June held out for exactly the price of one that had just turned down three bids.
A player who had been at the club eight years and was playing every week asked exactly what a
mercenary with a year left asked. There was one case where this already worked properly — a club
bidding for **your** player would improve its bid when you asked for more
([the ceiling in `TransferRules.Counter`](../FootballLifeModing.Engine/Sim/Economy.cs)) — and
everything pointing the other way was a wall.

## A demand is a position, not a number

```
Stance = what they ASK, the least they would TAKE, and how hard they HOLD between the two
```

Behind what somebody says out loud sits what they would actually sign for. How far apart those two
are is the whole model, and it comes from one thing: **how badly that side wants the deal done.**

```
floor   = asking × (1 − keenness × the most this kind of deal ever gives away)
resolve = 1 − keenness, nudged either way by the side's own temper
```

A club that must sell has a floor well under its asking price and comes down fast. A club that
would rather keep him has **no floor under its asking price at all** — `Firm` — and will say so
however often you ask. That case is the point of the exercise as much as the haggling is: some
deals are not negotiable, and a manager should find that out by being told no twice rather than by
reading a help page.

Every number runs the same way round — more is better for whoever holds the stance — so a transfer
fee, a weekly wage and a share of wages on a loan are the same problem, and `Haggling` never needs
to know which it is looking at.

## What they want today

Their price falls from the asking price towards the floor and never reaches it, giving up a share
of what is left each round:

```
want(round) = floor + (asking − floor) × (1 − 0.45 × (1 − resolve)) ^ round
```

So the first no costs them the most ground and the fourth barely any, which is how a real
negotiation runs out of road. Money reads to two significant figures, which can round a concession
straight back to the number they just named; when the arithmetic runs out of room they name their
real floor and have done with it.

| you offer | they say |
|---|---|
| at or over what they want today | **Agreed**, at your number, and it costs them nothing |
| under it, but not derisory | **Countered** — they name what they want, which may have come down |
| under 60% of what they would take | **Rejected** — their price again, and it costs them **two** goes |
| anything, once their patience is gone | **BrokenOff** |

A lowball is not the end of the world: a first bid that is too low is how a negotiation usually
opens rather than how one ends. It costs you twice the patience, and two of them in a row to a club
that did not want to sell will finish it.

```
patience = 6 − resolve × 3        (3 goes to 6)
```

A side that needs the deal will talk all day; one that does not want it loses interest quickly,
which is the other half of being firm.

## The clock

A negotiation knows how long it has. For a transfer or a loan that is the days left of the window;
for a contract it is the days left on his present one, because that is the thing that actually
presses a player.

It does **not** make everybody keener, which is the obvious reading and the wrong one. It makes
everybody **more of what they already were**:

```
keenness = keenness + (keenness − 0.45) × 2 × squeeze
squeeze  = 0.50 inside 3 days, 0.35 inside a week, 0.20 inside a fortnight, 0.08 inside a month
```

A club that wants rid of a man has days left to get money for him. A club that does **not** want to
sell has no time left to replace him — so the last week of a window is exactly when it stops
listening. Deadline day is both of those at once, which is why it looks like chaos.

Measured on the real world file, twenty-five clubs of the Ukrainian Premier League, early January
against 29 January:

| | came down after one push | patience | would not move at all |
|---|---|---|---|
| **a reason to sell** (his deal is up) | 16.4% → **17.8%** | 2.9 → **3.1** | 0/30 → 2/30 |
| **no reason to sell** | 11.8% → **6.5%** | 2.2 → **1.6** | 1/25 → **11/25** |

The two groups move in opposite directions. Near the deadline an ordinary player gets *harder* to
buy, and a distressed one gets easier — which is the right way round, and not what a single
"deadline makes clubs desperate" rule would have given.

The stance is worked out again on **every answer**, from the keenness and the roll settled when the
talk opened. So a club you rang in July and go back to on the last day of August is not the club
you rang, and going back cannot reroll how badly it wants to sell.

## Somebody else in for him

The thing that really moves a price in football is another club wanting the same man.

A rival is not invented out of nothing. It is drawn from the clubs that could **actually** take
him — his level against their eleven, and a transfer budget that covers the fee, the same question
asked of a bid out of the blue ([roadmap.md](roadmap.md) §5). A player nobody else could take has
no rival however the dice fall; a player half the continent could take usually has one. It is drawn
once, when the talk opens, so going back tomorrow cannot conjure one away or one into being.

What it does:

- **They harden.** Keenness is cut to **55%**: a club with another buyer in the room does not have
  to come down, and does not have all day. Measured live, contested targets ran out of patience in
  2–3 goes against 4–5 for uncontested ones, and stalled near their asking price instead of sliding
  towards a floor.
- **He can go, on the day they answer** (`RivalTakes`, 2026-12-22). Nothing is rolled. When your offer
  comes up for its answer the rival's is on the table beside it, and he goes to them when what they
  would pay (`TransferRules.Ceiling`) beats your fee and is a price his club would sell at, **and** he
  would rather go there (`Wishes.MoveScore`). He has really moved: a new club, a new contract, a row in
  `transfer`, and the message says why.
- **You can outbid them.** When your offer beats what they would pay, or he would rather come to you,
  they drop out for good, and his club is as keen again as it was before they came in.

**On a contract it only hardens him.** A man under contract cannot be signed from under you, so a
rival makes him hold his figure and nothing more; what it costs you is in June, not today.

## An offer is sent, and answered some days later

Since 2026-12-22 (`CareerGame.Replies.cs`, table `career_sent`; docs/transfer-deals-plan.md, 0b). An
offer waits, whole, until the day the other side answers, and is then put to them by the rules on this
page. You cannot send a second one about the same man meanwhile, but you can withdraw it.

| | answers after |
|---|---|
| A side that wants the deal (keenness 0.6 or more) | 1 day |
| An ordinary one | 2 |
| A firm one | 3 |
| The fee is over a quarter of the seller's own transfer budget | +1 |
| Another club is in for him | +2 |
| Three days or less of the window left | 1, whatever else |
| The window's last day | at once |
| The man himself, once his club has said yes; your own player on a new contract | 1 |

The answer is an alert, so it stops the calendar, and its card opens the talk where it stands. His
club's yes is ordinary news: the alert is his own answer a day later. A club that has said yes holds to
it for 21 days, so arguing on about his wage goes straight to him. **Nothing is held from your budget
while offers wait.** One you can no longer pay for on the day, or for a man who has moved, falls through
and says so. Leaving the club takes its offers with you.

## What comes with a fee

A fee can carry terms (`DealTerms`, `Engine/Sim/DealTerms.cs`): the seasons it is paid over (up to
four), money that follows only if something happens (matches, goals, a trophy), and a share of the
**profit** for the seller when he is sold on. His club turns the whole package into one figure and the
haggling above weighs that, unchanged. The Terms step of the offer shows what it counts each at:

| | Counted at |
|---|---|
| **Paid over seasons** | each later part loses 5% a season, up to 20% for a club short of money |
| **Appearances** | the matches a man of his standing plays for you over his contract, against the number to reach |
| **Goals** | the same matches, times what he has scored a match in his last two seasons |
| **A trophy** | where your strength stands in your league, never under 2% a season |
| **A share of the profit** | what he could be worth at 25 over the fee, less for the years until then; nothing for a man who will not be sold for more |

Nothing is ever counted at more than 90%, add-ons together never at more than half the fee, and a
club in need of money counts promises for as little as half. A release clause is met only by money
paid on the day.

A club selling a man of 23 or under who could be worth more, and whose price you are close to, answers
with the share that would close the gap (10 to 30%) instead of only a higher price.

On a **bid for your player** you can ask for a share and choose how they pay (`CounterOffer`). They
weigh your price with the share in it, against the same ceiling as before. A bid worth more than half
of what the club has left to spend comes in two parts.

**Paying** (`CareerGame.DealClauses`, `career_deal_clause`, looked at once a day). Only what is due the
day he moves leaves the transfer budget; later parts go on 1 July, off the new season's budget. An
add-on is paid the day he gets there and lapses when he leaves or the contract he signed runs out. A
share is paid out of whatever the club that owes it sells him for, to anyone. Each payment of yours is a
line in the inbox, and **Finances → Owed on transfers** lists what is still to come. Only deals of yours
have terms: the world's clubs still pay each other one fee.

## A clause paid

A clause binds both ways. On a Monday of a window, a club that would start your man, needs his line or
would clearly gain, and would go as high as his clause (`TransferRules.Ceiling`) with the money for it and
his wages, pays it (`PayClauses`). You are told and cannot say no. He answers the next day by the usual rules
(`Goes`: the size of the club, the wage, what home is to him) and may stay; that club then leaves him alone
until the next window. The world's clubs pay each other's clauses too, when the clause is no more than the
price they would be asked.

## Several clubs for one of yours

`CareerGame.Bidding.cs`. Up to three clubs can bid for the same man. A second one comes when it knows
he is available: he is listed, you have leaked a bid for him, or bigger clubs are circling him.

- **Telling them.** Each club is told the best bid, and all of them answer two days later. A club
  goes over it or stops, by its own ceiling and what it has to spend; the best bidder never bids
  against itself. You tell them again for another round, ask one club for more, or accept.
- **He has a say.** He is not sold to a club he will not join, though its bid still counts against
  the others.
- **Leaking.** With one club bidding, you can tell the papers. Three days later you hear what came
  of it: up to two clubs that need a man like him and can pay bid; the bidder raises if it had more
  to spend and withdraws if it was at its limit; a loyal man is hurt and an ambitious one tempted;
  and a favourite costs you some of the supporters' goodwill. The papers ask you about it. Once per
  man in a window. None of it is a roll, so the assistant's read before you press it is what happens
  unless something changes in those three days.

## Terms for the summer

In the last six months of a man's contract you can agree terms with him without asking his club
(`CareerGame.PreContracts`). There is no fee and no step about one: only his contract, haggled as
always, and he answers the next day. It works on any day, window or not, because nothing moves until
his contract ends; then he joins you with a new one. The rule is the same for every country. Buying
him from his club now stays possible beside it, until he says yes. A yes is final.

It is done to you too. On a Monday a man of yours in his last six months agrees with a bigger club when
it has a place for him, can pay what he would ask there, and he wants to go. He was never a surprise:
bigger clubs were named to you at least two weeks before, or he told you he would not sign again. Not
while he has an offer of yours to answer. You get an alert, he won't sign with you any more, and the
squad list says he is leaving. Until his contract ends you can still sell him in a window, for what a
man with months left is worth, to the club he is going to or to one he likes better.

What is agreed is a row of `transfer_agreed` with the kind `free`; `JoinAgreed` carries it out on the
day contracts run out, before the men who go to a club that wanted them (`JoinSuitors`).

## An insulting offer

A fee under **half** of what his club would actually take ends the talks the first time, when the club
did not want to sell. On wages it is under **70%** of what he earns now, or of the least he would take
if that is lower. A side that does want the deal only counts it as a low offer. Then the 21 days below
run as after any other end.

## Walking away

When they have had enough, the talks are over and **they will not discuss him again for 21 days** —
at any price, including the full asking price. Come back after that and they remember: a side that
has walked away once starts the next conversation at **70% of the keenness** it had the first time.
Its floor is higher and it gives up less ground each round. You can walk away yourself, and it
counts the same against you.

Every talk about a player ends when he moves, is released or his contract runs out.

## Who is keen, and why

None of this is a dice roll dressed up. Each side's keenness is read off things you could have
found out for yourself, and the reason is quoted back at you in words — *"he has a year left, and
after that he leaves on a free"* — so a price you cannot move is a price you can at least
understand.

### A club selling you a player

| | |
|---|---|
| **His contract is up this summer** | **+0.40.** Money now or nothing in June. The single biggest thing that makes any club sell. |
| A year left | +0.25 |
| One of their three best | **−0.30**, and usually firm |
| Not in their side at all | +0.20 |
| He is 32 or over | +0.20; 30 or over +0.10; 21 or under −0.12 |
| The club is losing money | +0.20 |
| He is unhappy there | +0.15 — and they know it |
| They are down to the bare squad | **keenness 0**: they are not selling at any price |

A fee has a lot of air in it, so a club will go as far as **40% under** what it asked.

### A player, on his wages

He is a person, not a price: `Personality` (docs/dressing-room.md) decides most of it, and it costs
nothing to have, because it is a pure function of the career's seed and his id.

| | |
|---|---|
| **Loyalty** | Worth up to ±0.25 on a renewal, half that on a move. A loyal man takes less to stay. |
| **Ambition** | Up to ∓0.15. An ambitious one will not take less than he asked. |
| His morale | +0.20 when he is happy, **−0.30** when he is not. An unhappy man is not cheap. |
| His deal has run down and nobody has come in | +0.20 |
| He has no club at all | +0.30 — he wants to be playing |
| He is 34 or over | +0.20; 32 or over +0.10; 20 or under +0.12 |

**The role and the clause** (`Sim/ContractAsk.cs`, `CareerGame.ContractExtras`) change the figure he asks
before anybody argues about it.

- **Role.** Better than the place his level gives him, he asks about 6% less a step (12% at most); worse,
  about 8% more a step (25% at most). An ambitious man minds both more. A better role is a promise: at the
  first half-way point or season's end at least 90 days on, his last 15 matches are held against the
  minutes that role expects, and being well short breaks your word to him (docs/dressing-room.md).
- **Release clause.** Worth something only to an ambitious man better than your side: up to 18% less, the
  lower the clause is against his value, and nothing at three times it. To anybody else it changes nothing.

The talk itself is kept in his plain wage, so changing either does not start it again.

A wage has far less air in it than a fee — a player who has named a figure has usually worked it
out with somebody whose job it is to work it out — so the most he comes down is **18%**.

### A club lending you a youngster

Most clubs want their kids playing somewhere, so a loan is easier to argue than a transfer: the
base is 0.45 against a transfer's 0.30, and the share will move by as much as **45%**.

| | |
|---|---|
| He is 19 or under | +0.25 — they want him getting a game |
| Ten levels below their first eleven | +0.20 |
| Close to their side | −0.15 — they want his wages covered |
| He is not happy sitting there | +0.10 |

### A club asking **you** for one of yours

This one is not a mood at all, it is arithmetic: how much of his wages their **wage budget** has
room for, against what they opened with. A club with nothing spare opened with everything it had,
and no amount of asking invents money it does not have. The talk is held in what *you* keep paying,
because that is the number they want high, and then everything runs the usual way round.

## What you see

The dialog shows **what they want today**, whether it has come down since they opened, how many
more goes they will give you, and why they are keen or why they are not. What they would actually
settle for is never sent to the screen, and neither is their resolve. A negotiation that showed you
its own next concession would not be one — which is why the row keeps the figure they last named
out loud, separately from the figure they would name if you pushed again.

The three things you can do are the three things anybody can do: meet them, push, or walk.

## Where it bites

| | |
|---|---|
| **Buying a player** | `Offer` — the selling club first, then the man himself on wages. A release clause is not a negotiation: it is a number his club agreed to in writing, and meeting it ends the argument before it starts. |
| **A new contract** | `Talk` (and `Renew`, which throws instead of answering, for callers that want the old shape). |
| **Borrowing** | `Borrow` — the share of his wages. Whether he would get a game is still **his** answer and is settled before any money is discussed. |
| **A club asking for one of yours** | `CounterLoanRequest` — ask them to cover more than they offered. |
| **A bid for your player** | unchanged: `CounterOffer` already worked this way, bounded by what the buyer would pay rather than by patience. With several clubs in, see above. |

## What is not modelled

A player who wants a cut of the fee. Terms other than the money: minutes played, a loan
fee, an option or obligation to buy argued over rather than named, bonuses in his contract, image rights. A side coming
back to *you* a week later with a better offer, rather than waiting to be asked.
And the whole of the world's own transfers, where clubs still settle with each other in one
step: the haggling is between you and them, not between them and each other.
