# Contracts, the transfer list, and leaving on a free

Status: planned 2026-11-17. Parts 1–5 are built; 6 is measured with every run but not finished.

## Why

A three-season run of the top five leagues (`TopLeaguesRunTests`, docs/sweep/top-clubs-transfers.md)
had Premier League clubs letting their best players walk for nothing: Kudus and Gallagher from
Tottenham, Caicedo from Chelsea, Isak from Liverpool, Gvardiol from City, Kamara from Arsenal a year
after a 42m fee. The cause is one line of `Expiries` (CareerGame.People.cs): on 30 June every AI
contract that ends is renewed by a roll of the dice — 85% for a key or regular player, 50% for
rotation and youth, 25% for a backup, halved from 33 — and squad status is ranked over the whole
list of names a club holds (Liverpool 64), so good players are often "backups". Nobody talks to a
player before that day, he has no say in it, AI clubs never put anybody up for sale, and what a
player costs takes no notice of how long his contract has left.

The aim: renewals, sales and free transfers come out of what the club needs and what the player
wants. A player leaving on a free stays possible, but as the consequence of a club's transfer
policy going wrong or of a player who does not want to stay — never as a rule.

## What is decided

- A club opens talks with a player it still needs when he enters the **last year** of his deal
  (a key man earlier), and tries again each window until he signs or turns it down for good.
- A player turns a new deal down for any of: **too little playing time** for his standing, a club
  **below his level** when he is ambitious, a **wage offer below** what he thinks he is worth, and
  **low loyalty** with a chance of a move. His personality (docs/dressing-room.md) weighs each.
- A listed player's asking price is **not a schedule**. It follows from the club's situation —
  how much it needs the money, what his wages weigh on its bill, whether it has a man to replace
  him, how many clubs have come in, and how long his contract has left — and from the player.
- How long a contract has left changes his price **everywhere**, your own players included, but
  hardly at all between four years and one; it counts over the **last few windows**.

## The parts

### 1. Squad planning — who a club still needs (built)
`Sim/SquadPlan.cs`, read through `CareerGame.PlanOf(club, day)` (CareerGame.SquadPlans.cs). Every
senior player of a club gets one role, from its squad and its manager's shape and nothing else:

| Role | Who |
|---|---|
| **Starter** | The eleven its shape would pick (`Selection.BestEleven`), with everybody fit, available and in ordinary form: a club does not plan next season round who is hurt this week. A man out of position counts at the level he plays there, so a midfielder who plays on the left can fill a 4-4-2's wide place. |
| **Cover** | The second eleven picked the same way from the rest, so every place is two deep — and a third keeper, the one place nobody else can fill. |
| **Prospect** | 23 or under, in neither eleven, whose ceiling reaches a starter's level here (the eleven less six, `LineCover.StarterBelow`) less the allowance a club makes for youth when it buys (`SquadAges.Allowance`: six at 19, four at 21, two at 23). His ceiling, not the discounted reach a fee is set by: a club keeps a boy for what he could become. A ceiling is never below what he already is. |
| **Surplus** | Everybody else. |

On the real world file at the start of a career (`SquadPlanRunTests`), the Premier League's clubs
hold 220 starters, 240 cover, 209 prospects and 500 surplus — the surplus is almost all reserves
of 16 to 22 whose ceilings do not reach the side, and the odd man behind two elevens (Mudryk at
Tottenham, Chavarría at Chelsea). Every regular whose contract runs out in 2027 — the men the
season runs let go on a free, Caicedo, Kudus, Gakpo, Semenyo — is a starter or cover.

Found on the way: a ceiling kept in `player_growth` can be below the player's level (Ngumoha, 78
with a ceiling of 77), so it was written before he improved and not moved since. The plan reads
past it; where else it matters is still to be looked at.

### 2. Renewal talks (built)
`CareerGame.Renewals.cs` holds the talks, `Sim/Renewal.cs` the player's answer; schema 55 keeps them
in `career_renewal` (the deal they were about, when, his answer, why, and the wage offered). The roll
of the dice in `Expiries` is gone.

**When.** On every Monday of a window, before anybody is bought or sold, each club but yours talks
to the senior men it needs (part 1) whose deals end within a year — eighteen months for a man in its
eleven. A man is talked to once a window whatever he said; a man who waits is asked again next
window; a man who refuses is not asked about that deal again. A man the club does not need is not
offered anything.

