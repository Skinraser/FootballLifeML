# UEFA: club competitions and coefficients

Status: researched 2026-10-26, for the 2026/27 season (the last season of the 2024–27 cycle).
Part of [continental-competitions.md](../continental-competitions.md).

Sources:
- **[REG]** UEFA regulations 2026/27 for the UCL, UEL and UECL (in force 29 Jul 2026):
  https://documents.uefa.com/r/Regulations-of-the-UEFA-Champions-League-2026/27-Online (the UEL
  and UECL editions use the same path). Annex A (the access list) didn't render, so the access list
  comes from C36 and the real 2026/27 entries.
- **[C36]** UEFA Circular 36/2023 "UEFA club competitions cycle 2024–27", with the default access
  list. A copy is in RFEF circular 3:
  https://rfef.es/sites/default/files/pdf/circulares/Circular%203%20Ciclo%20competiciones%20clubes%20de%20UEFA.pdf
- **[W]** Wikipedia: the 2026–27 UCL, UEL and UECL pages, 2027–28 UCL, and UEFA coefficient (live
  tables as of 22 Oct 2026).

Abbreviations:
- **Places:** CH = league champion; N2…N6 = the club finishing 2nd…6th; CW = cup winner.
- **Stages:** LP = league phase; PO = play-off round; Q1–Q3 = qualifying rounds; KPO = knockout phase play-off.
- **Paths:** CP = Champions Path; LgP = UCL League Path; MP = UEL/UECL Main Path.

## Which ranking decides what

- **Places:** the association ranking at the end of season N sets the places for season N+2.
  - The 2025 ranking (2020/21–2024/25) decides 2026/27.
  - The 2026 ranking decides 2027/28.
  - **In the game:** `delay: 2` on `uefa-association`, so an edition is filled from the ranking without the season just played (docs/continental-places.md).
- **Seeding:** club coefficients over 2021/22–2025/26, fixed before the season starts. [REG D.2]
- **European Performance Spots:** the one-season association coefficient of the previous season.

## Access list, 2024–27 cycle

Places per association rank [C36, matches the real 2026/27 entries]:

| Rank | UCL | UEL | UECL | Total |
|---|---|---|---|---|
| 1–4 | CH, N2, N3, N4 → LP | CW, N5 → LP | N6 → PO (MP) | 7 |
| 5 | CH, N2, N3 → LP; N4 → Q3 LgP | CW, N5 → LP | N6 → PO (MP) | 7 |
| 6 | CH, N2 → LP; N3 → Q3 LgP | CW → LP; N4 → Q2 | N5 → Q2 | 6 |
| 7 | CH → LP; N2 → Q3 LgP | CW → LP; N3 → Q2 | N4 → Q2 | 5 |
| 8–9 | CH → LP; N2 → Q3 LgP | CW → PO; N3 → Q2 | N4 → Q2 | 5 |
| 10 | CH → LP; N2 → Q2 LgP | CW → PO; N3 → Q2 | N4 → Q2 | 5 |
| 11–12 | CH → PO CP; N2 → Q2 LgP | CW → PO; N3 → Q2 | N4 → Q2 | 5 |
| 13–14 | CH → PO CP; N2 → Q2 LgP | CW → Q3 MP | N3, N4 → Q2 | 5 |
| 15 | CH → Q2 CP; N2 → Q2 LgP | CW → Q3 MP | N3, N4 → Q2 | 5 |
| 16–22 | CH → Q2 CP | CW → Q1 | N2, N3 → Q2 | 4 |
| 23–29 | CH → Q1 | CW → Q1 | N2, N3 → Q2 | 4 |
| 30–33 | CH → Q1 | CW → Q1 | N2 → Q2; N3 → Q1 | 4 |
| 34–50 | CH → Q1 | – | CW → Q2 or Q1; N2, N3 → Q1 | 4 |
| 51–55 | CH → Q1 | – | CW, N2 → Q1 | 3 |
| Liechtenstein | – | – | CW only (it has no league) | 1 |

