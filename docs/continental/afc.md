# AFC: club competitions and ranking

Status: researched 2026-10-26, for the 2026/27 season. Part of
[continental-competitions.md](../continental-competitions.md).

Sources (official AFC PDFs, read in full):
- **[ACLE]** ACL Elite 2026/27 regulations, amended 29 Apr 2026: https://assets.the-afc.com/downloads/tournament-regulations/Amended-ACL-Elite-26-27-Competition-Regulations-Apr28upd.pdf
- **[ACL2]** ACL Two 2026/27 regulations: https://assets.the-afc.com/downloads/tournament-regulations/AFC-Champions-League-Two-2026-27-Competition-Regulations-Jun18upd.pdf
- **[ACGL]** Challenge League 2026/27 regulations: https://assets.the-afc.com/downloads/tournament-regulations/AFC-Challenge-League-2026-27-Competition-Regulations---Feb12upd.pdf
- **[ENTRY25A]** Entry Regulations 2025, amended 29 Apr 2026 (for 2026/27): https://assets.the-afc.com/downloads/miscellaneous-regulations/AFC-Club-Competitions---Entry-Regulations-(Edition-2025)-Amended.pdf
- **[ENTRY26]** Entry Regulations 2026 (for 2027/28 on): https://assets.the-afc.com/downloads/miscellaneous-regulations/AFC-Club-Competitions---Entry-Regulations-(Edition-2026)-.pdf
- **[RANK2526]** Club competitions ranking 2025/26: https://assets.the-afc.com/Ranking/2025-26/Men/AFC-Men%E2%80%99s-Club-Competitions-Rankings-2025-26.pdf
- **[SLOT2728]** 2027/28 slot allocation: https://assets.the-afc.com/downloads/tournament-regulations/AFC-Club-Comps-2027-28-Slot-Allocation.pdf
- **[LIVE]** Live ranking: https://www.the-afc.com/en/more/afc_ranking.html

Abbreviations: ACLE = ACL Elite, ACL2 = ACL Two, ACGL = Challenge League, PS = preliminary stage,
LS = league stage, GS = group stage.

## Basics

- **Season:** autumn to spring (since 2023/24), and no return to a calendar year is announced.
- **Two regions:**
  - **West:** the West, South and Central zones.
  - **East:** the East and ASEAN zones.
  - Clubs only meet clubs of their own region until the ACLE Finals, or the ACL2/ACGL final.
- **Which ranking decides what:** the ranking at the end of season Y sets the places for season
  Y+2. 2024/25 → 2026/27; 2025/26 → 2027/28.

## Competitions, 2026/27

### ACL Elite

**Preliminary stage**
- Up to 3 rounds of **single** matches.
- **Seeding:** first each association's best indirect club, then each association's second indirect club; ties are broken by association rank.
- **Pairings:** higher seeds enter later and get the byes. They play the lowest available seed, at home.
- Same-association clubs are kept apart when possible.
- **Losers go to the ACL2 group stage.**

**League stage**
- **Size:** 32 clubs, in two leagues of 16 (West and East).
- **Matches:** each club plays 8 different opponents, 4 at home and 4 away. Clubs of one association never meet.
- **The draw** (the AFC's draw announcement, 2026; the pot rule is read off the published pots):
  - 4 pots of 4 per region, laid out as a 4×4 grid: pot 1 is the top row, so every column holds one club of each pot.
  - A club hosts the 4 clubs in the column to its right and plays away at the 4 in the column to its left, wrapping round. That gives 2 opponents from each pot, and it never meets its own column or the opposite one.
  - **Pots:** every association's clubs in slot order, with the title holder moved to the top of its association's. Then all first clubs in association-rank order, then all second clubs, and so on, with the preliminary winners last. So a champion of a low-ranked association can be in pot 2 (Neftchi, 2026/27), and Al-Nassr (Saudi champions, slot 2 behind holders Al-Ahli) is in pot 2 too. This fits every club of 2025/26 and 2026/27.
  - **Country protection:** clubs of one association are never in neighbouring columns, so they never meet, and at most 3 share a column.
  - **2026/27** (drawn 18 August 2026, Kuala Lumpur), columns top to bottom:
    - **West:** A Al Ain, Shabab Al Ahli, Al-Gharafa, Pakhtakor; B Esteghlal, Al-Nassr, Tractor, Al-Qadsiah; C Al Sadd, Neftchi, Al Wasl, Al-Shamal; D Al-Ahli, Al-Quwa Al-Jawiya, Al-Hilal, Al-Ittihad.
    - **East:** E Buriram, Daejeon, Port, Công An Hà Nội; F Kashima, Vissel Kobe, Beijing Guoan, Kyoto Sanga; G Jeonbuk, Newcastle Jets, Pohang, Ratchaburi; H Shanghai Port, Johor Darul Ta'zim, Kashiwa Reysol, Gamba Osaka.
  - **In the game:** `column_league` is drawn this way (`CareerGame.ColumnLeague.cs`). The 2026/27 grid is the file's `first_groups` (one line per column, the database's club names). A named club that isn't in the career's field leaves its cell to one that is.

