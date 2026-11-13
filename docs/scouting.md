# Not knowing everything

Status: 2026-11-12. Code: `FootballLifeModing.Engine/Sim/Scouting.cs`,
`FootballLifeModing.Engine/CareerGame.Scouting.cs`. Schema 40.
Screens: **Transfers → Scouting**, and every level you are shown anywhere.

## What this replaced

`/transfers/search` returned **every player in the world with his true level on it**, sorted by
that level. There was nothing to find out, so there was nothing to decide: the right signing was
whoever had the biggest number you could afford, and the transfer market was a database query with
an ORDER BY. A scout would have had nothing to do, which is why there were none.

## One number, read through everything

How well you know a player is 0 to 100. Everything you are shown about him is read through it: his
level, his abilities, what he might become, and what the screen says he is worth.

**There is a floor you get for nothing.** You know your own players; you have played against the
men in your division twice a season; you know the country; you have heard of the continent. And
you know the best players alive wherever they play, because everybody does.

| | |
|---|---|
| Your own players | **100** |
| Your own division | 55 |
| Elsewhere in your country | 32 |
| Your own confederation | 16 |
| The rest of the world | 5 |
| **Plus fame**, whatever country he is in | 72 at level 85+, 52 at 80+, 34 at 76+, 18 at 72+ |

Fame matters more than it looks. Without it, proximity alone had the best player in the world
reading **87–99** to a manager in Ukraine, which is not a thing anybody in football has ever not
known. You do not need a scouting network to have an opinion on Mbappé; you need one to have an
opinion on a nineteen-year-old at Defensor Sporting. So the floor rises with how good he is, and
the players scouting is actually *for* are the ones it leaves in the dark.

## Being wrong, and being wrong in a direction

```
your guess  = truth + bias × (how much you do not know)
what shows  = your guess ± spread × (how much you do not know)
```

The bias is drawn once from the career's seed and his id. It is a **misreading, not noise**: the
same career always gets the same man wrong in the same direction, which is what makes a scouting
report something you can be systematically fooled by rather than a number that flickers every time
you open his card. At most 7 levels out, with a range up to 9 either side of the guess.

The range is drawn around the **guess**, not around the truth, so it can sit entirely on the wrong
side of him. A scout can be wrong, and you have no way of knowing which one is.

Over 94 you are told a number instead of a range: close enough is close enough.

## Sending somebody

A **scout** is a member of staff like any other, hired on Board & club → Staff, with a quality and
a **country he knows** — simply where he is from. He is quicker there and sees more, so hiring one
is a decision about *where* you want to look as much as how good he is, and the market offers men
from all over the world rather than only your own country.

| | at home | abroad |
|---|---|---|
| One player | 10 days | 15 days |
| A whole competition | 28 days | 42 days |

A trip is **days of the calendar**, not a button: the scouts due back report on the career's own
daily tick. What a trip adds is a share of what you did **not** know, so the gap to certainty is
what closes:

```
Lucas Vargas, a 22-year-old in Brazil, really 66
  before anybody looks   52–70   known  5   a name on a list     potential: —
  after one trip         61–67   known 63   watched              potential: 68–78
  after two              64–66   known 85   well watched         potential: 70–76
  after three            66      known 94   known                potential: 70–76
```

Going back a fourth time is barely worth the journey, which is what stops one scout and one player
being the whole system. No amount of watching gets you past 99 — certainty is for your own players.

A **competition sweep** brings back a little on everybody in it, up to 600 players, and names the
five your scout liked. It is how you find the men you did not know to ask about. **Calling a scout
back early is worth nothing**: whatever he had half seen is of no use to anybody.

## What it does not touch

**Nothing in the simulation reads any of this.** The world buys, sells and picks its sides on true
levels exactly as before. What a club would ask for a player, what he would be paid, who a rival
is in for — all of it is worked out on what he *is*. That is what makes hiding the truth safe: a
wrong guess costs you a signing, it cannot corrupt a season.

It is also why `PlayerCard.Level` and `PlayerCard.Value` are the **truth** — the engine reads them
— and the screen draws `Reckon` and `LevelRead` beside them instead. A screen that drew `Level`
would hand you the one thing scouting hides, and the big badge on the player card did exactly that
until it was caught.

## Searching for what you cannot see

A level filter cannot be applied in SQL any more: you would be filtering on the truth, which is
the one thing you do not have. The query fetches 12 levels below what you asked for and the filter
is applied to your **guess**, and the list is ordered by your guess too — so the best player you
can see is the best player you have *seen*, not the best player there is.

## A career that already existed

Two things had to be true for this not to ship invisible:

- **The staff market now keeps at least five of every job.** It only ever topped up against a
  total, and the market was already full of the old six roles, so no scout would ever have been
  generated for a save that existed before this.
- **A club is given the scouts its standing says it has always had**, the first time you open the
  screen — the same reasoning as `EnsureStaffAt`, applied to the one job that came later. A club
  with a full coaching team and nobody out looking is not a club getting by; it is a club with a
  hole where this feature was added.

## The other half

Scouting players is one side of it; reading the side you play on Saturday is the other, and it
uses the same staff and the same knowledge model — [opposition.md](opposition.md).

## What is not modelled

A scouting *network* — assignments to a region or a position rather than
a named player or competition. Scouts who get better, or who are poached. Knowledge decaying when
nobody has watched a man for two years. A scout's own bias, so that two reports on the same player
disagree. Recommendations that arrive unasked, which is most of what a real scouting department
does. And the world's clubs scout nobody: they buy on true levels, as they always have.
