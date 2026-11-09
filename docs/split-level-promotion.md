# Levels played in parallel groups: how they promote, and how they keep their sizes

A working note, written to decide one thing: what the career should do when a level is played as
several leagues side by side and clubs arrive into it unevenly. It covers Belgium in full, then
every other country in `data/structures` that has such a level, and ends with the rule proposed
for them and where that rule does and does not bite.

## 1. Belgium

### What really happens

Tier 2 is the national Challenger Pro League. Tier 3 was split in 2024–25 **by the licence a club
holds** — "the teams holding a Flemish license and those playing with a Francophone license now
playing in separate divisions" — into Division 1 VV (16 clubs, Flemish) and Division 1 ACFF, since
April 2026 FFA (12 clubs, Francophone). A club holds one licence, so when it is relegated from the
Challenger Pro League it has no choice of destination: it goes to its own wing.

That means a wing can take two clubs in a season and the other none, and the two wings are
different sizes afterwards. Belgium fixes this **at the bottom of the wing, not the top**:

- Each wing always promotes one. The league-system table gives tier 3 as "↑ 1 Promotion spot" for
  both.
- The wing that received clubs relegates more out of its own bottom. The rule is stated at the
  level below: "based on the language group of the directly relegating teams from the Belgian
  National Division 1 each season, it is possible that there will be up to three extra relegations
  on each side."
- Each wing has its own fourth level to absorb them — Division 2 VV (32 clubs in two series of 16)
  and Division 2 FFA (18, two groups of 12 from 2027–28) — and the same elasticity continues
  downward.
- The two wings even handle the extra drops differently: on the Francophone side they come "from
  bottom upwards, starting with the 13th finisher, then 12th"; on the Flemish side "a relegation
  playoff is organised each season between the two teams finishing 14th".

### What our career does, and why it differs

The game data has **no Belgian fourth level** — four competitions in all, nothing excluded — so
both tier-3 leagues are `"bottom": true`. With no floor to push clubs onto, the only valve left is
promotion, and that is what the career uses: the wing that took clubs it has no room for promotes
an extra, the one left short promotes one fewer, and the level sends up the same total either way.

This holds every league at its declared size for as long as you care to run it, at the price of an
occasional champion not going up — in season 1 of the current run both relegated clubs were
Flemish, so VV promoted two and FFA none.

### Why the realistic valve cannot simply be copied

A wing's total club count can only change at tier 2, the league both wings share. Relegating extra
from tier 3 to tier 4 moves the surplus down a level; it never removes it. So **one level of each
wing must float**, and adding levels only chooses which one: the bottom.

The drift is not symmetric, because the Challenger Pro League is about two thirds Flemish. Fifteen
seasons of the current run, counting where each drop lands, and what the wing totals would do if
each wing simply always promoted its champion:

| season | → VV | → FFA | VV drift | FFA drift |
|-------:|-----:|------:|---------:|----------:|
| 1 | 2 | 0 | +1 | −1 |
| 3 | 2 | 0 | +3 | −3 |
| 5 | 1 | 1 | +3 | −3 |
| 8 | 2 | 0 | +4 | −4 |
| 10 | 1 | 1 | +5 | −5 |
| 15 | 2 | 0 | **+8** | **−8** |

23 drops into VV against 7 into FFA. Applied to a real fourth level that would be Division 2 VV at
40 and Division 2 FFA at 10 by season 15, and FFA empty around season 33. Nothing in the model ever
pushes a club back the other way, so the gap only widens.

## 2. Every parallel level in the files

24 countries have at least one level played as two or more leagues side by side. They fall into
four groups by what the file does with promotion.

### One champion per group, nothing else (14)

Austria (3 Regionalligas), **Belgium** (2), Bosnia (2 — the Federation and Republika Srpska
leagues), France (National 1, 3 groups), Indonesia (2), Italy Serie D (**9** groups), Netherlands
Derde Divisie (2), Norway (2), Portugal (4), Romania (**8** groups of 12), Russia Second League
Division B (4), Switzerland (3), Tunisia (2), Ukraine (2).

This is the shape with no slack at all: one place per group, so nothing can be shifted between
groups without taking a group's champion away from it.

### Champion plus a play-off from the rest of the group (7)

