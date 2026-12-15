# The manager market

How a manager leaves one club for another: the jobs that fall open around the world, asking for
one, being asked, resigning, and being sacked. Engine: `CareerGame.Jobs.cs`; screen: `/jobs`.

## The other managers are people now (2026-12-11)

Every club and country has a manager of its own, a made-up man with a name, a country, an age, a
standing and a style (docs/managers.md, "The men themselves"). A vacancy is still **a club between
managers** for its month; when the month is up the job goes to a person: the man doing best a step
below it, else the best of those out of work it is within reach of, else somebody new. The rival
candidates on a shortlist (below) are still described by what they did rather than named — that
screen has not been moved onto the people yet.

## How big a job is — and why you have no number (2026-12-10)

**A club's standing** is the strength of its best eleven read onto 0–100:
`(strength − 55) / 30 × 100`, clamped. It says how big a job is, and only boards and sorting use it;
no screen shows it.

**You have no number.** The 0–100 reputation and the "reach" above it were one figure for three
things a board actually reads, and they are gone from every screen and every decision
(`CareerGame.Standing.cs`):

- **Your record** — every season at a club, newest first: what the board asked, where you finished,
  the cups and the continent, and what a board makes of it (*Champions*, *Did the job*, *Just short*,
  *Fell short*, *Went up*, *Sacked*, *Left mid-season*), plus a country's campaigns and how that job
  ended (`RecordOf`).
- **Where you are known** — a level per country, *heard of*, *getting known*, *known*, *well known*,
  read off everything you did there: seasons (more for a bigger club), titles, promotions, cups, a
  national team, and continental ties, which show you to the countries you played and, past the
  qualifying rounds, to the whole continent. What happened three years ago counts half
  (`FameOf`). A country that has not seen you borrows a third of how well its neighbours know you.
- **What you are known for** — labels earned from the record: *Title winner*, *Cup manager*,
  *Promotion specialist*, *Keeps sides up*, *Does more than asked*, *Continental nights*, *Stays*,
  *International manager*; and against you, *Falls short*, *Moves on quickly*, *Walked out
  mid-season*, *Sacked* / *Sacked by a country*. The bad ones fade: two years for walking out or a
  sacking (`LabelsOf`).

All three are worked out from the career's own tables whenever they are asked for, so nothing
drifts and an old save has them the moment it opens. The season write-up and a country's campaign
message say what changed: "Germany has started to know you", "Now known for: promotion specialist"
(`ChangedSince`). `career.reputation` still exists in the schema and is still written by a few
old paths, but nothing reads it to decide anything.

## Jobs falling open

On the first of each month every league of the world is looked at. A club that has played at least
six matches is judged on how far it sits **below where its own squad says it should be**, and it
parts with its manager once that is more than its board will stand. Nothing is rolled: each board
has a **patience** of its own, five to eight places, fixed for that club in that career like a
player's temperament (`ClubPatience`, `CareerGame.Patience.cs`). A manager who came in within the
last 90 days is not judged yet — `career_manager_change` keeps the day each club last had a new
one, you or the somebody unnamed who filled a job — so a club does not reopen the job it filled
last month on its predecessor's results. The expected finishing order comes from the strengths the
season already stored, not from reading every squad again: this runs over hundreds of leagues every
month, and loading those squads would cost a season minutes.

At most 60 jobs are open at once. When more clubs are in crisis than that, the deepest crises open
first; among equally deep ones the order is spread over the world by a fixed mix of the club's id,
so the European leagues, whose ids come first, do not take every place. A vacancy stays open for
28 days, after which the club has appointed somebody and it is gone.

Your own club is never put on the market under you. It becomes a vacancy the moment you leave it,
whether you resigned, were sacked, or walked out for somebody else.

### Managers moving up (2026-12-11)

