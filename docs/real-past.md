# The real world before the career

A career's first season hands out places that the season before it earned:
- the Champions League field comes from last season's tables and cups;
- a super cup comes from last season's champion and cup winner;
- the continental holders' places, the Intercontinental Cup and the Club World Cup come from the continental cups' past winners.

The career never played that season. Until 2026-11-24 it could only guess, by the clubs' strength. Now the structure files say how it really ended (`CareerGame.RealPast.cs`). At the start of a career, the engine writes this down as if the career had played it, into the same tables the career fills itself every season after.

| Where | What | Written to |
|---|---|---|
| A country file's `before` | `tables`: each top league's final table, champion first. `cups`: each knockout cup's `winner` (and `runner_up`). `label`: which season it was. `verify`: what's uncertain. | `career_league_final` and `career_cup_won`, for the season before the career's first |
| A club competition's `past_winners` | `edition` (the year its first stage was played in: 2025 for 2025/26) and `club` | `career_cont_won` |

Clubs are named as the database names them. A league's own clubs are matched first, then any club. A league's clubs that the table doesn't name (promoted since) come after the named ones, by strength. A name that matches no club is skipped, and a league or cup with nothing given falls back on the clubs' strength, as before.

Both can be edited in the database app's Structures tab:
- a country's **The season before**;
- a competition's **Past winners** tab.

**Which season.** The season before the one a career starts in. For a country on a July–June calendar, that's 2025/26, which feeds the 2026/27 competitions. A calendar-year country is different: a career begun in July 2026 plays its 2026 season, the one in progress (from its first match, "on the way in"; its file's 2027 dates are only shifted into place). So its season before is **2025**, which feeds the 2026 competitions. Every season and cup given is finished.

**Not covered yet:**
- An Apertura/Clausura league's tournament champions aren't seeded: only the season's aggregate table is. A place given to a tournament champion in the first season is filled the way any vacated place is.
- National-team competitions' first editions (a Nations League's first tiers, for example) still start from the ranking.