**League stage ranking** [ACLE 8.3]
1. Points
2. Goal difference
3. Goals scored
4. Wins
5. Penalties, only between exactly 2 clubs that played each other on the last day
6. Discipline
7. Lots

If clubs have played different numbers of matches, the same criteria are used per match, to 3 decimals.

**After the league stage:** the top 8 per region go to the R16. Places 9–16 are out and do **not** drop down.

**Round of 16:** two legs within each region: 1v8, 2v7, 3v6, 4v5. The lower-ranked club hosts the first leg.

**Finals** (QF onward)
- Centralised in Saudi Arabia (Jeddah in 2025 and 2026). Press says the hosting is fixed to 2029; **verify**.
- QF, SF and final are single matches.
- The QFs are drawn across regions, but the two regions' top seeds can't meet before the final.
- Fixed semi-finals: SF1 = QF1 v QF2, SF2 = QF3 v QF4.

**Deciding a tie:** extra time (2×15) and then penalties, in PS matches, R16 second legs and every Finals match. There is **no away goals rule**.

### ACL Two

**Preliminary stage:** as in the ACLE. The losers go to the ACGL group stage.

**Group stage**
- 32 clubs in 8 groups of 4 (4 West, 4 East), home and away.
- Clubs of one association are kept apart when possible. The top 2 go through.

**Group ranking** [ACL2 8.3]
1. Points
2. Head-to-head points
3. Head-to-head goal difference
4. Head-to-head goals
5. Head-to-head reapplied to the clubs still level
6. Goal difference
7. Goals scored
8. Penalties (2 clubs that met on the last day)
9. Discipline
10. Lots

**Knockout**
- **R16:** drawn within the region, a group winner against another group's runner-up. Two legs, and the winner hosts the second leg.
- **QF and SF:** fixed bracket, two legs.
- **Final:** one match at a venue chosen by bidding. It is the only cross-region match.

### Challenge League

**Preliminary stage:** as above. The losers are out.

**Group stage**
- 20 clubs in 5 groups of 4: 3 West groups (A–C) and 2 East groups (D–E).
- Centralised and single round robin, 3 matches per club. Same ranking order as ACL2.

**Who reaches the quarter-finals**
- **West:** the 3 group winners plus the best runner-up.
- **East:** the winners and runners-up of both groups.

**West quarter-finals** (depend on which runner-up goes through; * hosts the second leg)

| Best runner-up | QF1 | QF2 |
|---|---|---|
| 2A | 2A v 1B | 1C v 1A* |
| 2B | 2B v 1C | 1A v 1B* |
| 2C | 2C v 1A | 1B v 1C* |

**East quarter-finals:** QF3 = 1D v 2E, QF4 = 1E v 2D.

**Later rounds:** QF and SF are two legs (SF1 = QF1 v QF2, SF2 = QF3 v QF4). The final is a single match at a venue chosen by bidding.

### Squads

- There is no foreign-player cap.
- **List A:** 18–25 players, with 6 places for homegrown players (at most 3 of them association-trained).
- **List B:** up to 10 players born on or after 1 Jan 2005.
- **Total:** at most 35, over 3 registration windows.

