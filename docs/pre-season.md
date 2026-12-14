# Pre-season friendlies

One popup, then plain rows in Fixtures. No tours, camps, new screens or new values.
Mockup: [mockups/pre-season.html](mockups/pre-season.html), and boards 52–53 on the "Squad and Tactics on a pad" canvas.

## When

On the first day your next competitive match is between 14 and 70 days away, clubs ask for a
friendly (`CareerGame.PreSeasonFriendlies`, run every day). That is usually the first day of
the season. The career stops with the message, and the popup opens over the screen.
**B** leaves it for later: the Fixtures screen then shows *Pre-season friendlies to choose*.
If nobody has answered by the day before the first date, the assistant's pick goes in by itself.

## The dates

The dates are the Saturdays and Wednesdays from five days ahead to four days before the first
match, at least three days apart. A date within two days of a match already on your list is
skipped, and at most the last eight are kept. A date nobody asked for still shows, as free.
There is room for six friendlies (`FriendliesRoom`).

## Who asks

Each club that asks comes from one of three parts of the world, and the popup shows them as three
sections: your country and the rest of the world side by side, your continent under them with the
room of two.

| Part | Who | Where | Money |
|---|---|---|---|
| Your country | a division above yours down to three below, picked by strength: from 20 weaker to 12 stronger | a club from below: theirs; else yours if they are smaller, theirs if not | from below about 12% of your matchday gate; else 30–40% |
| Your continent | another country of your confederation, from 8 weaker to 15 stronger | yours if they are smaller, else theirs | 50–60% of a gate, more from a bigger club |
| Rest of the world | another confederation (never Oceania), no more than 15 weaker | theirs | a gate or more, the trip paid |

There is no separate group for the lower divisions: a strong side lower down asks like any other club
of your country, and a much weaker one does not ask at all. When it asks, the match is the biggest
gate of its summer, at its ground.

For a date, your country and the rest of the world each bring one to three clubs, your continent up
to six, and sometimes a part brings none; each club asks for one date. What the date suits sets the
range: your own country early and late, trips abroad in the middle. A bigger club (strength 70+) can
get more (one more from your country or the world, two more from your continent), a small one
(under 55) fewer. A summer usually brings 4–10 offers a date. The strongest and the linked clubs are
dealt out over the dates, not all on the first.

The assistant wants a mix: each club he has already picked from a part of the world, or at the same
ground, counts against the next one like it.

Clubs with a link to yours come first, and the link is the reason they give:

- a player of yours came from them in the last three years
- a player of theirs used to be yours
- a player of yours is from their country

Without a link, the reason is what a club like that wants from a summer match against you.
Each offer is tagged with what it gives:

- **Fans:** at home.
- **Youth:** a much weaker side, so there are minutes to spare.
- **Money:** half a gate or more.
- **Test:** about as good as you, or better.

## The assistant's six

The assistant suits each date to its place in the summer:

- **The first weeks:** fans and minutes.
- **The middle:** the money.
- **The last weeks:** a test.

He takes the best offer for each date and leaves the weakest dates free until six are left.
In the popup, **▲ ▼** moves through the dates and **▶** (or **A**) goes into who asked for the
focused date. **A** puts a club on that date, and *Keep the date free* clears it. **Y** puts the
assistant's six back, and **X** sends them to Fixtures.

## The match

A friendly is a `fixture` row with `cup = 'friendly'`, no competition and no `international_id`
(an `international_id` marks your country's friendlies). It stops the calendar and is played like
any match of yours: in FL26, or by the sim. It counts for nothing but:

- **Money:** the agreed fee goes into the balance under gate income (`in_gate`). The home gate is
  not paid on top.
- **Supporters:** a home friendly adds one point of confidence (`career_fans_log`
  cause `friendly`).
- **Minutes:** the minutes go into `player_match`, so players grow from them as from any match.
  Fitness, form and injuries count too.

It does not touch the board, morale, the table, a player's season (`player_season`), yellow cards,
bans or fans' result reactions. Readers of the form, the record and match counts leave friendlies
out with `CareerGame.NotFriendly(alias)`. Other clubs' friendlies are not played.
