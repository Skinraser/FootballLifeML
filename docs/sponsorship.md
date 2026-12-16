# Who pays to be here

Status: 2026-11-12 (three slots, offers at the start of a season or a career, a monthly review). Code: `FootballLifeModing.Engine/Sim/Sponsorship.cs`,
`FootballLifeModing.Engine/CareerGame.Sponsors.cs`. Schema 30. Screen: **Club → Finances**.
Part of the club's money ([economy.md](economy.md)).

## What this replaced

A club's commercial income was one number: 22% of what its squad was worth, paid in twelfths and
never thought about again. A club that went up two divisions earned more only because its players
got better, and nothing about it was ever a decision.

It is the sum of **three signed deals** now — the shirt sponsor, the kit supplier and the sleeve
sponsor: three at most at any time, all of them on the kit, so on the shirts the players wear and,
once that is built, on the boards round the pitch. Each runs for a few seasons and then falls in, and what the next one is worth depends on how big a name
the club has become since the last one. The money comes out at much the same place, so the economy
it feeds is unchanged; it just arrives as three deals somebody argued over.

Until 2026-11-12 there was a fourth, the stadium naming rights. Its 20% went to the other three,
so a club's commercial money did not change. An older save is moved over once, the first time it
is opened: its stadium deals and offers go, and the other deals are rescaled to their new share
(`MoveToThreeSponsorSlots`).

## What a slot is worth

```
slot value = squad value × 22% × the slot's share × appeal
```

| slot | share of the money |
|---|---|
| Shirt sponsor | 55% |
| Kit supplier | 30% |
| Sleeve sponsor | 15% |

**Appeal** is the part the request was about: what a sponsor pays turns on how big a *name* the
club is, not only on what its players are worth. A club of no standing with an expensive squad is
a worse advertisement than a famous one that has fallen on hard times.

```
appeal = (0.76 + 0.006 × standing) × (1.15 if it is in Europe)
```

`standing` is the same 0–100 the manager market reads — a club's best eleven laid on the world's
scale ([reputation.md](reputation.md)) — so **going up a division is worth money off the pitch as
well as on it**, and so is a European campaign, which is seen by people who have never heard of
the league. Measured across the real world file, that comes out at about €114m a season for a
Premier League club, €11m in the Championship, €1.5m in the German third division and €0.4m in
Moldova's top flight.

## Three shapes, which is the decision

Every empty slot draws three proposals, each from a different company, each with its own number
on it (±12%), and each in a different shape:

| | guaranteed | on results | a division down | a division up | monthly review | years |
|---|---|---|---|---|---|---|
| **The safe one** | the whole rate | — | the same rate | the same rate | **none** | 4 |
| **The gamble** | 75% | up to **+80%** | **45–60%** | **130–150%** | **both ways**, 1.8–3.2% a place | 3 |
| **The short one** | 95% | — | 70–85% | 110–125% | **upward only**, 1–2% a place | 1 |

The three run from *nothing about this can change* to *everything about this moves with you*. That
is the decision: what you give up for knowing where you stand.

The gamble pays out on what the season did: **everything** for the title, **60%** for a place in
Europe, **30%** for the right half of the table, nothing below that. So it beats the safe deal for
a club that wins things and costs a quarter of the slot for one that does not — which is the point
of putting it on the table.

## The monthly review

A division clause only knows which league you are in. It says nothing about a club that goes from
fifteenth to fifth — not promoted, nothing won, but a considerably bigger name in May than it was
in August. The **review** is the term that does.

A deal with a review in it is looked at **on the 1st of every month** against **where the club
stands in the table that day**, measured from the place it finished the season before the deal was
signed — or, for a club with no season behind it in the career, from where its squad ranks, which
is the place the board expects it to finish. Before the season has a match in it — and for every other club in the world, whose deals
are worked out once a year on 30 June — it is read against where the club last finished:

```
places  = the place it was measured from − where it finished
factor  = 1 + places × (so much a place), clamped to 0.6 … 1.8
```

So a deal measured against 15th, reviewed at 2.5% a place, pays **+25%** in a month that starts
with the club 5th and **−25%** in one that starts with it 25th — if it is the sort of deal that can fall. A **one-way review** never
takes money away, which is what a sponsor offers a club it wants to stay with; **no review at all**
is what the safe deal's headline rate is buying you.

What a sponsor offers depends on the club again: one on the way up is offered more a place,
because the company wants the upside of being on the shirt when it arrives.

The review and the division clause are **different questions and are kept apart**: one is which
league you are in, the other is how you did in it. A deal can carry either, both or neither, and
what it is actually worth is the rate through both in turn:

```
worth = annual × division factor × review factor
```

Neither is written into the deal when it fires. Both are read off where the club is and where it
stands, so a club that falls away and comes back is paid what it was promised rather than what it
was cut to.

The reading taken on the 1st is kept (`meta.sponsor_review`), not taken live, so what Club → Finances
says a deal is worth is exactly what it pays that month.

