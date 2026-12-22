# Home and abroad: where the world's clubs sign from — a plan

Status: 2026-12-21. Decided: every club its own way, by its scouting, academy and purpose. Built (uncommitted): A, C, D, E, F; see "Built so far" at the end. Not built: B (academies), how ways change over a career, G. Part of
[world-market-plan.md](world-market-plan.md).

## Why a plan

The market has been changed rule by rule, each change measured and the next problem patched:

- a roll for whether a club looks abroad;
- a cap on foreigners by the level of a club's side (`ForeignTarget`);
- "abroad, only men put up for sale or rated 75+";
- then one pool with a cost for a man from abroad (`Stature.AwayCost`);
- then scouting by club size (`Stature.Scouts`).

Every one of them was a guess at a number. The last run shows where that leads: across the 12
countries measured, bought signings from home came out at 72%, which looks fine, but by country
it was:

| Country | Bought from home | Clubs buying mostly abroad |
|---|---|---|
| Netherlands | 25% | 27 |
| Ukraine | 30% | 15 (every club in Second League B bought all its men abroad) |
| Italy | 55% | 19 |
| England, Germany, Japan | 90–94% | 0 |

The world-wide 60–70% guide was met while whole countries were wrong.

## What the world file already says

The world file holds the real squads of 2026/27. Those squads are the result of years of real
transfers, so they say how much each division buys abroad, and from where. No guess is needed.

**Foreign share of senior squads, by division** (a few of the 12 countries):

| Division | Foreign | Average level |
|---|---|---|
| Premier League | 47% | 69.7 |
| League Two | 23% | 64.8 |
| National League South | 15% | 61.5 |
| Bundesliga | 54% | 75.0 |
| Regionalliga Bavaria | 16% | 63.7 |
| Serie A | 44% | 67.7 |
| Serie C (three groups) | 12–14% | 65 |
| Portuguese Premier League | 53% | 67.7 |
| Portuguese third division | 34% | 64.9 |
| Eredivisie | 33% | 67.6 |
| Derde Divisie | 6–8% | 61.5 |
| Ukrainian Premier League | 16% | 65.0 |
| Ukrainian First League | 5% | 64.3 |
| Ukrainian Second League | 2–3% | 61.0 |
| J1 / J3 | 16% / 8% | 72.1 / 65.3 |
| Argentine Primera | 10% | 68.6 |

Two things follow. A division's level does not explain its share: Portugal's third division and
Italy's Serie C play at the same level, at 34% and 13%. And the share falls steeply down every
pyramid.

**Where the foreigners come from** is the division's own, not its confederation's:

| Division | From its own confederation | Main countries |
|---|---|---|
| Portuguese third division | 12% | Brazil, Guinea-Bissau, Angola, Côte d'Ivoire, Colombia, Cape Verde |
| Portuguese Premier League | 43% | Brazil, Spain, France, Angola, Guinea-Bissau |
| League Two | 75% | Wales, Ireland, Scotland, Northern Ireland |
| J1 | 24% | Brazil, Korea, Australia |
| Ukrainian Premier League | 34% | Brazil, Nigeria, Spain, Albania, Senegal |
| Eredivisie | 62% | Belgium, Germany, Curaçao, Suriname, Denmark, Morocco |
| Polish First Division | 83% | Ukraine, Spain, Slovakia, Germany, Croatia |

So "a club knows its confederation" is wrong too: a Portuguese third-division club knows Brazil
far better than it knows Belgium.

## Decided (2026-12-21): every club its own way

The user, on real clubs: Real Madrid fields well under half Spaniards and Barcelona far more;
Ukraine's First League sides are 80–90% Ukrainian, while Shakhtar is about half and half and
Dynamo Kyiv three in four or more; Chelsea about a third English. No rule by league, by size or for
the world says that. Each club has its own way, and **it depends on the club's scouting and its
purpose, both of which can change**.

The world file agrees. Senior squads at career start (reserves and men out on loan included, so
lower than first elevens):

