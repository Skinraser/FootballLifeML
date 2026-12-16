# Plan: broadcasting split for the other 67 countries

Status: **proposal, nothing applied yet.** Follows [economy.md](economy.md), *The 2026-12-13
broadcasting split*, which named `tv_of_top` and `parachute` for England, France, Germany, Italy and
Spain only. Every other country with more than one division still pays `1 / level³` (0.125 at the
second level, 0.037 at the third, 0.0156 at the fourth).

## What the research says

`1 / level³` is too generous almost everywhere. Most second divisions get between 1% and 10% of a
top-division club's broadcasting. Very few get more:

- a handful share one central pot with their top division and take a fifth to two fifths of a top
  club's money: Chile, Switzerland, Sweden, Norway, J2, Colombia and Hungary;
- below the second level, money is close to nothing everywhere. Brazil's Série C, Argentina's third
  level, Scotland's League One and Poland's II liga are the only ones that get anything worth
  counting.

Two more top divisions pay parachutes: Scotland (small, one season) and Poland. Japan's J1 has had a
relegation relief payment, but it isn't confirmed for 2026/27.

Ratio = a lower-division club's broadcasting ÷ an average top-division club's (the same meaning
`tv_of_top` already has). Confidence: **H** a per-club figure is published, **M** worked out from
published pots, **L** estimate.

## Proposed figures

### Europe

| Country | L2 | L3 | L4 | L5+ | Parachute | Conf | Notes |
|---|---|---|---|---|---|---|---|
| Netherlands | 0.16 | 0.005 | 0.002 | | — | M | Disney/ESPN deal from 2025/26: 15% to the 20 KKD clubs |
| Portugal | 0.08 | 0.01 | 0.003 | | — | M/L | rights still sold club by club; 0.11 once centralised (2027/28+) |
| Belgium | 0.085 | 0.005 | | | — | M | 2023/24 split; DAZN's new deal is not split yet |
| Scotland | 0.14 | 0.04 | | | [0.1] | M | SPFL "ladder"; ~£360k parachute pot |
| Austria | 0.05 | 0.005 | | | — | L | solidarity money for the 2. Liga, amount unknown |
| Switzerland | 0.31 | 0.02 | 0.005 | | — | M/H | Challenge League gets ~20% of the pot |
| Denmark | 0.08 | 0.01 | | | — | L | |
| Sweden | 0.30 | 0.01 | | | — | H | 77/23 split fixed to 2031 |
| Norway | 0.30 | 0.01 | | | — | L/M | |
| Türkiye | 0.12 | 0.01 | | | — | L | |
| Greece | 0.02 | | | | — | L | Super League 2 on a small ERT deal |
| Israel | 0.10 | | | | — | L | |
| Cyprus | 0.04 | | | | — | L | |
| Poland | 0.12 | 0.02 | | | [0.2] | M/H | Ekstraklasa solidarity payment to relegated clubs |
| Czechia | 0.15 | 0.005 | | | — | M | 15% of the league pot, with the sponsor money |
| Hungary | 0.20 | | | | — | M | MLSZ pot is 0.26 but includes betting and marketing rights |
| Serbia | 0.08 | | | | — | H | |
| Croatia | 0.05 | 0.003 | | | — | L/M | |
| Russia | 0.016 | 0.003 | 0.002 | 0.001 | — | L/M | |
| Ukraine | 0.008 | 0.001 | | | — | L | |
| Romania | 0.01 | 0.001 | | | — | M | Liga 2 rights sold for €0.35–0.65m in all |
| Bulgaria, Slovakia, Georgia | 0.04 | | | | — | L | |
| Slovenia, Belarus, Lithuania, Azerbaijan, Kazakhstan | 0.02 | | | | — | L | federation support, not TV |
| Bosnia, Montenegro, North Macedonia, Albania, Luxembourg | 0.01 | | | | — | L | |
| Moldova | 0.01 | 0.002 | | | — | L | |
| Finland | 0.06 | | | | — | L | |
| Iceland | 0.10 | | | | — | L | |
| Republic of Ireland | 0.12 | | | | — | L | |

### Rest of the world

