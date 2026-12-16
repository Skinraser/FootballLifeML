# Squad building and the backroom: a plan

Status: planned 2026-12-15, nothing built. Comes from [gaffer-comparison.md](gaffer-comparison.md),
the parts *Scouting, training, youth*, *Dressing room* and *Later* (the assistant). Paths are
relative to the solution folder; `Engine` = `FootballLifeModing.Engine`,
`UI` = `FootballLifeModing.Ui/career/app`.

Rules this plan keeps to:

- **Keep features small.** Each item is a popup or a few rows on a screen that already exists
  (Scouting, Staff, Development, Academy, Dressing room, Transfers, the inbox). No new tab, no new
  screen. A new stored value appears only where nothing that exists can carry it.
- **Outcomes come from factors.** A scout's tip, a poaching offer, a player downing tools, a clique
  turning are worked out from people and situations. Seeded noise is allowed only to keep two alike
  men from reading the same, as team talks already do (`Engine/Sim/Talks`, docs/dressing-room.md).
- **Conversations are dynamic.** A word you start is previewed only by the assistant's read, in
  words, never by `+/−` marks. It is judged by who hears it.
- **Thin squads.** The director of football never sells or lends below the floor of 20
  (`CareerGame.MinSquad`, `WorldSellFloor`, `LendFloor`), the same as the world.
- **Gamepad first, mockup first.** Every new popup and every changed screen is drawn on the
  "Squad and Tactics on a pad" canvas before it is built (list under *Mockups*).
- **Knowledge stays hidden.** Nothing here shows a true level or a true ceiling of a man you do not
  know. Every list reads through `KnowledgeOf` / `Reckon` / `ReadLevel` (docs/scouting.md).

## What exists today

| Area | What is there | Where |
|---|---|---|
| Scouts | Up to three (`StaffRole.Room`). Each has a quality and a home country. Trips go to **one player** (10 or 15 days) or **one competition** (28 or 42 days, up to 600 men, names the best five). Knowledge goes up in `career_knowledge`. | `Engine/CareerGame.Scouting.cs:238,258,321`, `Engine/Sim/Scouting.cs:133-170`, `UI/pages/scouting.ts` |
| Scout pay | Paid like any staff, from the **wage budget**. Hiring is refused above it. | `Engine/CareerGame.Staff.cs:254-262`, `Engine/Sim/Training.cs:181-200` |
| Staff | Seven roles, quality 0–100. Quality never changes. Nobody poaches them. | `Engine/CareerGame.Staff.cs`, docs/training-and-staff.md *What is not modelled yet* |
| Squad needs | `SquadNeeds()`: short lines, no cover, expiring starters, ageing starters, weak links, at most five. Shown as plain rows on Transfers home. | `Engine/CareerGame.TransferSearch.cs:289-326`, `UI/pages/transfers/home.ts:27-30` |
| Training | Squad emphasis and intensity, plus one **focus** per player. | `Engine/CareerGame.Training.cs`, `Engine/Sim/Training.cs`, `UI/pages/development.ts:113` |
| Growth | Twice a year (`GrowthStep`, 1 January and the summer). It reads room to ceiling, age, minutes (`Growth.Enough` = 45%), drive (professionalism and determination), coaching (`TrainingRules.GrowthFactor`). `Growth.Wasted` takes ceiling from idle young men. | `Engine/CareerGame.People.cs:317-400`, `Engine/Sim/People.cs:312-360` |
| Academy | Rating, spending, the head of youth's focus. Promote and release. A yearly intake. | `Engine/CareerGame.Academy.cs`, `Engine/CareerGame.Intake.cs`, `Engine/Sim/Intake.cs` |
| Other clubs' youngsters | Transfer search hides every academy boy (`p.youth = 0`). There is no flag for made-up players either. | `Engine/CareerGame.TransferSearch.cs:56` |
| Squad plan | Starter, cover, prospect or surplus for every club. It drives the world's renewals, transfer lists and loans. | `Engine/CareerGame.SquadPlans.cs`, `Engine/Sim/SquadPlan.cs` |
| World renewals | Every club except yours (`k.club_id <> @yours`). | `Engine/CareerGame.Renewals.cs:37-60` |
| Dressing room | Personality (five hidden traits). Morale (65 = settled). Asking to leave. Promises (`playing_time`, `sell`, `contract`) are judged when due. Breaking one costs −32. | `Engine/Sim/Dressing.cs`, `Engine/CareerGame.Dressing.cs`, `Engine/CareerGame.Promises.cs:181-222` |
| Conversations | The press, the board and players ask **you**. Your answer has effects read off personality, and the assistant's read in words comes first. | `Engine/CareerGame.Conversations.cs`, `Engine/CareerGame.ConversationTopics.cs`, `Engine/Sim/Conversations.cs` |
| Captain | Chosen with the set-piece takers. He has no mood of his own. | `Engine/CareerGame.MatchDay.cs:7-42` |

