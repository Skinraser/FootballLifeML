# Your contract

Status: **design draft, 2026-12-10.** Nothing here is built. It extends the manager market
([manager-market.md](manager-market.md)): today a job is a spell (`career_job`: club, started,
ended, why) and nothing else. You are paid nothing, owe nothing, a sacking costs the club nothing,
and leaving a club you are doing well at is free for whoever wants you.

## What this changes

In real football a manager's contract decides most of how he moves:

- a club that wants a manager in work has to **buy him out**, so it usually waits for one who is free;
- a board thinking of a sacking is also thinking of the **pay-off**;
- a manager whose contract runs down without a new one **leaves in the summer**, with no sacking
  and no walking out;
- a manager who is doing well is offered a **new deal**, and one who has outgrown his club asks for one.

None of this needs other managers to exist. Every rule below is about you and the club you are at,
or the club that wants you. The somebody unnamed who fills the world's other jobs stays exactly as
he is.

The rule of the rest of the career holds here too: nothing is rolled.
Every answer comes from the club's situation, its board's mood and its money, and the reason is
put to you in words.

## The contract

One row per contract, `career_manager_contract`, tied to the spell it was signed in. A renewal
writes a new row and closes the old one, so the history of your deals is kept.

| | |
|---|---|
| `job_id` | the spell (`career_job.id`) |
| `signed`, `expires` | always ends on the last day of a season: the club's own, so 30 June or 31 December |
| `wage` | per week, like everybody else's in the career |
| `release` | a buy-out fee in euros, or null for none |
| `relegation` | `null`, `ends` (the contract ends if the club goes down) or `halved` |
| `bonus` | a lump sum for meeting the board's main objective of the season ([objectives.md](objectives.md)) |
| `ended`, `why` | `expired`, `renewed`, `sacked`, `resigned`, `bought out`, `relegation` |

**Length.** Offered as one, two or three seasons:

- a club's first offer is **two seasons**;
- **three** for a manager whose case clears its bar by a wide margin, which is what a club does
  to keep a man it got cheaply;
- **one** for a long step up (a job more than 15 above the biggest you have held, the same
  *experience* factor as in `CareerGame.JobCase`), or a club in a relegation fight looking for
  someone to get it to the summer.

A national job runs **to the end of the next finals tournament** the country is in the running
for, which is how associations do it. The association's verdict on that campaign decides whether a
new contract is offered ([manager-market.md](manager-market.md), "A country's board").

## What you are paid