**What the club offers.** What it would pay a man in his place (`Contracts.Wage` for his role:
key or regular for a starter, rotation for cover, youth for a prospect), never less than he earns now,
and as far towards what he asks as it needs him (`Renewal.Offer`): all the way for a starter, halfway
for cover, not at all for a prospect. What it pays him already is in its bill, so only a rise needs
room in its wage budget; a club with none offers him what he has.

**What he asks.** The going rate for the place he thinks he has — his level against the club's
eleven (`Renewal.Expects`) — and more than he has now, moved by his ambition and loyalty
(`Renewal.Demand`).

**What he says** (`Renewal.Answer`). A man starts out minded to stay — the club wants him — and
these pull him away, each weighed by who he is:

| | |
|---|---|
| **Minutes** | the share of minutes his role gets against what his level here expects; an ambitious man minds more |
| **A bigger club** | how far he is above the club's eleven — to an ambitious man only |
| **Money** | an offer short of his demand; more than he asked is welcome |
| **Somewhere else** | his loyalty, counting for more when other clubs would want him (75 or better, or better than his side) |
| **Security** | from 30, and more from 32, a man wants to know where he will be next year |

Leaning clearly one way he signs or refuses; in between he waits. In the last window before his deal
ends waiting is no answer, and he decides. On 30 June whoever has not signed leaves on a free, and
the news names the well-known ones and why.

Three seasons of the top five leagues (`TopLeaguesRunTests`): about 3,600–6,100 deals signed a year
against 165–416 refusals. Men of 78 or better leaving a top-five club on a free, retirements apart,
went from about 33 a season to 13–23 — mostly good squad players at big clubs who wanted to play
(Gakpo at Liverpool, Kulusevski at Tottenham, Xavi Simons), some over money at clubs with no room
(Ben White, Joe Gomez, Gallagher), and a few who wanted a bigger club (Alphonso Davies at Newcastle).
A refuser simply runs his deal down for now; part 3 is what lets his club sell him first.

**Your own players answer the same way** (`CareerGame.YourRenewal`, 2026-12-17). He takes a day over it
(docs/negotiation.md, 2026-12-22). Before a word about
money, an offer from their card goes through `Renewal.Answer` with the same inputs: the minutes he
has actually had (`PlayedShare`: his share of the club's last 15 matches he could have played in,
only since he joined, leaving out matches he missed hurt or banned, kept in `career_absence`)
against what his level here expects, how far he
is above your eleven, other clubs that would have him, his age, and the last-window rule. A wage
below what he asks is left to the haggle that follows; more than he asks still helps. He signs (the
wage talk goes on), **waits** (ask again from the next window's first day), or **refuses** (not again
for this deal; he leaves when it ends unless you sell him). A man whose request to leave you turned
down refuses, as at any other club. The answer is kept in `career_renewal` like everybody else's.
Before this, a player of yours signed whatever his situation if the wage was right.

**A clause instead of a no** (2026-12-22). A man whom only a bigger club keeps from signing names the
release clause he would sign with: 1.4 to 1.75 times his value, lower the more ambitious he is
(`ContractAsk.HisClause`). At every other club he signs with it; yours asks you, and refuses without it.
A better role you promise him counts for most of its minutes when he weighs how much he plays, less
from a manager who has broken more promises than he kept.

**Bigger clubs circling** (`ClubsCircling`). A man of yours with a year or less left, at least two levels
above your side, ambitious and not loyal, whom up to three bigger clubs could take as they are (a place
for him and his fee), is put in front of you once for each contract.

Not yet: the world's players are judged on their role's share of minutes rather than the minutes
they actually played, and nobody at another club has a mood that carries over between talks.

### 3. A transfer list for every club (built)
`CareerGame.Listing.cs`; schema 56 keeps every other club's list in `career_world_listed` (yours
stays `career_listed`, CareerGame.Selling). It runs on each Monday of a window, after the contract
talks and before anybody else buys or sells (`ListingWeek`):

- **Who goes on it.** Once a window each club but yours goes through its plan (part 1): a man it
  has no place for is listed; a man it needs again comes off. A surplus man of 21 or under is given
  that window to be loaned out (the AI loans, `CareerGame.Loans`) and is listed only if nobody took
  him. A man who turns down a new deal (part 2) is listed the moment he says so — his club would
  rather have a fee than nothing — and stays listed until he is sold or his deal runs out.
