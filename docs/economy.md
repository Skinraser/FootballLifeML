# Club finances

Status: 2026-11-09. Code: `FootballLifeModing.Engine/Sim/ClubFinance.cs`,
`FootballLifeModing.Engine/CareerGame.Finances.cs`. Schema 29.

Before this, money was a placeholder (`Sim/Economy.cs`): a club's balance, transfer budget and
wage budget were seeded once from what its squad was worth and then only ever went **up**
(`max(transfer_budget, excluded.transfer_budget)`). Nothing a club did on the pitch changed what
it could spend, and only the clubs of your own league even paid wages. Over twenty seasons the
world's money was therefore frozen: nobody rose, nobody fell, and the one thing that should drive
a club's rise or fall — what it earns — did not exist.

Now every club in the world earns money from football, pays for itself every week, and gets next
season's budgets from what it earned this one.

## What a club earns

There is no attendance, sponsorship or television data for twelve thousand clubs, and there never
will be. So income is worked out from the two things the database does know: **what the squad is
worth** (`Economy.Value` over its players) and **which league it plays in** — the league's level
in its country's pyramid, and how strong that country is.

A country's pull is the average squad value of the clubs in its top division. England's is
hundreds of millions, Moldova's a few million, and that one number separates a television deal
worth €100m from one worth €100k.

| Stream | Worked out as | Paid |
|---|---|---|
| **Gate** | 6/28ths of what the squad *trades* on — not a share of what it is worth, see below | per home match, as it is played |
| **Broadcast** | from the country's pull and the league's level | monthly, a twelfth at a time |
| **Commercial** (sponsors, merchandise, the owner) | the sum of the club's four signed sponsorship deals, which come to 22/28ths of what the squad trades on, and more for a big name ([sponsorship.md](sponsorship.md)) | monthly, a twelfth at a time; bonuses as a lump when the tables are written up |
| **Prize money** | the league's pool, shared by final position | when the league settles |
| **European prize money** | where the competition's file has a `prizes` block (UEFA's three cups and Super Cup): its published sums — a fee per round reached, wins and draws in the league phase, a share by final place and by standing, knock-out money, the title; elsewhere a share of what the competition's own entrants earn, per match, to both clubs | a round's fee when it is drawn, a result's when it is played, a place's when the stage is over |
| **Transfer fees** | what the club is paid | on the day |

Broadcast money falls away fast down a pyramid, because that is what really happens, but not at
the same rate everywhere: a league's structure file can name its share of the top division's deal
(`tv_of_top`), and a top division can pay parachutes to the clubs it relegates (`parachute`). A
league that names nothing takes `1 / level³`: an eighth at the second level. See
"The 2026-12-13 broadcasting split" below.

**What a squad trades on** is `ClubFinance.Trading`: `18.5 × squad value ^ 0.77`, and above a
squad of €250m it is multiplied again by `(squad value ÷ €250m) ^ 0.6` (see "The 2026-11-10
income refit" below). It is deliberately
not a share of what the squad is worth, because a club's commercial size grows much more slowly
than its players' value does — a Premier League squad is worth three hundred times a National
League one and takes about a hundred times as much at the gate and from its sponsors. A flat share
got the top roughly right and then left a sixth-tier club earning a few thousand euros a season
against a wage bill of a million.

**The stadium and the ticket** are derived, not modelled the other way round: the capacity comes
from the squad's worth, and the price per head is whatever makes the season's gate come out at the
figure above. So a match shows a believable crowd and a believable take, and the two agree.

## What a club pays

| Cost | How much | Paid |
|---|---|---|
| **Wages** | the club's weekly bill | every Monday |
| **Running costs** (travelling, matchday staff) | 35% of the wage bill | every Monday |
| **Operating costs** (the ground, the academy, the offices, the fees still being written off) | 5–20% of a season's income, by how big the club is | every Monday |
| **Transfer fees** | what it agreed | on the day |

The wage bill is worked out for every club in the world on 30 June and kept on the club's row, so
paying the world's wages is one statement a week rather than twelve thousand. A transfer adjusts
both clubs' bills as it happens; the drift that leaves is corrected each summer.

## Next season's budgets

On 30 June every club's budgets are set from what it is expected to earn:

```
wage budget (a week)  = the smaller of
                          (income × 62% + savings × 10% − debt × 25%) ÷ 52
                          (income − operating costs + savings × 10% − debt × 25%) ÷ 1.35 ÷ 52
                        never below zero (as a career begins, never below the contracts it starts with)
transfer budget       = max(squad value × 5%, expected income × 15% + min(balance × 40%, income × 50%))
                        − any debt (never below zero)
```

A club in the red pays its debt before it buys: what it owes comes off the transfer budget. The
squad-value floor used to apply whatever the balance, so a Dynamo Kyiv €22m overdrawn was still
handed €6.7m to spend. Selling a player still adds half his fee to the budget, so a club in debt
can sell to buy.

A club the career has only just reached opens with about **half a season's wages** in the bank.
That used to be a share of what its squad was worth, which stopped meaning anything once squad
values down the pyramid became realistic: a reserve is measured against what a club pays out every
week, not against what its players would fetch.

There is no floor under the wage budget any more (see the 2026-11-19 rework below). A club whose
bill is over its budget signs nobody and offers its men no more than they earn, so the ones who
want more leave when their deals end, and the club lists men it cannot afford.

The second line is the break-even line: every euro of wages brings 35 cents of running costs with
it, and the operating costs are paid whatever the bill, so 62% of income in wages plus its running
costs is already 84%, and a club with an operating share near the top of its range paid out more
than it earned at its full budget, every season, until the bank was empty. Held to the second
line, a club spending its whole budget covers every cost from what it earns and draws on its
savings no faster than the tenth a season it is allowed. It only bites above about €75m of
turnover; below that the 62% share is the smaller.

A club that is relegated earns less next season, because its league's level is lower; one that is
promoted earns more. That is the whole point: a club's fortunes now follow its results. So a club
that has just gone up or down (`career_division_move` for the season just gone) is budgeted, and
counted in its new league's pay scale, on what its new league is reckoned to pay it (with the
sponsors it has signed) rather than on last season's takings, which were another league's. Before
this, a club relegated from the Bundesliga carried its top-flight operating costs (~€365k a week on
€97m of turnover) and a €1.5m-a-week wage budget through a season of second-division income.

