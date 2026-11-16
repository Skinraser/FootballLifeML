# The dressing room

What your players feel about being here, and what it costs you when they stop feeling much.

Two halves, built on different bargains. A **personality** is derived: a pure function of the
career's seed and the player's id, so every one of a hundred thousand players in the world has one,
it is the same every time it is asked for, and nothing had to be written, migrated or generated to
give him it. **Morale** is written down, but only for the club you manage. It starts at the settled
point, which changes nothing on the pitch, so the rest of the world plays exactly as it did before
any of this existed. It is the same bargain the staff struck: a man is made real where somebody
will look at him.

## Who he is

`Sim/Dressing.cs`, `Personality.Of(seed, playerId)`. Five traits, 1 to 20, drawn on a bell so most
players are ordinary and a few are not:

| | |
|---|---|
| **Ambition** | How much he wants to play. Decides how hard being left out bites, and how soon he says so. |
| **Loyalty** | What the club itself is worth to him. A loyal man falls further before he asks to leave. |
| **Professionalism** | How he keeps himself. Steadies his morale — he turns up whatever he thinks of it. |
| **Temperament** | How level he is. `Swing` multiplies every move of mood, so a brittle player is the one you spend the season managing. |
| **Determination** | Whether he plays through a bad spell. Softens a beating, and decides whether a rocket works. |

You never see the numbers. `Read()` gives what the staff would say — "ambitious", "a model
professional", "level-headed" — which is all a manager ever gets.

## What he feels

`Morale`, 0 to 100 on `player_state.morale`. **65 is settled** and is worth exactly nothing on the
pitch; that is what lets a career that was already running carry on unchanged.

- **A week of being played, or not** (`SettleMorale`, each Monday beside the wages and the
  training). His share of the minutes *he* could have played — the club's matches at ninety
  minutes each, which is his own ceiling and not the eleven places the club had to fill —
  against what his standing expects —
  80% for a key player, 60% for a regular, down to 5% for a youth. Being played more than expected
  is worth less than being played less is worth against you: nobody is delighted to be picked, they
  are only upset to be dropped. Deliberately slow — a fortnight out is a grumble, half a season of
  it is a problem.
  The share is the better of his season and his last five matches (`PlayingShares`). On the season
  alone a man left out until November and picked every week since still read 60% in March — under
  the 80% a key player expects — and asked to leave while starting. A man who is playing now knows
  it: his mood mends, and nobody playing the share his standing expects asks for a move, however
  sore he still is. The same share judges a promise of playing time.
- **A result** (`MoraleAfterMatch`, from `AfterYourMatch`). Worth more to the men who were on the
  pitch than to the ones who watched.
- **A word** (`MoraleWord`) — a promise kept or broken, a request answered, a team talk. Felt at once.

It reaches the match through `SquadPlayer.MoraleBonus`, worth up to ±0.5 of a level (it was ±2 while a level was worth a quarter of what it is in a duel now, docs/match-engine.md) — the same weight as form,
because what a man feels about being here is worth about what his last five games are worth. It is
subtracted from his handicap in the duels (`MatchEngine.Now`), so it lands where matches are
decided rather than on a team rating.

Below **30** he says so, and the crossing is an alert — once, on the crossing only, or a squad of
twenty would fill the inbox every Monday.

## Asking to leave

`CareerGame.Promises.cs`. A player unhappy enough asks for a move, once, the more readily the less
loyal and the more ambitious he is. Then it is yours to answer:

- **Let him go** (`GrantRequest`) — he settles at once, and the club will listen to offers.
- **Turn him down** (`RefuseRequest`) — it costs him, and it costs more the more he wanted it.
- **Turn him down with a promise** — it costs a third of that, because he is waiting to see.

## Promises

A promise has a day by which it has to be true, and is judged on that day whatever you have done
since (`JudgePromises`, weekly).

| Kind | Kept when | Due |
|---|---|---|
| `playing_time` | he has had 80% of the minutes his standing expects | 90 days |
| `sell` | he is no longer yours | the end of the next window |