Whoever fills a job came from somewhere (`CareerGame.ManagerMoves`). When a vacancy closes, the
biggest jobs choose first, each taking the manager doing best a step below it: a club at least
**four places above** where its squad should be, or a country with **half a disappointment of
credit** from its campaigns, whose standing is below the job's and no more than 12 under it — the
biggest of those, then the one furthest ahead. His job falls open in turn ("Their manager has left
to take over …"), so a big job going starts a chain down the world that stops where nobody below
is doing well enough. A manager in his first 90 days, a country playing a finals tournament, your
own club and your own country are never taken; the caps (60 jobs, 12 countries) hold.

## Asking, and being asked

A club decides on **your case against the best of its other names**, never on a roll
(`CareerGame.JobCase.cs`, `CareerGame.Shortlist.cs`):

- **Your case** is the job's size moved by what a board reads, each weighed by what the club wants
  (its need): *your name* — how well its country knows you against how well a club this size wants
  its manager known, which for the biggest clubs is the whole country; *known for* — the labels it
  wants for its need (a club fighting relegation wants *Keeps sides up*, one that wants trophies
  wants *Title winner* and *Continental nights*), less the ones it holds against you; *form* — your
  side against its squad and your board's mood; *record* — trophies in the last three seasons and
  your last season against what was asked; *experience* — a job far bigger than any you held;
  *availability*; and, for a club, *local knowledge*.
- **The shortlist** is the three other names a board in that country would think of: the manager of
  a club nearby doing more than his squad promised (last season's table until six games are played),
  a man who lost his job this year, a manager of about the job's size between jobs, and somebody from
  inside the club. Each has a case on the same scale. **The bar is the best of them**, 2 above at
  opening and 6 below by the last day: a club still looking in its last week settles.
- **Its own taste**, a few points either way, is fixed for that club in that career and never shown.
- **The interview**: applying brings three questions — what the club wants, what worries it about
  you (a sacking, walking out, a job too big, a country that has never heard of you, the club you
  would leave, or for a country the club you would keep), and why you and not its front-runner. They
  are asked out of the situation on the day you apply: the place in the table, the gap to safety or to
  the promotion places, the games left, whether the window is open, how your own side is doing, and
  what the front-runner is (a man just sacked, a youth coach, a former national manager). The answers
  offered are ones you could give honestly: your survival or promotion record is only offered if you
  have one. Each answer is a kind (a plan, your record, an ask, owning it, deflecting, blaming, now, the
  long run) and is judged when the board decides, against what it wants and what it knows of you
  *then*: "blaming the board" never lands, "pointing at your record" lands only where you are known,
  "two seasons to build" goes down worse at a side that has slipped below the drop since. Together
  they move your case by up to 6 either way; a question left unanswered costs 2. The answer message
  says how each landed and why, in the board's terms ("…was cold on asking for signings: the window is
  shut and the fight is now").

- **Applying** (`career_job_offer.kind = 'application'`) puts your name in. The club answers within
  a week, or the day before the job closes if that is sooner, and offers you the job if your case
  and its taste reach its bar that day. A yes turns the row into an offer; a no closes it, and that
  club will not read another application from you for 21 days.
- **The Jobs screen** reads the same case: *They'll have you* and *Not yet* are always right, and
  only a *Close call* can go either way, because the board's taste is the one thing your assistant
  cannot see. A close call against you names the day from which applying would tip it, if one comes
  before the job closes. Each factor is listed as your assistant would put it.
- **Being approached** (`kind = 'approach'`) is a club asking you first, checked each Monday among
  the open jobs no more than 30 below the biggest you have held (further down the longer you are out
  of work). A club asks only when you clear its bar by a clear margin — 6 when you are in a job it
  would have to prise you out of, 2 when you are free; 2 less for a club that has been watching you,
  4 less if you let it know you would listen — and once per opening. Watching clubs ask first, then
  the biggest.
- **Looking or not** (`career_looking`, the Jobs screen): two switches, club jobs and national teams,
  both on until you change them. Switched off, no club (or country) with a job open calls you —
  only a club you told you would listen to, or offered yourself to, since that is you asking. You
  can still apply for any job yourself.
- **Clubs watching you** (`career_watch`, `CareerGame.Watching.cs`): on the first of each month,
  the clubs around the size of jobs you have held, in countries that have at least heard of you, are
  weighed as if their job opened that morning; the six that would take you once their search had run
  a while are watching. The Manager screen links to them (Y). You can let one know you would listen;
  when its job comes open you hear at once, and it calls you first. One club at a time: nobody talks to a
  manager who is already talking.
- An offer sits on the table for 14 days. The career **stops** on the day one arrives, the way it
  stops for a contract running out, so it is never missed in the middle of a long simulation.

Taking a job moves you the same day: the career's club and league change, the board's confidence
starts again at its opening value, the lineup is picked afresh from your new squad, every other
conversation ends, the new board says what it wants of you — read off the table as it stands that
day, not off the season it opened ([objectives.md](objectives.md)) — and the club you left goes on
the market. The new club's league gets the
contracts and the budgets that until then only your own league had.

## Leaving with nowhere to go

Resigning, and being sacked, both leave you **between jobs** — `career.unemployed_since` is set.
There is no separate unemployed mode: `career.club_id` goes on naming the club you were last at, so
the career can still say whose manager you were. It is a name and nothing more. `MyClub(c)` is the
club that is actually yours, and it is null between jobs; `AtWork(c)` is the same club for the work
that cannot be done without one, and it throws instead of returning null. Everything that reads or
runs a club of yours goes through one of the two, never through `ClubId` — that field is the last
club, which is not the same question.

While you are between jobs:

- No match is yours. Your old club's matches are played for it like any other club's, the career
  never stops on one, no fixture is marked `yours`, and no row of a table is either. Its cup ties
  are drawn and played by the world rather than waiting for you.
- No club screen has anything of yours on it. The squad, the XI, training, the staff, the transfers,
  the loans, the bids, the board and the books all answer with nothing (`null`, or an empty list),
  and the shell drops those sections from the top bar rather than offering empty screens. Asking for
  a club **by id** still works — `SquadList(clubId)`, `FinanceHistory(clubId)` — because looking at
  another club was never the same as running one.
- Nothing can be done to a club. Picking a side, training it, hiring and sacking staff, signing,
  releasing, renewing, lending, borrowing, recalling, taking a bid, playing a match in FL26: each
  one asks `AtWork` and refuses.
- The screens that are about watching football are untouched: the calendar, the fixtures of the
  league, its table, the World screen, and the Competition screen, which goes on showing the
  competitions your last club is in and the rest of the country's football beside them. Nothing
  there claims to be yours.
- Your season is not written up — there is no season of yours to write.
- The world plays on, and clubs with jobs open come to you. Your old club takes part in the world's
  transfer market like any other, and nobody bids for "your" players, because you have none.

The board sacks you when its confidence has fallen below the warning mark, your season has had at
least eight matches to say something, and how far below the mark it has fallen — a turned crowd
counted in — passes what that board will stand: 8 to 14 points, fixed per club like a club's
patience with its other managers (`BoardPatience`). It is checked each Monday, and nothing is
rolled: the same season ends the same way.

**Unless you have lifted them.** A manager who took the club over part-way through a season is
judged against the season he walked into, not against the number the board named in August for a
club that was somewhere else at the time. If it stands higher in the table than it did on the day
his spell began (`AboveWhereYouFoundThem`), the run the board has been grumbling about has still
carried the club forward, and nobody is sacked for that. A manager who was there from the first
match day inherited nothing, so nothing here protects him. What the board asks of a mid-season
appointment in the first place is re-based the same way, on the same day
([objectives.md](objectives.md)).

Being sacked costs you six reputation the day it happens, walking out of a job whose board had
already lost patience costs three, and a season with no club of yours in it at all costs three
more ([reputation.md](reputation.md)).

## A record is a spell's, not a club's

`career_job` keeps every spell: the club, the day it started, the day it ended and how it ended.
A manager's played/won/drawn/lost is the sum over his spells, so the matches a club played before he
arrived or after he left are not his. A spell counts matches **after** the day it started: the day's
football is played before you walk in, which is also what stops the two spells of a same-day move
from both claiming that day's match.

## Managing a country

A national job is held **beside** a club one, not instead of it. That is the one liberty the
model takes — most managers do one or the other — and it is taken because it keeps a country out
of the club season's way entirely: `career.nation_club_id` names the country, `career.club_id`
goes on naming the club, and nothing in the league engine has to learn that a career might have no
league. A manager with no club and a country simply manages the country.

A country is a job on the same market, with the same reach rule. Its standing is where its ranking
points place it among the countries of the world. ### A country's board

A country is judged on **its campaigns**, not its defeats, and like a club it is told beforehand
what is expected (`CareerGame.NationBoard`, kept in `career_nation_ask`; the **Association**
screen under Career, there while you manage a country). Each campaign — a qualifying campaign, a
finals tournament, a Nations League — gets its association's ask **30 days before its first
match**, for every country in it, from where the ranking puts that country in the field that day.
A country entered later (a qualifier, a side entered in a later round) is asked the day it is
entered. The ask is written down and not worked out again; friendlies count for nothing.

| Campaign | What is asked | What a miss costs, in disappointments |
|---|---|---|
| **Qualifying** | *Qualify* when the seed is within the places the file sends to the finals (`FinalsPlacesCount`: a range of group places times the groups, capped by the best/worst it names, plus a winner per tie); *a bonus* otherwise | `2 × (places − seed + 1) / places`: 2 for the top seed, next to nothing for the last place; an outsider going through earns 0.5 back |
| **A finals** | The round its seed reaches along the winner's path (each stage's file size): the top seed to win it, the 2nd the final, 3rd–4th the semis… the rest *do yourselves justice* in the first stage | How far below its seed it finished, against the field, weighed by how favoured it was: a top seed out in the groups of 24 is 2; going further earns up to 1 back |
| **Nations League** | Its group place, from its rank in its league (the pots): the strongest of a league to win their groups, the next second… | The same against the group size, at a third of the weight: a top seed bottom of its group is about 0.8 |

**What is at stake.** Each ask keeps the ways of falling short and what each would cost, by the
same measure it will be judged by — *missing out* for a qualifier; *going out in the first stage*
and *going out one round short* for a finals (the top seed: *losing the final*); *finishing
bottom* and *one place lower* in a Nations League. Your screen and the message read them against
you as things stand that day (`StakesFor`): the cost plus what is already held against you, against
your association's patience — *would cost you the job* (reaches it), *would leave your job hanging
by a thread* (confidence below 25), *would be held against you*, or *would hardly be held against
you*; an ask with nothing to fall short of says nobody would hold it against you. The ask is
written once; the stakes are a reading of you, so a good campaign before it buys you room and a
bad one takes it away.

*Going through* means being entered in the finals the campaign is for (`Qualified` reads the
entries, so the Euro's best-eight runners-up count and its play-off four do not), at a stage its
qualifiers go to — not another qualifying competition, and not a play-off of the finals. Qualifying
campaigns are named for the finals they are for ("FIFA World Cup 2030 qualifying"). Oceania's
campaigns are not asked or judged. A campaign under way when a save first runs this code has no
ask, and is not judged.

When a campaign is over, every ask is closed: met or missed, and its disappointments. The
association adds up those of the campaigns played under its manager, each fading by half a year
on — that is its **confidence**, on the club board's scale: 60 with nothing held against him,
`60 − 50 × held / patience`, down to 10 the day the total reaches its patience (1.25, 1.5 or
1.75, fixed per country, `NationPatience`), which is the day it changes him. A campaign that ended
before the manager came is not held against him. You are judged the same way: told the ask when it
is made, told the verdict when the campaign is over, and the sacking names the campaign that did it.

Replayed over a real career (three and a half years, 212 countries), the top seeds out in their
groups — Morocco at AFCON, Iran and Australia at the Asian Cup — and Spain missing the Euro as
third seed cost their managers the job; a semi-final as favourite (England, France at the Euro) or
a quarter-final as third seed (the Netherlands) did not.

> **Superseded 2026-12-15** by [manager-standing.md](manager-standing.md), steps 6–7: a national
> manager has a contract in seasons, decided at the close of the first campaign after it runs out
> (`NationalContractsDue`): let run out at half the association's patience, or for a fresh start,
> or ended by the man (outgrown, steps away). The four-year rule is gone. Kept below as history.

**A country's contract runs from campaign to campaign** (2026-12-11). The day a qualifying
campaign or a finals tournament is judged — a continental championship, the World Cup, or the
qualifying for either; not a Nations League — each association in it decides whether to keep its
manager for the next one (`RenewNationalManagers`, `NotRenewed`). It lets him go when what it holds
against him is **half its patience or more** — a missed qualification or a tournament exit well
below the seeding usually is — and, once he has had the job **four years**, at any shortfall at
all. One appointed within the last 90 days is not judged on it; one in the job when the career
began was appointed up to four years before it, fixed per country (so they do not all reach their
fourth year together). You are read the same way: the
spell ends *contract not renewed*, which is not a sacking and costs no reputation.

Read against a real save's verdicts (Dinamo Batumi, July 2030 to March 2031), sackings alone had
opened six countries in five years; the half-patience rule alone would have let 10–19 managers go
over those nine months (5–7 after each campaign), before the four-year rule adds any.

**A manager who qualifies takes his side to the finals** (2026-12-15). Once a country is entered
in a World Cup or a continental championship at a stage its qualifiers go to — not a play-off still
to win — its association neither sacks him nor lets his contract run out until that tournament is
over (`WaitingForFinals`); the qualifying campaign's verdict still counts, and it decides after the
finals, on all of it. Only he can end it before then, by leaving for a bigger job (*moving up*,
below) — or, if it is you, by resigning. Read against the Dinamo Batumi save, the day Euro 2032
qualifying was judged had let England, Spain, France, the Netherlands, Italy, Portugal, Croatia and
Norway go with the rest.

**Nobody is sacked during a final tournament.** While a country is playing in a World Cup or a
continental championship — from the tournament's first day to its last, if it has a match inside
it (`InATournament`) — neither you nor the somebody unnamed at any other country can lose the job.
The association waits, and judges the tournament on the first Monday after it.

What you do with a country counts toward your reputation, at half the weight of a club season:
each campaign is written up the day it ends, and an association sacking costs 3 where a club's
costs 6 ([reputation.md](reputation.md), "A country's campaigns").

### Its matches are yours

A country's football lives in two places, and both are the country's:

- **Friendlies** are arranged per window in `career_international`. The world leaves yours alone
  and the career stops on them; you play them with `SimulateInternational` or by entering the score.
- **Qualifiers and tournaments** are continental competitions like the Champions League, kept in
  `career_cont_match`. Yours are mirrored into `fixture` by the same `ScheduleYourNights` that
  gives you your club's European nights, so they arrive as ordinary matches of yours and everything
  — the calendar, simulating, entering an FL26 score, the report — works on them unchanged.

Anything that reads a country's history reads both tables (`CountryMatches`). Reading only the
friendlies, which an early version did, leaves a national manager with an empty record, an empty
fixture list, and no country ever falling open — every one of those was real until both were read.

The squad is yours to name while a window is open, up to 23 of the eligible players, and it is
fixed once the country has played in that window. Name nobody and the selectors pick for you.

### On the screens, the way the club is (2026-11-28)

The country is shown the way the club is, not on a page of its own under the World tab. Holding
both jobs, the row under the top bar carries a **club / country switch** on the Team and Season
tabs (`CareerState.side`, remembered between sessions); holding only the country, the screens show
it without asking. With the country on show:

- the top bar names it, with its flag, and its next match;
- **Team** mirrors the club's where a country has the same thing: **Squad** (the call-ups as a
  list — club, caps, goals and ratings for the country, fitness and form; no wages, contracts or
  selling) and **Tactics** (its own shape, XI and instructions, kept in `career_nation_tactics` and
  `career_nation_lineup`, which its matches — simulated or watched — are played with), plus
  **Call-ups**, where the squad is named. Staff, the academy, development and the dressing room
  stay the club's. Between windows the squad is the side the selectors would pick today, so the XI
  can be set before the squad is named; a player who is not called up is replaced by the best left;
- **Fixtures** and **Calendar** read its qualifiers, tournament games and friendlies
  (`CareerGame.NationFixtures`), July to June whatever your league's season is;
- **Competition** opens on its first competition, and lists all of them in the row.

The Competition row lists **every competition of the team on show** — the club's league, its
domestic cups and its continental ones — and opens a continental one at `/competition/continental`,
the confederation screen kept inside the Season tab. The European nights used to be reachable only
from the World tab. A calendar-year league's season meets two continental editions (the one ending
in its spring, the one starting in its summer), and both are listed.

