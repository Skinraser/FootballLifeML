# Transfer Centre

Status: 2026-11-26. Code: `FootballLifeModing.Engine/CareerGame.TransferCentre.cs`,
`FootballLifeModing.Ui/career/app/pages/transfer-centre.ts`. Endpoint: `GET /api/career/transfer-centre`.
Tests: `FootballLifeModing.Tests/TransferCentreTests.cs`. Mockup: `docs/mockups/transfers-centre.html`.

Every move in the world in one window, on one screen. It is the first page of the **Transfers**
section (Transfer Centre · Transfers · Scouting), and the only one of the three that is there
between jobs: it is about the world, not your club.

## What is on it

| | |
|---|---|
| **Header** | Whether a window is open and how many days it has left, and the window you are looking at. |
| **Totals strip** | Spent, deals done (with loans and free moves counted apart), the average fee and the biggest fee of the window. They follow the part of the world you pick. |
| **Headline deals** | The five biggest fees of that part of the world: one large card and four small ones, with the clubs' crests. Clicking one opens the player's card. |
| **Filters** | World or one confederation (each with its number of deals), then a country, then one of its leagues. Then the kind of move, the line he plays in (GK / DEF / MID / ATT), a search on player or club, and your own club. Each filter in use is a chip that removes it. |
| **Table** | Sortable on date, player, either club and fee; 25 deals a page. Your club's deals are marked. Clicking a row opens the player's card in the right-hand column. |
| **Side panels** | Spending by league, the clubs that spent or took in the most, and how the deals split between transfers, loans and free moves. |

The confederation, country and league are the **part of the world**: they decide the totals, the
headline deals, the side panels and the table. The kind of move, the line, the search and your club
only narrow the table, so the headline deals stay the window's biggest even when you are looking
for goalkeepers.

## What counts as a deal

| Kind | From | Shown when |
|---|---|---|
| **Transfer** | a `transfer` row with a fee | its date is in the window |
| **Free** | a `transfer` row without one; with no selling club for a free agent's signing | its date is in the window |
| **Loan** | a `loan` row | it started in the window and is still running |

A release (a `transfer` row with no buying club) is not a deal and is left out. A loan that has
ended is gone from `loan`, so it is no longer listed.

A deal is in a part of the world when **either** club is. A move from Egypt to Spain is in CAF,
in UEFA, in Egypt and in Spain. That is also how the money is counted: a part of the world's
spending is the fees of the deals it is in.

## Windows

The career has two windows a year (`SeasonCalendar.Window`), but players also sign as free agents
between them. So the screen splits the year in two and every move belongs to one half:

- **Summer YYYY**: 1 June to 31 December
- **January YYYY**: 1 January to 31 May

It opens on the current half if that has moves yet, otherwise on the latest half that has. Earlier
halves are chosen from the header.

## Tags on the headline deals

| Tag | When |
|---|---|
| **‹League› record** | The fee is the most any club of the buyer's league has paid in this career. |
| **Club record** | Otherwise, the most the buyer has paid in this career. |
| **UEFA → CAF** and so on | The two clubs are in different confederations. |
| **Wonderkid** | He is 21 or younger. |
| **Your club** | Your club bought or sold him. |

Records are counted from the start of the career, since the database holds no earlier fees.

## What you know about a player

A player's level reads as your scouts know it (`ReadLevel`): a number for a man you know, a range
such as "71–83" for one nobody has watched (docs/scouting.md). The screen would otherwise tell you
for nothing what a scout spends a fortnight finding out. For the same reason the table does not
sort on level.

The reading takes a look-up per player, so only the deals sent to the screen are read: the page of
the table, the headline deals and the window's record.

## Where the clubs are

A club's country is its nation and its confederation that nation's, as everywhere else. Its league
is the one it plays in now (`club.competition_id`), not the one it was in on the day of the deal:
a club promoted since then shows under its new league.

## Size

A window of the whole world is around ten thousand moves. The engine reads them all, filters,
sorts and totals them, and sends one page of rows; the screen never holds the window. On a full
world save that answer takes about half a second.