Keeping one is worth **+14** of his mood. Breaking one costs **−32** — far more than refusing him
ever cost, which is the whole point of being able to make one. A player who has left takes his
feelings with him; there is nobody to tell.

## What you say before kick-off

`Talks` for the rules, `CareerGame.TeamTalk.cs` for the career's side of them. Five things to say,
once per match, worth a point or two of mood either way.

It is said to **the men who are there**: the eleven you picked and the bench, and nobody else
(`MatchdaySquad`). A reserve who is not at the ground hears none of it and his mood does not move
— which is also what makes telling a side you picked them for a reason mean anything. The point is never how far it moves a man
— it is which way it goes, for whom, **and in what week**: the same words are a lift in one
dressing room and an insult in another.

What a man makes of it is read off his personality, the room, what he already feels, and how much
he has been playing:

| | |
|---|---|
| **Say nothing much** | Never wrong, and worth nothing — until a bad run makes saying nothing look like having no answers, and then it stings. |
| **Tell them they can win it** | For a side that doubts itself, and for an underdog. Wasted on favourites at home, who already believe it, and **wrong** for one that is better than its table: soft words to a side letting you down. |
| **Tell them what you expect** | A professional hears a standard. Anybody else hears a complaint — and a side already winning hears nagging. |
| **Tear into them** | For a side **worse than it ought to be** — its league position against the rank its strength says it should hold. Only a steady, determined squad answers it; it is unfair to a weak side merely losing, and hardest on the men already low. |
| **Tell them you picked them for a reason** | You picked them. Worth most to the men in the side today who are not used to being in it, and to the ambitious. |

The room itself is `TalkRoom`: whether anybody fancies them, whether they are at home, how the last
five went, and how far **below the table their strength says they belong** they actually are, read
the way the board reads it. That last one is what a blast is for. Losing is not it — a weak side
losing is a weak side, and telling it off is telling it off for being weak.

Each of the five is the best thing to say somewhere, which a test holds them to. A side eight
places below where it belongs: tear into them (91% lifted, none stung), and encouragement is
actively wrong there (65% stung). A side simply outmatched: tell them they can win it (100%
lifted). A man out of the side: tell him you picked him. Before this, encouragement beat a blast
in every state worth measuring — one of the five was a trap and another a free win. A little seeded noise per man per match keeps two alike players from always
reading identically, without making the same choice give a different answer twice.

It reaches the pitch through morale rather than a number of its own, so a talk that lands is felt
in the duels the same way good form is.

### Reading the room before you speak

A talk is given once and cannot be taken back, so choosing one blind was a guess rather than a
decision. `TalkOptions` answers the question before it is asked: every one of the five, with how
many of the side it would lift, sting and leave cold — this room, this week. Nothing is written
by reading it, and what it says will happen is what happens; the same seeded noise decides both.

`GET /api/career/world/../fixtures/{id}/talk/options`, drawn as a card per thing you could say on
the match panel. Once it is said, who took it how is **grouped** — lifted, stung, then unmoved —
because the shape of the answer is the part worth reading, not the roll-call.

## Where it is read

- `DressingRoom()` — every player, what he feels, what the staff make of him, and the share of the
  club's minutes he has had against the share his standing expects. The unhappiest first.
- `Promises()` — what you have told them, and what became of it.
- `GET /api/career/dressing-room`, `/promises`, `POST /players/{id}/request/grant|refuse`,
  `GET|POST /fixtures/{id}/talk`.
- The **Dressing room** screen, under Squad.

Between jobs there is no dressing room: it answers with nothing, like every other club screen
(docs/manager-market.md).

## Still to come

- Team talks at half-time, with the score in front of you, not only before kick-off.
- Promises made when you sign a player, and when you take a job.
- Players who down tools rather than ask — a refusal that turns into a strike.
- Cliques, and a captain whose own mood carries the room.