A country taken after a stage was drawn has that stage's remaining matches put on your list when
the job is taken (and, for older saves, when the career is opened) — before, the world played them
for you. Leaving a country hands its unplayed matches back to the world.

Every match of yours — club or country — keeps both team sheets in full (`player_match`), whatever
league it belongs to: the world's other matches keep only the lines where something happened
(docs/match-detail.md), which left a national match's report with seven of your starters and one
of the opponent's. Played through in a save (March 2029, South Africa): simulated and watched
matches both start the XI set on the country's Tactics screen, and an instruction changed during a
watched national match changes the country's instructions, not the club's.

## Offering yourself

Any club in a league can be offered your name from its page (X), with no job open. Before your agent
goes, the screen shows how secure their manager is, how they read you, and whether a no would get back
to your own board. Their board answers within days (three when it is sure either way, eight when in
two minds), from factors only (CareerGame.Pitch):

- **No** — their case for you falls short even knowing you want the job. The answer names what held
  them back. If you are in work and they are in your own country, word gets back: your board's
  confidence drops by 4. They stop watching you for six months.
- **Keep you in mind** — they would have you, but their manager is new or doing his job. You go on
  their watch list as told; their board stands two places less from him for six months; if the job
  opens, you are their first call.
- **Make room** — they would have you by a clear margin (2 out of work, 4 in work) and their manager is
  already within three places of their patience: they part with him that day and offer you the job.

One offer per club per six months; at most three waiting at once. The Watching screen lists them.

**Your club contract** (2026-12-15, docs/manager-contracts.md). A club job now runs to a contract's
end: the day after it, you leave free with no reputation lost and the club goes on the market.
Clubs come to you as before and the choice is yours; your board can hold you to your contract when
you take the job only on a knife-edge (a relegation fight, or a race for the title, promotion or a
continental place it wants, three points either way), and never in your last six months.