Argentina (Federal A and Metropolitan B, each with a bracket from places 2–7 / 2–5), Australia
(NSW League One), England (National League North and South, 2–7 each), Spain (Primera Federación
2–5, Segunda Federación 2–5 in five groups), Sweden (Ettan Norra and Södra — second place plays a
single final), Türkiye (Red and White groups, 2–5), Germany (see below).

Here the level has slack: a group already sends up one or two clubs through a bracket, so a place
can move between groups without touching anyone's champion.

### Two up per group (1)

Nigeria — both Conference A and B promote places 1–2.

### Parallel but closed (2)

New Zealand (Northern and Central Leagues) and the United States (MLS and USL Championship) have
no promotion at all; they are parallel leagues, not a split level.

### The ones with a level below them (3)

Australia's NPL state leagues, Italy's Serie C girone and Spain's Primera Federación are the only
parallel levels in the files that also relegate. These are the ones where the realistic valve —
balancing by sending extra clubs *down* — is actually available.

### Germany, the interesting case

Five Regionalligas, four places in 3. Liga. Our file models it exactly as it is: Nordost, West and
Südwest promote their champions directly, while Nord and Bayern play a two-legged final against
each other for the fourth place. It is the one file that already solves "more champions than
places" explicitly, by writing the shortage into the structure rather than leaving it to a rule.

## 3. Two families, and why the distinction matters

- **Geographic groups, re-dealt every year.** Italy's nine Serie D girone, Spain's five Segunda
  Federación groups, Romania's eight, France's three. A club is not permanently a Group B club; the
  federation redraws the groups each summer to even them out. The career already models this
  (`keep_sizes` and the re-deal), and for these countries the existing room rule is correct —
  regions would be wrong.
- **Fixed-membership wings.** Belgium's licences, Bosnia's two entity leagues, Australia's state
  federations. A club belongs to its wing permanently; the groups are never redrawn. These are the
  ones that need the region mechanism, and the ones where drift is possible.

Only Belgium is set up with regions today. Bosnia and Australia are the obvious next candidates.

## 4. The rule proposed, and where it bites

Agreed shape:

1. A group's **first promotion place is never held back** — its champion always goes up.
2. A **second or later place may be held** when the group is already about two clubs below its
   declared size.
3. The place freed this way goes to a group that is over its size, **as an extra place beyond its
   own count**: a group that normally sends two up sends three, the short group sends one.

This keeps every champion in place, lets the groups breathe within a couple of clubs, and corrects
itself whenever one group drains and another swells.

**Built on 2026-11-03 as "floor plus pull-back"**, in `CareerGame.Movement.PromotionQuotas`: a
place moves from the league that would be left shortest to the one that would be left furthest
over, repeatedly, and a league is never asked for more clubs than it has places to give. Fifteen
Belgian seasons hold 12 and 16 exactly, with a wing promoting nobody in 8 of them.

Note on the earlier version of this rule: a floor on its own is a brake, not a spring. It stops a
wing falling further but can never win a club back, so Belgium would come to rest at 11/17 and
stay there. Acting whenever one league is short and another is over is what returns it to 12/16.

**The one-place catch, which is why this matters less than it looks for Belgium:** Both wings promote exactly one, so there is
no second place to hold back and nothing to shift. The rule can only work where a level has slack —
which is the 8 countries in groups 2 and 3 above (Argentina, Australia, England, Germany, Nigeria,
Spain, Sweden, Türkiye), not the 14 in group 1.

With a single place per wing there is only ever one lever, so the rule reduces to today's
behaviour there; it is the countries with two or more places that get the gentler treatment.
Belgium remains a choice between two behaviours, and no rule removes it:

- **Today's promotion valve.** Sizes exact forever; an FFA champion occasionally held back.
- **Always promote the champion.** Every season right at the top; the wings drift ±8 in fifteen
  seasons, and nothing stops them.

My recommendation is to keep the promotion valve for the one-place-per-group countries, and build
the proposed rule for the ones that have slack, where it is strictly better than what they do now.

## 5. Open question

Whether the same shifting should apply to **relegation** when a split level has a level below it
(Australia, Italy Serie C, Spain Primera Federación). That is the realistic Belgian mechanism and
would be the right valve for those three, but it is not needed for any country that is bottom of
its pyramid. Not decided.

---