### Calendar 2026/27 (AFC and Wikipedia; in the files)

Most match days span two days (West and East apart); the files use the first day.

| | ACLE | ACL2 | ACGL |
|---|---|---|---|
| Preliminary | 11 Aug 2026 | West 12 Aug, East 31 Aug | West 11–12 Aug; East 11 Aug, 8 and 15 Sep |
| Group / league stage | MD1–6 14 Sep – 8 Dec; MD7–8 8–17 Feb 2027 | 15 Sep – 9 Dec | West 17–23 Oct, East 18–24 Oct (three match days) |
| Round of 16 | West 1–16 Mar, East 9–17 Mar 2027 | 9–18 Feb 2027 | – |
| Quarter-finals | 23–30 Apr (Finals, Saudi Arabia) | 2–18 Mar | 3–18 Mar |
| Semi-finals | Finals | 6–14 Apr | 7–15 Apr |
| Final | 1 May 2027 | 15 May 2027 | 8 May 2027 |

## Places [ENTRY25A Art. 3; the same in ENTRY26 for 2027/28]

Direct = straight into the LS/GS; PS = preliminary stage.

**West**

| Rank | ACLE direct | ACLE PS | ACL2 direct | ACL2 PS | ACGL direct | ACGL PS |
|---|---|---|---|---|---|---|
| 1 | 3 | 2 | 1 | – | – | – |
| 2 | 3 | 1 | 1 | – | – | – |
| 3 | 3 | – | 1 | – | – | – |
| 4 | 2 | – | 1 | – | – | – |
| 5 | 1 | 1 | 1 | – | – | – |
| 6 | 1 | – | 1 | – | – | – |
| 7 | – | 1 | 1 | – | – | – |
| 8–10 | – | – | 1 | 1 | – | – |
| 11–12 | – | – | – | 1 | 1 | – |
| 13 | – | – | – | – | 1 | – |
| 14–25 | – | – | – | – | – | 1 |

**East**
- Ranks 1–10: the same as the West.
- Ranks 11–12: ACL2 PS 1 + ACGL **PS** 1.
- Ranks 13–22: ACGL PS 1.

**Before the April 2026 change** (24-club ACLE), for the history seasons:

| Rank | ACLE direct + PS | ACL2 |
|---|---|---|
| 1 | 3+0 | 1 direct |
| 2 | 2+1 | 1 direct |
| 3 | 2+1 | 1 direct |
| 4 | 1+1 | 1 direct |
| 5–6 | 1+0 | 1 direct |
| 7–10 | – | 1 direct + 1 PS |

### Entry rules

**Title holders** [ENTRY25A 3.6–3.14]

| Holder | Gets |
|---|---|
| ACLE winner | an ACLE direct place |
| ACL2 winner | an ACLE PS place |
| ACGL winner | an ACL2 direct place |
| ACGL runner-up | an ACL2 PS place |

- **Seeding:** each holder is the top seed of its stage.
- **If the holder also qualified domestically:** it uses one of its association's places, and the next club takes the freed place.
- **If it didn't:** it still takes one of its association's places. An extra place is only added if the association has no place of that kind, or only one and that one belongs to the league champion.

**Drop-downs:** ACLE PS losers go to the ACL2 group stage and ACL2 PS losers to the ACGL group stage. Both get extra places for this.

**Unused places** [3.16–3.18]
- **When a place is unused:** the association fails the criteria, is over a cap, or lacks licensed clubs, or a club refuses.
- **Where it goes:** to the highest-ranked eligible association of the same region, for the same competition. For the ACLE that means ranked 6th or higher, for ACL2 12th or higher, for the ACGL 13th or lower.
- Direct places are redistributed before PS places, and a place nobody can take is cancelled.

**Caps** [3.19–3.20]
- At most 6 places per association across all three competitions.
- From 2031/32: the lower of 6 and a third of the clubs in its top division.

