# A competition's next format, in the same file

Status: 2026-11-28. Code: `CompetitionDef.Next` / `Before` and `StageDef.PotRivals`
(`FootballLifeModing.Domain/Structures/BodyStructure.cs`), `FootballLifeModing.Engine/CareerGame.NextFormat.cs`,
`TiersFromLastEdition` (`CareerGame.NationalCups.cs`), checked by `BodyCheck`. Data:
`data/structures/confederations/uefa/unl.json`. Tests: `NationalCupTests` (pot rivals, a next format),
`NationsLeagueFormatTests` (the real file over two editions).

## The idea

A competition file can hold two formats at once: the one being played, and under `next` the one
after it, written as a whole competition of its own for the edition its `edition` names. It is not
an update to the file: both are there from the start, and a career plays each in its turn.

- A career plays the file's format until the **last edition of it is over** — won, or every match of
  it played by its last day — and the next one to begin is the next format's. It never changes in
  the middle of an edition.
- A career that begins after the old format's own edition has ended starts in the next format.
- The next format is the same competition: its id and kind are always the first's; its name, short
  name, cycle and past winners are the first's unless it says otherwise.
- **Its stages keep the ids of the ones they replace** wherever something else names them (another
  competition's places, a tier a country carries over).

## Moving countries into the new format

A tiered competition (the Nations League) settles each edition's leagues from the last one. At the
changeover the last edition is read **by the rules it was played under**: the old format's tiers and
movements move the countries, and then a league the new format no longer has sends whoever is left
in it to the new bottom league. Countries that took no part start at the bottom, as always.

Which format an edition was played in is read off its entries and its draw, not only its year: an
edition entered in a league the new format does not have (League D), or drawn into more groups than
the new format's (2028-29's leagues of 18 drawn in the old four groups, in a career whose own file
was given the next format only after that draw), was the old one's. So a career already under way
when the file was given its next format — one that began 2028-29 in the old format — finishes that
edition in it and moves on with the one after.

## The Nations League

| | 2026-27 (the file's format) | from 2028-29 (`next`) |
|---|---|---|
| Leagues | A, B, C of 16 (4 groups of 4); D of 7 (4 + 3) | A and B of 18, C of 19 (3 groups: 6, 6, 6; C 7, 6, 6) |
| Group matches | double round robin | each team plays the other of its pot home and away and the other four once (`pot_rivals`); League C's seven play everybody once on seven match days, five of them in the September–October window |
| To the quarter-finals | A's winners and runners-up | A's winners, runners-up and two best third-placed |
| Down | A's two worst fourth-placed | sixth in A and B |
| Up | B's and C's winners, all of D | winners of B and C |
| Play-offs (two legs) | A's two worst thirds and two best fourths v B's runners-up; B's fourths v C's runners-up | A's 4th and 5th v B's 2nd and 3rd; B's 4th and 5th v C's 2nd and 3rd (six ties each) |
| Dates | Sept–Nov 2026; March 2027; June 2027 (third place on the day of the final) | 18 Sept–3 Oct and 13–21 Nov 2028 (FIFA windows; C's group of seven from 18 Sept, the others from 21 Sept); 19–27 March 2029; semi-finals, third place and final 4–12 June 2029 |

2026-27 uses UEFA's transitional rules, so its promotions and relegations already leave 18, 18 and
19 (19 because the world has Russia, which UEFA's 55 includes). Sources: FIGC, 20 May 2026; the
2028-29 Wikipedia page. Match days inside the windows are approximate.

## A group of pot rivals

`pot_rivals` on a group stage: the draw fills each group a pot at a time, so a group of six holds two
teams of each pot in order. Each team meets the other of its pot on the first and last match days,
home and away, and the four others once in between — three home and three away in all, once a
match day. A group of any other size plays a single round robin on the last match days it needs.

## Leagues set by hand

An edition whose leagues are already entered before it begins keeps them: the last edition's
promotions and relegations add no one (`PlannedField`). This is how a save is repaired by hand — the
Dinamo Batumi career (2026-12-11), whose 2030-31 edition was drawn 22/18/15 from a 2028-29 played in
the old groups, had 2032-33 entered as 18/18/19: League A's 7th and 8th down to B, and Finland, North
Macedonia, Slovenia and Bosnia (B's teams that stayed up through the B/C play-off) down to C. It is
written into the save's database, not its structure files, which the general folder replaces.

## Not modelled

The play-off draw pairs the stronger half against the weaker by strength rather than strictly
League A against League B; in practice it comes to the same. UEFA's ranking of third-placed teams
(points, goal difference, goals) is the one the engine already uses for every "best of a position".