Sources for the Belgian rules: [Belgian Division 1](https://en.wikipedia.org/wiki/Belgian_Division_1),
[Belgian Division 2](https://en.wikipedia.org/wiki/Belgian_Division_2),
[Belgian football league system](https://en.wikipedia.org/wiki/Belgian_football_league_system),
[2026–27 Challenger Pro League](https://en.wikipedia.org/wiki/2026%E2%80%9327_Challenger_Pro_League).
The league shapes in part 2 are read from the files themselves. The remarks about Italy, Spain and
Germany redrawing or writing out their groups are general knowledge, not checked against sources
this time.

## 6. How each parallel level really allocates its clubs

Researched 2026-11-04 against Wikipedia and federation sources, to answer one question: are a
level's groups a **draw** (any club can land in any group, so the career should share them out
again every season) or **geography** (where a club is from decides, so it should not)?

| level | how clubs are allocated | what the file should do |
|---|---|---|
| Türkiye 2. Lig Red/White | **DRAW** — a public TFF draw (*kura çekimi*) at Riva before each season | share out again each season |
| Moldova Liga 1 | **no regional rule found**; three Comrat clubs split across both groups | share out again each season |
| Germany Regionalliga ×5 | geography, **fixed** by regional association | regions |
| Austria Regionalliga ×3 | geography, **fixed** by Bundesland | regions |
| Belgium Division 1 ×2 | licence, **fixed** | regions |
| Argentina Federal A / Metro B | separate competitions, interior v Buenos Aires | regions |
| Australia NPL states | state federations, **fixed** | regions |
| Italy Serie C ×3 | geography, **redrawn**: "un criterio meramente geografico", set by Lega Pro each season | leave clubs where they are |
| Italy Serie D ×9 | geography, redrawn each summer | leave clubs where they are |
| Spain Primera / Segunda Federación | geography, redrawn — the clubs vote the distribution every June | leave clubs where they are |
| Portugal Campeonato ×4 | geography, redrawn: the FPF format says a court ruling triggers "nova redistribuição geográfica" | leave clubs where they are |
| France National 2 | geography, redrawn each July | leave clubs where they are |
| Netherlands Derde Divisie ×2 | **regional since 2023**, no longer Saturday/Sunday | leave clubs where they are |
| Norway 2. divisjon ×2 | NFF sets the groups each December on geography, travel, and spreading the relegated clubs | leave clubs where they are |
| Sweden Ettan Norra/Södra | northern and southern Sweden; no rule text found | leave clubs where they are |
| Romania Liga 3 ×8 | "eight geographically based series of twelve clubs" | leave clubs where they are |
| Ukraine Druha Liha ×2 | "two main regions roughly north-west and south-east" | leave clubs where they are |
| Russia Second League B ×4 | "four groups, mostly based on geography" | leave clubs where they are |
| Switzerland 1. Liga Classic ×3 | by region (west / centre / east + Liechtenstein); redraw unknown | leave clubs where they are |
| Indonesia Liga 2 ×2 | "based on geographical location", but the groups do not follow a clean split | unresolved |
| Bosnia FBiH / RS | **not a grouped level**: two separate entity leagues, one a 16-club table, one 14 with a split | regions, no re-deal |

**So nothing else should be merged.** Only Türkiye and Moldova are genuinely drawn, and both
already share their clubs out again every season — Moldova as one league of twelve whose two
groups are dealt each year, Türkiye as two leagues with `keep_sizes`.

A level that is geography-but-redrawn is the awkward case: a club keeps roughly to its own part
of the country while the federation rebalances the bands each summer. The data holds no club
locations, so the career can neither redraw geographically nor safely shuffle by strength —
shuffling would send a Sicilian club to Girone A. Leaving clubs where they are is the closest
of the three, which is what the files do today for most of them.

Sizes that disagree with the real 2026/27 competitions, found along the way:

- **France National 2** is 112 clubs in 8 groups of 14; the file has 3 groups of 16.
- **Russia Second League B** is 17 / 16 / 15 / 14; the file has 14 / 15 / 15 / 11.
- **Austria** reorganises into four Regionalligen for 2026/27 (Ost, Nord, Süd, West); the file
  has three, and the data merges the west into one 32-club league.
- **Switzerland**'s Promotion League (tier 3) is a single group of 18, not a split level.