- **UCL league phase (36):**
  - 29 direct: the UCL holder, the UEL holder, 2 EPS, CH 1–10, N2 1–6, N3 1–5, N4 1–4.
  - 7 from the play-offs: 5 from the CP, 2 from the LgP.
- **UEL league phase (36):**
  - The UECL holder, CW 1–7 and N5 1–5.
  - 12 PO winners.
  - From the UCL: 5 CP PO losers, 4 LgP Q3 losers and 2 LgP PO losers.
- **UECL league phase (36):** 12 UEL PO losers, 5 CP PO winners and 19 MP PO winners.
- **The UECL cup-winner Q1/Q2 boundary isn't fixed.** UEFA moves the highest-ranked cup winners up
  to make every round an even size. In 2026/27, CW 34–37 were in Q2 by default, and CW 38–44 moved
  to Q2 because Russia's places were missing. Model it as "fill to even sizes", not as fixed ranks.
- **England's UECL place (N6) goes to the EFL Cup winner.** UECL Art. 3.03 allows another official
  competition to replace the lowest league place.
- **Maximum per association:** 3 in the UECL [REG UECL 3.02]. **verify** whether the UCL has an
  explicit cap beyond 4 + EPS + holders.

### Real 2026/27 entries (81 UCL, 76 UEL, 165 UECL) [W]

**UCL**

| Round | Entrants |
|---|---|
| Q1 (28) | CH 24–25 and 29–55, without RUS and LIE |
| Q2 CP (24) | CH 15–22; CH 27–28 (moved up); 14 Q1 winners |
| Q2 LgP (4) | N2 of 10 and 13–15 |
| Q3 CP (12) | Q2 winners |
| Q3 LgP (8) | N2 of 8–9; N3 of 6; N4 of 5; N2 of 11–12 (moved up); 2 Q2 winners |
| PO CP (10) | CH 11–14; 6 Q3 winners |
| PO LgP (4) | Q3 winners |
| LP (36) | 2 EPS (Liverpool, Real Betis); CH 1–10; N2 1–6; N3 1–5; N4 1–4; Shakhtar (holder rebalancing); Sporting CP (UEL-holder rebalancing); 7 PO winners |

**UEL**

| Round | Entrants |
|---|---|
| Q1 (12) | CW 21–33 |
| Q2 (18) | CW 16–20; N3 7–12; N4 of 6; 6 Q1 winners |
| Q3 CP (12) | UCL Q2 CP losers |
| Q3 MP (14) | CW 13–15; 9 Q2 winners; 2 UCL Q2 LgP losers |
| PO (24) | CW 8–12; 13 Q3 winners; 6 UCL Q3 CP losers |

**UECL**

| Round | Entrants |
|---|---|
| Q1 (52) | CW 45–55; N2 34–55; N3 30–50 |
| Q2 CP (12) | UCL Q1 losers |
| Q2 MP (86) | CW 34–44; N2 16–33; N3 13–29; N4 7–15; N5 of 6; 26 Q1 winners; 6 UEL Q1 losers |
| Q3 CP (8) | 6 Q2 winners; 2 UCL Q1 losers with byes |
| Q3 MP (52) | 43 Q2 winners; 9 UEL Q2 losers |
| PO CP (10) | 4 Q3 winners; 6 UEL Q3 CP losers |
| PO MP (38) | N6 1–5; 26 Q3 winners; 7 UEL Q3 MP losers |
| LP (36) | 5 CP and 19 MP PO winners; 12 UEL PO losers |

### The career's 2026/27: real entrants, with Russia back in

Decided 2026-10-26:
- **Real entrants:** the career's first season uses the real 2026/27 entrants.
- **Russia isn't suspended:** its clubs take the places of its rank in the 2025 ranking (26th: the row for 23–29).
- **The rounds are rebuilt:** the qualifying rounds are rebuilt around Russia's clubs, using UEFA's own balancing rules.
- **The draws are the career's own:** everything else is real, but every 2026/27 draw is made by the career, not copied, because the fields differ.

