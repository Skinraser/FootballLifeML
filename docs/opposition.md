# Reading the other side

Status: 2026-11-12. Code: `FootballLifeModing.Engine/Sim/Opposition.cs`,
`FootballLifeModing.Engine/CareerGame.Opposition.cs`. No schema change.
Screen: **Transfers → Scouting → Next match**. The other half of [scouting.md](scouting.md).

## What this replaced

You walked into a match knowing the other club's name and where it sat in the table, which is
what a newspaper tells you. Meanwhile **every match in the world is played by the real match
engine** and leaves behind possession, shots on and off target, corners, fouls and expected goals
(`match_stats`), plus every player's minutes, goals, assists and rating (`player_match`). Almost
none of it was ever read back.

Nothing here invents anything. Every number in a report is one the world actually produced, and
every sentence is drawn from those numbers — which is why the report can be about the opposition's
**season** rather than about its star rating.

## What a report says

```
AT HOME TO BUKOVYNA CHERNIVTSI            13th    DWLLD
2027-01-09 · Ukrainian Premier League · Your scouts have been to watch them

RECORD 2–6–7   GOALS 23:39   SHAPE 4-3-3   THEIR MANAGER Youth project
SCORED / XG 1.5 · 1.6    LET IN / XGA 2.6 · 1.5    POSSESSION 48%    SHOTS 13.2 · 13.1

Youth project: Builds a young side and lets it grow up together. — they are balanced, they press high.

WHAT YOUR SCOUTS SAY
  They have let in 2.6 a game off 1.5 of chances: they are being punished for what they give up.
  They press, which means your defenders will be asked questions on the ball.
  They foul: 15 a game. There will be set pieces.

Their goals: 65% from the front, 21% from midfield, 13% from the back.
```

The verdict is the point of the screen. A league table says they have let in 39 goals; it cannot
say that their chances conceded were only worth 22, and that something has been going badly wrong
in front of their keeper. Each line is a measured thing:

| said when | |
|---|---|
| goals and expected goals part company by over 0.28 a game | they are riding their luck, or wasting it |
| the same at the back | their keeper is carrying them, or their defence is being punished |
| 54% of the ball or more, or 46% or less | they will have it, or they do not want it |
| they counter and do not keep the ball | everything is in the first six seconds |
| a high line, or a high press | there is room in behind; your defenders will be asked questions |
| 14 fouls a game or more | there will be set pieces |
| three won or three lost in a row | the run is its own problem |

## How much you are told

The same shape as a player's level: what you get depends on who you employ. It reads
`Coaching.With(StaffRole.Scout)` — your scouts, with the assistant lending a little.

| | under 30 | 30–64 | 65 and up |
|---|---|---|---|
| | **thin** | **fair** | **full** |
| The table, form, goals | yes | yes | yes |
| Their shape, the men who hurt you, the season's numbers | — | yes | yes |
| Their instructions, the side they will put out, where the goals come from | — | — | yes |

"Nobody has been to watch them" is what a thin report says, and all it gives you is the table —
which anybody can read. A **fair** report's verdict is drawn from the measured numbers only: it
will not quote their instructions, because that is the tier above it.

Every player in a report is read through [the knowledge model](scouting.md), so a danger man at a
club nobody has watched is a **range**, like anybody else. Sending a scout to their competition
sharpens the report as a side effect, which is the join between the two halves.

## The side they will put out

Their best eleven in their manager's shape, by **the slot each man would fill** rather than the
position on his registration — a report that lists two left backs because both are registered
there tells you nothing about the shape they will stand in.

Their manager himself is no more written down than before: a style is derived from the career's
seed and the club's id ([managers.md](managers.md)), so his formation, his instructions and the
sentence describing him cost nothing and are the same man every time you look.

## Where the goals come from

By the position of whoever scored them, grouped into the back, midfield and the front.

This is the one thing the report would like to say better. The match engine knows what **kind** of
chance every goal was — `Shot.Kind` is one of open, through, cross, header, cutback, long, corner,
free-kick, penalty, rebound, counter — but only yellows, injuries, substitutions and sendings-off
are written to `match_event`, so the kind is computed and thrown away. Storing it would make
"they live off crosses" or "a third of their goals are set pieces" possible, and it is a change to
the match engine's own hot path, which is why this reads the next best thing that *is* recorded.

## What is not modelled

The chance kinds above. Their injuries and suspensions, so a report cannot tell you their best
centre half is out. Head-to-head history. How they set up **against a side like yours**
specifically, rather than in general. Anything about their mood or their manager's job security.
Reports on a cup opponent from another country read the same as a league one, with no allowance
for how little anybody has seen of them beyond what the knowledge model already does. And nothing
is remembered: the report is worked out fresh each time you open it, so there is no record of what
your scouts told you last time and no way to be shown they were wrong.