---

## 1. Scouting

### 1.1 Assignments ("a brief")

**Design.** A scout can be sent on a third kind of job beside *one player* and *a competition*: a
**brief**. It names a place and what to look for, and runs until you change it or call him back.

- **Where:** one country, one confederation ("region"), or **free agents** anywhere.
- **What:** a line of the pitch (GK, DF, MF, FW, or any), an age band (`≤ 21`, `≤ 24`, any), a level
  floor *as he would read it*, and a value ceiling (the club's transfer budget by default).
  These are the search filters the Transfers screen already has (`UI/shared/search-filters.ts`),
  so the same stepper rows are used.

**What happens.** On the career's daily tick (`ScoutsReport`), a scout on a brief takes in a slice
of the players who match it. Each pass is a *sweep* of the matching men, at the sweep rate
(`Scouting.Learned(..., onePlayer: false)`) and away from home at the away rate. One pass takes as
long as a competition trip (28 days at home, 42 abroad). Free agents count as home for everybody.
A pass covers at most `SweepLimit` men, and in a big country the men he has seen least come first.
A region is slower than a country: a pass covers the whole confederation at the away rate, except
the scout's own country.

**Factors.** His quality and home country (already there). How narrow the brief is: a narrow brief
fills the 600 places with the men you asked for, a wide one spreads thin. Nothing else is new.

**Store.** `career_scouting` gets `kind = 'brief'` and a `brief` JSON column
(`{nation|continent|free, line, maxAge, minLevel, maxValue}`). There is no end date: `until` is the
end of the current pass.

### 1.2 Recommendations that arrive unasked

**Design.** At the end of each pass of a brief, the scout **names up to three men** he would sign.
There is no "found nobody" message unless nobody matched at all. This is most of what a scouting
department does, and it is the payoff of a brief.

**How he picks** (factors, no dice):

- his **reading** of each man (`Reckon`), not the truth, so a scout can be wrong in the career's
  own seeded direction (`Scouting.Bias`);
- the man fits the brief;
- the man is **gettable**: his club's transfer-list status, his contract end, his wish to move
  (`Engine/CareerGame.Wishes.cs`), and the fee against your budget. A man nobody would sell is
  ranked down, not left out;
- the man **fills a need**. A tip that fills a line in `SquadNeeds()` comes first and says so
  ("short at left-back").

**Not repeated.** A man recommended in the last 180 days is not named again unless his read or his
situation has changed (contract into its last year, transfer-listed).

**UI.** It arrives as an inbox card in the existing `card = "scout"` shape
(`CareerGame.Scouting.cs:395-433`) with a `recommend` stage. Each man has one line: read level,
read ceiling, age, club, value, and the scout's reason in words. The pad actions on the focused row
are: A open the player, X add to shortlist, Y send this scout to watch him properly. The Scouting
screen's Reports tab gains a **"Recommended"** filter chip. There is no new tab.

### 1.3 Where scout wages come from

Today a scout is a member of staff, paid weekly from the **wage budget**. The Gaffer charges
scouting to the **transfer budget**.

**Recommendation: keep wages on the wage bill** (they are salaried staff, the same as everywhere
else in the backroom, docs/training-and-staff.md). The money question is better answered by
**trip costs**: a brief abroad, or a single-player trip abroad, costs a travel sum taken from the
**transfer budget** when the scout sets off. The sum is a small share of a scout's weekly wage ×
the trip's days, so it scales with the club the same way staff pay does
(`TrainingRules.Wage`). That makes scouting abroad a real trade against the money for signings
without touching the wage budget logic. **This is the user's decision** (see *Open questions*).
It also touches the budget work of the club-money planning session.

### 1.4 Scouts who improve, and scouts who are poached

**Improve.** A scout's quality rises **from his work**, read when a pass or trip ends:

- each completed trip or pass adds experience; the gain gets smaller as he approaches a ceiling
  that his age sets (rising to about 50, flat to 60, falling after);
- a man **he recommended who you signed** and who then plays well for you (level at or above his
  read a season later) adds a larger step. A tip that turned out well below his read takes a little
  away. So a scout is judged on what he told you;
- work in his own country counts double toward his knowledge there. That is already true of
  learning (`Scouting.AwayLearns`), and it stays as it is.

At most +3 a season, and never past 95. It is written to `staff.quality` on 30 June together with
the summer's other staff changes. His wage is re-priced only when his contract is renewed, not
mid-contract.

**Poached.** Once a season, at the window's opening, a scout whose quality is **well above what
your club's standing would hire** (`TrainingRules.Derived(standing).Scout`) can be approached by a
club of higher standing. Which club follows from the world: a club with a higher standing whose
derived scout quality is below his. Whether it happens is read from the size of that gap and the
time left on his contract, not rolled. A man in his last year is the easiest to take.

**UI.** It arrives as an inbox card with a popup: **Let him go** (you get nothing; he leaves at the
window's opening), **Match it** (his wage rises to what the other club would pay, priced against
*their* first team, `TrainingRules.Wage`, and the contract runs a year longer; refused if it would
take you over the wage budget, as hiring is), or **Hold him to his contract** (he stays, his quality
gain stops for a season, and he is approached again next window with nothing to stop him if he is
in his final year).

**Scope.** The same rule fits every staff role (docs/training-and-staff.md lists "staff who improve
over time, staff poaching between clubs"). This plan builds it for **scouts first**. Using the same
code for coaches and the rest is an open question.

**Store.** `staff` gets `experience REAL` and `tips_kept INTEGER`, `tips_wrong INTEGER` (or a small
`career_scout_tip` table: scout, player, read on the day, signed on). The table is better, because
it also drives 1.2's "not repeated" rule.

---

## 2. The assistant manager

### 2.1 His voice on what the squad lacks

**Design.** `SquadNeeds()` stays the rule. What changes is who says it and when.

- **When.** On the day a window opens, the morning after an injury or a sale leaves a line short (a
  new `short` or `cover` need that was not there yesterday), and on 1 January with the contract
  reminder (`NewYear`, `CareerGame.People.cs:190`).
- **As whom.** An inbox card from the assistant by name, `card = "assistant"`, in sentences:
  "We have one fit left-back and he plays every week. If Rossi gets hurt, Dumitru plays out of
  position." The card has at most three needs. Each need comes with what can be done about it now:
  - an academy boy or a loanee who could cover ("Okafor (17) is a natural there; his read is
    58–63");
  - a man out on loan who could be recalled;
  - a scout who is free or on a brief that fits.
- **How well he sees.** This follows the assistant's quality, as his read of conversations does
  (below 50 he says he cannot tell how a man will take something). A weak assistant names only
  `short` and `cover`. A good one also names expiring contracts, ageing starters and weak links,
  and looks **a season ahead**: starters who will be 33+, contracts in their last year at the
  next window. That is a small addition to `SquadNeeds(ahead: true)`.
- **Actions** on the card: **Search for it** (opens Transfers search with the line and level
  filled in), **Brief a scout** (opens the 1.1 popup filled in), **Not now** (that need is quiet for
  30 days unless it gets worse).

Transfers home keeps its rows (`UI/pages/transfers/home.ts:27`), titled "Your assistant says", with
his wording.

### 2.2 A director of football: handing over renewals, surplus sales and loans

**Design.** No new staff role. The **assistant manager does it**: the job is real at small
clubs, the assistant already exists, and a new role would be a new value. On **Team → Staff**, the
assistant's row has a **"Hand him…"** popup with three switches and one list:

| Switch | What he does | Same rule the world uses |
|---|---|---|
| **Renewals** | Talks to your men whose contracts run down: starters 18 months out, cover and prospects 12, as the world does. He offers, haggles within the wage budget, and lets go the ones the plan calls surplus. | `RenewalTalks` (`Engine/CareerGame.Renewals.cs:37`), today `k.club_id <> @yours` |
| **Sell surplus** | Lists the men the squad plan calls **surplus** at the price the club would ask, and accepts bids at or above it. | the world's transfer list (docs/contracts.md part 3, `Engine/CareerGame.Listing.cs`) |
| **Loan youngsters** | Sends out **prospects** who will not get `Growth.Enough` of the minutes at home, to clubs where they would play, and recalls one when a place opens. | youth.md part 5, `Engine/CareerGame.Loans.cs`, `LoanRequests.cs` |

**Untouchable list.** The men he must never move or let run down, picked from the squad. Starters
are on it by default.

**Limits from the club** (no new values):

- never below the squad floor of 20 (`MinSquad`) or the lend floor;
- never over the wage budget;
- never a man you have **promised** something (`career_promise` open) or **pledged** to keep
  (`career_pledge`);
- never in the last seven days of a window without asking you (a stop alert with Yes/No).

**He judges the way he can.** Potential is read through his own spread
(`TrainingRules.PotentialSpread`). A poor assistant may call a real prospect surplus. That is the
cost of a cheap assistant, and it comes from his quality, not dice.

**What you see.** Each thing he does is one inbox line in a weekly **"From your assistant"**
summary card (renewed, listed, sold, lent, recalled, let go), with A to open the player. Nothing
he does is hidden. If a deal he made goes against a promise, it was a bug: the promise check comes
first.

**Store.** `career_delegation (renewals, sell_surplus, loan_youth)` as one row, plus
`career_untouchable (player_id)`.

**Code.** The world's renewal, listing and loan paths are made callable for one club with a "this
is the user's club, done by his assistant" flag, so there is one rule, not a copy. The exclusions
`k.club_id <> @yours` and the like stay for the world pass. The assistant's pass runs straight after
it on the same Monday.

---

## 3. Training and youth

### 3.1 A training plan per player, beyond one focus

**Design.** The existing per-player **focus** popup on Development (`UI/pages/development.ts:113`)
becomes **"His plan"**, with three rows of ◀ ▶ steppers:

1. **Focus** — unchanged (balanced, attacking, defensive, technical, physical, none).
2. **Load** — *rest*, *as the squad*, *extra*. Rest uses the light-intensity numbers for him alone:
   more fitness back, no training injury, slower growth. Extra uses hard: faster growth, more
   tiredness, more injury risk. The squad's intensity stays the default. Everything goes through
   `TrainingRules.GrowthFactor`, `Recovery` and `InjuryChance` with his own intensity in place of
   the squad's. No new numbers.
3. **New position** — one position he is learning. Each growth step, his rating there moves from 0
   (cannot) to 1 (can) to 2 (natural) in `PositionRatings`. How fast follows from:
   - **age**: quick under 21, slow after 28, not at all after 32;
   - **how near the position is**: full-back to wing-back is near, centre-back to striker is not.
     Use the distance on the existing position grid;
   - **coaching**: the coaches' `With(Coach)`, or the goalkeeping coach for a keeper;
   - **minutes there**: a match played in that slot counts more than training.

   Typical time: two growth steps for a near position at 20, four or more for a far one at 26.

**Store.** `player_training` gets `load TEXT` and `learning INTEGER NULL` (a position index).
`learned REAL` holds the fraction.

Mentoring (an older pro beside a youngster) is left out: it would be a new relation. See *Open
questions*.

### 3.2 An in-app explanation of how a man develops

**Design.** Two pieces, both popups.

- **"How he grows"** on a player's card (your own men, and your academy boys), opened with Y.
  It says, in words and with the actual numbers, what the next growth step on 1 January or 30 June
  will be made of:
  - **room**: his ceiling as you read it, against his level;
  - **age**: the rate for his age (`Growth.Step`);
  - **minutes**: his share against the 45% a young man needs (`Growth.Enough`); below it, how
    many points of ceiling the last half-season cost him (`Growth.Wasted`);
  - **drive**: what the staff say of his professionalism and determination (`Personality.Read`);
  - **coaching and training**: `GrowthFactor` for his position, plan and load;
  - **from 28, ageing**: which abilities go first (`Ageing.KindOf`) and what playing does to that.

  It ends with "expect about +1 to +3 by 30 June", worked out from the same functions with the
  noise left out. **What it says is what happens**, the rule `TalkOptions` already follows: one
  method `GrowthReading(playerId)` feeds both the popup and `GrowthStep`.
- **"How players develop"**, a help popup reached from the Development screen header. It is the
  same model in general terms, a page of text taken from youth-and-potential.md and
  training-and-staff.md, with no numbers that could go stale. It is static text in the UI.

### 3.3 Browsing other clubs' youngsters and made-up players

**Design.** No new screen. Two changes to **Transfers → Search**, plus one to the club view.

- **A "Young players" preset** in the search filters: age ≤ 21, sorted by your read of his ceiling
  ("Could become", which the Scouting reports already sort by, `UI/pages/scouting.ts:26`). A man
  nobody has watched shows his read only as a range or "not scouted", as now.
- **"Include academies"** switch. It lifts `p.youth = 0` (`TransferSearch.cs:56`) for the search
  only. Academy boys are listed but **cannot be bid for** (they have no contract). Their row offers
  *Watch him* and *Shortlist*, and they become biddable the day their club gives them a first
  contract (`Intake.Decide`). Signing a boy from an academy with compensation is a market feature
  that youth.md *Still open* left out. It is an open question here too.
- **"Made-up players only"** (regens) — a filter on `player.generated = 1`. It is the only marker
  there is. It covers intake boys and the fill-ins `FillThinSquads` made (memory: thin squads).
  Whether the user wants the fill-ins counted as regens is an open question.
- **Club view → squad**: the club page lists that club's academy below the first team, read through
  knowledge.

**Scouts tie in.** A brief (1.1) with "≤ 21" is the way to *find* the boys. Intake day sends no
news
of its own here; the news planning session owns "the world's most promising intakes"
(youth.md part 7, not built).

---

## 4. The dressing room

### 4.1 Starting a talk yourself: praise or warn

**Design.** A **"A word with him"** popup, from the player's card and from the Dressing room row
(X). It runs the same machinery as conversations, but **you** start it. That means a new speaker
direction in `career_conversation` (`who = 'you'`) and the answer list is what you can say:

| What you say | Lands well when | Lands badly when |
|---|---|---|
| **Praise his form** | his last five ratings are above his usual; ambitious and level men | his form is poor (hollow); he was praised less than three weeks ago (worth less each time) |
| **Praise his attitude** | a professional, or a man out of the side who is still working | a man who is downing tools (4.3), who hears it as weakness |
| **Tell him he'll get his chance** | a man under his expected share, if your word is good (`CreditWithPlayer`) | your word is poor with him; it **holds you to it** as a `playing_time` promise, judged in 90 days like any other |
| **Warn him about his form** | a professional, a determined man | a brittle man (`Temperament`), a man already low |
| **Warn him about his attitude** | a man coasting (low professionalism) with your backing in the room | a loyal man who has done nothing wrong (it insults him) |

**Effects** go through `MoraleWord` with `Morale.AfterWord` and the personality functions in
`Engine/Sim/Conversations.cs` (`Words.Challenged`, `Lean.*`). They also reach the man's **group**
(4.2): what you say to one man is heard by his friends at a smaller weight. A warning that lands
also changes how he plays: a coasting man's drive in growth (`Growth.Step`) and his `MoraleBonus`
lift for a month when he takes it as a standard. The same warning does nothing for a brittle man.

**Preview.** Only the assistant's read in words, as now (`CareerGame.Conversations.cs:334-396`).
Below quality 50 he says he does not know the man well enough.

**Limits.** One word per man per fortnight. A second word inside a fortnight is refused in the
popup ("you spoke to him on 3 March"), not punished.

### 4.2 Cliques and the captain's mood

**Groups, not a stored value.** A player's group is **derived**, as personality is: men who share
a **nation** (or a language: one small table of nation → language), men of the **same age band**
(under 23, 23–29, 30+), and men who **came together** (signed in the same window). His group is the
largest of these he belongs to, with ties going to nation. That gives two to four groups in most
squads, recomputed each Monday with morale. Nothing is written.

**What a group does** (all through the existing morale):

- **Weekly pull.** In `SettleMorale`, each man moves a little toward his group's mean mood. A
  happy group carries a newcomer; a sore group drags its own.
- **Words spread.** A word to one man (4.1, a promise kept or broken, a sale) reaches his group at
  about a third of its weight. Selling the best-liked man in a group is felt by the group.
- **A group turns** when its mean mood falls under 40. The assistant names it in a dressing-room
  card ("the Brazilian lads are unhappy since Silva was sold"). The press topic "is there a
  problem?" (`Topics.Unhappy`) can then be about the group, not only one furious man.

**The captain** (the man set as `captain` in `MatchDay`) is weighed by the room:

- his mood counts **three times** in the room's mood (`DressingRoomView.Morale`);
- a team talk lands better when he is happy (above 65) and worse when he is sore (below 40). A
  multiplier of 0.8 to 1.2 on the talk's effect in `TeamTalk`;
- **taking the armband off him** is a word to him (a hurt read from ambition and loyalty) and to
  his group. Giving it to a man is a lift to that man;
- a captain under 30 is named in the assistant's weekly read on the Dressing room screen.

**UI.** The Dressing room screen (`UI/pages/dressing-room.ts`) gets one **Group** column and,
above the list, one line per group (name from what binds it, size, mean mood, its most-liked man).
The captain's row is marked, and his mood is shown at the top beside the room's.

### 4.3 Players who stop training after a broken promise

**Design.** When a promise is **broken** (`JudgePromises`, `CareerGame.Promises.cs:181`) or a request
to leave is **refused without a promise**, the man may **down tools**. Whether he does follows from:

- his **morale after the blow**: below 25;
- **professionalism**: low;
- **temperament**: brittle;
- **ambition**: high, and other clubs want him (a suitor, `career_suitor`, or interest in the last
  window).

A professional never downs tools; he sulks in his morale instead, as now. A small seeded nudge per
man keeps alike men apart, as in team talks.

**What it does while it lasts:**

- he does not train: growth drive 0, ageing at the idle rate (`Ageing.Pace` with no minutes),
  fitness as on rest;
- he cannot be picked; the match-day list marks him as **refusing to train**;
- his group's mood falls each week he is out;
- the press can ask about it (`Topics.Unhappy`).

**How it ends.** These are the factors, not a timer:

- his morale climbs back above 40 (a word that lands, 4.1; a promise you make him now, which
  counts for less from a manager who broke one, `Words.Credit`);
- you **list him** and he wanted to go: he trains again at once;
- he is **sold or lent**;
- you **drop him to the reserves** (`CareerGame.Reserves.cs`): he stays out, but the group stops
  hearing about it.

**UI.** It shows as an alert card ("Kovač has not trained since Tuesday"), a red status on his
Dressing room row and player card, and the actions **A word with him** (4.1), **List him** and
**Send him to the reserves**, all from the existing places.

**Store.** `player_state` gets `strike_since TEXT NULL`.

---

## Mockups

Each is one 1920×1080 artboard on the "Squad and Tactics on a pad" canvas, drawn from
`FootballLifeModing.Ui/career/career.scss` and `app/app.scss`. None is drawn yet.

1. **Scouting → Scouts tab, the brief popup** — where, line, age, level and value steppers; the
   pass length and travel cost read out.
2. **Scout recommendation inbox card** — up to three men, each with the scout's reason; A/X/Y actions.
3. **Scout poached popup** — let go, match, hold him, with the other club and the wage.
4. **Assistant's squad-review inbox card** — up to three needs in words, each with what can be done now.
5. **Team → Staff, "Hand him…" popup** — three switches and the untouchable list.
6. **"From your assistant" weekly card** — what he renewed, listed, sold, lent and recalled.
7. **Development, "His plan" popup** — focus, load, new position, with how long the position will take.
8. **"How he grows" popup** — the factors of his next growth step.
9. **Transfers → Search with "Young players" and "Include academies"** — a row of an academy boy who
   cannot be bid for.
10. **"A word with him" popup** — five things to say, the assistant's read of the focused one.
11. **Dressing room with groups and the captain** — the Group column, the group lines, the captain at the top.
12. **A player downing tools** — the alert card and his Dressing room row.

The "How players develop" help popup is static text and needs no mockup.

## Open questions (the user's to answer)

1. **Scout money.** Keep wages on the wage budget and add trip costs from the transfer budget (the
   recommendation)? Or move all scout wages to the transfer budget, as The Gaffer does? Or leave it
   as it is?
2. **Improvement and poaching for every role** (coaches, physio, head of youth…), or for scouts only
   for now?
3. **The director of football: the assistant, or a role of its own?** The plan gives the job to the
   assistant to avoid a new role. A separate director of football would be an eighth role, with its
   own wage and a quality that decides his judgement.
4. **Signing boys from other academies** with training compensation. youth.md left it out. Do you
   want it now that you can see them in the search?
5. **Regens.** Should "made-up players" include the fill-ins made for thin squads, or only intake
   boys? (The second needs a new marker to tell them apart.)
6. **Mentoring** an older pro with a youngster: wanted, or too much?
7. **Fines** for a man who downs tools. Players have wages, so a fine is possible, but it is a new
   lever. Leave it out?
8. **Groups by language.** Is nation → language (for example Brazil and Portugal together) worth a
   small table, or should groups be by nation alone?

## Build order

Each step is small and stands alone. The ones that touch the same files are kept in sequence.

1. **The assistant's voice on squad needs (2.1).** It reuses `SquadNeeds`, adds one card and one
   trigger, and has the most effect for the least work. The "ahead" reading comes with it.
2. **Scout briefs and recommendations (1.1, 1.2)** together. Recommendations are what a brief is
   for. `career_scout_tip` comes in here.
3. **Trip costs (1.3)**, once question 1 is answered.
4. **"How he grows" and the help popup (3.2).** It is read-only; `GrowthReading` is a refactor of
   `GrowthStep` with no change to the results. A test holds that.
5. **His plan: load and new position (3.1).** It needs `GrowthReading` from step 4 so the popup can
   say how long a position will take.
6. **Young players in the search (3.3).**
7. **A word with him (4.1).**
8. **Groups and the captain (4.2).** They need 4.1's spreading of words.
9. **Downing tools (4.3).** It needs groups (4.2) and words (4.1).
10. **Scouts improve and are poached (1.4).** It needs the tips table from step 2 to judge a scout.
11. **The assistant as director of football (2.2)** last. It touches the renewal, listing and loan
    code that the transfer-deals and world-market planning sessions also cover, so it waits until
    their work has landed.

Each step gets tests in the style of `ConversationTests` and `TalentLedger`. Steps 2, 9 and 11 are
also measured in a career run: recommendations signed, strikes per season, and the assistant's deals
per window against a club you run yourself.