**Russia's clubs** (2025/26 Russian Premier League and Russian Cup; [W 2025–26 Russian Premier League](https://en.wikipedia.org/wiki/2025%E2%80%9326_Russian_Premier_League), [W 2026 Russian Cup final](https://en.wikipedia.org/wiki/2026_Russian_Cup_final)):

| Place | Club | Enters |
|---|---|---|
| CH | Zenit (68 pts) | UCL Q1 (Champions Path) |
| CW | Spartak Moscow (beat Krasnodar on penalties) | UEL Q1 |
| N2 | Krasnodar (66 pts) | UECL Q2 (Main Path) |
| N3 | Lokomotiv Moscow (53 pts) | UECL Q2 (Main Path) |

**What changes.** In reality UEFA rebalanced every round after removing Russia: the Ukrainian
champion moved UCL Q1 → Q2, the Danish cup winner moved UEL Q1 → Q2, and cup winners 38–44
moved UECL Q1 → Q2, with one extra UECL Champions Path bye. With Russia back, those moves are undone. The
title-holder rebalancing still happens, as it did for real (PSG and Aston Villa both qualified
through their leagues), but on the new field:

**UCL Champions Path**

| Round | Real 2026/27 | Career 2026/27 |
|---|---|---|
| Q1 | 28: CH 24–25, 29–55 | **30**: CH 23–55 except LIE, UKR (Shakhtar) and SVK (Slovan Bratislava); Zenit included |
| Q2 | 24: CH 15–22, CH 27–28, 14 Q1 winners | 24: CH 15–22, **Slovan Bratislava**, **15** Q1 winners |
| Q3 | 12 | 12, unchanged |
| PO | 10 | 10, unchanged |

- **Shakhtar still gets the UCL title holder's league-phase place.** It has the best club coefficient in the Champions Path, but it now takes it from Q1 rather than Q2.
- **Q1 is left with 31 clubs,** so the best-ranked of them, Slovan Bratislava, gets a bye to Q2.
- **Celje stays in Q1:** in reality it was moved up only to fill the gap Russia left.

**UEL**

| Round | Real 2026/27 | Career 2026/27 |
|---|---|---|
| Q1 | 12: CW 21–33 | **14**: CW 20–33, Spartak included |
| Q2 | 18: CW 16–20, N3 7–12, N4 of 6, 6 Q1 winners | 18: **CW 16–19**, N3 7–12, N4 of 6, **7** Q1 winners |
| Q3, PO | | unchanged |

- **Q1 starts with 18 clubs** (CW 16–33). The UEL-holder knock-on that really moved four cup winners up from Q1 now moves CW 16–19.
- **The UECL gets an extra loser:** UEL Q1 has 7 losers instead of 6 to send to UECL Q2.

**UECL**

| Round | Real 2026/27 | Career 2026/27 |
|---|---|---|
| Q1 Main Path | 52: CW 45–55, N2 34–55, N3 30–50 | **58**: CW 39–55, N2 34–55, N3 30–50 |
| Q2 Main Path | 86: CW 34–44, N2 16–33, N3 13–29, N4 7–15, N5 of 6, 26 Q1 winners, 6 UEL Q1 losers | 86: **CW 34–38**, N2 16–33 and N3 13–29 (**Krasnodar and Lokomotiv included**), N4 7–15, N5 of 6, **29** Q1 winners, **7** UEL Q1 losers |
| Q2 Champions Path | 12 UCL Q1 losers | **14** UCL Q1 losers |
| Q3 Champions Path | 6 Q2 winners + 2 byes | **7** Q2 winners + **1** bye (the best-ranked UCL Q1 loser) |
| Q3 Main Path, PO, LP | | unchanged |

- **The cup-winner boundary:** to keep Q2 Main Path at 86, exactly 5 cup winners (ranks 34–38) must start in Q2. That is the boundary C36's illustrative list gives for a full field.
- **The arithmetic:** 45 fixed Q2 places + 5 cup winners + 29 Q1 winners (from 58) + 7 UEL Q1 losers = 86.