The club pays you, the way it pays its staff ([training-and-staff.md](training-and-staff.md), "What
staff are paid"): from the average wage of its best-paid eighteen players, rising more slowly than
theirs, then moved by how big you are against how big the club is.

```
wage = 8.5 × (first team's average weekly wage)^0.81 × standing factor
standing factor = 0.7 … 2.0, from your reputation against the club's standing
```

These numbers are a first fit to check before building. The curve is fitted so that a manager of
middling standing earns about what the players average at a Premier League club (around €80k a
week), about twice the average in League One (€4–5k against €2.3k), and a little more than the
players at a semi-professional club. A manager bigger than his club earns up to twice that, and a
young man given a chance at a big club takes less.

Your wage goes on the club's **wage bill and running costs**, like the staff, but **not** on the
players' wage budget: hiring a manager does not take room from the squad. You have no money of your
own to spend. What you have earned is a figure on the **Manager** screen: career earnings, and the
best deal you have signed. It is a record, like trophies.

## Signing: the terms are a conversation

Today an offer is yes or no. With contracts, saying yes opens the **terms**. It is the same haggle
as a player's wage ([negotiation.md](negotiation.md)), with the club holding the stance and you
pushing.

**How keen the club is**, which sets how far it comes down and how many times you can push:

| | |
|---|---|
| It approached you | +0.20: it chose you |
| Your case clears its bar by a lot | up to +0.25 |
| The job closes within a week | +0.15 |
| You applied and only just cleared the bar | −0.15 |
| You are out of work | the club knows you want a job: **your** side is weaker. It opens lower, not tighter |
| The club is losing money | −0.10 on the wage. It will give you length instead |

What can be argued over, one step at a time in the terms popup (below, "What you see"):

1. **Length.** Ask for a season more or a season less. A longer deal is security for you and a
   risk for the club, so it costs you wage: about 5% a season.
2. **Wage.** The haggle itself. It moves less than a player's (about 12% at most), because a club
   names its manager's wage after somebody has worked it out.
3. **Release clause.** Off by default. Asking for one is asking to be cheap to leave, so a club
   that is keen sets it at about two years of your wages; one that is not sets it at four, or
   refuses.
4. **Relegation clause.** Only a club whose league objective is **Stay up** puts one in, and it
   does so itself. A careful board (`BoardCharacter.Careful` ≥ 0.5, [board.md](board.md)) makes the
   contract **end** on relegation; any other board **halves** the wage instead. You can push to have
   the clause taken out, which costs you wage.

Walking away from terms is turning the job down, with the usual 21 days before that club will talk
to you again.

## Leaving for another club while you are in a job

This is the biggest change. A club that wants you while you are employed has to get you out of
your contract:

- **With a release clause**, it pays the fee. Your club cannot stop it.
- **Without one**, it asks your club for **permission to speak to you**. Your board answers from its
  confidence in you:
  - **Unhappy** (below the warning mark): yes, and it asks for little, about the rest of this
    season's wages.
  - **Satisfied:** yes, for **compensation** of the wages left on your contract, more if there is
    more than a season left.
  - **Delighted, mid-season, with something to play for** (in a title race or a cup final):
    **no**. A board does not let its manager go in April.

  Compensation is paid from the new club's **transfer budget**. A club that cannot pay it **does not
  approach you**. That is the factor that stops small clubs calling a manager who is doing well,
  which today they do as freely as they call a man out of work.
- **Applying** for a job while you are in one still works. If the club wants you, the same question
  of permission and compensation is asked before the offer reaches you.

Messages say it the way it happened: *"Heidenheim have asked Dinamo Batumi for permission to speak
to you. Your board has agreed, for €1.2m."*, or *"…your board has refused while the title race is
on."*

Leaving this way costs you no reputation. It is how managers move up.

## Being sacked

A sacking now costs the club the rest of your contract. Two things follow from that.

**The board weighs the cost.** `BoardPatience` gains up to **+3** when the pay-off is a large share
of the club's balance (from a quarter of it upwards). A poor club with its manager on a long deal
waits longer than a rich one. Nothing is rolled; it is the same patience, made larger by money.
The board's character already moves the same patience by −2 to +2 (`PatienceLean`,
[board.md](board.md)). **Together the two add no more than +3**, so a careful, poor board is slow
to sack you but never unable to. `ClubPatience` for the world's clubs is unchanged, because their
unnamed managers have no contracts (see the open questions).

**You are paid off.** The pay-off is the wages left on the contract, as a **settlement**: half of
what is owed, paid at once, the way most real exits are agreed. It goes into your earnings. A
national association pays nothing; its contracts are built to end with a campaign.

## The end of a contract

### Renewal

From **twelve months before** it runs out, the board looks at your contract each month, as it
looks at a player's:

- **It offers a new deal** when its confidence is at least *satisfied* and the season's main
  objective is on course. The offer is two seasons, at a wage read from the club's wages and your
  reputation **today**. A manager who has grown since he signed is offered more without having to ask.