| Competition | Max per association | Direct | PS |
|---|---|---|---|
| ACLE | 5 | 3 | 2 |
| ACL2 | 2 | 2 | 1 |
| ACGL | 2 | 1 | 2 |

Places added for drop-downs and holders don't count towards the caps.

**Association criteria** [Art. 4]
- **The six criteria:** rank, club licensing, integrity, league organisation, stadiums, and logistics/visas.
  - League organisation in 2026/27: at least 24 matches over at least 8 months, home and away.
  - From 2027/28: at least 12 matches, a single round robin is allowed, and VAR is required.
- **Failing them turns every direct place into a PS place** (e.g. 2+1 → 0+3).

**Club rules** [Art. 5–8]
- **Seeding:** an association's top seed must be its league champion.
- **League places:** only clubs in the top half of the table can qualify on league position; cup winners are exempt.
- **Two places:** a club qualified for two competitions plays in the higher one.
- **Licence:** a club refused a licence for its competition can't enter any other that season.
- **Common ownership:** only one club under the same owner per competition.
- **Deadlines:** associations name their method by 31 Mar and their club order by 31 May.
- **From 2027/28 [ENTRY26 7.2]:** the domestic league or cup used for qualification must finish by 30 June.

## The association ranking [ENTRY25A Appendix 1]

**Window and weights**
- Each association's points are averaged over the **last 8 seasons**, weighted as below. The 2020 season is skipped, and the one before is used instead.

| Season | Y | Y-1 | Y-2 | Y-3 | Y-4 | Y-5 | Y-6 | Y-7 |
|---|---|---|---|---|---|---|---|---|
| Weight | 1.0 | 0.9 | 0.8 | 0.7 | 0.6 | 0.5 | 0.4 | 0.3 |

**Club points per season (from 2024/25)**

| | ACLE | ACL2 | ACGL |
|---|---|---|---|
| PS win | 0.3 | 0.2 | 0.1 |
| PS draw | 0.15 | 0.1 | 0.05 |
| LS / GS / KO win (raw) | 3 | 3 | 3 |
| LS / GS / KO draw (raw) | 1 | 1 | 1 |
| Knocked out in ACGL PS (fixed) | – | – | 0.5 |
| Reaching the LS / GS | 3 | 3 | 3 |
| Reaching the R16 | 3 | 3 | – |
| Reaching the QF | 1.5 | 1.5 | 3 |
| Reaching the SF | 1.5 | 1.5 | 1.5 |
| Reaching the final | 1.5 | 1.5 | 1.5 |

**Scaling the main-stage points**
- **ACLE:** raw points as they are.
- **ACL2:** raw × (ACLE max ÷ ACL2 max) × 2/3.
- **ACGL:** raw × (ACLE max ÷ ACGL max) × 1/3.
- **The max** is the most points a club could score in that competition's format. The AFC's example: ACLE max 49.5, ACGL max 33, so 15 raw ACGL points = 15 × 49.5/33 × 1/3 = 7.5.
- Recompute the maxima from each season's format, because the 32-club ACLE changed it.

**Association season points** = the **sum** of its clubs' PS points + the **average** of its clubs'
scaled main-stage points.
- **verify:** the divisor seems to be its clubs that played a LS or GS.

**Rules**
- **Normal time only:** only results at 90 minutes count; extra time and penalties don't. (Wikipedia says otherwise; the AFC's text wins.)
- **Rounding:** 3 decimals.
- **Withdrawals:** a withdrawn club scores 0.

**Ties**
1. The most recent season where they differ
2. The FIFA ranking

**No club coefficient:** the AFC only publishes a single-season club table. Draws are seeded by
association rank, the association's own club order (champion first) and the holder rule.

**Check:** KSA 2025/26 = 18.6×0.3 + 10×0.4 + 26.35×0.5 + 20.95×0.6 + 19.075×0.7 + 27.1×0.8 +
34.542×0.9 + 31.1 = **132.545** ✓

## Rankings