Every round size from the league phase back to Q3 is unchanged, so nothing after August is
affected. The engine has to produce these tables itself:
- **Test 1:** the 2025 ranking with Russia excluded must give the real 2026/27 rounds exactly.
- **Test 2:** the same ranking with Russia in must give the career tables above.

These tables are worked out by hand from the round-size rules, so the engine is the final word.

**Russia in the rankings**
- **Association:** Russia keeps UEFA's filler, 4.333, for the excluded seasons 2022/23–2025/26. From 2026/27 it earns its season value from real matches.
  - The 2025 ranking (26th) and the 2026 ranking (28th) are unchanged, so Russia has the same four places in 2027/28.
- **Clubs:** Russian clubs only have 2021/22 inside their five-season window, so most of them sit on the floor of 20% × 22.632 = 4.526.
  - In practice they are unseeded in qualifying.
  - Zenit's 2021/22 points (UCL group stage, then a UEL knockout play-off) are worth about 9. **verify** the exact figure.
- **Draw bans:** RUS–UKR and RUS–KOS apply from the first draw (see Special cases).

**Later seasons**
- **Russia is just another association.** From 2027/28 its places come straight from the access-list row of its rank.
  - It is 28th in the 2026 ranking, so the row for 23–29 again.
  - All 55 associations take part, so the default list is balanced as designed.
  - Nothing is moved because of Russia, and the engine has no country-specific code. The 2026/27 tables above are simply what it produces once Russia is in.
- **What still moves clubs between rounds** is UEFA's normal rebalancing, which happens in real seasons too. The engine applies it from the rules every season:
  - title holders who also qualified through their league;
  - the European Performance Spots;
  - a cup winner who already has a league place;
  - a club refused a licence;
  - the UECL cup-winner boundary.
- **Russia's 4.333 fillers leave the five-season window one by one:** 2022/23 drops out of the 2028 ranking, and the last one (2025/26) drops out of the 2031 ranking. From the 2031 ranking (which sets 2032/33), Russia's rank comes entirely from its clubs' own results.

### Where losers go

| Lost in | Goes to |
|---|---|
| UCL CP Q1 | UECL Q2 CP (Q3 CP if there are byes) |
| UCL CP Q2 | UEL Q3 CP |
| UCL CP Q3 | UEL PO |
| UCL CP PO | UEL LP |
| UCL LgP Q2 | UEL Q3 MP |
| UCL LgP Q3 | UEL LP |
| UCL LgP PO | UEL LP |
| UEL Q1 | UECL Q2 MP |
| UEL Q2 | UECL Q3 MP |
| UEL Q3 (CP / MP) | UECL PO (CP / MP) |
| UEL PO | UECL LP |

From the league phase on nothing drops down. Places 25–36 of a league phase are out of Europe.

## Title holders, EPS and vacated places [REG UCL Art. 3, UEL Art. 3]

**Title holders**
- **Guaranteed places:** the UCL and UEL holders get UCL LP places, and the UECL holder gets a UEL LP place.
- **UCL holder already in the UCL LP through its league:**
  - Its place goes to the Champions Path club with the **highest club coefficient**.
  - Each knock-on vacancy goes to the highest-coefficient club of the round before, in the same path.
  - In 2026/27 PSG were the holders. Shakhtar moved Q2 → LP, and Slovan Bratislava and Celje moved Q1 → Q2.
- **UEL holder already in the UCL LP:**
  - Its place goes to the highest club coefficient among all CP and LgP clubs.
  - That club must be the next-best club of its league not already in the LP; otherwise the next-highest coefficient is taken.
  - In 2026/27 Aston Villa were the UEL holders. Sporting CP moved Q3 → LP; Bodø/Glimt and Olympiacos moved Q2 → Q3; CW 17–20 moved UEL Q1 → Q2.