- **Who comes.** Each week a listed man has the chance a man on your own list has (45%) that a
  club comes in: one whose eleven puts him in its band (further below it for a young man,
  `SquadAges.Allowance`), with the fee in its transfer budget and his wage in its wage room, and
  not one that sold him lately without a reason to want him back. It has to have a place for him
  (`ListedPlace`): he would start, or be the cover behind a starter (the best two of his line for
  every place the shape puts there, three keepers), and a first team already as big as a squad
  takes only a man who would start — the same reading as its own plan, so a man bought off one
  list is not on the buyer's at the next. Most of his suitors are found in his own country and some
  abroad (see *Home and abroad* below). A club signs at most one man off the lists a week, and the
  buyer is any of the clubs that want him, not the strongest of them. It pays what is asked. Before
  this the buyer was one of the first twelve clubs below his level anywhere in the world, with no
  look at their squads: a club whose eleven stood just under a level and three was first in line
  for every man of that level on every list, and SC Poltava (71.9) signed 47 men of 69 from four
  continents in one January, three in four of whom its own plan listed again the next window.
  On a 2031 save one window Monday went from 2,620 moves (a club signing up to 24, 2,336 of them
  men below 75 crossing a border, 1,975 surplus at the buyer) to 1,065 (one a club, none abroad
  below 75, one surplus). And a club
  out shopping in the ordinary way (`Sign`) looks at listed men first and buys one at his price,
  without the seller's protections — a club does not guard a man it has put up for sale.