**In the game:** the career's live ranking keeps these weights by place, oldest 0.3 to newest 1
(`CareerGame.LiveDef`): a season played in the career takes the 1 and the ones before it move down.
Until 2026-11-26 it counted every season at 1, which ranked India 13th in the West (an ACGL direct
place) instead of 15th, and reordered most of both regions. It now gives the AFC's own 2025/26
totals and 2027/28 places for all 47 associations (`LiveRankingWeightsTests`).
The places of an edition come from the ranking two seasons before it (`delay: 2` in body.json):
in summer 2027 the career fills 2027/28 from the 2025/26 ranking, not from the 2026/27 season it
has just played (`RankingDelayTests`; docs/continental-places.md).

### 2024/25 ranking → 2026/27 places

**West**

| # | Assoc | Points | 2026/27 |
|---|---|---|---|
| 1 | KSA | 119.957 | ACLE 3+2, ACL2 1 |
| 2 | UAE | 74.466 | ACLE 3+1, ACL2 1 |
| 3 | QAT | 69.326 | ACLE 3, ACL2 1 |
| 4 | IRN | 68.907 | ACLE 2, ACL2 1 |
| 5 | UZB | 49.821 | ACLE 1+1, ACL2 1 |
| 6 | IRQ | 39.280 | ACLE 1, ACL2 1 |
| 7 | JOR | 36.905 | ACLE PS 1, ACL2 1 |
| 8 | BHR | 27.233 | ACL2 1+1 |
| 9 | OMA | 26.069 | ACL2 1+1 |
| 10 | IND | 24.958 | ACL2 1+1 |
| 11 | TKM | 24.211 | ACL2 PS 1, ACGL 1 |
| 12 | KUW | 21.260 | ACL2 PS 1, ACGL 1 |
| 13 | LBN | 20.304 | ACGL 1 |

Ranks 14–25 get one ACGL PS place each:

| # | Assoc | Points |
|---|---|---|
| 14 | TJK | 20.033 |
| 15 | KGZ | 18.378 |
| 16 | BAN | 16.428 |
| 17 | SYR | 14.174 |
| 18 | MDV | 9.910 |
| 19 | PLE | 6.198 |
| 20 | BHU | 4.035 |
| 21 | NEP | 1.300 |
| 22 | AFG | 0.560 |
| 23 | SRI | 0.480 |
| 24 | YEM | 0 |
| 25 | PAK | 0 |

**East**

| # | Assoc | Points | 2026/27 |
|---|---|---|---|
| 1 | JPN | 107.663 | ACLE 3+2, ACL2 1 |
| 2 | KOR | 90.982 | ACLE 3+1, ACL2 1 |
| 3 | THA | 54.873 | ACLE 3, ACL2 1 |
| 4 | CHN | 54.682 | ACLE 2, ACL2 1 |
| 5 | AUS | 40.420 | ACLE 1+1, ACL2 1 |
| 6 | MAS | 40.039 | ACLE 1, ACL2 1 |
| 7 | VIE | 35.038 | ACLE PS 1, ACL2 1 |
| 8 | SGP | 29.405 | ACL2 1+1 |
| 9 | HKG | 24.436 | ACL2 1+1 |
| 10 | CAM | 20.112 | ACL2 1+1 |
| 11 | IDN | 18.653 | ACL2 PS 1, ACGL PS 1 |
| 12 | PHI | 16.706 | ACL2 PS 1, ACGL PS 1 |

Ranks 13–22 get one ACGL PS place each:

| # | Assoc | Points |
|---|---|---|
| 13 | MYA | 12.837 |
| 14 | TPE | 12.280 |
| 15 | PRK | 11.730 |
| 16 | MNG | 6.962 |
| 17 | MAC | 3.233 |
| 18 | LAO | 2.375 |
| 19 | BRU | 0.090 |
| 20 | TLS | 0 |
| 21 | GUM | 0 |
| 22 | NMI | 0 |

The 2026/27 places come from Wikipedia, citing an AFC PDF that is now offline. **verify**.

### 2025/26 ranking (published 19 May 2026) → 2027/28 places [RANK2526, SLOT2728]

Raw season points for the top five of each region, from 2017 to 2025/26 (the seed needs these for
every association; they are in RANK2526):

