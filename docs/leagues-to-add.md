# Leagues to add

Status: 2026-11-24. These are the countries that have a national team in the game but no league in `data/structures/`, so they have no clubs. Their continental places stay empty until a league is added: the structure files pass nothing on (see `docs/continental/afc.md`, "Unused places").

The list was made by comparing `data/nations.csv` with the `country` of each structure file. Liechtenstein is left out on purpose: its clubs play in Switzerland, and `liechtenstein.json` gives it a cup only. The Northern Mariana Islands (AFC) aren't in the game at all.

League names are the 2026/27 top divisions as best known; check each one when you add it.

## AFC (18)

The game has clubs for the other 28 of its 46 AFC countries.

| Code | Country | Top league | AFC places it leaves empty (by the 2025/26 ranking) |
|---|---|---|---|
| PHI | Philippines | Philippines Football League | **Champions League Two** preliminary place (East, 12th) and a Challenge League place |
| BAN | Bangladesh | Bangladesh Premier League | Challenge League (West) |
| MDV | Maldives | Dhivehi Premier League | Challenge League (West) |
| BHU | Bhutan | Bhutan Premier League | Challenge League (West) |
| PLE | Palestine | West Bank Premier League | Challenge League (West) |
| NEP | Nepal | Martyr's Memorial A-Division League | Challenge League (West) |
| AFG | Afghanistan | Afghanistan Champions League | Challenge League (West) |
| SRI | Sri Lanka | Sri Lanka Super League | Challenge League (West) |
| YEM | Yemen | Yemeni League | Challenge League (West) |
| PAK | Pakistan | Pakistan Premier League | Challenge League (West) |
| TPE | Chinese Taipei | Taiwan Football Premier League | Challenge League (East) |
| MYA | Myanmar | Myanmar National League | Challenge League (East) |
| MNG | Mongolia | Mongolian Premier League | Challenge League (East) |
| LAO | Laos | Lao League 1 | Challenge League (East) |
| MAC | Macau | Liga de Elite | Challenge League (East) |
| BRU | Brunei | Brunei Super League | Challenge League (East) |
| TLS | Timor-Leste | Liga Futebol Timor-Leste | Challenge League (East) |
| GUM | Guam | Guam Soccer League | Challenge League (East) |

## CAF (17 left)

The game has clubs for the other 37 of its 54 CAF countries.

Most of these leagues are in NewLife's Africa part, but were deleted from the world database on 26 October 2026 with their clubs and players. Adding a structure file alone gives the country nothing: the league has to be copied back first from `snapshots/world-20261026-230601-before-deleting-leagues.fl26db` (competition, club, player and source_link rows; take a snapshot of the live database before). That was done for DR Congo (2026-11-24) and for Sudan, Mali, Congo, Mauritania and Gambia (2026-11-25, snapshot `world-20261125-233231-before-restoring-caf-five.fl26db`), which now have structure files too, and for Benin, Gabon, South Sudan, Namibia, Malawi and Sierra Leone (2026-11-26, snapshot `world-20261126-103818-before-restoring-caf-six.fl26db`; relegated clubs left out, their players made free agents, the structure files set to the real 2026/27 sizes that the accepted additions reach). Their `data/additions/` files (the first five researched 2026-10-26, the six re-researched 2026-11-26) are still waiting to be accepted.

