# Changes to the world since the last deploy

What the next world publish will carry that the devices don't have yet. Covers everything a publish
sends ([world-updates.md](world-updates.md)): the world database, `data/structures/`,
`data/additions/` and `data/nations.csv`. Careers' own saves don't count.

**Every change to any of these gets a line below on the day it is made. After a publish, the list
starts again under the new deploy.**

## Last deploy

**2026.12.13.1759**, published 2026-12-13 17:59, the `world` release on GitHub.

## Since then

Checked 2026-12-15 against the released zip:

| Part | Change |
|---|---|
| World database | None. Every table is the same as in the release. |
| `data/additions/`, `data/nations.csv` | None. |
| `data/structures/` | Broadcasting split in five countries, below. |

### 2026-12-13: broadcasting split, England, France, Germany, Italy, Spain

From [economy.md](economy.md), *The 2026-12-13 broadcasting split*. Two new keys in the country
files:

- `tv_of_top`, on each league below the top: its clubs' broadcasting as a share of a top-division
  club's.
- `parachute`, on a top division: what a club it relegates is still paid, one share per season down.

| Country | Parachute (top division) | `tv_of_top`, by league |
|---|---|---|
| England | Premier League 0.35, 0.29 | Championship 0.06 · League One 0.014 · League Two 0.01 · National League 0.002 · National League North/South 0.0005 |
| France | — | Ligue 2 0.1 · Ligue 3 0.005 · National 1 groups A–C 0.0005 |
| Germany | — | 2. Bundesliga 0.22 · 3. Liga 0.026 · the five Regionalligen 0.001 |
| Italy | Serie A 0.35 | Serie B 0.06 · Serie C groups 0.006 · Serie D groups 0.0005 |
| Spain | LaLiga 0.15 | Segunda 0.1 · Primera Federación groups 0.008 · Segunda Federación groups 0.001 |

Each changed league also gets a `verify` note that the figures are approximate.

## How to check

1. `gh release download world -p 'world-*.zip'` and unzip it somewhere outside the checkout.
2. Compare its `structures/`, `additions/` and `nations.csv` with `data/` (`diff -rq`).
3. Compare its `world.fl26db` with the live world table by table; ignore `meta` rows
   `world_version` and `world_published_at`.

The publish notes count edits "since the last world", but the count is every `edit_log` row since
the import (541,493 on both the 11 Dec and 13 Dec worlds), so it doesn't say what changed.
