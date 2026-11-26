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

**Which season.** The world begins on 1 January 2026 (docs/league-structures.md, "The world begins on 1 January"). The July–June countries' season before is 2025/26, which feeds the 2026/27 competitions and is not simulated. The calendar-year countries' season before is 2025, which feeds the 2026 competitions; their 2026 is played from 1 January. Every season and cup given is finished.

**The first editions' real fields.** A club competition whose field was settled before the world began (the 2026 Libertadores by the 2025 seasons, the 2026/27 Champions League by 2025/26) names its real entrants. These are edition rows in `entry.rows`: `edition`, the association in `members`, the clubs in `clubs` and the stage they enter in `places[0].stage`. That edition is filled by those rows alone: no league place, holder or extra place is worked out for it. A club that came in from another competition (a Champions League qualifying loser in the Europa League) still arrives by the flows. A named club is looked for in its association's top league, then among the association's other clubs. A named club plays even if it also plays another of the body's competitions that edition (the Champions Cup's clubs in the Leagues Cup). A club the database doesn't have leaves its place to its association's best club that isn't in. An association the database has no league for leaves the place empty, as its places by the rules would be. Later editions are filled by the rules, from the career's own seasons. Edited in a competition's access list: a row's **Only edition** and **Clubs that really entered**.

**Not covered yet:**
- An Apertura/Clausura league's tournament champions aren't seeded: only the season's aggregate table is. Where a competition names its first edition's clubs, this doesn't matter for it; elsewhere, a place given to a tournament champion in the first season is filled the way any vacated place is.
- National-team competitions' first editions (a Nations League's first tiers, for example) still start from the ranking.