Eswatini, Burundi, Eritrea, Guinea-Bissau, Liberia, Mauritius, Seychelles and São Tomé have no league in NewLife at all. Cape Verde has only six small island leagues, not the national championship. Of the rest, the snapshot still has Lesotho (12 clubs), Madagascar (9), Central African Republic (9), Djibouti (7) and Niger (7), and pieces of Equatorial Guinea (two regional groups of 8), Chad (4 + N'Djamena's 5) and Comoros (one island's 5).

| Code | Country | Top league |
|---|---|---|
| BDI | Burundi | Burundi Ligue A |
| CPV | Cape Verde | Cape Verdean Championship |
| CTA | Central African Republic | Central African League |
| CHA | Chad | Chad Premier League |
| COM | Comoros | Comoros Premier League |
| DJI | Djibouti | Djibouti Premier League |
| EQG | Equatorial Guinea | Equatoguinean Primera División |
| ERI | Eritrea | Eritrean Premier League |
| GNB | Guinea-Bissau | Guinea-Bissau National Championship |
| LES | Lesotho | Lesotho Premier League |
| LBR | Liberia | Liberian First Division |
| MAD | Madagascar | Madagascar Pro League |
| MRI | Mauritius | Mauritian League |
| NIG | Niger | Niger Super Ligue |
| STP | São Tomé and Príncipe | São Tomé and Príncipe Championship |
| SEY | Seychelles | Seychelles Premier League |
| SWZ | Eswatini | Eswatini Premier League |

## CONCACAF (23)

The game has clubs for the other 12 of its 35 CONCACAF countries.

| Code | Country | Top league |
|---|---|---|
| HAI | Haiti | Ligue Haïtienne: structure file written, clubs in `data/additions/` waiting to be accepted (2026-11-25) |
| SUR | Suriname | Suriname Major League: structure file written, clubs in `data/additions/` waiting to be accepted (2026-11-25) |
| CUW | Curaçao | Promé Divishon |
| GUY | Guyana | GFF Elite League: structure file written, clubs in `data/additions/` waiting to be accepted (2026-11-25) |
| PUR | Puerto Rico | Liga Puerto Rico |
| CUB | Cuba | Campeonato Nacional de Fútbol |
| BLZ | Belize | Premier League of Belize: all 7 clubs in `data/additions/belize.json`, waiting to be accepted; structure file written (2026-11-26) |
| ARU | Aruba | Aruban Division di Honor |
| BER | Bermuda | Bermudian Premier Division |
| BRB | Barbados | Barbados Premier League |
| ATG | Antigua and Barbuda | Antigua Premier Division |
| BAH | Bahamas | BFA Senior League |
| CAY | Cayman Islands | Cayman Islands Premier League |
| DMA | Dominica | Dominica Premier League |
| GRN | Grenada | GFA Premier League |
| SKN | St Kitts and Nevis | SKNFA Premier League |
| LCA | St Lucia | SLFA SemiPro League |
| VIN | St Vincent and the Grenadines | SVGFF Premier Division |
| MSR | Montserrat | Montserrat Championship |
| AIA | Anguilla | AFA Senior Male League |
| TCA | Turks and Caicos Islands | Provo Premier League |
| VGB | British Virgin Islands | BVIFA National Football League |
| VIR | US Virgin Islands | USVI Premier League |

### The CFU Club Shield's leagues

The Shield (`confederations/concacaf/cfu-shield.json`) takes one club from each Caribbean association. In 2026 it had 22, from 22 associations. Six of those leagues are now written: Jamaica, Trinidad and Tobago and the Dominican Republic are in the game; Guyana, Haiti and Suriname wait on their additions files. The other 16 are added a few at a time, in this order. Bahamas, Bermuda, Cuba and Montserrat had no club in the 2026 Shield and are not on the list.

| Batch | Code | Country | Top league | 2026 Shield club | 2026 entry |
|---|---|---|---|---|---|
| 1 | ATG | Antigua and Barbuda | Antigua Premier Division | All Saints United (2024–25 champion; withdrew) | Bye to R16 |
| 1 | ARU | Aruba | Aruban Division di Honor | SV Britannia (2024–25 champion) | Bye to R16 |
| 1 | BRB | Barbados | Barbados Premier League | Weymouth Wales (2025 champion) | Bye to R16 |
| 1 | CUW | Curaçao | Promé Divishon | Inter Willemstad (2025–26 champion) | Bye to R16 |
| 1 | PUR | Puerto Rico | Liga Puerto Rico | Metropolitan FA (2025 Clausura champion) | Bye to R16 |
| 2 | AIA | Anguilla | AFA Senior Male League | Roaring Lions (2025 champion) | First round |
| 2 | VGB | British Virgin Islands | BVIFA National Football League | Virgin Gorda United (2024–25 champion) | First round |
| 2 | CAY | Cayman Islands | Cayman Islands Premier League | Elite SC (2024–25 champion) | First round |
| 2 | DMA | Dominica | Dominica Premier League | Dublanc (2025 champion) | First round |
| 2 | GRN | Grenada | GFA Premier League | St. John's Sports (2025–26 champion) | First round |
| 2 | LCA | St Lucia | SLFA SemiPro League | La Clery (2025 champion) | First round |
| 3 | SKN | St Kitts and Nevis | SKNFA Premier League | St. Paul's United (2025 champion) | First round |
| 3 | VIN | St Vincent and the Grenadines | SVGFF Premier Division | North Leeward Predators (2024–25 champion) | First round |
| 3 | TCA | Turks and Caicos Islands | Provo Premier League | SWA Sharks (2024–25 champion) | First round |
| 3 | VIR | US Virgin Islands | USVI Premier League | Helenites (2025 champion) | First round |
| 3 | SXM | Sint Maarten (not FIFA; nation 906 in `data/nations.csv`) | Sint Maarten Premier League | SCSA Eagles (2024–25 champion) | First round |

**Done for now (2026-11-25): one club per association.** Each of the 16 has a country file with no league. It names the 2026 Shield entrant in a placeholder cup, which makes that club the default entrant. Each also has an additions file that creates the club alone in a new one-club league with its real players. The full leagues are still to be added; the survey of what can be found for each is in the session notes (survey-shield-batch1-3).

Each league needs the same three things as Guyana, Haiti and Suriname:
- an additions file (`"new": true`) with its clubs and the real players that can be found;
- your approval of it on the Additions screen;
- a structure file with its continental place (`CH` to the Shield) and the real 2025/26 table.

Once all 22 are in, the Shield goes back to the real knockout. 12 clubs play a first round. The 6 winners join 10 clubs with byes in the round of 16: the five professional leagues' clubs and batch 1.

Source for the 2026 field: [Wikipedia, 2026 CFU Club Shield](https://en.wikipedia.org/wiki/2026_CFU_Club_Shield).

## OFC (10)

Only New Zealand has clubs.

| Code | Country | Top league |
|---|---|---|
| FIJ | Fiji | Fiji Premier League |
| NCL | New Caledonia | New Caledonia Super Ligue |
| PNG | Papua New Guinea | PNG National Soccer League |
| SOL | Solomon Islands | Solomon Islands S-League |
| TAH | Tahiti | Tahiti Ligue 1 |
| VAN | Vanuatu | VFF National Super League |
| SAM | Samoa | Samoa National League |
| TGA | Tonga | Tonga Major League |
| COK | Cook Islands | Cook Islands Round Cup |
| ASA | American Samoa | FFAS Senior League |