| Club | Foreign |
|---|---|
| Chelsea | 46% |
| Real Madrid | 41% |
| Manchester City | 40% |
| Benfica, Porto | 38% |
| Barcelona | 33% |
| Shakhtar Donetsk | 32% |
| Polissia Zhytomyr | 18% |
| Athletic Club | 15% |
| Dynamo Kyiv | 14% |
| Inhulets Petrove | 0% |

Inside one division the most and the least foreign club are typically 29 points apart. Around the
world: 20% of senior players play outside their own country (Europe 24%, Asia 21%, North and
Central America 23%, South America 11%, Africa 10%), rising with the level of the side from about
9% at 54–59 to 58% at 78–80.

The world-wide 60–70% of bought signings from home, the shares by country and by level, and
each league's mix are **results**, checked in the report. None of them is a setting.

## The model: a club's scouting, its academy and its purpose

No rolls anywhere: who a club signs follows from what it needs, who its scouts have found, what
it is trying to do, what the move costs and whether the man will come.

### A. Its scouting network: who it can find

Your own club already has scouts, each with a quality and a home country (docs/scouting.md,
docs/squad-and-staff-plan.md). The world's clubs get the same thing, held as a network:

- **its countries:** where its scouts work. A man at a club in one of them can be found;
- **its quality:** how well it judges the men it finds, read through `Reckon` like yours, so a
  poor network buys mistakes.

Outside its countries a club knows only its own country and the world-famous men (75+).

**At career start** both are read from the club's real squad: its countries are where its
foreigners come from (Shakhtar: Brazil; Chelsea: dozens), its quality from what it spends and how
widely its foreigners range.

**It changes:**

- money: scouting is paid from the transfer budget (as squad-and-staff plan part 1.3 does for
  yours), so a club that spends adds countries and judges better, one that cuts back loses them;
- use: a country a club keeps buying from stays in its network; one it has not bought from for a
  few seasons drops out;
- a man who comes good from a country brings his club back to it.

### B. Its academy: what it grows

Each club's academy (`career_academy`, the youth facilities) decides how many good young men it
brings up, and so how much it needs to buy at all. A club with a strong academy buys less, and
what it buys is mostly home men around its own youngsters.

**Today** an academy's start level comes from the club's prestige plus how good its under-21s are
against its league's. That makes a rich club's academy good because it is rich. It is wrong: some
top clubs have ordinary academies, and Dynamo Kyiv's should start a few levels above Shakhtar's.

**The fix:** an academy's start level comes from **what it has really produced**: the players in
the world today who came through it, counted by how good they are, wherever they play now. The real
youth clubs come from the player-past import (docs/player-past-plan.md: the Wikidata and Wikipedia
youth clubs, for every man with an article). A club with no record keeps today's rule. Done when
Dynamo starts above Shakhtar, Ajax, Benfica, Sporting, Barcelona and Athletic Club start near the
top, and the rich clubs that bought their way up do not.

After the start it moves as it does now: money, the head of youth, and investment.

### C. Its purpose: what it is trying to do in the market

Every club has one, never shown as a label (like the boards: you see it in what the club does):

| Purpose | How it buys | Real examples |
|---|---|---|
| **its own first** | academy and home men; a foreigner only when he is clearly better | Athletic Club, Dynamo Kyiv |
| **buy young, sell on** | young men from its scouting countries, sold on at a profit | Shakhtar, Benfica, Porto |
| **the best there is** | whoever is best, wherever he is | Chelsea, Real Madrid |
| **get by** | cheap and local: free agents, loans, men from below | most small clubs |

**At career start** it is read from the club's real squad: its foreign share, the ages of its
foreigners, how many of its men came through its own academy (B), and its money against its
league.

**It changes, for reasons:**

- a new manager brings his own leaning (managers are people, docs/ai-managers-plan.md);
- a richer owner, or money trouble;
- promotion or relegation;
- an academy that keeps producing makes "its own first" pay; one that stops makes it hard to keep.

### D. How it chooses: one ranked list

Home men and the men its network has found are ranked together, by what it ranks on now: what he
is and will be, its need, his age, the manager's style. Then its purpose weighs in: "its own first"
asks much more of a foreigner, "buy young, sell on" prefers the young man from its countries,
"the best there is" does not mind where he is from, "get by" looks at price first.