| Assoc | Total | Raw season points, oldest → newest |
|---|---|---|
| KSA | 132.545 | 18.600, 10.000, 26.350, 20.950, 19.075, 27.100, 34.542, 31.100 |
| UAE | 79.470 | 11.350, 8.100, 7.633, 14.400, 8.083, 25.500, 16.400, 19.550 |
| IRN | 71.449 | 16.200, 18.850, 11.500, 14.225, 13.250, 9.300, 13.274, 16.102 |
| QAT | 69.347 | 13.400, 19.850, 15.900, 7.300, 13.500, 8.100, 14.701, 15.896 |
| UZB | 47.251 | 5.050, 9.400, 9.000, 8.960, 10.057, 11.250, 10.333, 6.760 |
| JPN | 120.410 | 21.850, 13.850, 21.800, 17.875, 20.088, 21.350, 27.970, 30.375 |
| KOR | 87.334 | 9.950, 18.350, 13.600, 22.750, 15.800, 22.350, 14.762, 14.333 |
| THA | 62.846 | 15.050, 16.200, 5.050, 8.500, 11.110, 8.567, 14.875, 16.208 |
| CHN | 49.483 | 24.567, 16.200, 17.350, 0.800, 0.500, 11.900, 10.250, 7.383 |
| AUS | 49.178 | 5.900, 7.300, 2.600, 0.000, 7.900, 10.593, 12.796, 17.667 |

**West, the full order**

| # | Assoc | Total | 2027/28 places |
|---|---|---|---|
| 1 | KSA | 132.545 | ACLE 3+2, ACL2 1 |
| 2 | UAE | 79.470 | ACLE 3+1, ACL2 1 |
| 3 | IRN | 71.449 | ACLE 3, ACL2 1 |
| 4 | QAT | 69.347 | ACLE 2, ACL2 1 |
| 5 | UZB | 47.251 | ACLE 1+1, ACL2 1 |
| 6 | JOR | 43.330 | ACLE 1, ACL2 1 |
| 7 | IRQ | 42.163 | ACLE PS 1, ACL2 1 |
| 8 | BHR | 29.548 | ACL2 1+1 |
| 9 | OMA | 29.412 | ACL2 1+1 |
| 10 | KUW | 28.242 | ACL2 1+1 |
| 11 | TKM | 26.704 | ACL2 PS 1, ACGL 1 |
| 12 | TJK | 22.377 | ACL2 PS 1, ACGL 1 |
| 13 | KGZ | 22.355 | ACGL 1 |

Ranks 14–25 get one ACGL PS place each:

| # | Assoc | Total |
|---|---|---|
| 14 | LBN | 21.687 |
| 15 | IND | 20.765 |
| 16 | BAN | 16.313 |
| 17 | SYR | 11.610 |
| 18 | MDV | 8.513 |
| 19 | BHU | 6.149 |
| 20 | PLE | 4.862 |
| 21 | NEP | 1.134 |
| 22 | AFG | 0.995 |
| 23 | SRI | 0.405 |
| 24 | YEM | 0 |
| 25 | PAK | 0 |

**East, the full order**

| # | Assoc | Total | 2027/28 places |
|---|---|---|---|
| 1 | JPN | 120.410 | ACLE 3+2, ACL2 1 |
| 2 | KOR | 87.334 | ACLE 3+1, ACL2 1 |
| 3 | THA | 62.846 | ACLE 3, ACL2 1 |
| 4 | CHN | 49.483 | ACLE 2, ACL2 1 |
| 5 | AUS | 49.178 | ACLE 1+1, ACL2 1 |
| 6 | MAS | 45.184 | ACLE 1, ACL2 1 |
| 7 | SGP | 38.894 | ACLE PS 1, ACL2 1 |
| 8 | VIE | 38.020 | ACL2 1+1 |
| 9 | CAM | 27.850 | ACL2 1+1 |
| 10 | IDN | 27.299 | ACL2 1+1 |
| 11 | HKG | 23.933 | ACL2 PS 1, ACGL PS 1 |
| 12 | PHI | 18.590 | ACL2 PS 1, ACGL PS 1 |