| Country | L2 | L3 | Parachute | Conf | Notes |
|---|---|---|---|---|---|
| Brazil | 0.10 | 0.011 | — | M | Série B R$14m against an average Série A club of ~R$140m |
| Argentina | 0.10 | 0.03 (Metro B) · 0.02 (Federal A) | — | L | AFA's own streaming from 2026 |
| Mexico | 0.01 | | — | M | Liga MX rights are sold club by club; promotion suspended |
| Japan | 0.27 | 0.05 | ? | H | all J.League distributions; equal share alone would be 0.40 / 0.08 |
| Korea Republic | 0.10 | | — | L | |
| Chile | 0.39 | 0.005 | — | H | CDF/TNT money shared with Primera B |
| Colombia | 0.30 | | — | L | Dimayor pools across all 36 clubs |
| Uruguay | 0.20 | | — | L | |
| Ecuador | 0.15 | | — | L | |
| Paraguay | 0.10 | 0.01 | — | L | |
| Peru, Venezuela, China, Saudi Arabia, UAE, Tunisia | 0.05 | | — | L | |
| Indonesia | 0.20 | | — | L | PT LIB subsidy |
| South Africa, Morocco | 0.10 | | — | L | PSL grant / FRMF subsidy |
| Egypt, Qatar, Costa Rica, Guatemala, Honduras | 0.02 | | — | L | |
| Iran, Bahrain, Lebanon | 0.005 | | — | L | |
| Nigeria | 0.002 | | — | L | |
| Australia | 0.0005 | 0.0002 | — | M | NPL has no TV deal; 0 isn't allowed, it means "use the default" |

Every group of a split level (Romania's eight Liga 3 groups, Spain-style) takes its level's figure.
No league takes more than the one above it.

## How to apply

1. Add `tv_of_top` to every listed league and `parachute` to the Scottish Premiership
   and Ekstraklasa in `data/structures/<country>.json`. Add a `verify` note to each league:
   "tv_of_top: share of a top-division club's broadcasting, approximate". This is the same as for
   the five.
2. Leave the engine's `1 / level³` default as it is. Once every country names its own figure, it
   only covers a country added later.
3. Measure one season of the real world file, as for the five: broadcasting and income per club in
   each second division, before and after. Check the handful with published figures (Sweden,
   Switzerland, Chile, Japan, Netherlands, Serbia, Brazil) against reality, and look for clubs that
   start spending more than they earn.
4. Write the results into economy.md under the broadcasting split, and add a line per country to
   [world-changes.md](world-changes.md).

## Open questions

- **Japan's relegation relief.** It was about 80% of the J1–J2 gap in the first season down, if it
  still exists. Add it as `parachute: [0.6]` only once it's confirmed for 2026/27.
- **Hungary and Czechia** figures include sponsor/betting money paid through the league. They are
  proposed a little under the measured ratio. Use the full figure if that money should count as
  broadcasting.
- **Second-division wages.** Cutting broadcasting by up to 90% leaves many second-division clubs
  with less income. Wages follow what each league can earn, so they should fall with it. Step 3 has
  to confirm this instead of assuming it.

## Sources

Main per-club sources: J.League distribution 2026 (jleague.jp), Svensk Elitfotboll's 2025
distribution model, encancha.cl (Chile 2025), vi.nl (Eredivisie/KKD split), blick.ch (Swiss
split), telegraf.rs (Serbia 2023/24), Grant Thornton *Piłkarska liga finansowa* 2024/25 (Poland),
seznamzpravy.cz (Czechia), telex.hu (Hungary), infomoney.com.br (Brazil), dhnet.be (Belgium),
abola.pt (Portugal). The rest are estimates and marked L.

## Reference: how clubs outside the big five really earn (researched 2026-12-16)

Use for step 3: a lower-division club should get most of its income from local sponsors, then
other income (grants, rent, events), then gate. TV is a small part, and player sales decide whether
it ends the year in profit or loss.

| League | Avg revenue/club | TV | Gate | Sponsors/commercial | Other (grants, rent, events) | Player sales | Wages/revenue | Source |
|---|---|---|---|---|---|---|---|---|
| Superettan 2024 | €3.3m | 22% | 12% | 34% | 21% | 11% | 53% (~€2.2k/month a player) | SvFF Superettan analysis 2024 |
| OBOS-ligaen 2024 | €3.7m | 23% | 9% | 30% | 38% | outside revenue | 51% | Toppfotballbarometeret 2025 |
| Poland I liga 24/25 | €4.2m | 17% | 15% | 60% (incl. city grants) | — | 8% | 70% | Grant Thornton |
| 3. Liga 23/24 | €16.2m | 12% | 19% | 36% | 33% | — | 34% (players/coaches) | DFB Saisonreport |
| Serie C 22/23 | €3.6m | — | — | — | owners cover ~€2m loss a year | small | ~90% | calcioefinanza |
| Championship 23/24 | €46m | — | — | — | — | — | 93% | Deloitte |

Top divisions: TV is 6% (Switzerland), 9% (Türkiye), ~11% (Sweden), ~17% (Belgium) and ~31%
(Portugal) of revenue. Norway, Sweden, the Netherlands, Portugal and Serbia lose money before player
sales and break even after them. Owners or benefactors cover the losses in Belgium, Switzerland and
Austria, owners and towns in Poland. Türkiye runs on debt (negative equity of €0.77bn).
