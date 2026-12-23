# Transfer deals, agents and contract terms: plan

Status: **planned 2026-12-15, decisions taken 2026-12-22.** Of this plan only the first half of §5
is built (your players answer a renewal by `Renewal.Answer`). It answers the gaps listed in
[gaffer-comparison.md](gaffer-comparison.md) under *Transfers (yours)* and *Contracts and agents*,
plus items 9 (your bids are answered at once) and 11 (an insulting bid does not end the talks) of
*may not work as wanted*.

**What the world-market work has changed since this was written**
([world-market-plan.md](world-market-plan.md)). Where a section below disagrees, this list is right:

- Bids, loans and answers work on any day. Out of a window the deal waits in `transfer_agreed` and
  the player moves when the window opens (`Engine/CareerGame.Agreed.cs`).
- The rolls are gone: the rival's snatch and existence, the bid chances, the appetite in
  `CeilingFor`. A rival now signs him after you have gone back to his club twice (`RivalWaits`);
  §6.1 still replaces that count with the rival's own answer day.
- A release clause is written for a club's key men at three times their value
  (`Contracts.ReleaseClause`), not by a 35% roll.
- Loans have a working option to buy (`Engine/CareerGame.LoanOptions.cs`).
- Line numbers below are those of 2026-12-15.

Read with [negotiation.md](negotiation.md) (the stance, patience, clock and rival),
[contracts.md](contracts.md) (squad plan, renewals, lists, wishes, suitors),
[selling.md](selling.md), [loans.md](loans.md), [transfers-search.md](transfers-search.md) and
[conversations.md](conversations.md). Paths are relative to the solution folder;
`Engine` = `FootballLifeModing.Engine`, `UI` = `FootballLifeModing.Ui/career/app`.

## The rules this plan keeps

- **Small.** Each feature is a step in a dialog that exists already (the negotiation dialog,
  `UI/shared/negotiation-dialog.ts`; the offer steps, `UI/shared/offer-dialog.ts`), a popup at the
  moment it matters, or a line on a screen that exists. The only new popups are *the medical*, *deadline day* and *the
  unveiling*. There are no new tabs.
- **Factors, not dice.** Every answer below is read off things the world already keeps: keenness
  (`SellKeenness`, `WageKeenness`), the squad plan (`PlanOf`), `Personality`, `Listing.Need`,
  `career_strength`, budgets, `player_season`, the clock. Where today's code still rolls dice on
  the same question, the plan says so and replaces the roll (see *Dice this plan removes*).
- **The haggle stays one number.** `Haggling` (`Engine/Sim/Haggling.cs`) argues over one figure
  where more is better for the side holding it. Every new term is turned into money *as that side
  counts it* before it reaches `Haggling.Weigh`, so the haggling code itself never changes. A
  €10m fee with €4m of add-ons is not €14m to a seller. It is €10m plus what the seller expects
  the €4m to come to.
- **No manager wages.** Nothing here touches your own pay. Player wages, bonuses and agents'
  fees are club money (wage budget and transfer budget) and are in scope.
- **Mockups first.** The screens that need one are listed at the end. None are drawn here, because
  other planning sessions are numbering artboards on the same canvas at the same time.

## What other plans own

Several of the gaps touch areas that other planning sessions are covering now. This plan uses them
but does not design them:

| Thing | Owner | What this plan needs from it |
|---|---|---|
| Rumour mill, journalists, a newspaper, saga stories | news-stories plan | a hook to post "bid leaked", "deadline-day collapse", "record signing" as stories |
| Injury history on the profile | player-past plan | a per-player list of past injuries (days out, when) for the medical; works without it, at lower quality |
| Club money: where fees and instalments land in next season's budgets | club-money plan | instalments owed and add-ons expected as *committed spend* in the 30 June budget formula (`Engine/CareerGame.Finances.cs`) |
| World market's own pre-contracts and AI loans | world-market plan | the world's clubs signing expiring men from 1 January (the *Bosman* section below says only what touches you) |
| Physio and medical staff | squad-staff plan | the medical reads the physio's quality (`Coaching.Physio`, `Engine/Sim/Training.cs`) |

---

## 0. Two foundations

Two pieces of groundwork come first, because almost everything else stands on them.

### 0a. A deal is a package, not a fee

**Today.** `Offer(playerId, fee, wage, years)` (`Engine/CareerGame.Club.cs:398`) carries the whole
deal. A bid for one of yours is one `fee` in `transfer_offer`. `Move(...)`
(`Engine/CareerGame.Market.cs:30`) writes one `transfer` row with one `fee`.

**Change.** One record, `DealTerms`, passed beside the fee wherever a deal is made, and one table
for the parts of a deal that live on after it is signed.

```
DealTerms      fee now · instalments (seasons) · add-ons[] · sell-on % · loan option/obligation
ContractTerms  wage · seasons · role · release clause · appearance bonus · goal bonus · agent fee
```

```sql
-- every promise of money a signed deal leaves behind; read on every move and each matchday
CREATE TABLE IF NOT EXISTS career_deal_clause (
  id INTEGER PRIMARY KEY,
  transfer_id INTEGER NOT NULL,            -- the transfer row it came with
  player_id INTEGER NOT NULL,
  kind TEXT NOT NULL,                      -- 'instalment' | 'apps' | 'goals' | 'honour' | 'sell_on'
  payer_club_id INTEGER NOT NULL,
  payee_club_id INTEGER NOT NULL,
  amount INTEGER,                          -- money for instalment/apps/goals/honour
  share INTEGER,                           -- percent, for sell_on
  threshold INTEGER,                       -- apps or goals needed; competition id for honour
  due TEXT,                                -- instalments: the day it falls due
  status TEXT NOT NULL DEFAULT 'open',     -- open | paid | lapsed
  settled TEXT
);
```

