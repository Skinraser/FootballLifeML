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
| **Gate** | 6% of squad value a season, divided by the league's level | per home match, as it is played |
| **Broadcast** | from the country's pull and the league's level | monthly, a twelfth at a time |
| **Commercial** (sponsors, merchandise, the owner) | the sum of the club's four signed sponsorship deals, which come to about 22% of squad value and more for a big name ([sponsorship.md](sponsorship.md)) | monthly, a twelfth at a time; bonuses as a lump when the tables are written up |
| **Prize money** | the league's pool, shared by final position | when the league settles |
| **European nights** | a share of what the competition's own entrants earn, per match, to both clubs | as the match is played |
| **Transfer fees** | what the club is paid | on the day |

Broadcast money falls away fast down a pyramid (it is divided by the cube of the level), because
that is what really happens: England's second division earns a fraction of its first, and its
fourth almost nothing.

**The stadium and the ticket** are derived, not modelled the other way round: the capacity comes
from the squad's worth, and the price per head is whatever makes the season's gate come out at the
figure above. So a match shows a believable crowd and a believable take, and the two agree.

## What a club pays

| Cost | How much | Paid |
|---|---|---|
| **Wages** | the club's weekly bill | every Monday |
| **Running costs** (travelling, matchday staff) | 35% of the wage bill | every Monday |
| **Operating costs** (the ground, the academy, the offices, the fees still being written off) | 5–42% of a season's income, by how big the club is | every Monday |
| **Transfer fees** | what it agreed | on the day |

The wage bill is worked out for every club in the world on 30 June and kept on the club's row, so
paying the world's wages is one statement a week rather than twelve thousand. A transfer adjusts
both clubs' bills as it happens; the drift that leaves is corrected each summer.

## Next season's budgets

On 30 June every club's budgets are set from what it is expected to earn:

```
wage budget (a week)  = max(this bill × 1.15, expected income × 55% ÷ 52)
transfer budget       = max(squad value × 5%, expected income × 15% + min(balance × 40%, income × 50%))
```

The floor under the wage budget matters: a club whose budget fell under its own bill could never
sign anyone again, not even a replacement, and the world's transfer market would quietly stop
([career-mode-plan.md](career-mode-plan.md)). The floor lets a club in trouble stand
still rather than die.

A club that is relegated earns less next season, because its league's level is lower; one that is
promoted earns more. That is the whole point: a club's fortunes now follow its results.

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
  the world's pyramid could not fit one inside its whole wage budget. Steepened so a coaching team
  stays a fraction of a squad all the way down ([training-and-staff.md](training-and-staff.md)).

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

- **Second divisions keep too much.** The Championship spends two thirds of what it earns. Its
  broadcasting is a third of the top division's by the rule that divides by the cube of the
  level, and against squad values that are now realistic that is too generous. A league's
  television money wants to come from the league rather than from its country's top division
  divided down.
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
or every club rich. The value curve itself is pinned at three points — about €76k at level 65,
€30m at 81 and €190m at 89 — so a recalibration cannot drift unnoticed.

## What is not modelled yet

Cup prize money, parachute payments, stadium expansion, moving money between the transfer and wage
budgets, and financial fair play. Amortisation of transfer fees is not modelled as such either —
the operating cost above stands in for it, which is honest about the money but not about which
transfer it came from. They are in [roadmap.md](roadmap.md).

A country's qualifiers and tournaments pay nobody: a national side keeps no books.