**After the season** the deals are looked at once more, against where the club **finished**, and
that is what they pay from 1 July until the new season's first monthly reading. You are told what
each one now pays for the season ahead against what it was signed at (*"You finished 6th of 20…
Emberline €47m a year for the shirt sponsor (+20% on what was signed)"*). Changing clubs starts the
reading again from the new club's last finish. When the review moves your deals you are told which
ones and by how much: *"You are 5th of 20 on the 1st of the month. The deals with a review in them
have moved: … The rest pay what they always paid."*

## The division clause

A sponsor is buying an audience, and a club that goes down takes a smaller one with it. So most
deals say in writing what happens: the rate falls by so much a division and rises by so much if
the club goes the other way, up to two divisions either side, which is as deep as anybody writes
them. **The safe deal has no clause at all** — that is what you are paying for by taking a smaller
headline number — and the gamble, which is already betting on the club, has the hardest one.

What a sponsor asks for depends on the club: a side near the bottom of the world's scale looks
more likely to go down, so it is offered a harder cut and a bigger rise, while a strong club is
offered gentler terms both ways. Hull City, the weakest side in the Premier League, is offered
53–57% of the rate a division down against a comfortable club's 60%.

**It is read off the division the club is in now, not written into the deal when it moves.** That
matters: a club that goes down and comes straight back up is paid what it was promised rather than
what it was cut to. `career_sponsor` keeps the rate as signed and the division it was signed in,
and `Sponsorship.Payable` works out what is actually due:

```
payable = annual × (down% / 100) ^ divisions dropped
        = annual × (up%   / 100) ^ divisions climbed
```

A move is not something you find out from a smaller commercial line: the clause is quoted back to
you in the inbox the day the division changes — *"Vela Airways now pay €3.5m for the shirt, against
€6.6m before"* — and the Finances screen shows what each deal says on the page beside what it
is actually paying.

## Who is asked, and who just signs

**Your club is asked, at the start.** A deal that runs out is torn up on 30 June with the season it
was paying for. The three proposals for the empty slot arrive on **1 July, the first day of the new
season**, because a sponsor signs up for the season coming rather than the one being written up.
They wait on the Finances screen until **the 1st of next month**, and the slot pays nothing
until one is signed.

**An empty slot is offered again every month.** The board never signs for you. If a slot is still
empty on the 1st, last month's offers go — those companies have taken their money elsewhere — and
three new ones make theirs, priced from the club as it is now. That goes on every month until you
sign one. Offers still open when a season ends go with it, and the new season's companies make
theirs on 1 July.

**Every other club in the world signs for itself**, the moment a slot falls empty, in one statement
over twelve thousand clubs. Its board does not simply take the most money: a big club backs itself
and takes the gamble, a small one takes the money it is sure of, and some take the short deal to be
back at the table a year bigger. Choosing by expected value alone made every club in the world sign
the same safe deal and the other two shapes might as well not have existed.

**A new career starts by choosing.** What the club had signed before you came is torn up, and three
proposals for each of the three slots are on your desk on day one. Taking over another club
mid-career is different: you inherit its deals, which fall in on their own schedule.

## The sponsors

There is no sponsor data for twelve thousand clubs and there never will be, so the names are made
up — and deliberately made up rather than borrowed. A database of real clubs carrying real
companies' names in invented deals is not something to ship. There are ten trades (airlines,
insurers, brewers, banks…) with a handful of invented names each, drawn by the career's own dice so
a club's sponsor never moves between one reading and the next. A kit supplier is always a
sportswear company; the rest can be anybody.

## Where the money goes

The guaranteed money is `career_club.commercial_income`, exactly as before, paid in twelfths with
the television money — so everything downstream (the ledger, next season's budgets, what a European
night is worth) is untouched. Signing a deal moves it the same day. The bonuses are paid as a lump
when the league tables are written up, into the same commercial line.

## Exit fees

Every deal has a price for leaving it early, both ways (`Sponsorship.ExitPc`): 40% of the guaranteed
money still to come for a safe deal, 25% for a gamble, nothing for a one-year deal — plus up to ten
points where the club's standing has grown since it signed (`career_sponsor.signed_standing`).

- **You** can buy a deal out from Finances → Sponsors (A on a deal): the popup sets what it pays,
  what leaving costs and what a slot like it is offered today side by side, with the assistant's
  read. The fee is booked against the commercial line; the slot gets three offers on the next 1st.
- **A sponsor** walks out on 30 June when what the deal still has to pay is more than 1.5 × the slot's
  worth today plus the fee (`Sponsorship.Walks`) — a fall of two divisions or a collapse in standing,
  never an ordinary bad season. It pays the fee to the club. All clubs; only yours is told.

## What is not modelled

Reviews tied to anything but the
league table (a cup run, a European campaign, how many shirts were sold), a club refusing a trade
it does not want its name beside (a betting company, say), rival clubs competing for the same
sponsor, asking a sponsor to re-open a deal before it runs out, and anything at all about what a
sponsor gets for its money.