## The 2026-11-19 rework: a league pays what it can, a club spends what it earns

Two seasons of ten countries playing (the big five, the Netherlands, Portugal, Argentina,
Australia, Romania) found a third of the world's clubs in debt, almost all of them in second
divisions and small countries, and the number growing every season. Four causes, fixed where they
start:

- **A club without contracts was costed at every man's full going rate.** Only your own league's
  players get contracts as a career begins; every other club's bill was each player's whole wage,
  reserves and all, about half as much again as contracts for their places would pay. Now a man
  without a contract is costed as a contract for his place in the squad would pay him (`Uncontracted`).
- **A wage came from a player's ability alone.** A 70 cost the same in Romania's second division as
  in Germany's. Each league now has a pay scale (`CareerGame.Pay`, `career_pay_scale`): what its
  clubs earned last season (as a career begins, what they are reckoned to earn) against what their
  men would cost at the world's going rate. A league that can pay the going rate within half its
  income pays it in full; one that cannot pays less, however little. Every wage a club agrees —
  a first contract, a renewal, a signing, what a man asks to come — is at its league's scale.
- **There was a least wage.** €120 a week put thirty part-timers in an Australian state league on a
  full-time wage. There is no floor on a player's wage now; staff keep theirs.
- **The wage budget was never under the bill.** It was at least the bill and a sixth again, so a club
  losing money could go on adding wages for ever. It now comes from what the club earns and has
  saved, less a quarter of any debt a season (`ClubFinance.WageBudget`), and nothing else.

And two things were missing from what a club earns:

- **Television was split equally inside a league:** Lecce were paid what Inter were, Mainz what
  Bayern were. Half of a league's pool is now shared equally and half by how big the club is, its
  squad's worth under a square root (`ClubFinance.TvShare`): a giant takes about twice what the
  smallest club does. The league's pool is unchanged, and merit money is paid on its average.
- **National cups paid nothing.** Each round won pays half the next; the final pays 3% of a
  top-division club's season of television (`ClubFinance.CupPrize`), and a tie the world plays with
  no fixture pays the home gate (`CareerGame.CupMoney`).

The same ten countries over three seasons, after all of it:

| | after one season | two | three |
|---|---|---|---|
| clubs in debt, the whole world | 188 | 101 | 68 |
| before the rework | 1,618 | 2,333 | — |

Every playing country's typical club spends 73–89% of its income in all; the Premier League's is
just over 100%, because its clubs now spend from their savings. The giants still bank more than
they use — Real Madrid and PSG end three seasons with €840–880m — because the market seldom finds
a man good enough to improve them; that is the market's problem, not the budget's.

The countries a test run does not play earn no gate and no prize money, so their books in such a
run are not real; a career plays all of them.

## The 2026-11-09 rebalance: what a club earns and pays

Measured over a full season of the real world file, the model was handing out money it never took
back. Three things were wrong, and the first was a plain bug.

**European money reached one club in the world: yours.** It was paid on `fixture` rows, and the
only European nights that become fixtures are the career's own — so every other club in the world
played in Europe for nothing. It was also a share of *your own* income, 4% of it per match, so a
sixteen-match run paid more than the whole television deal. Crystal Palace finished 2026/27 with
€225m of broadcast money against €110m for every other club in the Premier League.

It is the **competition** that pays now, not the club that earns: a share of what the clubs
entered in that competition take between them, the same cheque to both sides of every tie, and
the world's clubs are paid out of `career_cont_match` as yours are out of `fixture`. That is what
makes a European run a fortune to a small club and a useful season to a big one, which is how the
money really falls.

