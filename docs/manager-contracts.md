# Your contract

Status: **steps 1–5 built without wages, 2026-12-15** (branch `manager-contracts`). Everything
marked *(with wages)* waits; see "As built" at the end for where the code differs from the design.

**No manager wages for now (decided 2026-12-15).** The contract is its length, its end and how it
ended; there is no wage. So everything priced in your wages waits with it: the wage itself, the
sacking pay-off and its patience, career earnings, haggling over the wage, compensation and release
clauses measured in wages, and the bonus. Those sections are kept below as the design for when
wages come in, each marked *(with wages)*. It extends the manager market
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

The world's other jobs are held by real people now (`career_manager`,
[managers.md](managers.md)): they are sacked, move up a step when a bigger job opens
(`MoveManagersUp`), and retire. **Your contract comes first.** Their jobs get contracts in step 5:
until then a world manager moves up without his club being paid, and a world club sacks without a
pay-off, exactly as today.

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

**Length.** One to four seasons, never a fixed number. The same reading decides a first contract
and every renewal; it starts at two seasons and each thing the board can see moves it:

| | |
|---|---|
| A patient board, or one building through its academy | **+1**: it plans in years |
| A thin bank against the wages | **−1**: it will not tie itself down |
| A hungry board after a trophy with you, or the objective met | **+1**; the same board after a failed season, **−1** |
| You are bigger than the club (your reputation 10+ above its standing) | **+1**: a long deal keeps others off |
| A long step up for you (the *experience* factor of `CareerGame.JobCase`) | **−1**: a first chance, not a promise |
| Seasons with you already, still on course | **+1** from the third |
| The club fighting to stay up, or the season's objective in doubt | **−1**: to the summer and then see |
| Taken over mid-season | the rest of this season counts as a season |

The board's character is read with `BoardCharacterToday` ([board.md](board.md)) and never named:
the offer says what the board means in its own words (*"The board wants you here while the
academy's players come through"*, *"The board will commit to you to the end of next season"*).

**Choosing it yourself.** Every offer, a first contract or a renewal, comes with the board's
length, and you can answer with your own: **one to five seasons**. A long one is security; a short
one leaves you free sooner. The board has a range it will sign, around its own reading:

| | how much longer it will go | how much shorter |
|---|---|---|
| As a rule | 1 season | 2 seasons |
| A thin bank, or a failed season | none | 2 seasons |
| It badly wants you (you are bigger than the club, or it is delighted) | 2 seasons | 1 season |
| You are bigger than the club and it fears losing you | 2 seasons | none: it will not let you go cheaply |

Inside the range it agrees, in its own words. Outside it, it names the nearest length it would
sign and why (*"The board will not go beyond two seasons with the bank as it is"*), and you take
that, take its first offer, or turn the contract down. It is one answer, not a haggle: asking again
for the same gets the same reply. The range is never shown, only what the board says.

A national job already works this way and needs nothing new: an association keeps its manager,
you included, from campaign to campaign, and decides the day after each qualifying campaign or
tournament is judged whether to keep him for the next (`RenewNationalManagers`,
`CareerGame.ManagerMoves.cs`). The contract card shows it in those words. A national job has no
wage row: an association's pay is not worth an invented number.

## What you are paid *(with wages)*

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

## Being sacked *(with wages)*

Without wages a sacking ends the contract and costs nobody anything, as today. With them:


A sacking now costs the club the rest of your contract. Two things follow from that.

**The board weighs the cost.** `BoardPatience` gains up to **+3** when the pay-off is a large share
of the club's balance (from a quarter of it upwards). A poor club with its manager on a long deal
waits longer than a rich one. Nothing is rolled; it is the same patience, made larger by money.
The board's character already moves the same patience by −2 to +2 (`PatienceLean`,
[board.md](board.md)). **Together the two add no more than +3**, so a careful, poor board is slow
to sack you but never unable to. `ClubPatience` for the world's clubs is unchanged until their
managers have contracts (step 5).

**You are paid off.** The pay-off is the wages left on the contract, as a **settlement**: half of
what is owed, paid at once, the way most real exits are agreed. Half is the same share as letting a
member of staff or a player go early (`Contracts.PayOff`), so the club's books treat all three alike. It goes into your earnings. A
national association pays nothing; its contracts are built to end with a campaign.

## The end of a contract

### Renewal

The board has a **stance** on your contract, not a monthly routine. From twelve months before it
runs out (eighteen for a delighted board, which moves early to keep a man), it reads your contract
on the 1st of each month, **silently**, and holds one of four stances:

- **Not yet**: nothing to say.
- **Offer**: a new contract, its length read from the table above on that day.
- **Wait for the summer**: unsure, so the season's verdict decides. On the day the season's
  objectives are judged ([objectives.md](objectives.md)) a waiting board moves to an offer or to
  letting it run, and says which.
- **Let it run**: confidence is low but not low enough to sack you. The contract ends on its day.

**You only hear when something changes.** A message comes when the stance moves (an offer made, an
offer withdrawn, a wait, a decision to let it run), when an offer gets better because the season
did (a trophy, the objective met early: a longer deal), and once if an offer is still unanswered
when the contract enters its last three months. Nothing else: no popup on the 1st of each month.

**It moves only on a real change.** Each stance has a margin around it, so a board does not flip
between offer and wait on a point of confidence. It takes a fall of ten points past the line, the
season's objective going from on course to lost (or the other way), a trophy, relegation becoming
certain, or the board's character turning at a new season.

**An offer stays open** until you answer it, the board withdraws it, or the contract's last day.
You take it, answer with a length of your own (above), or turn it down, from the message or the
contract card. Turning it down is letting the
contract run: you leave free on its last day.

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

