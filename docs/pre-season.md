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

| Part | Who | Where |
|---|---|---|
| Your country | a division above yours down to three below, picked by strength: from 6 weaker to 5 stronger (further down if needed, below) | a club from below: theirs; else yours if they are smaller, theirs if not |
| Your continent | another country of your confederation, from 3 weaker to 5 stronger (further down if needed) | yours if they are smaller, else theirs |
| Rest of the world | another confederation (never Oceania), from 3 weaker to 5 stronger (further down if needed) | theirs |

Abroad, the clubs come from many countries rather than the top of the strongest leagues: linked
clubs first, then one club a country in turn, the countries in a different order every summer (a country with more clubs your size tends to come earlier), and
from each country the club nearest your strength first.

The fee is the match's, never the part of the world's, so a trip far away is not picked for the
money: at your ground about 30% of your matchday gate, more the stronger the side that comes; at
theirs about 30% of their gate, more the bigger you are next to them. The popup does not show it;
the money comes in after the match.

There is no separate group for the lower divisions: a strong side lower down asks like any other club
of your country, and a much weaker one does not ask at all. When it asks, the match is the biggest
gate of its summer, at its ground.

For a date, your country and the rest of the world each bring one to three clubs, your continent up
to six, and sometimes a part brings none; each club asks for one date. What the date suits sets the
range: your own country early and late, trips abroad in the middle. A bigger club (the top tenth of the world, strength 76+) can
get more (one more from your country or the world, two more from your continent), a small one
(the bottom four tenths, under 68) fewer. A summer usually brings 4–10 offers a date. The strongest and the linked clubs are
dealt out over the dates, not all on the first.

When a part of the world has too few clubs in that range, the reach goes further down a step at
a time (up to 8 more), so a strong club, which has few clubs above it, is still asked by strong
sides and some a little weaker. A big club also gets at least one more club from each part on a date.

The assistant wants a mix. Each club he has already picked from a part of the world counts against
the next one from there, and he keeps home and away level: a ground he already has more of counts
heavily against the next match there, and the dates he leaves free come from the side he has more
of.

Clubs with a link to yours come first, and the link is the reason they give:

- a player of yours came from them in the last three years
- a player of theirs used to be yours
- a player of yours is from their country

Without a link, the reason is what a club like that wants from a summer match against you.
Each offer is tagged with what it gives:

- **Fans:** at home.
- **Youth:** a much weaker side, so there are minutes to spare.
- **Test:** about as good as you, or better.

## The assistant's six

The assistant suits each date to its place in the summer:

- **The first weeks:** fans and minutes.
- **The middle:** a mix of grounds and parts of the world.
- **The last weeks:** a test.

He takes the best offer for each date and leaves the weakest dates free until six are left.
In the popup, **▲ ▼** moves through the dates and **▶** (or **A**) goes into who asked for the
focused date. **A** puts a club on that date, and *Keep the date free* clears it. **Y** puts the
assistant's six back, and **X** sends them to Fixtures.

## The match

A friendly is a `fixture` row with `cup = 'friendly'`, no competition and no `international_id`
(an `international_id` marks your country's friendlies). It stops the calendar and is played like
any match of yours: in FL26, or by the sim. It counts for nothing but:

- **Money:** the fee goes into the balance under gate income (`in_gate`). The home gate is
  not paid on top.
- **Supporters:** a home friendly adds one point of confidence (`career_fans_log`
  cause `friendly`).
- **Minutes:** the minutes go into `player_match`, so players grow from them as from any match.
  Fitness, form and injuries count too.

It does not touch the board, morale, the table, a player's season (`player_season`), yellow cards,
bans or fans' result reactions. Readers of the form, the record and match counts leave friendlies
out with `CareerGame.NotFriendly(alias)`. Other clubs' friendlies are not played.