- **Home and abroad.** Most of what a club signs is from its own country, sixty to seventy in a
  hundred. Each time it shops it looks abroad with a chance that grows with its level
  (`AbroadShare`: an eighth at the bottom, a quarter in the middle, over half at the top), and only
  while foreigners are fewer in its senior squad than clubs of its level hold at the start of a
  career (`ForeignTarget`: about 12% for an eleven of 60, 16% at 66, 22% at 72, 35% at 78, 42%
  past 80, read off the world's squads). Abroad it sees the men other clubs have put up for sale;
  at home everybody. A man from another confederation is asked about half as often and ranked a
  level lower. Without the ceiling a club abroad, where everyone it saw was for sale, always found
  somebody and at home, where clubs guard their starters, often did not: four in five signings
  crossed a border. A January window on a fresh world: before, 11,012 moves, 38% at home, a club
  signing up to 65; after, 9,914 moves, 66.5% at home (80% below 60, 61–73% above), at most 9 a
  club, the squads' foreign share 20.4% to 22.3%.
- **Nobody came.** On the last Monday of a window a club decides whether to keep an unsold man or
  pay off half of what his contract still owes and let him go (`Listing.Releases`): only a club
  short of money or wage room, for a man whose wages count on its bill, who has had a window on the
  list and whose deal does not end soon anyway. A club at ease keeps him and waits.

Three seasons of the top five leagues: about 17,000–19,000 men on the world's lists at any time,
nearly all lower-league surplus; 1,400–4,600 a season sold off a list, at a median 0.88–0.95 of
what they opened at; 200–620 let go unsold. The men who would not sign now go for a fee — Gakpo
from Liverpool to Real Madrid, Joe Gomez to Barcelona, Gallagher to Dortmund, Ødegaard from
Arsenal to Betis for 65m — and men of 78 or better leaving a top-five club on a free (retirements
apart) fell from about 33 a season before any of this to 19, 9 and 1.

### 4. What a player costs (built)
`Sim/Listing.cs`. A listed man **opens at what he is worth** — `Economy.Value` for his level, age
and ceiling — times what his contract leaves a buyer (`Listing.ContractFactor`): all of it from
eighteen months up, 0.92 from twelve, 0.78 from six, 0.6 in his last months. Then, each window week
he goes unsold, the price comes down (`Listing.Asking`) — by 1.5% a week for a club at ease, faster
the more the club is short of wage room or money (`Listing.Need`: its bill over its budget, or a
balance below nothing) and the more of its bill his wages are — and no further than his deal makes
worth holding out for: 0.6 of the opening price with a year or more left, 0.45 with six months,
0.25 when he is about to walk, each lower still for a club in trouble.

The same contract factor sets **every fee in the game** (`CareerGame.FeeValue`): what a club asks
and pays in the world's market and your league's, a bid for one of your players and what you can
haggle it up to, what a club asks you for one of its men, and the price your own list suggests. A
man with eighteen months or more left costs what he is worth; over his last three windows he costs
less, and everybody knows his club is about to lose him for nothing. His **wages are not** moved by
it — what a man is paid follows what he is worth, not how long he has left — nor are his release
clause or a squad's value.

### 5. The player's own say (built)
`Sim/Wishes.cs` holds the rules, `CareerGame.Wishes.cs` reads them; schema 57 keeps every other
club's requests in `career_world_request` (yours stay `career_request`, docs/dressing-room.md).

**Asking to leave.** In the window review (part 3) each man a club still needs weighs what a man
weighs over a new deal — the minutes his level here expects and does not get, being better than the
side when he is ambitious, little to keep him when other clubs would have him — with no money on the
table, and leaning further before he asks than before he refuses to sign. He asks only when other
clubs would want him (`Wishes.AsksToLeave`). His club lets him go if it can do without him — he is
not in its eleven, or it has a man in his line within three levels of him — or if it needs the money
(`Listing.Need` 0.3 or more); then he is listed, at the price a club asks for one of its three best if
he is one. Otherwise it refuses, and a man refused does not sign a new deal there (part 2).

**Turning a move down** (`Wishes.AcceptsMove`). Whatever the clubs have agreed, a man goes only if he
wants to, and at every door: the world's market, your league's, a listed man's buyer, and your own
signings. He starts out willing and three things hold him back:

| | |
|---|---|
| **A step down** | a club more than three levels below him; an ambitious man minds it most, a man of 31 or more half as much |
| **Less money** | a wage under what he earns now. A buying club offers what he asks if its wage room allows, and otherwise what room it has |
| **A club that still wants him** | a loyal man is hard to prise from a club that has not listed him or let him go; a man it has put up for sale is keener to go |

For your own signings the money is argued over afterwards (`WageTalk`), so only a step down and a
club at home count; a man who will not come says why, and the talks end (`declined`).

**A move his club turned down** (`CareerGame.Suitors`, `career_suitor`). A club that bids for a man
offers him a wage with the fee. If his club keeps him — rejects the bid in the world's market or your
league's, or asks more than the buyer can pay, breaks off your talks for him, or you reject or leave unanswered a bid for one of yours —
and the move was one he wanted (`Wishes.WantsMove`: a bigger club for an ambitious man, or a good
deal more money, the more so past thirty, against what the club he is at means to a loyal man), he
does not forget it, so long as his deal has two years or less to run. He will not sign a new
contract there (part 2, or your own talks), so his club can sell him or lose him; and when his deal
ends he joins the club that wanted him on the wage it offered, as a free agent, if it can still pay
it. Your players and your bids follow the same rule both ways.

**Terms agreed before his deal ends** (`CareerGame.PreContracts`). In the last six months you can agree
terms with another club's man, and a bigger club can with one of yours: [negotiation.md](negotiation.md),
"Terms for the summer". When the deal ends that comes first, before a club that wanted him.

**Past his prime** (`Contracts.PastPrime`, `Renewal.Keeps`). From 31 a man's pay comes down a range
at a time — 95–100% of what he earns at 31 and 32, 85–90% at 33 and 34, 75–80% at 35 and 36, less
after — he asks the top of the range and his club opens where its need of him puts it. A star (83 or
more at his best, still 80 or more) takes no cut. Clubs whose owners bankroll them
(`ClubFinance.OwnerMoney`: Saudi Arabia, Qatar, the Emirates, the USA, Brazil, Mexico, Türkiye) and
the top division of his own country, or the club he started at, can reach above their usual band for
a man past thirty, and he weighs the money and home more than he did at 25 (`Wishes.AcceptsMove`).

### 6. Measuring it
`TopLeaguesRunTests` reports, per season and league: renewals agreed and refused, players listed,
sold off the list and at what share of their value, and every player of 78+ who left on a free with
the reason. Tests per rule, and a run of the top five leagues before and after.

## Order

1 first — everything reads it. Then 2 and 3, which touch different files and can go side by side
(2: `CareerGame.People.cs` and a new renewal file; 3: the two markets and `CareerGame.Selling`).
3 waits until the world-market rework another session has in `CareerGame.WorldMarket.cs` is
committed. 4 builds on 3, 5 on 2 and 3, 6 runs throughout.

## Still open

- What a club's need for money is read from (balance, wage bill against budget, budget for next
  season) — docs/economy.md has the pieces.
- Morale is kept only for your club; the rest of the world's players are judged on playing time and
  personality, without a stored mood. Whether that is enough is to be seen in part 6.