## Bonuses *(with wages)*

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
- **A renewal offer** opens a small popup from its message or the contract card: the board's
  length, a length of your own (one to five, left and right on the pad), and take or turn down.
  A first contract's length is the first step of the terms popup, before the board's promises.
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

1. **The contract exists.** Its length read from the board and the situation, its end date, the
   contract card, an end by sacking, resignation or move, and **the board's stance** on renewing it
   (offer, wait, let it run), told to you only when it changes, with an offer you can take, answer
   with your own length (one to five seasons), or turn down. No wage, no pay-off. Asking for one yourself is step 2.
2. **Renewals you take part in**: asking for a new contract (the board conversation), the board
   waiting or letting it run down, and leaving free when it does.
3. **Terms** on an offer: length, wage and clauses as steps in the board's `JobTermsDialog`, before
   its promises. Mockup first.
4. **Getting you out**: permission, compensation, release clauses, approaches that check the new
   club's budget.
5. **Clauses, bonuses and the world's contracts**: relegation clause, the objective bonus, and
   contracts for the world's managers, so that moving one up pays his club and sacking one costs it.

Each step can be played on its own.

## Open questions

- **Earnings as a figure only**, or something to spend? This draft keeps them a record, like
  trophies. Spending them (a house, a coaching badge that widens your reach) would be a game of its
  own.
- **The world's managers' contracts** (step 5): the world now has its managers as people, so
  their contracts are no longer invented numbers on nobody. Whether a sacking at Batumi should cost
  Batumi what it would cost you is the question left; this design says yes, in step 5.
- **Coaching licences** (UEFA Pro and the rest) are what really stops a young manager walking into
  a top-flight job. They are left out here, because reach already does that job.

## What is not modelled

Agents. Image rights. Staff you bring with you: the club's backroom stays its own, as it does today.
A manager owing his club money for walking out. Gardening leave. A national manager's wage.


## As built (2026-12-15)

- **Code**: `Engine/CareerGame.Contract.cs` (your contract, the stance, asking, a job's terms,
  permission), world managers in `CareerGame.ManagerPeople.cs` (`contract_ends`, `ManagersSummer`).
  Table `career_manager_contract`; columns `contract_seasons`, `contract_said`, `relegation` on
  `career_job_offer` and `contract_ends` on `career_manager`, added on open with no version bump.
- **Seasons counted**: a first contract counts the season under way as one unless fewer than 90
  days of it are left; a renewal adds whole seasons to the current end.
- **Stance lines**: offer at confidence 55 and on course; wait 40–55; run below 40. Taken back below
  45; a wait turns to run below 30, to an offer at 60 and on course; run back to an offer at 65.
  At the season's verdict a waiting board offers if the target was met (confidence ≥ 40) or at 55
  if it was not, and otherwise lets it run. A delighted board (≥ 80) starts reading 18 months out.
- **What moves the stance** besides confidence (`ContractLean`, added to confidence for every read):
  trophies won since signing (+8 each, up to +12), promises to the board and its demands kept or
  broken (±, up to 10), the board's character turning between seasons (purse tighter −6, more
  patient +4, hungrier while off course −4), the crowd (±6 around 60), the last eight league
  matches' form (±6), and the season's other objectives as judged (±6). A trophy, a promise
  judged, a new season's character or relegation becoming certain makes the board read it that
  day (`ContractEvents`); a trophy or promotion opens talk up to 24 months out. Relegation
  (certain, or at the verdict) withdraws an offer and lets the contract run unless the board is
  very keen; promotion counts as a met season with +10. The board's messages give the strongest
  reason.
- **Turning an offer down** fixes the stance at "run" for the rest of that contract (−2 confidence).
  Signing is +2.
- **Asking yourself** is a button on the contract card (Jobs → Your career), not a row in the board
  talk. A no (more than 18 months left, confidence below 55, or off course) holds until the
  season's end.
- **Approaches come to you** (changed 2026-12-15): no permission step. You decide; your board
  can hold you to your contract when you take the job (`ReleaseRefused`), only on a knife-edge,
  with a third of the season played and the season not over:
  - a fight against the drop: in the drop places, or three points or fewer above them;
  - a race it wants (a hungry board, or a league ask at or above that line) for the title,
    promotion or a continental place, three points or fewer either side of the line.
  Never in the last six months, nor with a contract it is letting run out. The job terms popup
  shows the board's words and Sign is off; the offer is filed as "blocked".
- **Relegation clause**: put in by a careful board (≥ 0.5) whose league ask is "Stay up", on a first
  contract or a renewal. Asking for it out works when the board's goodwill is 2 or more. Relegation
  sets the end to the day it is confirmed, and you leave free the next day.
- **World managers**: two seasons, +1 at a club of standing 70+, +1 for a man 10 above the club,
  ±1 after a season two places either side of expectation; one to four. A contract runs to his own
  league's season end, 31 December in a calendar-year country and 30 June elsewhere, and is looked
  at in that club's season-end work (`ClubsSeasonEnd` → `WorldContractsDue`): let go at three
  places or more below expectation ("Contract not renewed" on his record), otherwise renewed. Old
  saves get a contract running from the man's spell start. His profile shows "Contract to".

## Open after building (2026-12-15)

Settled:

- **Asking again after turning an offer down** stays allowed.
- **World contracts follow each league's calendar** (31 December or 30 June).
- **World managers' profiles show the contract's end.**
- **Calendar-year order checked** (`CalendarContractOrderTests`): the board speaks in the last
  year, the season is written up on its last match day in November, and you leave free on
  1 January.
- **Old saves** keep the two seasons from the spell's start.

Still open:

- **The lean's sizes** (how much a trophy or the crowd weighs) are first guesses: to tune in play.
- **The contract card and popup**, and asking from the card rather than the board talk: you're
  checking them.
- **Not played through in the running app.**