**A European run pays by round and result (2026-11-27).** The flat fee paid a Conference League
qualifier in July what it paid the final, a loss what it paid a win, and nothing for the title — a
Georgian club took €480k a night in the qualifiers, where UEFA pays €175k a round. A competition
can now carry its organiser's own figures (`prizes` in its file, `CareerGame.ContinentalPrizes`);
UEFA's come from its distribution circular for 2026/27:

| | Champions League | Europa League | Conference League |
|---|---|---|---|
| Each qualifying round played | €175k | €175k | €175k |
| Knocked out | play-offs €4.29m | — | Q1 €150k, Q2 €350k, Q3 €550k, play-offs €750k |
| League phase | €18.62m | €4.31m | €3.17m |
| Win / draw | €2.1m / €700k | €450k / €150k | €400k / €133k |
| Final place (shares from the bottom) | €275k a share | €75k | €28k |
| 1st–8th / 9th–16th on top | €2m / €1m | €600k / €300k | €400k / €200k |
| Standing share (value pillar) | €1.281m a share | €297k | €86k |
| Knockout play-offs / last 16 / QF / SF / final | €1m / €11m / €12.5m / €15m / €18.5m | €300k / €1.75m / €2.5m / €4.2m / €7m | €200k / €800k / €1.3m / €2.5m / €4m |
| Winning it | €6.5m | €6m | €3m |