### E. Whether he comes: the player's side

`Wishes.AcceptsMove` gets a factor for going abroad: a man goes readily for more money or a step
up, less readily to a weaker league far from home. His personality and the facts.

### F. The same logic everywhere in the market

- a listed man's buyer (`BidsForWorldListed`);
- the world's loans (`WorldLoans`);
- your own league's clubs (`Market.TryBuy`).

### G. Supply at home: measured, not guessed

A club lets a starter go only to a club at least as strong as itself, which closes most of the
home market to a small club. The report counts how many home candidates each rule turns away
before anything here is changed.

### Measuring it

The market report shows, every window:

- the world's bought-from-home share, each country's, each level band's;
- the foreign share of the clubs named above, and of every Ukrainian club, at the start and now;
- how many clubs hold each purpose, and how many changed it, with the reason;
- the clubs that bought mostly abroad, with their purpose and network;
- the home candidates turned away by each rule (G).

**Done** means, after one season and after three:

- the world's bought signings 60–70% from home;
- the clubs named above in the same order of foreign share as at the start, give or take a
  neighbour, unless their purpose changed for a reason the report names;
- each country's and each level band's foreign share within 5 points of the start;
- the market no slower per trading day than before this work began.

## Later: league rules

Real registration rules (non-EU quotas in Italy and Spain, UK work permits, the homegrown rules in
England and UEFA's competitions) are not modelled. Their effect is already in the real squads the
clubs start from. Model them later, or never: for the user to say.

## Speed

The market now costs about 20 seconds per trading day, against roughly 10 before. Only 3–5
seconds of that is the signing itself. The rest is building each country's market every day
(reading its squads, laying out its shelf, planning every club). The fix is to read the world's
squads once a day and keep them up to date as men move, instead of again per country. A club's
network (A) replaces the confederation shelves with one shelf per country, which is smaller.

## What happens to the code written so far (uncommitted)

**Kept:**
- one pool for home and abroad, with no roll;
- the end of the "abroad only if for sale or 75+" rule;
- every roll removed from transfers, loans, haggling and contracts;
- the daily world shelf and `Owners`.

**Replaced:**
- `Stature.Scouts` and its size tiers → each club's network (A);
- `Stature.AwayCost` → the club's purpose (D);
- `ForeignTarget`, the one curve by level for the world → the club's purpose and its own squad;
- `AbroadShare` in loans → network and purpose (F).

## Build order

1. The report: everything under "Measuring it", run on today's code as the baseline.
2. A: each club's network, read at career start, and the market looking only through it.
3. C and D: each club's purpose, read at career start, and the ranked list weighing it.
4. E: the player's side.
5. F: listed men, loans and your own league's clubs.
6. One season and three seasons on the real world file; the done list.
7. B: academies from what they really produced. It needs the player-past import's youth clubs,
   so it follows that work; until then academies start as they do now.
8. How A and C change over a career (money, managers, promotion, the academy).
9. G, only if the report shows home supply is still the cause of odd countries.
10. Speed.

## Built so far (2026-12-21, uncommitted)

- **A, the network:** `career_club_scouting`, the countries a club's foreigners come from, read at
  career start (`CareerGame.ClubWays.FillClubWays`). The world's market, its listed men's buyers,
  its loans and your own league's clubs all look abroad only there, plus the famous (75+).
- **C, the purpose:** `career_club_way` (`Sim/ClubWay.cs`): own first, sell on, the best there is,
  get by, read from the club's squad against its league's better-off half and its money.
- **D:** a man from abroad has to look better by what the club's purpose, its scouting quality and
  how far it has strayed from its starting share ask (`ClubWay.AwayCost`). `ForeignTarget`,
  `AbroadShare`, `Stature.Scouts` and `Stature.AwayCost` are gone.
- **E:** `Wishes.AwayPull`: moving abroad costs a man something, more to another confederation,
  nothing for a step up of five levels or going to his own country, less for an ambitious man.
- **F:** listed men, loans, your own league's clubs on the same rules.
- **A club is its family:** its B team's men are counted with it, since they move between the
  sides with no transfer (CareerGame.Family). Counted on the first team alone, Benfica went from 38%
  to 74% foreign in 25 days.
- **Speed:** about 10 s of market a trading day, from 20.

**One season on the real world file** (12 countries, 1 July 2026 – 2 September 2027):

| | Bought from home |
|---|---|
| Summer 2026 | 74% |
| January 2027 | 76% |
| Summer 2027 | 66% |

Foreigners in senior squads: 20% → 22%. By country within 2 points (Spain 19 → 21). By level within
4 (78–80: 52% → 56%). The named clubs: Chelsea 46 → 44, Real Madrid 26 → 26, Benfica 31 → 31,
Porto 37 → 37, Barcelona 33 → 34, Shakhtar 32 → 35, Athletic Club 12 → 13, Dynamo Kyiv 14 → 15,
Inhulets Petrove 0 → 0, Ajax 45 → 45 (whole families).

**Clubs buying a whole window from one country (fixed 2026-12-21).** Crotone bought 12 of 12 from
Argentina, Kulykiv-Bilka (own first, 3% foreign) 11 of 11, Vis Pesaro 16 of 16. Two causes:

- a country a club had one man from was in its network as fully as Brazil is in Shakhtar's. Now a
  route costs `ClubWay.ThinRouteAsks / men` levels: 1.5 for one man, 0.75 for two, next to
  nothing for a dozen;
- a man from abroad only had to beat the men at home, and where nobody at home would come (the
  protection rules close most of the home market to a small club) any foreigner in the band won.
  Now he has to clear the club's own bar by what he costs it (`ClubWay.AtTheBar`), in the world's
  market, its listed men's buyers, its loans and your own league's clubs.

Set side by side on the same 25 days:

| Thin route (one man) | Bar | Bought from home | Clubs mostly abroad (12 countries) |
|---|---|---|---|
| none | none | 74% | 47 |
| 3 | full cost | 88% (whole season) | 9 |
| **1.5** | **full cost** | **86%** | **13** |
| 1.5 | half the cost | 81% | 33 |

Taken: 1.5 and full cost. Kulykiv-Bilka now buys at home (its season: 3 bought, all Ukrainian).
Crotone still takes five or six Argentines a summer (best there is; it had several).

**Three seasons (2026-12-22): the squads hold either way.** The setting taken (thin route 1.5, bar
at full cost) and the loose one (neither) were each played on the real world file from July 2026
to September 2029:

| | Taken | Loose |
|---|---|---|
| Bought from home, by window | 81–90% | 64–76% |
| Foreigners in squads: start, then each September | 20%: 21, 21, 20, 19% | 20%: 21, 22, 21, 21% |
| Furthest a country moved | 2 points | 3 points |
| Chelsea (start 46%) | 43% | 50% |
| Manchester City (start 40%) | 42% | 53% |
| Dynamo Kyiv (start 14%) | 10% | 13% |
| Inhulets Petrove (start 0%) | 3% | 8% |
| Clubs mostly abroad, 12 countries, all seven windows added up | 143 | 393 |

So the squads do not decide the home share: the taken setting drifts slightly towards home, the
loose one slightly abroad. The loose one meets the 60–70% guide but brings back whole windows from
one country (Guidonia Montecelio 27 of 27 and Tenerife 16 of 16 from Argentina, VfR Aalen 17 of 17
from England). The taken one keeps some too (Louletano 11 of 12 from Brazil, a worn route).
The constants stay as taken until the user says which matters more.

In both runs the foreign share leaves the weak players and gathers in the strong: level 60–62
14% → 7–8%, level 78–80 52% → 59%. Not traced.

**Also seen, outside this plan:** in summer 2027 some small clubs borrow 30–47 men in one
window (RKAV Volendam 47 loans, Avanhard Lozova 35). That is the world's loans (world-market-plan
item 3), not where they come from; it needs its own look.

Squad sizes: after three seasons one club of the 12 countries holds 195 (loose) or 220 (taken)
seniors, against a median of 38–40. Which club and why is not traced; it happens with both settings.