Only deals in which **you** are one side write clauses. The world's own deals stay one step, as
[negotiation.md](negotiation.md) "What is not modelled" says. That keeps ten thousand moves a window
from writing clause rows nobody will read. A clause you are owed after you have left the club stays
with the club, because it was the club's deal.

`transfer_offer` gains `terms TEXT` (JSON `DealTerms`) so a bid for your player can carry
instalments and a sell-on, and `career_bargain` gains `terms TEXT` for the package as last offered.
Those two are `ALTER TABLE`s: **schema 66**.

### 0b. Answers take days

**Built 2026-12-22**, from mockups 125–129; how it works now is in [negotiation.md](negotiation.md).
Where it differs from the design below: offers live in a table of their own, `career_sent`, so no
schema bump was needed and the talk itself has no `waiting` status; the code is
`Engine/CareerGame.Replies.cs`. The rival is settled on your answer day, not on a day of its own. On
the window's last day everybody answers at once, until deadline day (§6) gives it rounds. The insulting
bid is built with it. Not built yet: the agent's extra days (§3).

This is item 9. Your bid is answered inside the call that makes it, while a club's bid for your
player waits seven days (`OfferDays`, `Engine/CareerGame.Market.cs:24`). That makes pushing a free
action. It also makes deadline day and stalling impossible, because there is no time for anything
to happen in.

**Change.** An offer is **sent**. The other side answers on a day the engine works out when the
offer is made, and the answer lands in the inbox as an alert that stops *run to*. Until it comes,
the talk is `waiting` and you cannot push it again. You can withdraw it.

How long they take is read off why they would take long:

| | days |
|---|---|
| a keen seller (keenness ≥ 0.6) or a free agent with no club | next day |
| an ordinary club | 2 |
| a firm club (`Stance.Firm`) | 3 |
| the fee is more than a quarter of the seller's own transfer budget (a board decision) | +1 |
| another club is in for him (`rival_club_id`) and the seller is waiting to hear from it | +2, the *stall* (§6) |
| his agent drags it out to draw other offers (§3) | +1 or +2 |
| the window's clock | never past its last day. Inside 3 days everything is answered the next day, and on deadline day in the next round (§6) |

A player's answer to the wage follows the club's by one day, or comes on the same day on deadline
day.

**Data.** `career_bargain` gains `answer_due TEXT` and `status = 'waiting'`. The daily loop
(`Engine/CareerGame.cs`, beside `ExpireOffers` and `RemindAnswersDue`) runs `AnswersComing(d)`,
which plays each due answer through the existing `Push` (`Engine/CareerGame.Bargaining.cs:160`)
exactly as `Offer` does now.