The Super Cup pays each club €4m and the winner €1m more. The value pillar ranks a league
phase's 36 clubs on the average of their country's place (UEFA's market ranking stands in for the
country's TV market) and their own strength (the career keeps no club coefficient), and the last
gets one share, the first thirty-six. Left out: the €260k for a domestic champion that does not
reach a league phase, and the round fees UEFA withholds from clubs going on to a league phase.
Every sum is paid once and kept in `career_cont_prize`. It is counted as television income, as
UEFA's is. A career's own copy of the files takes the new block for each competition's next
edition (docs/world-sync.md).

**The costs that are not wages were a flat share of the wage bill**, and that got both ends wrong
at once: a Premier League club's whole outgoings came to 55% of what it earned, while a German
third-division club's came to 127%. They are split now — a third of the wage bill for what the
wages drag with them, plus a share of income for what the club carries whatever it pays its
players. The second part stands in for the stadium, the academy, the offices and, most of all,
the transfer fees a club is still writing off, all of which scale with the size of the club
rather than with its payroll.

**Budgets were set from a reckoning that did not know about prize money or Europe.** Next
season's budgets now come from what the club **actually took from football** last season, read off
the counters before 30 June clears them. Transfer fees are left out: selling a player is not
turnover.

Measured over the same season of the same world file, before and after:

| | before | after |
|---|---|---|
| Premier League, costs as a share of income | 55% | **86%** |
| Championship | 85% | 96% |
| German 3. Liga | 127% | 118% |
| Moldovan Liga 1 | 126% | 100% |
| Premier League clubs finishing in profit | 20 of 20 | **10 of 20** |
| clubs of the world finishing in profit | 37% | 48% |

The board's ask about the books is a real question again: half the Premier League misses it.

## What a player is worth: the 2026-11-09 recalibration

The rebalance above left one thing plainly wrong, and it was underneath everything else: squad
values down the pyramid. A German third-division squad came out worth about €100m — roughly
twelve times what one is worth — and since a club's commercial income is a share of what its
squad is worth and a player's wage is a share of what HE is worth, the whole lower pyramid was
inflated on both sides at once.

`Economy.Value` was a straight line in the log: ten times the money every twelve levels, all the
way from the worst professional to the best player alive. Real football is not shaped like that.
The whole of it sits inside about thirty levels in this database — the weakest clubbed player is
40 and Mbappé is 89 — and the money across that span is **flat at the bottom**, where thousands
of players are worth much the same little, **very steep through the levels where the leagues with
money bid for each other's players**, and **flat again at the very top**, where there is nobody
left to pay more. So the curve is now an S:

```
value = 10 ^ (6.6 + 1.75 · tanh((level − 78) / 5.5)) × age factor
```

| | level | was | now | really |
|---|---|---|---|---|
| Mbappé | 89 | €110m | €194m | ~€180m |
| Bellingham | 85 | €60m | €150m | ~€180m |
| Salah, at 34 | 86 | €15m | €37m | ~€30m |
| a first eleven in one of the big five | 81 | €21m | €32m | ~€40m |
| a Championship starter | 77 | €9m | €3.3m | ~€5m |
| a German third-division starter | 74 | €4.9m | €345k | ~€500k |
| a Moldovan second-division starter | 62 | €509k | €69k | ~€30k |

Three things had been fitted against the old values and had to move with them:

- **Broadcasting.** `TvScale` and `TvExponent` turned a country's pull into a television deal, and
  with the pulls now spread much further apart an exponent of 1.45 made the gaps absurd — the
  Eredivisie came out on a twelfth of the Bundesliga's deal. Refitted to 0.0895 and 1.163 against
  England at one end and Moldova at the other.
- **Wages.** `Economy.Wage` divided a player's value by 260. Arsenal's squad is worth about a
  billion and its payroll about €6m a week; Mbappé is worth about €180m and earns about €1m.
  Both land near **180**, and at 260 a club's whole payroll came to barely a third of its turnover
  at every level of the world, where real football spends half to two thirds.
- **Operating costs.** With wages now a realistic share of income, the share of income those costs
  take had to come down from 42% to **20%**, or the top divisions would have spent more than they
  earned.
- **Staff.** A coach's wage was an absolute curve that no longer matched: a club in the middle of
  the world's pyramid could not fit one inside its whole wage budget, and at the top of a smaller
  league the club's quality-95 staff cost Real Madrid prices — Dynamo Kyiv paid €382k a week to
  nine people against €552k to its players, and lost €37m in a season. A man is now paid by his
  club's first-team wages, on a curve fitted to real coaches' pay, so a coaching team is a few
  percent of a big club's bill ([training-and-staff.md](training-and-staff.md#what-staff-are-paid)).

### Where it stands, measured over a season of the real world file

| league | wages, as a share of income | all costs | income |
|---|---|---|---|
| Premier League | 51% | 89% | €256m |
| Spanish First Division | 52% | 90% | €185m |
| Bundesliga | 54% | 91% | €94m |
| Eredivisie | 55% | 83% | €21m |
| German 3. Liga | 52% | 76% | €4m |
| Sky Bet Championship | 37% | 66% | €46m |
| Moldovan Super Liga | 36% | 51% | €2m |
| Moldovan Liga 1 | 113% | 158% | €1m |

A wage bill of half to two thirds of turnover is what real football spends, and the first
divisions now do. A Premier League squad is worth €460m and pays €137m a year in wages against
€256m of income, with €100m to spend and a ground holding 35,000 — all of which is roughly what
the real ones do.

### What is still wrong

- ~~**Second divisions keep too much.**~~ Their broadcasting is settled: see "The 2026-12-13
  broadcasting split" below. The rest of what they take over-earns, the gate and the sponsors,
  comes from squad values (the league-money factor, below).
- ~~**Young players are all priced the same.**~~ Settled. What a player can still become is now a
  number of its own, decided by the academy that raised him and discounted by how likely he is to
  reach it, and `Economy.Value` takes it as a third argument — see
  [youth-and-potential.md](youth-and-potential.md). The raw age multipliers came down to suit
  (1.15 and 1.10 for the young bands, where they were 1.40 and 1.20), because the youth premium
  the real data asks for was never about a birthday.
- **An old player is cheap twice over, and the AI lives on it.** The same level-80 player costs
  €23.5m and €144,000 a week at twenty-five, and €10.6m and €70,000 a week at thirty-one. The fee
  discount is right — he has fewer seasons in him and nothing to sell on. The wage is not: in real
  football a thirty-one-year-old of that ability is paid as much or more, because a wage is for
  what he does on Saturday and he does exactly as much of it. The wage falls only because it is
  read off the depreciated value. An AI that asks "how good is he, can I afford him" therefore
  buys nothing else: 115 of 141 transfers in a four-season run of England were men of twenty-eight
  or over.

  Running wages off ability at a peak age (`Value(level, 26)`) fixes it and was tried: with the
  wage curve taken down 17% to hold the calibrated bills, England's total came back within 0.1% of
  where it was. It was pulled back out because of what it exposes rather than what it breaks — a
  club's income is derived from what its squad would SELL for, so a side that ages loses income
  while keeping its wages, and a squad of thirty-somethings ends up unable to pay men it could
  afford a year earlier. Income wants to come from the club's standing before wages can come from
  ability. The two are one piece of work.
- **The very bottom spends more than it earns.** The value curve flattens below level 62, so a
  Moldovan second-division squad comes out worth about €2m where it is really worth a few hundred
  thousand, and the wage bill that follows is more than the club takes. Those clubs bleed slowly
  rather than collapsing; the curve needs a longer tail than a tanh gives it.

## Calibration

The numbers were chosen so that the totals land where real football's do, and — just as
importantly — so that the budgets come out near what the old placeholder seeded, because the
world's transfer market was tuned against those.

| Club | Squad value | Income | Wage bill | Transfer budget |
|---|---|---|---|---|
| A European giant | €1.1bn | ~€450m | ~€320m | ~€140m |
| A mid-table first-division club (Crystal Palace) | €308m | ~€196m | ~€121m | ~€72m |
| A champion of a small country | €2m | ~€0.8m | ~€0.6m | ~€0.3m |

Those are the reckoned figures a season is planned on. What a club actually takes is more, because
prize money and European nights come on top, and that is what next season is then budgeted from.

`CareerTests` and `FinanceTests` check the shape rather than the exact figures: that income rises
with squad value, that no club in the world is left with a wage budget under its own bill at the
start, that what a club carries beyond its wages grows with what it earns, that a European night
pays what the competition pays, and that a season of the world does not leave every club bankrupt
or every club rich. The value curve itself is pinned at four points — about €14k at level 65,
€300k at 72, €35m at 81 and €200m at 89 — and so is the fact that the wage is a falling share of
the value, so a recalibration cannot drift unnoticed.

## Where the money goes

Status: built 2026-12-16. Code: `CareerGame.MoneyRule.cs`, `ClubFinance.SplitWindfall`. Screen:
Club → Finances → Overview, the *Money beyond the plan* row (A opens the popup).

The budgets are set on 30 June. Money your club takes during the season beyond what they were
planned on used to reach them only next summer, through the bank. You now set one standing rule:

- what share of the money **beyond the plan** goes to the transfer budget;
- what share goes to the wage budget, weighed at a year of wages (€5.2m is €100k a week);
- what share of a **sale fee** reaches the budgets. This replaces the fixed half, and it is divided
  between transfers and wages as the rule divides a windfall.

The rest stays in the bank. With no rule set, the club does exactly what it always did: nothing is
shared, and half of a sale fee goes to transfers.

**Beyond the plan** is what the club has taken from football this season (gate, broadcasting,
sponsors, prize money) less what the plan reckoned on so far: the month's broadcasting and sponsors'
money for every 1st since the season opened (or since the career began, in its first season), and
the reckoned gate for every home league match played. Cup and European home gates, prize money,
sponsors' bonuses and a fuller ground than reckoned are all beyond it.

On the 1st of each month, after the month's money is paid, whatever has come in beyond the plan
since the last time is shared out, and the inbox says how. A month that falls behind takes nothing
back from the budgets; the next windfall first makes the shortfall up. Nothing reaches a budget
while the balance is below zero. Wages are never raised past the break-even line of `WageBudget`
(`ClubFinance.BreakEvenWages`).

**What the board allows** comes from its character, and the screen shows only its words:

| The board | The most to the budgets | Of a sale fee | Wages |
|---|---|---|---|
| Careful ≥ 0.6 | 30% | 30% | not while wages are over 60% of income |
| Backed ≥ 0.5 | 100% | 100% | yes |
| Develops ≥ 0.5 and Careful ≥ 0.4 (a selling club) | 100% | 50% | yes |
| Any other | 70% | 70% | yes |

The world's clubs keep half of a fee for transfers; their windfalls reach next season through the
bank, as before. Tests: `MoneyRuleTests`.

## Facilities and the ground

Status: built 2026-12-16 (`Sim/Facilities.cs`, `CareerGame.Facilities.cs`), on its own page, Club →
Facilities. Your training ground and medical department are ratings that move each summer, a third
of the way to where the money aims them: what a club keeps anyway holds them at its standing, an
ordinary year's more on top aims them five points above, and no amount past fifteen (paid in the
summer, as running costs). They act only where they stand above or below your standing: at most +4%
growth, −15% training injuries, −10% injury length and +3% recovery; at worst a little less the
other way. The world's clubs keep none and are neutral.