- **It waits** when it is unsure. The board says so in words (*"The board will talk about your
  future in the summer"*), and the offer comes or does not with the season's verdict.
- **It lets the contract run down** when confidence is low but not low enough to sack you. You are
  told in the spring, as clubs do.

You can also **ask** for a new contract: a conversation with the board ([conversations.md](conversations.md)), answered from the same factors. Asking too early (more than 18 months
left), or from a weak position, is turned down and remembered for a season.

### Running out

On the last day of the season, a contract nobody renewed ends with `why = expired`. You are free,
the club goes on the market, and it costs you **no reputation**. That is the difference from a
sacking or a walk-out, and it is the most common way real managers leave.

While a contract is in its last six months and you are not renewing, a club can approach you
**without compensation**, as with a player.

### Relegation

A contract with a relegation clause ends, or halves the wage, on the day the club's relegation is
certain. An ended one leaves you free with no reputation cost beyond what the relegated season
already costs ([reputation.md](reputation.md)).

## Resigning

Resigning gives up whatever is left of the contract: nobody pays you anything. The reputation cost
stays as it is today. There is no fee for you to pay. In real life a manager who walks out can owe
his club, but you have no money for the career to take, and the lost wages are the price.

## Bonuses

One bonus per season, for the board's **main** objective ([objectives.md](objectives.md)): the
title, promotion, survival, a European place. It is paid on the day the objective is judged and
added to your earnings. The club offers it as a share of a season's wages: a quarter for a
realistic objective, half for a stretch. It can be raised in the terms like anything else, at the
cost of wage.

## What you see

- **Jobs → your career** gets a **contract card**: club, the day it ends, wage, release clause,
  relegation clause, the bonus and what it is for, and the board's stance on renewal in words.
- **An offer** opens the terms in **one popup**, not new screens: the board plan's
  `JobTermsDialog` (`shared/board-dialogs.ts`, opened from `pages/jobs/common.ts` `answer()` after
  *Take the job*) grows the contract steps in front of its promises. Length, wage and the clauses
  come first, then the board's promises (`JobTerms` / `AskJobPromise`, `CareerGame.JobPromises.cs`),
  then signing. One thing in focus at a time. The negotiation shows what the club wants **today**
  and how many more pushes it will take, and never its floor ([negotiation.md](negotiation.md),
  "What you see").
- **Messages:** a permission request and your board's answer, a renewal offered or declined, a
  contract with six months left, a pay-off.
- **Manager screen:** career earnings and the deals signed, one line each.

The contract steps in the popup need a **mockup first**, before any code, as the other gamepad
screens had.

**Pricing terms writes the club's books.** A club in a league the career does not keep books for
yet reads as having no money, and its board then reads as very careful. So pricing an offer first
calls `EnsureBooksFor(club, competition, day)`, as `JobTerms` does. Because that writes, terms are
priced from a write endpoint, never from a read.

## Old saves

A career opened with no contract gets one for its current spell: signed on the day the spell began,
running to the end of the season two seasons after that (or, if that has passed, to the end of
next season), at the wage the formula gives today, with no clauses.

## Shared with the board plan

The board's own plan (board character, objectives, the season-start meeting, promises) is a
separate piece of work, and the two meet in five places:

- **This plan owns the contract**: wage, length, clauses, pay-off, renewals, permission and
  compensation, and the terms screens.
- **The board plan owns the objectives and the promises** shown before you sign. They are extra
  one-decision screens in **this** terms flow, after the clauses and before signing, not a flow of
  their own.
- **The bonus is for the league objective**, which the board plan always marks as a must. How heavy
  an objective is (must / should / would like) is a different thing from the bonus's size here
  (a quarter of a season's wages for a realistic one, half for a stretch).
- **Asking for a new contract and asking for money are one conversation**, with the same rules.
- **The board's hidden character shapes the offer.** A careful board offers shorter deals and dearer
  release clauses, and a club fighting relegation adds the relegation clause. It also adds to the
  same `BoardPatience` as the pay-off, with one cap for both (+3, set in "Being sacked").
  Board character is kept per club and season in `career_board` (`BoardCharacterOf(club, season)`),
  written for your own club only. Terms for a job elsewhere read that club's board with
  `BoardCharacterToday(c, club, day)` (board-character branch), which stores nothing. The character
  kept when you join is read the same way on the day the league objective is first written, so it is
  the offer-day one unless the club's money, squad or academy changed in between.

## Order of building

1. **The contract exists**, with its wage paid on the club's bill, shown on the contract card,
   ending on expiry, and the pay-off on a sacking (board patience included).
2. **Renewals**: the board's monthly look, its offer, asking for one, running down.
3. **Terms** on an offer: the haggle over length and wage. Mockup first.
4. **Getting you out**: permission, compensation, release clauses, approaches that check the new
   club's budget.
5. **Clauses and bonuses**: relegation clause, the objective bonus, the national cycle.

Each step can be played on its own, and step 1 already changes something real: a sacking costs money.

## Open questions

- **Earnings as a figure only**, or something to spend? This draft keeps them a record, like
  trophies. Spending them (a house, a coaching badge that widens your reach) would be a game of its
  own.
- **A club's own unnamed manager.** Should the world's clubs pay notional pay-offs too, so a
  sacking costs Batumi as much as it would cost you? It would make the world's money more honest,
  but it adds an invented number to every vacancy.
- **Coaching licences** (UEFA Pro and the rest) are what really stops a young manager walking into
  a top-flight job. They are left out here, because reach already does that job.

## What is not modelled

Agents. Image rights. Staff you bring with you: the club's backroom stays its own, as it does today.
A manager owing his club money for walking out. Gardening leave. Contracts of the world's unnamed
managers.