Ranks 13–22 get one ACGL PS place each:

| # | Assoc | Total |
|---|---|---|
| 13 | TPE | 14.528 |
| 14 | MYA | 12.612 |
| 15 | MNG | 9.804 |
| 16 | PRK | 9.537 |
| 17 | LAO | 3.387 |
| 18 | MAC | 2.696 |
| 19 | BRU | 0.580 |
| 20 | TLS | 0 |
| 21 | GUM | 0 |
| 22 | NMI | 0 |

### Live 2026/27 ranking (26 Oct 2026, sets 2028/29)

- **The top five, from the AFC:**

| Assoc | Points |
|---|---|
| KSA | 116.632 |
| JPN | 106.174 |
| KOR | 76.437 |
| UAE | 72.431 |
| IRN | 62.161 |

- **The rest of the West:** QAT 59.552, UZB 44.016, JOR 40.546, IRQ 38.513, KUW 29.128, BHR 28.174, OMA 27.554, TKM 25.707, LBN 23.667, KGZ 20.328, IND 19.083, TJK 18.989, BAN 17.155, SYR 15.260, BHU 7.535, MDV 6.606, PLE 4.085, AFG 1.350, NEP 0.967, SRI 0.301, YEM 0.
- **The rest of the East:** THA 53.447, AUS 46.078, MAS 43.142, CHN 42.564, SGP 36.088, VIE 35.241, IDN 30.309, CAM 28.474, HKG 22.732, PHI 17.037, TPE 16.140, MYA 14.272, MNG 9.736, PRK 6.657, BRU 3.620, LAO 3.463, MAC 2.159, TLS 0.500, GUM 0.

## Announced for 2027/28

- **The places don't change.** ENTRY26 has the same tables.
- **The ACLE knockout play-off:** in April 2026 the Competitions Committee recommended it from 2027/28.
  - The top 6 per region would go straight to the R16, and places 7–10 would play off for the last 4 R16 places, with 7th and 8th at home.
  - **verify:** whether it was ratified, and whether it is one or two legs.
- **The domestic qualification season must end by 30 June,** which matters for calendar-year leagues (China, Korea, Iran's timing).

## National teams: Asian Cup and World Cup qualifying

The Asian Cup is played every four years from 2027. Its qualifying is shared with the World Cup's (`afc-wcq.json`, `asian-cup-q.json`). The files use the 2027 cycle's format, with its dates moved four years on.

- **First round:** the 20 lowest-ranked teams play 10 home-and-away ties, and the 10 winners go to round 2. The losers are ranked on their ties (points, goal difference, goals). Losers 1–3 go to Asian Cup qualifying round 3, losers 4–9 go to its play-off round, and the 10th is out.
- **Second round:** 36 teams (the 26 best and the 10 first-round winners) in 9 groups of 4. The top two of each group qualify for the Asian Cup and go to World Cup round 3. 3rd and 4th go to Asian Cup qualifying round 3.
- **Asian Cup qualifying:** the play-off round is 3 ties, and the winners go to round 3. Round 3 is 6 groups of 4 (24 teams), and the group winners go to the Asian Cup.
- **World Cup rounds 3–5:** the 2030 format isn't published, so these copy 2026's. Round 3 is 3 groups of 6, and the top two go to the World Cup. 3rd and 4th go to round 4, two groups of 3, whose winners go to the World Cup. The runners-up play round 5, and its winner goes to the inter-confederation play-off.
- **Asian Cup 2027:** qualifying was over before a career starts, so the field is the real one, set by first-edition-only rows. The teams are the 18 top-two finishers of round 2 (Saudi Arabia among them), and the round-3 winners Syria, Singapore, Vietnam, Thailand, Tajikistan and Yemen. From 2031 the field is the 18 + 6 qualifiers. Hosts get no place of their own, in any cup (see national-teams.md).

Engine support: a flow's `years` sends it to an edition that many years on, so qualifying begun in 2027 fills the 2031 Asian Cup. On a knockout stage's `winners` or `losers`, `places` picks a range of them ranked across the ties. An entry row's `first` makes it apply to the file's own edition only.