The ground still grows with the club. You can ask the board for a corner (+10%), a stand (+25%) or
a rebuilt ground (+50%), at eight seasons of a full seat's takings, paid monthly while the works run
(a tenth of the ground shut meanwhile). The board answers from how often the ground was full, the
bank, its confidence in you and its character. New seats fill only on days the old ground would
have overflowed, so they pay only at a club that sells out.

## Owners and takeovers

Status: built 2026-12-16 (`Sim/Takeover.cs`, `CareerGame.Takeovers.cs`), not yet calibrated over
a ten-season run. Each summer, before the budgets, a top- or second-division club whose owner wants
out (two losing seasons, debt over a quarter of a season's income, relegation) and that a buyer
wants (rich league, big city, under-achieving, little debt) is sold — one a division at most. An
investor clears the debt, puts in half a season to a season and a half of income and backs the club
for five seasons; a consortium of the town clears half the debt and cuts running costs a tenth; an
asset-stripper turns the debt into a loan the club repays monthly. The board's character follows
from the new money on its own.

## What is not modelled yet

Stadium expansion and financial fair play. Amortisation of transfer fees is not modelled as such either —
the operating cost above stands in for it, which is honest about the money but not about which
transfer it came from. They are in [roadmap.md](roadmap.md).

A country's qualifiers and tournaments pay nobody: a national side keeps no books.


## What a player is worth and what he is paid: the 2026-11-10 refit

The S-curve above had the right shape and stood in the wrong place, and the symptom was plain in
the game: **every player from level 40 to 65 was worth exactly €71,000 and four of the five squad
statuses paid him exactly €500 a week.** A Moldovan reserve and a Championship regular were on the
same money.

Two causes, and the first was the deeper one.

**The curve was fitted against guessed levels.** The table above reads "a Championship starter at
77, a German third-division one at 74, a Moldovan second-division one at 62". The database does
not look like that. Measured over its 428,777 players:

| | the guess | what the database actually has |
|---|---|---|
| Sky Bet Championship | 77 | mean 67.1, median 66 |
| 3. Liga | 74 | mean 68.0, median 69 |
| Moldovan Liga 1 | 62 | mean 58.8, median 60 |
| every player in the world | — | median 62, 95th percentile 73, 99th 77 |

The levels in this database are packed far more tightly than real football's spread of money. With
the pivot at 78 the whole steep part of the curve stood **above the 99th percentile of the world**,
so everybody in it sat on the flat bottom tail — which is exactly the lower asymptote of
`10 ^ (6.6 − 1.75)`, €70,795. The number every player was worth was the curve's floor.

**And `Contracts.Wage` carried a €500 floor** that `Economy.Wage` had already lowered to €200 for
the reason the comment there gives. The change landed in one place and not the other, and
`Contracts.Wage` is the one that writes contracts. With four of the five status factors under 1.0
and a value stuck at €71,000, every one of them clamped to €500.

### What it is fitted against now

Real figures, not guesses:

- **Market value**: the average market value of a player in 46 real divisions, from the Premier
  League to the English sixth tier (Transfermarkt, 2026/27), together with what the most valuable
  player in each one fetches — paired against the levels *this database* gives those same
  divisions. The curve is asked to reproduce the average value of each league's actual squad, not
  the value at the league's average level.
- **Wages**: the average first-team wage in each English division from the Premier League to the
  sixth tier, *and* a club's whole season wage bill in nine real divisions — both ends at once,
  because matching only the first would leave the bills wrong and matching only the second would
  leave every individual wage wrong.
- **Income**: the published turnover of a club in eleven real divisions.

### The curves

```
value = 10 ^ (6.23 + spread · tanh((level − 75) / width)) × age factor
        spread 2.28 and width 9.10 above level 75; 3.15 and 12.57 below it
wage  = 10 ^ (0.3046 + 0.41·v + 0.03373·v²),  v = log10(value), capped at 8 and straight above
        never under €120, then multiplied by where he stands in the squad
```

Two sides to the value curve because the fall below the pivot is steeper than the climb above it:
below the level at which anybody pays a fee a player is worth almost nothing, while at the top
there is a ceiling. Both halves meet at the same slope — 0.25 decades of money per level — so the
curve has no corner in it. It runs from €1,200 at the very bottom to €320m at the very top.

The wage is **not** a fixed share of the value any more, and that is the point. In real football
the share falls steeply as the value rises:

| level | value | a regular's wage | value ÷ wage |
|---|---|---|---|
| 55 | €2,100 | €120 (the floor) | 18 |
| 62 | €5,900 | €235 | 25 |
| 66 | €18,700 | €516 | 36 |
| 70 | €102,000 | €1,765 | 58 |
| 74 | €885,000 | €9,492 | 93 |
| 78 | €8.4m | €63,632 | 132 |
| 82 | €48m | €307,476 | 157 |
| 88 | €179m | €1,059,412 | 169 |

A non-league player worth €10,000 still earns a living wage; the best-paid man in the world earns
about a hundred and seventieth of what he would fetch. One divisor could not do both.

**The squad-status factors moved too**: Key 1.30, Regular 1.10, Rotation 0.80, Backup **0.35**,
Youth **0.25**. A squad in this database is half as big again as a real one — a League Two club
carries about forty names where the real club carries twenty-three — and the men beyond the first
eighteen are reserves and academy boys. Paying them four fifths of a first-teamer was what forced
the fit to choose between a realistic individual wage and a realistic wage bill.

### Where it lands against the real thing

Market value, a player's average, model against real:

| league | levels here | real ø | model ø |
|---|---|---|---|
| Premier League | mean 69.7 | €25.8m | €8.5m |
| Spanish First Division | 71.2 | €11.8m | €8.5m |
| Sky Bet Championship | 67.1 | €3.6m | €1.4m |
| Sky Bet League One | 65.5 | €516k | €379k |
| 3. Liga | 68.0 | €278k | €302k |
| Sky Bet League Two | 64.8 | €151k | €122k |
| Moldovan Super Liga | 65.1 | €109k | €92k |
| Enterprise National League | 62.9 | €9.9k | €37k |

Typical error across the 46 divisions is a factor of about 1.8, and the two ends are where it
bites: the Premier League is a third of what it should be and the English non-league divisions a
few times too much. That is not the curve's fault — those divisions sit within six levels of each
other in this database and two thousand times apart in money. **Level alone cannot carry a
country's wealth**, and nothing fitted to level alone will. See "What is still wrong" below.

Wages and income, a club's average:

| league | squad | income (real) | wage bill (real) | wages as a share |
|---|---|---|---|---|
| Premier League | €506m | €254m (€300m) | €161m (€190m) | 63% |
| Spanish First Division | €365m | €183m (€150m) | €120m (€95m) | 66% |
| Bundesliga | €227m | €114m (€160m) | €80m (€110m) | 70% |
| Sky Bet Championship | €81m | €43m (€35m) | €32m (€40m) | 75% |
| Eredivisie | €65m | €34m (€40m) | €26m (€22m) | 75% |
| Sky Bet League One | €19.7m | €13.6m (€12m) | €9.9m (€7.8m) | 73% |
| 3. Liga | €11.9m | €7.6m (€8m) | €6.6m (€4.5m) | 87% |
| Sky Bet League Two | €5.3m | €5.3m (€7m) | €3.5m (€3.9m) | 66% |
| Moldovan Super Liga | €1.5m | €1.3m (€1.5m) | €1.3m | 101% |
| Enterprise National League | €1.5m | €2.3m (€1.8m) | €1.3m | 56% |

Income is within a factor of 1.5 of real turnover across five orders of magnitude, and a wage bill
of two thirds of turnover is what real football spends. The second divisions are the hungriest,
which is also true — Championship clubs really do spend more than they earn.

### What is still wrong

**Level cannot tell a rich league from a poor one.** The German third division and the English
Championship are a level apart in this database and thirteen times apart in money; the Bundesliga
has a *higher* mean level than the Premier League and half its value. Anything that works out a
player's worth from his level alone must split the difference, which is why the Premier League
comes out a third low and the English non-league a few times high. What a player is worth really
depends on who can pay for him, and the honest fix is a league-money factor on top of the ability
curve — the country's pull, which the broadcasting already uses. That is the next piece of work,
not something the curve above can be tuned into.

**The very bottom still spends more than it earns.** A Moldovan Liga 1 club comes out on a wage
bill of €250k against €180k of income. It is far better than it was — the bill used to be €600k —
but a second division in a small country is still underwater.

## The 2026-11-10 income refit: a giant earns like a giant

Measured over a season of the real world file, the money inside a league was far too flat. The
pyramid's income curve (`squad value ^ 0.77`) was fitted across eleven divisions, and across a
pyramid it is right. But television pays a whole league much the same, so within one league
nearly everything that separates a club comes from the gate and the sponsors, and that grew
more slowly than the wages. Against the 2026 Deloitte Football Money League (2024/25):

| club | squad here | income before | after | real |
|---|---|---|---|---|
| Real Madrid | €1.57bn | €458m | €894m | €1,161m |
| Arsenal | €1.18bn | €461m | €732m | €822m |
| Liverpool | €1.09bn | €411m | €653m | €836m |
| Manchester City | €1.07bn | €462m | €663m | €829m |
| Paris Saint-Germain | €1.02bn | €261m | €459m | €837m |
| Bayern München | €899m | €274m | €440m | €861m |
| Juventus | €759m | €264m | €402m | €402m |
| Everton | €289m | €309m | €292m | ~€220m |

Before the refit, Real Madrid, Bayern and PSG paid their whole income in wages and went into the
red, while Everton spent under a third of what they took and banked €167m in a season.
Two changes:

- **Above a squad of €250m the gate and the sponsors climb faster**, by `(value ÷ €250m) ^ 0.6`.
  That is where a club stops selling to its own town and starts selling to the world. Below it
  nothing has changed, so the fit down the pyramid stands.
- **Prize money is 20% of a league's television money, not 35%.** A real league pays its merit
  money out of the broadcasting pool rather than on top of it; at 35% a mid-table Premier League
  club was paid €60–100m a season beyond its television deal.

The same season of the same world file, with the same seed, before and after:

| | wages as a share of income, before | after |
|---|---|---|
| Real Madrid | 101% | 52% |
| Bayern München | 103% | 64% |
| Paris Saint-Germain | 118% | 67% |
| Liverpool | 80% | 50% |
| Premier League | 50% | 44% |
| Spanish First Division | 54% | 47% |
| Bundesliga | 55% | 53% |
| Championship | 65% | 70% |
| Bundesliga 2 | 81% | 86% |
| the world | 65% | 64% |

The price is a little less prize money down the divisions, so the second tiers are slightly
hungrier, which the Championship really is. The PSG and Bayern figures are still below the real
ones because their leagues' television money is small and their squads here are worth less than
their names. A club's name outside its squad is the sponsors' `Appeal`, not this curve.

**Still open:** Dynamo Kyiv (a €73m squad, under the curve's corner) still pays about its whole
income in wages. That is the player wage curve against a small league's money, not this curve,
and it is the same "level cannot tell a rich league from a poor one" problem as above.

Sources: [Deloitte Football Money League 2026, via GOAL](https://www.goal.com/en/news/deloitte-football-money-league-2026/bltedf9c4b411ec7212);
[Deloitte Annual Review of Football Finance](https://www.deloitte.com/uk/en/services/consulting-financial/research/annual-review-of-football-finance-premier-league-clubs.html)
(Premier League revenue £6.8bn, wages 65% of it).


## The 2026-11-26 wage floor: a professional is paid like one

Once the old €120 floor went, a reserve's wage was his value's alone, and a man worth a few
thousand euros came out at €15–50 a week — half the senior players of Ligue 1, Serie A and the
Eredivisie, Premier League reserves included. Real professional football does not pay that:

| League | Least a first professional contract pays | A week |
|---|---|---|
| Ligue 1 | €2,800 a month gross (LFP charter, 2024-25) | ~€650 |
| Ligue 2 | €2,170 | ~€500 |
| National | €1,680 | ~€390 |
| Argentina, top flight to third tier | ARS 1.62m to 0.86m a month (2026 basic wages, secondary source) | ~€120–250 |
| A-League | AU$55,000 a year (season not confirmed) | ~€600 |

Those minimums are agreed, not paid by the market, so they hardly move from one division to the
next. The floor (`Sim/Pay.cs`) is built the same way:

- **A league's base** is €650 × (its first elevens' median wage ÷ €46,000)^0.16, fitted to the
  French minimums, and never more than a fifth of that median — where football is part-time,
  part-time money: Serie D, the Derde Divisie, Romania's third league stay well under €100.
- **A club's base** is its league's × (its own first eleven's median ÷ the league's)^0.3, kept
  between 70% and 140% of the league's: a rich club's reserves are paid more than a poor one's, and
  a club promoted from the part-time game pays its new league's minimum. (It was first held to a
  fifth of the club's own first-eleven median, which left Sydney United, up from the NSW league,
  paying A-League reserves €42 a week.)
- **A man** is paid between 70% and all of it as his value comes up to his league's typical
  player's: (value ÷ typical)^0.2.
- Nobody senior is paid below it — contracts, renewals, bids, the wage bill of men without one.
  Above it the going rate is unchanged.

The floor is paid out of the same money as everything else. A league's pay scale is now solved
with the floor in its bill, so what lifts a reserve comes off the going rate above him in a league
that cannot pay that in full, rather than out of the bank; and a league whose floors alone would
take more than half of what it may spend on wages has them cut to that half. With the floor in,
the share of income a league pays at its going rate rose from 50% to 55% (`WageTarget`) and the
wage budget from 55% to 62% (`ClubFinance.WageShare`): real clubs pay 50–75% of turnover in wages,
and 55% leaves a typical club 10–15% of what it earns for fees and savings after its other costs.

## The 2026-12-13 broadcasting split: a league's own deal, and parachutes

Every league below the top took `1 / level³` of its top division's television money, the same
eighth at the second level in every country. Real leagues are nothing like as alike. The DFL
shares one pot, so the 2. Bundesliga takes about a fifth of what a Bundesliga club does. The
Championship takes about a sixteenth of the Premier League, Serie B a sixteenth of Serie A, the
Segunda a tenth of LaLiga. Measured over a season of the real world file, the Championship's clubs
took €30m each from broadcasting, Serie B's €17m and the Segunda's €21m, against roughly €10m, €5m
and €8m in reality.

Two fields in the structure files, both editable on the league's *Points & tiebreakers* tab:

- **`tv_of_top`**, on a league below the top: its clubs' broadcasting as a share of a top-division
  club's. Named for England (0.06, 0.014, 0.01, 0.002, 0.0005 down to the National League North
  and South), Germany (0.22, 0.026, 0.001), Spain (0.1, 0.008, 0.001), Italy (0.06, 0.006, 0.0005)
  and France (0.1, 0.005, 0.0005), so no league takes more than the one above it. These are
  approximate and marked to verify.
  Everywhere else is still `1 / level³`.
- **`parachute`**, on a top division: what a club it relegates is still paid, per season down, as
  a share of a top-division club's broadcasting. England [0.35, 0.29], Spain [0.15], Italy [0.35].
  The seasons down are counted from the last season the club finished in that division
  (`career_league_final`), so the real season before the career counts too: the real past is
  written before the first season's money is worked out, and a club relegated in the real 2025/26
  takes its first parachute in 2026/27 and its second in 2027/28.

A career already under way takes both fields like any other change to a country's file: the day
that country settles its season it takes the general folder's version of its leagues
(CareerGame.StructureRefresh), and the money for the next season is planned on 30 June from it.

A parachute is paid as broadcasting (`tv_income`), and next season's budget for a club in its
second season down takes the first season's parachute back out of what it earned. A league's merit
money is now worked out from its middle club's television deal rather than the average, or three
clubs on parachutes would double a second division's prize pool.

The same season of England, Germany, Spain, Italy and France, before and after (each club's league
as it played that season):

| league | broadcasting a club, before | after | income a club, before | after |
|---|---|---|---|---|
| Championship | €29.8m | €16.0m (€9.1m without the parachutes) | €70.1m | €43.3m |
| 2. Bundesliga | €12.4m | €13.8m | €37.5m | €33.4m |
| Segunda | €21.1m | €10.9m | €51.5m | €32.9m |
| Serie B | €17.1m | €5.3m | €40.1m | €21.1m |
| Ligue 2 | €8.2m | €4.2m | €21.2m | €13.3m |

The "before" is an older save, so the top divisions' figures differ for other reasons and are left
out. In the first season West Ham, Burnley and Wolves, relegated in the real 2025/26, took about
€67m each in broadcasting with their parachutes, against about €57m in reality, because the Premier
League's own deal comes out a little high here. A Championship club without one takes less than a
2. Bundesliga club (€9m against €14m), as in reality: the DFL shares one pot between its two
divisions, the EFL has a small deal of its own. The Championship's clubs still earn more on the
whole (€43m against €34m), from parachutes, gates and sponsors.

Still wrong: second divisions' gate and sponsors are still worked out from what their squads are
worth, and the Championship's €18m of sponsorship is about twice the real figure. That is the
league-money factor on player values (above), which also fixes the bottom of the world spending
more than it earns.

