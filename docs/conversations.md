# Who wants a word: the press, the board and your players

Status: 2026-11-27. Code: `FootballLifeModing.Engine/Sim/Conversations.cs` (the rules),
`CareerGame.Conversations.cs` (asking, answering, the assistant's read), `CareerGame.ConversationTopics.cs`
(what each of them asks and what you can say), `CareerGame.Pledges.cs` (what you said that has to
come true). Schema 60. Screens: an answer card in the **Inbox**, and **Club → Supporters → Who wants
a word / Your word**. Tests: `ConversationTests`.

## What this replaced

[press.md](press.md): one reporter, five fixed questions, the same four tones for every one of them,
and a table of numbers behind each tone shown as `Fans + · Squad − · Board −`. Saying "take it on
yourself" did the same thing whoever had had a bad game, whatever the board thought of you and
however often you had said it before — a meter to read rather than a decision, and nothing you said
was ever held against you. The board never asked you anything, and a player only ever came to ask to
leave.

## Who asks, and about what

Each asks out of what the week actually held. At most one reporter a week, the board once a month,
one of your players a fortnight. Nobody asks the same thing about the same man again for weeks.

| Who | When | The question |
|---|---|---|
| **The press** | a derby inside a week | what it means to you |
| | a defeat in the last week | what went wrong — and the answers know who had the worst of it and whether you were down to ten |
| | a bid for one of your men, or — while a window is open or a fortnight from opening — a club that has said it wants him | is he for sale? Once answered, not again while you are held to keeping him, not about the same club inside a year, and not about another club inside four months |
| | the supporters have turned | what do you say to them? |
| | two places or more below the board's ask, after six games | is this squad good enough? |
| | top two after eight games, having just won | can you win the league? |
| | somebody in the squad is furious | is there a problem? |
| **The board** | overdrawn, or the wage bill over budget | will you sell *him* — the dearest man outside your first eleven? |
| | three places below its ask after eight games, and worried | where will we finish? |
| | a window has just opened (or you called for signings in public) | is the money enough? |
| **A player** | left out — under 60% of the minutes his standing expects, and unhappy | what's going on? |
| | his contract runs out inside nine months, a key man or a regular | where do I stand? |
| | you named him in public after a defeat | why did you hang me out to dry? |

A question you never answer **lapses** — a reporter after a week, a player after ten days, the board
after two. The press shrug. The board and a player who came to your door do not: silence is itself
an answer, and it costs you with them.

## What an answer does

Each answer is a list of **effects**: who feels it, how much, and why, in words. Nothing is a fixed
number; each is read off the people who hear it.

- **A named man** takes it by his personality (docs/dressing-room.md). Being named in public hurts
  everybody, a determined professional least (`Words.Named`). Being told to earn it is a standard to a
  professional and a complaint to anybody else (`Words.Challenged`). Being shown the door is welcome
  to the ambitious and a wound to the loyal (`Words.ShownTheDoor`). And then his temperament
  multiplies it, as every word does (`Morale.AfterWord`).
- **The dressing room** is moved man by man, each by the trait the word leans on (`Lean`): standing up
  for them reaches the loyal, calling for signings stings the ambitious most, and some words **split
  the room** — taking the pressure off is a relief to the nervy and a let-down to the fiery
  (`Lean.Temper`); "not good enough" is a standard to the professionals and a complaint to the rest
  (`Lean.Standard`). The reaction names who took it worst and who it lifted.
- **The supporters and the board** read the situation: a manager under pressure is heard differently
  from one who is flying, and a board with no money hears a public call for signings very
  differently from one that has some.
- **Your record.** A promise is worth more from a manager who keeps his (`Words.Credit`, from 0.3 to
  1.4 of its worth): every promise to the supporters or the board you have kept adds a little to the
  next one, every one you have broken takes a lot more off it.

Some answers set things in motion: a player put on the list, money found or handed back, a lower
league objective (kept beside the old one, superseded, as a split league does), a promise to one of
your players (in `career_promise`, judged with the dressing room's), and a man you named knocking on
your door. Calling for signings in public brings the board to ask what you need.

## What you see before you answer

**Your assistant's read** — never a meter. For each answer he names the one or two things that will
matter most, who will feel them and why: "Kalandarishvili is faint-hearted; he would not like it —
being told to earn it." He says what it would hold you to and by when, and how often you have kept
your word to these people before. An assistant below **50** does not know your players well enough
to say how a particular man will take something, and says so rather than guessing.

What he says is what happens: the read and the answer are worked out from the same effects.

## What you see after

Who took it how — "The supporters liked it — they want their best players kept", "Took it worst:
…" — the headline for the press, and, if you gave your word, what you are held to.

## Your word (pledges)

A promise to the supporters or the board is written down with a day it falls due and what keeping
and breaking it will do, and judged on that day whatever you have done since (`career_pledge`):

| | Kept when | Judged |
|---|---|---|
| beat them (a derby) | you won the match | the evening it is played |
| take N points from the next five | the points came | as soon as it is certain either way |
| finish Nth or better | the season's write-up says so | when the season is written up |
| keep him past the window | he is still yours | when the window shuts — broken the day he goes |
| sell him | he has gone | the day he goes — broken when the window shuts |
| the wage bill within budget | it is | the day after the window shuts |

Keeping your word is worth more than the answer bought you; breaking it costs more again, and it is
remembered. A promise made at a club you have since left is void: there is nobody there to hold you
to it. Each verdict arrives in the inbox with who took it how.

## What is not modelled

The rest of the world's managers never say anything. A reporter with a grudge, or a paper with a
line. Questions about a referee or another manager. A captain whose word carries the room. Players
reacting to what you said about a team-mate beyond the whole room's lean.