- **UECL holder already in the UEL LP:** its place goes to the highest-coefficient UEL MP/PO club. That club must be its association's cup winner or its best-placed club not yet in the LP. Cup winners get priority when the rounds are refilled. [UEL 3.09]
- **UECL holder that qualifies for the UCL:** it chooses the UCL or the UEL. [UEL 3.13]
- **A holder that would have qualified domestically for the UEL or UECL:** its association **loses** that place; it isn't passed down. [UCL 3.03, UEL 3.07–3.08, UECL 3.07] **verify** the exact wording.

**Other vacancies:** a UCL vacancy goes to the best club of the highest-ranked association in the round before, in the same path. [UCL 3.06]

**European Performance Spots (EPS)** [UCL 3.08–3.09]
- **Who gets them:** the two associations with the best coefficient for the previous season alone.
- **The place:** one more UCL LP place each, given to the highest-finishing league club not already in the LP.
- **Order and limits:** applied after the holder vacancies are filled. A title holder can't take an EPS.
- **Knock-on:** the EPS club's previous place passes down the league table, and the next club takes the UECL place.

| Based on | 1st | 2nd | Extra place in |
|---|---|---|---|
| 2023/24 | ITA 21.000 | GER 19.357 | 2024/25 |
| 2024/25 | ENG 29.464 | ESP 23.892 | 2025/26 |
| 2025/26 | ENG 28.680 | ESP 22.093 | 2026/27 |

**Cup winners** [UEL 3.03–3.04, UECL 3.04–3.05]
- **Cup winner already in the UCL:** its UEL place goes to the highest-placed league club not yet qualified. Every other representative moves up one stage, and the next club in the table takes the lowest place.
- **Cup winner also in the UEL through the league:** the club below it takes its league place, and the same cascade follows.