**Engine.** `Offer`, `Talk` and `Borrow` split into *send* (checks, `BeginTalk`, `answer_due`) and
*answer* (today's body from `Push` on). The API call returns `"sent"` with the day. The rival's
16%-a-push snatch (`Snatched`, `Bargaining.cs:466`) becomes the rival's own answer day (§6).

**UI.** The negotiation dialog keeps its log of lines. A sent offer adds a line, *"Sent. They will
come back to you by Thursday."* The answer arrives as a message whose card opens the same dialog at
the new line. Transfers → Bids gets a lane for **your** waiting offers, above the bids for your
players.

**Decided:** a renewal with your own player takes a day too. A free agent's answer comes the next day.

---

## 1. Deal terms when you buy

**1.1 to 1.3 built 2026-12-22**, from mockups 130–133; how they work now is in
[negotiation.md](negotiation.md). Different from the plan below: terms are a step of their own after
the fee, a trophy is any title (league, cup or continental) and its kind is `trophy`, later parts come
off the new budget on 1 July rather than before it is handed out, and add-ons are only for you to
offer when you buy. 1.4 to 1.6 are not built.

### 1.1 Add-ons (appearances, goals, a trophy)

**What.** Part of the fee is paid only if something happens at your club: *€2m after 25
appearances*, *€1m after 15 goals*, *€3m if you win the league*. You offer them in the fee step;
the seller weighs them.

**From factors.** The seller counts an add-on at what it thinks it will come to. That is read off
facts, not a guess:
- **Appearances**: his level against your eleven (`StatusIn` on your squad), which gives the share of
  matches a man of that standing plays (the same share the dressing room's minutes topic uses).
  A man who would start for you is worth nearly all of an appearance add-on. A backup is worth
  little of it.
- **Goals**: his goals per 90 over his last two seasons (`player_season`), times the minutes above.
- **A trophy**: your club's strength against its league (`career_strength` rank), the same read the
  board's objective uses.

A seller with `Listing.Need` (needs money now) counts add-ons for less, because it wants cash today.
So `counted = Σ amount × likelihood × (1 − 0.5 × need)`, and `Weigh` sees `fee + counted`. The
messages say it in words: *"they count your add-ons at about €1.5m: they do not see him playing
every week for you."* As everywhere else, the figure they would settle for is never shown.

**Paying.** `career_deal_clause` rows of kind `apps`/`goals`/`honour`. They are checked after each
match day for the player at your club (`player_season` summed since the transfer date) and on the
day a competition is decided. A trigger pays from your **balance and transfer budget** with an inbox
line. The clause lapses when he leaves you, or after the contract he signed ends.

**Engine.** `Engine/CareerGame.Club.cs` (`Offer`), `Engine/Sim/Haggling.cs` untouched, a new
`Engine/Sim/DealTerms.cs` (the counting) and `Engine/CareerGame.DealClauses.cs` (rows, triggers).
Triggers hook into the matchday write-up (`Engine/CareerGame.Matches.cs:248`, where `player_season`
is written) and into season write-up.

**UI.** The fee step of the offer dialog gets a second line, **Add-ons**: a pick list of three
kinds, each with a stepper for amount and threshold. It stays a stepper list, with no big option
cards.

### 1.2 Instalments

**What.** The fee is paid over one to four seasons instead of at once.

**From factors.** Only this season's instalment comes out of your transfer budget now. The rest is
owed. The seller counts later money at a discount that follows **its** need for money
(`Listing.Need`): a club at ease takes instalments almost at face value, and a club in trouble
wants cash today and counts each later season at up to 20% less. A seller with no need at all and a
rich buyer (you) counts them at about 5% a season.

**Data.** `career_deal_clause` rows of kind `instalment` with `due` dates, each one 1 July of the
following seasons. The budget formula on 30 June (`Engine/CareerGame.Finances.cs:489-500`) takes
instalments due next season off next season's transfer budget **before** it is handed out. That
is the club-money plan's hook (see the table above). A club you leave keeps paying. A club that
cannot pay goes into debt as it would with any bill.

**Open:** when you are sacked, do instalments owed by your old club say anything about you in the
next job interview? The plan says no.

### 1.3 Sell-on clause (both ways)

**What.** A share of a future fee goes to the club that sold him.

**When you buy.** A seller may *ask* for one. That follows from factors: it asks when he is 23 or
under and his ceiling is above his level (it is selling a future), and it asks for more the bigger
that gap. You may also offer one to lower the fee. The seller counts a sell-on at
`share × (his value at his ceiling − fee)`, discounted by how far off that is (years to 26). A
man already at his ceiling makes a sell-on worth nothing to a seller, and the dialog says so.

**When you sell.** You add a sell-on to your counter on a bid (`CounterOffer`,
`Engine/CareerGame.Market.cs:414`). The buyer's ceiling (`TransferRules.Ceiling`) drops by the
same expected value, counted from its side, so a sell-on costs you fee today. When he is later
sold anywhere in the world, `Moved` (`Market.cs:38`) looks up open `sell_on` rows for the player
and pays the payee `share × (fee − fee paid for him)`, nothing when that is not a profit. This is the one place the world's own deals read a
clause, and it is one indexed look-up per move.

**Decided:** a share of the **profit**. You buy him for €10m with a 20% sell-on and later sell him
for €30m: the profit is €20m, so his old club gets €4m. Sold for €10m or less, it gets nothing.

### 1.4 Setting a release clause

**Built 2026-12-22**, with §1.5 and §5, from mockups 134–137; how it works now is in
[negotiation.md](negotiation.md) and [contracts.md](contracts.md), part 2.

**What.** When signing or renewing one of yours, you may write a release clause into his contract.
Today you can only pay a clause (`Club.cs:423`), your signings get none (`Move(..., null, ...)`,
`Club.cs:509`), and every other club's clause is a 35% roll of 2–4× value (`Contracts.ReleaseClause`,
`Engine/Sim/People.cs:176`).

**From factors.** A clause is something a player wants when he has leverage: he is ambitious, and he
is better than your side (the same two things that make him want a bigger club in
`Wishes.WantsMove`). Such a man **takes less money for a clause**: the lower the clause against his
value, the larger the discount, up to the most `WageGiveaway` allows. A loyal man at a club he is
happy at is indifferent and gives nothing for it. So a clause is a trade you choose: a cheaper
wage, or a renewal he would otherwise refuse (§5), against the risk of losing him at that price.

**Triggered by the world.** A clause binds both ways. When a club's ceiling for one of your men
(`CeilingFor`) reaches his clause, and it wants him (it is a club `BidForYours` would draw), it
pays it. You get a *"clause met"* alert with no accept or reject buttons. Then only **he** decides
(`Wishes.AcceptsMove`, and `WageTalk` with the buyer). Nothing like this exists today, so a clause
of yours cannot cost you anything.

**The world's clauses.** The 35% roll is replaced: a clause is written when the player had leverage
at signing (above the buying club's strength and ambitious), at the 2–4× range read from how far
above.

**UI.** One more line in the contract step: **Release clause: none / €X** on a stepper.

**Decided:** no country writes a clause into every contract. Leverage is the only reason for one.

### 1.5 Squad role as a term

**Built 2026-12-22** (see §1.4).

**What.** You promise him a role when he signs or renews (key, regular, rotation, backup; youth
for 20 and under). It is already stored, because `contract.status` exists, but it is computed
(`StatusIn`, `Engine/CareerGame.People.cs:118`) and never chosen.

**From factors.** The role decides what he asks (`Contracts.Wage` already prices by
`SquadStatus.WageFactor`) and what he expects to play. The minutes topic already measures him
against the minutes "his standing expects", and his standing *is* `status`. So letting you pick
the role costs almost nothing new. Promise him **more** than his level makes him in your squad and
he asks for less money, or signs where he would not have. Then he holds you to it. Promise **less**
and an ambitious man asks more or will not come.

**Being held to it.** A role is a standing promise. At the half-season and season write-ups, a man
well short of his role's minutes counts it as a broken promise. That uses the existing promise
machinery (`career_promise`, [dressing-room.md](dressing-room.md)): a morale word, and a reason in
`Renewal.Answer` and `Wishes.AsksToLeave`.

**UI.** One line in the contract step: **Role**, a stepper over the five roles, with his own read
next to it ("he sees himself as a regular here").

### 1.6 Player bonuses (appearance, goal)

**What.** Part of his pay comes per appearance and, for a forward or attacking midfielder, per goal.

**From factors.** As with add-ons, he counts a bonus at what he expects it to bring: his role's
minutes share, and his goals per 90. A man of high determination counts it at more of its face
value, and a nervous one at less. The wage talk weighs `wage + counted bonuses per week`, so
`Haggling` is unchanged. The club pays bonuses from its wage bill as they are earned, checked on the
same matchday hook as add-ons.

**Why bother.** It is the lever that lets a club with little wage room sign a man who wants more
than it can promise every week. The wage budget check (`Offer`, `Club.cs:418`) uses the wage plus
the bonuses it **expects** to pay.

**Data.** `CREATE TABLE IF NOT EXISTS career_contract_bonus (player_id PK, appearance INTEGER, goal INTEGER)`,
for your players only. It is dropped when he leaves.

**Decided:** built, last in the order.

---

## 2. Medicals that can fail

**What.** A deal agreed on fee and wage is not done until he passes a medical. It takes one day
(two when he is in another confederation). Until then he is not yours.

**From factors.** A medical finds what is there; it does not roll for it.

| What the medical sees | What happens |
|---|---|
| He is injured now, with more than a fortnight to go (`player_state.injured_until`) | **Fails.** The deal is off, and you may come back once he is fit, at the price of the day |
| Injured now, a fortnight or less | Passes with a note |
| A history of long injuries (player-past plan), or a low `InjuryResistance` past 30 | **Concerns.** You choose: go ahead, ask for a lower fee (the seller's answer is a normal `Push`, and a keen seller takes some of it), or walk away with no cool-off |
| Nothing | Passes |

**How much it sees** follows from your physio (`Coaching.Physio`): a good one reads a weak
history as *concerns*, while a poor one passes him and you find out later. That is the one place
your staff decide the outcome, and it is honest. The man was injury-prone either way.

**Data.** No table. The talk row's `status = 'medical'` with `answer_due` is the day of the medical.
The result is a message.

**Engine.** Between the wage agreed and `Move` in `Offer` (`Club.cs:503-509`), and in `Sell`
for your own player sold abroad (his medical at the buyer can fail the same way, which loses you
the fee). New `Engine/Sim/Medical.cs`.

**UI.** A small popup, **The medical**, only when there are concerns: what the doctor found, three
answers. A pass or a plain fail is an inbox line.

---

## 3. Agents

**What.** Every player is represented. You never meet the agent as a screen. The agent is the voice
in three moments that exist already: signing (a fee for the agent), renewal talks (pressure), and
a conversation the player raises (a raise, or a client to offer).

**Who he is.** No table of agents. A player's agent is worked out from the career's seed and the
player's id, as `Personality.Of` is, so it costs nothing to keep. It has two traits:
- **Greed**, 0–100, how hard he pushes for money and fees;
- **Reach**, how many clubs he talks to, which follows the player's level (a star's agent knows
  every big club).

He has no name and belongs to no named agency (decided): he is always "his agent".

### 3.1 The agent's fee

Paid by the **buying** club from its transfer budget, on top of the fee:
- on a transfer: a share of the fee, 3–10% by greed;
- on a free transfer or a pre-contract: a larger sum, a number of weeks of the new wage
  (8–26 by greed and his level), because there is no fee to take a share of;
- on a renewal: a smaller sum, 4–12 weeks.

The fee is **argued** in the wage step as a second figure, with the agent's own stance (base
keenness from greed) so the wage and the agent's cut can be traded against each other. *"His agent
wants €1.2m. He will take €900k if the wage goes to €48k."* That is two stances, not one sum,
because the player and the agent are different people. A high-greed agent who is refused his cut
can break off the whole talk even when the player was happy. That is the classic story, and here it
comes from a trait the user can learn.

**Engine.** `WageTalk` (`Engine/CareerGame.Bargaining.cs:372`) gets a sibling `AgentTalk`. The
talk kind `"agent"` goes into `TalkKinds`. `MoveMoney` takes the agent fee off the buyer's balance
and transfer budget.

### 3.2 Pressure during renewals

The agent hardens the player when there is something to harden him with, never otherwise:
- clubs that could take him and are bigger than yours (the *interest* read in §5) give him a
  rival to name: *"his agent tells you Atlético would pay him €60k"*. The rival is real, and the
  figure is what that club's `Asks` would give him;
- a greedy agent drags a renewal out (`answer_due` +1–2 days) when the clock is long, to see who
  calls.

This replaces nothing. The contract rival already hardens (`RivalHardens`), and the agent is the
voice of it.

### 3.3 In-form raise requests

A new **player** topic in `Engine/CareerGame.ConversationTopics.cs` (`Topics.Raise`), raised by his
agent when:
- his average rating over the last ten rated appearances (`player_season.rating_sum/rated`, this
  season) is clearly above what his level expects, **and**
- he is paid under the going rate for the role he is now playing (`Contracts.Wage` for the
  status his minutes show, against his contract's), **and**
- he has two years or more left. With less, it is a renewal (`Topics.Contract`), which exists.

Greed decides how far into a good run he asks, and ambition decides how much it stings to be told no.
The answers are the usual shape of a conversation ([conversations.md](conversations.md)): open talks
(the negotiation dialog, kind renew), promise it in the summer (a pledge judged then), or refuse.
How he takes a no follows his personality and lands in `Renewal.Answer` and `Wishes.AsksToLeave`.

### 3.4 Offering free-agent clients

On a window Monday, or the week after a long injury in your squad, an agent whose client is a free
agent and **fits one of your needs** (`SquadNeeds`, `Engine/CareerGame.TransferSearch.cs:289`) and
**would come** (`Wishes.MoveScore` ≥ 0) offers him to you: one inbox message with the player card,
*"his agent says he would sign for €18k and a €300k fee to the agent."* At most one a fortnight. An
offer you ignore lapses in a week. Accepting opens the negotiation dialog at the wage step, already
open.

Agents offer only what exists, so this cannot invent players. On a fresh world there are few free
agents, and most offers come in late summer when contracts have run out.

**Decided:** no names. Agents offer free agents only, not players under contract who want out (the
plan's own proposal; the user did not object).

---

## 4. Pre-contracts and Bosman moves

**What.** In the last six months of a player's contract you may agree terms with him directly, with
no fee, and he joins you when it ends.

**Most of it exists.** `career_suitor` (`Engine/CareerGame.Suitors.cs`) already holds *"joins this
club on this wage when his deal ends"* and `JoinSuitors` carries it out. Today it is written only
when his club turned a bid down and he minded. A pre-contract is the same row, written because he
**agreed**.

**From factors.** Whether he talks to you at all is `Wishes.WantsMove` (a bigger club, more money,
against what his club means to a loyal man), plus his club's own renewal stance: a man who has
already turned down his club's renewal or is refused a new deal (`career_renewal`) is open; a man
whose club is still talking to him and who is minded to stay is not. Then wage and agent fee are
haggled as for a free agent (`WageTalk`, `AgentTalk`). He decides on his answer day like anybody.

**Your own players.** The reverse holds. A man of yours inside his last six months who has not
renewed, and whom a club wants (it has a need in his line and the money: the same read as
`BidForYours` without the dice), may sign a pre-contract there. You get an alert, *"he has agreed
to join Porto in the summer"*. From then on he will not renew, and you may still sell him in
January for whatever a buyer pays for a man with months left (`FeeValue`).

**Data.** `career_suitor` gains `agreed INTEGER DEFAULT 0`, `years INTEGER` and `agent_fee INTEGER`
(schema 66 with §0). An agreed row cannot be overwritten by a later `Turned`.

**Engine.** `Suitors.cs` (`Agree`, and `JoinSuitors` reading `years`). The offer path in
`Club.cs:Offer` gets a `precontract` branch for a man with a club whose deal ends within six months
and the window **closed or open**. A pre-contract needs no window, because nothing moves until the
contract ends. The world's clubs doing the same among themselves belongs to the world-market plan.

**UI.** On the player's card in Transfers, a man with six months or less shows **Talk to him now
(pre-contract)** in place of *Make an offer*, opening the negotiation dialog at the wage step. The
squad page marks your men who have agreed elsewhere.

**Decided:** one six-month rule everywhere, between two clubs of the same country too.

---

## 5. A star who will not renew while bigger clubs circle

**Built 2026-12-22** (see §1.4), except the pre-contract, which is §4.

**What.** Today he refuses only after you turned a bid down (`Turned`, the suitor row). The world's
players already weigh "other clubs would want him" in `Renewal.Answer`, but your own players do
not: their talks are the negotiation dialog with no reasons (contracts.md part 2, "Not yet").

**Change, from factors.**
1. Your players' renewals use `Renewal.Answer` (`Engine/Sim/Renewal.cs`) as the world's do
   (minutes, a bigger club, money, somewhere else, security), with the money part replaced by your
   haggled wage.
2. A new read, **interest**: how many clubs bigger than yours could take him and have the money,
   the query `RivalFor` (`Bargaining.cs:442`) runs, without its dice. With one year or less left,
   interest weighs on an ambitious man much more, and the agent names those clubs (§3.2).
3. Then the story plays out from what you do. You can:
   - **meet him**: a role promise (§1.5), a **release clause** (§1.4: the compromise an ambitious
     man takes), or more money;
   - **sell him**: list him, or answer the bids that interest brings (§7);
   - **run it down**: from 1 January he can agree a pre-contract with one of those clubs (§4) and
     leave on a free in the summer.

Nothing is scripted. A loyal star at a club near his level signs. An ambitious one at a club below
him, with Real Madrid able to pay, does not, unless you give him the clause.

**Engine.** `Engine/CareerGame.People.cs` (`Talk`, `:148`) calls `Renewal.Answer`. Interest is a new
`Interest(playerId, d)` beside `RivalFor`.

**UI.** No new screen. The renewal dialog's line from him says why, in words. An expiring-contract
reminder (`People.cs:186-215`) names the man whose agent says he is waiting.

---

## 6. Talks: stalling, deadline day, a collapse

### 6.1 Stalling

Covered by §0b. A seller with a rival in stalls (+2 days) to hear the rival's number, and a greedy
agent drags it out. You see it as *"they have not come back to you yet: Benfica are in for him
too."*

**The rival, without the 16% roll.** The rival is still drawn from the clubs that could take him,
but **once, with no roll** of whether there is one: the club that wants him most (need in his line,
budget). Its offer to the seller is its own ceiling, worked out as `CeilingFor` does for a bid on
your men. On the seller's answer day, if the rival's ceiling beats what you have offered and the
player would rather go there (`Wishes.MoveScore` for both clubs), the rival signs him. Otherwise
the rival is out. So pushing is still a decision, but now you can see why you lost him: they paid
more, or he preferred them. With a package (§1) you can now **outbid** a rival, which
negotiation.md lists as missing.

### 6.2 Deadline day

**What.** The last day of a window plays in **three rounds**: morning, afternoon and the late
evening before it shuts. Answers due that day, late bids and collapses come round by round, and you
answer between them. The rest of the year stays one step a day.

**From factors.** Late bids come from clubs whose need is still unfilled on the last day. That is the
world market's `Needs` read after its last Monday, and the clubs that kept a listed man of yours in
their band. Not dice: a club short of a left-back that has the money bids for the left-back you
listed.

**Engine.** The day loop runs `DeadlineRound(d, round)` three times on the window's last day
(`Engine/CareerGame.cs:718-722`, where the deadline message is sent now), each running due answers
(§0b), late bids (`BidForYours` with the factor read) and late world deals. *Run to* stops at the
day and does not run through it.

**UI.** A popup, **Deadline day**, opens on the morning of the last day of each window: your open
talks with their state ("waiting, answer this afternoon"), bids for your men, and a log of the day's
deals in your league. X advances to the next round. It replaces today's inbox message
(`CareerGame.cs:720`) and closes with the window.

**Decided:** three rounds.

### 6.3 Deadline-day collapse

**What.** A deal agreed on the last day can fall through after it is agreed.

**From factors**, never a roll. It collapses only when:
- **the medical cannot be done in time**: agreed in the late round, or in the afternoon with a
  two-day medical (another confederation). It is simply too late, and you are told so when you
  agree;
- **the seller's replacement fell through**: a seller with no cover for him (`Spare` is false,
  `Market.cs:230`) agrees only **subject to signing a replacement**. That is said when it agrees.
  It looks for one in the same rounds. If it does not find one by the last round, the deal is off;
- **you cannot pay**: an add-on or agent fee agreed in one talk and another signing in the same day
  that took the budget below it.

**Data.** `career_bargain.status = 'conditional'` with `why` holding the condition.

**UI.** A line in the deadline-day popup and an inbox alert, plus a news hook for the news-stories
plan.

### 6.4 Insulting bids (item 11)

**Today.** Under 60% of what they would take is *Rejected*, costing two goes. Only two in a row ends
a reluctant club's talk (`Haggling.cs:72,191,197`).

**Change.** A bid under **half of what they would take**, to a seller whose keenness is below the
middle (`Haggling.Middle`), ends the talk at once with the 21-day freeze. That is a club that did
not want to sell, being told its player is worth half. A keen seller still only counts it as a
lowball. The wage side has the same rule: a wage under 70% of what he earns now, to a man who is
not keen, ends it. This is one change in `Haggling.Weigh`, with a test per case.

---

## 7. Selling: a bidding war, and leaking a bid

### 7.1 A bidding war for your player

**Today.** One pending bid per player (`BidForYours` skips a player with a pending bid,
`Market.cs:161`). The counter moves one club up to its own ceiling (`TransferRules.Counter`).

**Change.**
- **Several bids at once.** A second club bids when it has the same reasons as the first (a need
  in his line, a budget that covers his value) and knows he is available: he is listed, a bid has
  been leaked (§7.2), or interest (§5) is high. The pending-bid exclusion becomes "one bid per
  **club** per player".
- **Telling them.** On a player with two or more bids, a new answer, **Tell them there is another
  bid**: each club answers on its day (§0b) with `min(its ceiling, the other's bid + a step)` or
  steps out. It is an English auction you drive one round at a time. It ends when one club is
  left, or when you accept one.
- **The player has a say**: if he wants one club (`Wishes.WantsMove`), taking the other's higher
  bid unsettles him ("he wanted Milan"). That is a morale word and the suitor row as today.

**Ceilings without a roll.** `CeilingFor` (`Market.cs:449`) draws an *appetite* per bid
(`Seeded.Rng(c.Seed, 11, o.Id)`). This is replaced by facts: how much he would improve their eleven
in his line, their budget headroom, how their manager's style fits his position (`style.Fit`), and
the window's clock. Two clubs then bid against each other for reasons you can read in the messages.

**UI.** Transfers → Bids already shows one bid at a time, soonest deadline first. Bids for the
same man group under him, with one more answer (Y: *tell them*). The negotiation dialog, kind
`sell`, shows each club's last figure.

### 7.2 Leaking a bid to the press

**What.** On a bid for your man, **Leak it**. The world hears he is available and at what price.

**From factors.** What follows is read off who is listening, as with any public word
([conversations.md](conversations.md)):
- **other clubs**: those with a need in his line and the money bid within days (§7.1). A player
  nobody else needs draws nobody, and the leak was a bluff the market called;
- **the bidder**: a club well under its ceiling raises sooner. One already at its ceiling withdraws
  ("they do not negotiate in the papers"). Its margin decides which, and the assistant's read tells
  you roughly, in words;
- **the player**: a loyal man who reads he is being shopped takes a morale word. An ambitious one
  whose bidder is bigger starts wanting the move (the suitor row once you then refuse);
- **the supporters**: a favourite being shopped costs goodwill as a sale would, at a fraction
  (`FansOnSelling`, [fans.md](fans.md));
- **the press**: next week's question is about him (the existing `Topics.Rumour`).

One leak per player per window. The story goes to the news-stories plan as a rumour item.

**Engine.** `Engine/CareerGame.Market.cs` (`LeakOffer(offerId)`), reading `CeilingFor`, `Interest`
and `FansOnSelling`. The press topic is in `ConversationTopics.cs`.

**UI.** One more answer on the bid (Transfers → Bids), with the assistant's read before you press it.

---

## 8. Search: a loan list, one club, a value filter

Small, and all in `Engine/CareerGame.TransferSearch.cs` (`SearchQuery`, `:454-460`) and
`UI/shared/search-filters.ts`.

- **A loan list.** Other clubs do mark men for loan: a surplus man of 21 or under is "given that
  window to be loaned out" (`career_world_listed.waiting`, `Engine/CareerGame.Listing.cs:23,121`).
  `Availability = "loan"` lists them, and transfers-search.md's "no loan-listed filter" goes.
  Their row's fee column reads *loan*. A on the row opens the loan offer (`?kind=loan`).
- **One club.** `ClubId`, picked from a club search popup (the Transfer Centre's club search,
  reused). With one club picked, the results show that club's whole squad as you see it, which
  also gives "browse another club's youngsters" from the scouting gap for free.
- **A value filter.** `MinValue`/`MaxValue` on **value as your scouts read it** (`ValueAsRead`), not
  the fee, with the range's middle as the value. The doc already explains why value and fee differ.
  Steppers, as the fee is.

No open questions here.

---

## 9. Signing: the unveiling and a record signing

**What.** A signing is an inbox `MoveCard("signed")` today (`Club.cs:513-514`). It becomes a
popup, **The unveiling**, for a signing worth one: he goes straight into your eleven, the fee is a
club or league record (the Transfer Centre already works this out), or he is 80 or more. Anyone
else stays an inbox card.

**What it shows.** The contract on paper: fee, instalments, add-ons, sell-on, wage, bonuses,
seasons, role, release clause, agent's fee. Then what the world makes of it:
- **the supporters**: a new small factor in [fans.md](fans.md) terms, read off facts. A signing
  well above the squad's level, or a record, lifts the crowd's mood a little. A man from a derby
  rival, or one who once refused you, splits it. Neutral for an ordinary signing, as every fan
  factor is neutral at 60. The crowd's figure for paying a lot for a man already exists ("knows
  what was paid", the jeers threshold), so a record signing is also a man the crowd will turn on
  faster;
- **the record**: *"the most Feyenoord have ever paid"*, which counts from the career's start as
  the Transfer Centre does;
- **the board**, one line, only when the fee was over its patience (a board plan hook).

**Data.** No new table. The record is read from `transfer` as the Transfer Centre reads it. The
fan effect is one line in the fans code (`Engine/CareerGame.Fans.cs`).

**Engine.** `Move` sends a `MoveCard("unveiled")` with the full terms when the test above holds.
A shirt number is not on the paper, because editable numbers belong to the match-day area.

**Decided:** yes, through `Topics`, and only for a record signing.

---

## Cut or merged, and why

| From the list | Decision | Why |
|---|---|---|
| Stalling, and agents dragging talks out | **merged** into §0b (reply days) | they are the same thing: an answer that takes days, and why |
| Rumour mill, journalists of varying reliability | **left to the news-stories plan** | this plan only posts the facts (a leak, a collapse, a record) as hooks |
| Contract paper as its own screen | **merged** into the unveiling | one popup, not a document viewer |
| Ceremony as an animation or press event | **cut** to a popup plus one press question | keep-features-small; nothing in FL26 to export it to |
| Agent as a person you phone, agent screen, agent relationships | **cut** | the agent is a voice in the existing moments, with two traits; no screen, no relationship number |
| Image rights, loyalty bonus, signing-on fee to the player | **cut** | more numbers that do the same job as the wage; the agent fee covers the free-transfer case |
| A player taking a cut of the fee | **cut** | same reason; the agent fee is the cut |
| Add-ons for *your* sales (you receiving them) | **kept, but second** | the same clause rows work both ways; the buyer's ceiling counts them as the seller's does |
| Instalments for the world's own deals | **cut** | ten thousand moves a window would carry rows nobody reads (the same reason as negotiation.md) |
| Deadline-day screen as a page | **a popup** | it lives for one day a window |
| Rival snatch at 16% per push | **replaced** (§6.1) | a roll; now the rival's own ceiling and the player's preference |
| Release clause roll 35% | **replaced** (§1.4) | a roll; now leverage at signing |
| Bid appetite roll in `CeilingFor` | **replaced** (§7.1) | a roll; now need, room, style fit and clock |
| Loan option/obligation to buy (item 3) | **not in this plan's scope, but it fits** | `DealTerms` has the slot; whichever plan owns loans can fill it with the same counting |

### Dice this plan removes

`SnatchChance` (`Bargaining.cs:423`), the rival's existence roll (`RivalFor`, `:461`), the appetite
roll in `CeilingFor` (`Market.cs:449-456`) and `Contracts.ReleaseClause` (`Sim/People.cs:176`).
`BidChance` (`Market.cs:22`) and `ListedBidChance` (`Selling.cs:22`) still decide **when** a club comes; the
**who** and **how much** are factors. Replacing the *when* belongs with the world-market plan.

---

## Data, all in one place

| Change | Kind |
|---|---|
| `career_deal_clause` | new table, `CREATE IF NOT EXISTS` |
| `career_contract_bonus` | new table, `CREATE IF NOT EXISTS` (last) |
| `career_bargain.answer_due`, `.terms`; statuses `waiting`, `medical`, `conditional`; kind `agent` | **schema 66**, `ALTER TABLE` |
| `transfer_offer.terms` | schema 66 |
| `career_suitor.agreed`, `.years`, `.agent_fee` | schema 66 |
| Agents | none: derived from seed and player id |

Old saves: open talks get `answer_due = touched` (answered on the next day they are looked at),
old bids `terms = NULL` (fee only), and suitor rows `agreed = 0` (as today).

## Engine touchpoints, all in one place

| File | What changes |
|---|---|
| `Engine/CareerGame.Club.cs` | `Offer` split into send/answer; terms; medical; pre-contract branch |
| `Engine/CareerGame.Bargaining.cs` | `answer_due`; `AgentTalk`; rival without rolls; `Interest` |
| `Engine/Sim/Haggling.cs` | insulting bid ends a reluctant side's talk (§6.4); otherwise untouched |
| `Engine/CareerGame.Market.cs` | several bids per player; tell them; leak; `CeilingFor` from factors; sell-on in `Moved`; deadline rounds' late bids |
| `Engine/CareerGame.Suitors.cs` | pre-contracts (agreed rows) |
| `Engine/CareerGame.People.cs` | your renewals through `Renewal.Answer`; role as a term; clause in the contract |
| `Engine/Sim/Renewal.cs`, `Engine/Sim/Wishes.cs` | interest; clause and role as things he weighs |
| `Engine/Sim/People.cs` | `Contracts.ReleaseClause` from leverage |
| `Engine/CareerGame.ConversationTopics.cs` | `Topics.Raise`, agent client offers |
| `Engine/CareerGame.TransferSearch.cs` | loan availability, club, value range |
| `Engine/CareerGame.cs` | `AnswersComing(d)`; `DeadlineRound` ×3 on the last day |
| new `Engine/Sim/DealTerms.cs`, `Engine/Sim/Medical.cs`, `Engine/Sim/Agents.cs`, `Engine/CareerGame.DealClauses.cs` | counting, medical read, agent traits, clause rows and triggers |
| `Engine/CareerGame.Finances.cs` | instalments owed come off next season's budget (club-money plan's hook) |
| `Api` career endpoints, `UI/core/career-api.ts` | `Offer` takes `DealTerms`/`ContractTerms` and returns `sent` |

Tests: one per factor rule (an add-on counted down for a backup, instalments counted down by a
needy seller, a clause traded for wage by an ambitious man and not by a loyal one, a medical failing
only on facts, a reluctant seller ending talks on an insult, a pre-contract joining on the day, a
bidding war stopping at the second-highest ceiling), and a top-five-leagues run before and after for
the rival and clause changes, which touch the world.

---

## Suggested build order

1. **Reply days** (§0b), with the rival's answer day (§6.1) and insulting bids (§6.4). Everything
   about time depends on it, and it fixes item 9 by itself.
2. **Search filters** (§8). Independent and small; can go side by side with 1.
3. **The package** (§0a) and **buying terms**: add-ons, instalments, sell-on when buying
   (§1.1–1.3). One schema bump with step 1's columns.
4. **Contract terms**: role and release clause (§1.4–1.5), and your renewals through
   `Renewal.Answer` with **interest** (§5).
5. **Agents** (§3): fee, renewal pressure, raise topic, client offers.
6. **Pre-contracts** (§4). It needs 4 and 5 (the clause compromise, the agent fee).
7. **Selling**: several bids, telling them, leaking (§7), and the sell-on when selling.
8. **Medicals** (§2). Better once the player-past plan has injury history.
9. **Deadline day**: rounds, late bids, collapses, the popup (§6.2–6.3). It needs 1, 2 and 7 to have
   anything to show.
10. **The unveiling** (§9).
11. **Player bonuses** (§1.6).

## Screens that need a mockup

Drawn later, on the "Squad and Tactics on a pad" canvas, numbered when the other plans have taken
theirs:

1. **Offer: the fee step with add-ons, instalments and sell-on** (the offer dialog, one more line
   each, steppers).
2. **Offer: the contract step with role, release clause, bonuses and the agent's fee** (two stances
   in one dialog).
3. **The negotiation dialog while waiting** (a sent offer, the day it is due, the rival line) and
   Transfers → Bids with your waiting offers as a lane.
4. **The medical** (popup).
5. **Bids: several clubs for one man**, with *tell them* and *leak*, and the assistant's read.
6. **Deadline day** (popup, three rounds).
7. **The unveiling** (popup: the contract paper, the crowd, the record).
8. **Search: the loan / one club / value filters** (rows in the refine screen, no new screen; a
   mockup only if the refine screen's seven rows overflow).

## Questions for the user

All were answered on 2026-12-22 and are marked **Decided** in their sections.
