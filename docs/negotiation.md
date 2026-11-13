# Haggling

Status: 2026-11-10. Code: `FootballLifeModing.Engine/Sim/Haggling.cs`,
`FootballLifeModing.Engine/CareerGame.Bargaining.cs`. Schema 39.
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
- **He can go.** Each time you push, a **16%** chance the rival simply signs him and the talks are
  over — *"Alavés have signed him from Shakhtar Donetsk for €2.9m while you were still talking
  about the fee."* He has really moved: a new club, a new contract, a row in `transfer`. Across 51
  contested negotiations on the real world file, **9 ended with somebody else signing him**.

That last part is what makes pushing a decision rather than a free optimisation. Before it, going
back one more time cost nothing but the other side's patience.

**On a contract it only hardens him.** A man under contract cannot be signed from under you, so a
rival makes him hold his figure and nothing more; what it costs you is in June, not today.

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
| **A bid for your player** | unchanged: `CounterOffer` already worked this way, bounded by what the buyer would pay rather than by patience. |

## What is not modelled

Agents, and a player who wants a cut of the fee. Terms other than the money: minutes played, a loan
fee, an option or obligation to buy argued over rather than named, bonuses, image rights. A rival
you can **outbid** — it signs him or it does not, and paying more does not see it off. A side coming
back to *you* a week later with a better offer, rather than waiting to be asked. A bidding war for
one of **your** players, where two clubs in for him should be worth money to you and currently is
not. And the whole of the world's own transfers, where clubs still settle with each other in one
step: the haggling is between you and them, not between them and each other.