**Clubs that refuse or aren't admitted**
- **A club that refuses:** it isn't replaced, and the association's coefficient is still divided by the number of clubs it was entitled to. [UCL 4.05]
  - **Not in the career:** clubs never refuse a place (see the plan's Decided, 3).
- **A club refused a licence:** the next league club takes its place. [UCL 4.10]

**Special cases**
- **Russia:** excluded in reality since 28 Feb 2022, and its places removed.
  - Its coefficient is filled with 4.333 per excluded season (the minimum of its previous five) [W only, **verify**].
  - It still holds a rank: 26th in 2025, 28th in 2026.
  - **The career readmits Russia from 2026/27** (see "The career's 2026/27" above). Exclusion is kept as a rule-set option, so an association can still be excluded in the sandbox.
- **Liechtenstein:** has no league (its clubs play in Switzerland), so it only gets a cup-winner place in the UECL.
  In the files, `liechtenstein.json` has no league and one cup, the Liechtenstein Cup, whose entry names its clubs
  one by one (`clubs`). A club named there is Liechtenstein's: it plays that cup and not the Swiss Cup, its UEFA
  points count for Liechtenstein, and it takes no Swiss place in Europe. Only FC Vaduz and USV Eschen/Mauren are in the data.
- **Banned pairings in draws:** historically RUS–UKR, KOS–SRB, KOS–BIH, KOS–RUS, ARM–AZE, GIB–ESP and BLR–UKR. **verify** the 2026/27 list.

## Formats [REG Art. 14–19, C36]

**Qualifying rounds**
- Every round is two legs; a tie still level after both goes to extra time and then penalties. There are no away goals (abolished in 2021/22).
- Each tie pairs a seeded club with an unseeded one, by club coefficient. UEFA may split a round into groups (2026/27 UCL Q1: 2 groups of 7 + 7).
- A separate draw decides which club is at home first.
- A club still unknown at the draw is seeded with the higher coefficient of its tie.

**League phase**

| | UCL / UEL | UECL |
|---|---|---|
| Size and pots | 36 clubs, 4 pots of 9 by club coefficient | 36 clubs, 6 pots of 6 |
| Pot 1 | UCL: the holder + the top 8. UEL: the top 9 | the top 6 |
| Opponents | 2 from each pot, 1 at home and 1 away: 8 matches, 4 home | 1 from each pot: 6 matches. Pots 1&2, 3&4 and 5&6 are paired, with one home and one away match in each pair |

- **Draw restrictions:**
  - No opponent from the club's own association.
  - At most 2 opponents from any one other association.
  - An association with 4 or more clubs may exceptionally get one same-association match, only if that is the only way to complete the draw.
- **Points and timing:** 3 for a win and 1 for a draw. The last matchday kicks off simultaneously.

**League phase tiebreakers** [UCL 18.01; **verify** that the UEL and UECL use the same list]
1. Goal difference
2. Goals scored
3. Away goals scored
4. Wins
5. Away wins
6. Opponents' points
7. Opponents' goal difference
8. Opponents' goals
9. Disciplinary points: yellow 1, red 3, two yellows 3
10. Club coefficient

**Knockout phase**
- **After the league phase:** places 1–8 go to the R16, places 9–24 play the knockout play-off (KPO), and places 25–36 are out.
- **KPO:** 9/10 v 23/24, 11/12 v 21/22, 13/14 v 19/20, 15/16 v 17/18. The seeded club plays the second leg at home.
- **R16:** 1/2, 3/4, 5/6 and 7/8 are each drawn to one of two bracket positions against the KPO winners of their branch.
- **Bracket:** fixed to the final, and a winner keeps the seed of the club it beat.
  - Ranks 1–4 host the second leg of their QF; ranks 1–2 host the second leg of their SF.
  - No association protection from the KPO onward.
- **Final:** one match at a neutral venue.
- The UEL and UECL use the same knockout structure.

### Calendar 2026/27

| | UCL (Tue/Wed) | UEL (Thu) | UECL (Thu) |
|---|---|---|---|
| Q1 | 7–8 / 14–15 Jul | 9 / 16 Jul | 7–9 / 14–16 Jul |
| Q2 | 21–22 / 28–29 Jul | 23 / 30 Jul | 21–23 / 28–30 Jul |
| Q3 | 4–5 / 11 Aug | 6 / 13 Aug | 6 / 13 Aug |
| PO | 18–19 / 25–26 Aug | 20 / 27 Aug | 20 / 27 Aug |
| LP draw | 27 Aug | 28 Aug | 28 Aug |
| LP | 8–10 Sep, 13–14 Oct, 20–21 Oct, 3–4 Nov, 24–25 Nov, 8–9 Dec, 19–20 Jan, 27 Jan | 16–17 Sep, 15 Oct, 22 Oct, 5 Nov, 26 Nov, 10 Dec, 21 Jan, 28 Jan | 15 Oct, 22 Oct, 5 Nov, 26 Nov, 10 Dec, 17 Dec |
| KPO | 16–17 / 23–24 Feb (draw 29 Jan) | 18 / 25 Feb | 18 / 25 Feb (draw 15 Jan) |
| R16 | 9–10 / 16–17 Mar (draw 26 Feb) | 11 / 18 Mar | 11 / 18 Mar |
| QF | 6–7 / 13–14 Apr | 8 / 15 Apr | 8 / 15 Apr |
| SF | 27–28 Apr / 4–5 May | 29 Apr / 6 May | 29 Apr / 6 May |
| Final | Sat 5 Jun 2027, Madrid (Metropolitano) | Wed 26 May 2027, Frankfurt | Wed 2 Jun 2027, Istanbul (Beşiktaş) |

- **Sources:** dates from the KPO onward, and the UECL final, are from Wikipedia only (**verify**).
- **Kick-offs:** 18:45 and 21:00 CET.
- **Not researched:** the UEFA Super Cup (UCL v UEL winner, August). **verify** its format.

## Club coefficient [REG D.4–D.8]

**The total:** the sum of the club's last 5 season values, **but at least 20% of its association's
5-season coefficient**.

**Points per season**
- **Matches:** from the league phase on, a win is 2 and a draw 1.
  - Extra-time results count; a shoot-out counts as a draw.
  - KPO matches **don't** count for clubs. **verify**: this seems surprising.
- **Qualifying matches:** don't count for clubs (they count for the association, at half).
  - A club knocked out of Europe altogether (in practice in the UECL) gets a fixed amount instead: Q1 1, Q2 1.5, Q3 2, PO 2.5.
- **Guaranteed minimum for the league phase:** UEL 3, UECL 2.5. It is a floor, not extra points, and it doesn't count for the association.

**League phase position bonus**

| Competition | 1st | Then | 25th–36th |
|---|---|---|---|
| UCL | 12.000 | −0.25 per place, to 6.250 for 24th | 6.000 |
| UEL | 6.000 | −0.25 per place, to 0.250 for 24th | 0 |
| UECL | 4.000 | −0.25 per place to 2.000 (9th), then −0.125 per place to 0.125 (24th) | 0 |

- **Knockout bonus:** each round reached (R16, QF, SF, final) is worth UCL 1.5, UEL 1 and UECL 0.5. They add up, so a UCL finalist gets 6.
- **Bonuses count for the association too.**

**Ties** [D.8]
1. The most recent season
2. The next most recent season where the values differ
3. The association coefficient
4. The club's latest league position

**Top clubs, 22 Oct 2026 (2022/23–2026/27)**

| Club | Coefficient |
|---|---|
| Bayern | 131.50 |
| Arsenal | 130.00 |
| Real Madrid | 126.50 |
| PSG | 125.00 |
| Inter | 117.00 |
| Liverpool | 109.00 |
| Man City | 108.50 |
| Barcelona | 108.25 |
| Dortmund | 100.75 |
| Leverkusen | 97.00 |

The full table is the seed for the club ledger. Collect it per season from the UEFA site.

## Association coefficient [REG D.3, D.7, D.8]

**Season value:** all points of the association's clubs in the three competitions, divided by the
number of its clubs that took part. A club that refused or was excluded and not replaced still
counts in the divisor.

**Points**
- **Main stage:** a win is 2 and a draw 1.
- **Qualifying rounds and the qualifying play-off:** a win is 1 and a draw 0.5.
- **What counts:** extra time counts; shoot-outs don't. Bonuses count; the UEL and UECL guaranteed minimums don't.
- **KPO matches:** probably counted in full. **verify**: the wording is ambiguous.
- **Single-leg rounds:** a win is 3, a draw after extra time 2 and a loss 1, halved in qualifying. Finals are excluded.

**Precision:** 3 decimals, **truncated**, not rounded (2⅔ → 2.666).

**The total:** the sum of the last 5 season values.

**Ties**
1. The most recent season
2. The next most recent season where the values differ

## Rankings

### 2025 ranking (2020/21–2024/25) → 2026/27 places

| # | Assoc | Coeff | # | Assoc | Coeff | # | Assoc | Coeff |
|---|---|---|---|---|---|---|---|---|
| 1 | ENG | 115.196 | 20 | SWE | 27.125 | 39 | KAZ | 11.125 |
| 2 | ITA | 97.231 | 21 | CRO | 27.025 | 40 | FRO | 10.750 |
| 3 | ESP | 94.453 | 22 | SRB | 25.500 | 41 | MLT | 8.500 |
| 4 | GER | 86.331 | 23 | UKR | 24.400 | 42 | NIR | 8.333 |
| 5 | FRA | 73.093 | 24 | HUN | 24.000 | 43 | LTU | 8.250 |
| 6 | NED | 67.150 | 25 | ROU | 23.250 | 44 | LIE | 8.000 |
| 7 | POR | 62.266 | 26 | RUS | 22.632 | 45 | EST | 7.957 |
| 8 | BEL | 56.850 | 27 | SVK | 21.250 | 46 | ALB | 7.875 |
| 9 | CZE | 44.100 | 28 | SVN | 20.343 | 47 | MNE | 7.208 |
| 10 | TUR | 43.900 | 29 | BUL | 19.875 | 48 | LUX | 6.875 |
| 11 | NOR | 39.687 | 30 | AZE | 19.625 | 49 | WAL | 6.791 |
| 12 | GRE | 39.312 | 31 | IRL | 14.968 | 50 | GEO | 6.625 |
| 13 | AUT | 36.450 | 32 | MDA | 14.500 | 51 | MKD | 6.166 |
| 14 | SCO | 35.550 | 33 | ISL | 13.520 | 52 | BLR | 6.000 |
| 15 | POL | 35.000 | 34 | BIH | 13.031 | 53 | AND | 5.498 |
| 16 | DEN | 33.981 | 35 | ARM | 12.250 | 54 | GIB | 5.457 |
| 17 | SUI | 33.625 | 36 | LVA | 12.250 | 55 | SMR | 2.498 |
| 18 | ISR | 31.625 | 37 | KOS | 12.041 | | | |
| 19 | CYP | 27.537 | 38 | FIN | 11.750 | | | |

ARM ranks above LVA on the season tie-break.

### 2026 ranking (2021/22–2025/26) → 2027/28 places

| # | Assoc | Coeff | # | Assoc | Coeff | # | Assoc | Coeff |
|---|---|---|---|---|---|---|---|---|
| 1 | ENG | 119.519 | 20 | CRO | 28.156 | 39 | LVA | 12.875 |
| 2 | ITA | 99.946 | 21 | ISR | 27.500 | 40 | FRO | 9.750 |
| 3 | ESP | 97.046 | 22 | HUN | 27.187 | 41 | MLT | 9.000 |
| 4 | GER | 92.902 | 23 | UKR | 25.912 | 42 | LIE | 8.500 |
| 5 | FRA | 83.498 | 24 | SRB | 25.750 | 43 | EST | 8.207 |
| 6 | POR | 73.166 | 25 | ROU | 25.250 | 44 | ALB | 8.125 |
| 7 | NED | 67.929 | 26 | SVN | 24.468 | 45 | MKD | 7.759 |
| 8 | BEL | 62.250 | 27 | AZE | 22.937 | 46 | LTU | 7.750 |
| 9 | TUR | 51.875 | 28 | RUS | 22.632 | 47 | NIR | 7.250 |
| 10 | CZE | 48.525 | 29 | SVK | 22.375 | 48 | GIB | 7.124 |
| 11 | GRE | 48.412 | 30 | BUL | 21.062 | 49 | AND | 6.832 |
| 12 | POL | 46.750 | 31 | IRL | 17.343 | 50 | BLR | 6.625 |
| 13 | DEN | 42.106 | 32 | ISL | 16.520 | 51 | LUX | 6.625 |
| 14 | NOR | 41.237 | 33 | ARM | 15.062 | 52 | MNE | 6.583 |
| 15 | CYP | 35.693 | 34 | MDA | 14.625 | 53 | GEO | 6.000 |
| 16 | SUI | 34.700 | 35 | FIN | 14.000 | 54 | WAL | 5.624 |
| 17 | AUT | 33.850 | 36 | KOS | 13.989 | 55 | SMR | 2.831 |
| 18 | SCO | 32.050 | 37 | KAZ | 13.750 | | | |
| 19 | SWE | 29.625 | 38 | BIH | 13.718 | | | |

The seed needs the **per-season values** behind these totals, which [W]'s coefficient page lists
for every association. Example, England: 2022/23 23.000, 2023/24 17.375, 2024/25 29.464,
2025/26 28.680.

## 2027/28 and later

- **No official 2027–30 access list or format change found.** Wikipedia's 2027/28 page copies the
  2024–27 list.
- **Reported, not official:** the title holders get an exclusive opening Tuesday, and MD1 gains a Thursday.
- **Known:** the 2028 UCL final is in Munich on 27 May 2028.
- **To check later:** UEFA ExCo communiqués and circular letters.
