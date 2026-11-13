# What happened everywhere else

Status: 2026-11-12. Code: `FootballLifeModing.Engine/Sim/WorldNews.cs`,
`FootballLifeModing.Engine/CareerGame.WorldNews.cs`. No schema change.
Screen: the inbox, **Media**.

## What this replaced

Every league in the world plays a full season and every match of it goes through the real engine.
None of it reached you. You could manage ten years in Ukraine without once hearing that the
European champions had been knocked out by a third-division side.

## The hard part is not telling you

Twelve thousand clubs play on a Saturday, and a feed of everything is a feed of nothing. So a
result has to clear two bars at once.

**Is it anybody you have heard of?** A club's standing is the 0–100 the manager market already
ranks every club on ([reputation.md](reputation.md)).

| | |
|---|---|
| anywhere in the world | one side at **62** or above |
| **in your own country** | one side at **28** — that is where you work |

Reserve and B teams are never news, in any country.

**Is the result worth repeating?** Everything that clears the first bar is given a weight, and only
the best few of a day survive:

```
upset     (loser's standing − winner's) × 4,  × 6 in a cup
thrashing (margin − 3) × 10
haul      a hat-trick 30, four goals 45, five or more 60,  three assists 25
```

The numbers matter more than they look. **An upset has to outrank a man's good afternoon**: left
level with hauls, a day's news came out as four men who had scored four against relegation sides
and not one shock anywhere in the world. A 35-point upset now weighs 140 against a four-goal
haul's 60.

Then three rules on what actually goes out:

- **At most four lines a day**, and **at most two of them hauls** — somebody somewhere scores four
  every week.
- **One match, one line.** A hat-trick in a 4–0 was being reported twice, once as the haul and once
  as the scoreline: the same news in two voices.
- **Your own country goes in first**, whatever else happened. A round-up with room for Bahrain and
  none for the league you work in is the wrong round-up.

## What it reads like

```
Paris Saint-Germain 0–1 AJ Auxerre. Paris Saint-Germain will not want to see that one again.
Olympique de Béja 2–0 Espérance Tunis. Espérance Tunis will not want to see that one again.
Rasisalai United 6–2 Port FC — and Port FC are not supposed to lose like that.
Ahly Benghazi 0–1 Khaleej Sirte SC. Khaleej Sirte SC were not given a prayer beforehand.
```

```
Shirak Gyumri 2–1 Ararat-Armenia Yerevan. A result Ararat-Armenia Yerevan will be asked about all week.
Metalist Kharkiv 1–7 Prykarpattia. Not a scoreline anybody saw coming.
Maksym Voitikhovskyi helped himself to a hat-trick as FC Oleksandriia beat Inhulets Petrove 4–1.
Andrii Boriachuk helped himself to a hat-trick as Nyva Ternopil beat Lokomotyv Kyiv 4–2.
```

There are five ways of saying a shock and three of saying a scoreline, chosen by the match's own
id, because four identical sentences in one bulletin read like what they are — a template.

## What it costs to run

Two queries a day, both bounded by the matches actually played that day:

- the day's fixtures with both sides' standing beside them, which is a row a club the career
  already keeps (`career_strength`);
- the day's `player_match` rows with three or more goals or assists — and **goals and assists are
  kept for every league in the world** ([match-detail.md](match-detail.md)), which is exactly what
  this needs and all it needs.

## What is not modelled

Runs — unbeaten, winless, a club that has not scored since October — which need history rather
than a day. Titles won, clubs relegated and cups lifted, which the career knows about and does not
report. Record transfers. A manager sacked at a big club, though the manager market has it. A
teenager scoring on debut, which would need an age and a first appearance rather than a goal
count. And nothing is ever followed up: a shock on Saturday has no consequence anybody mentions
again.
