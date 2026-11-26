# Transfer Centre

Status: 2026-11-26. Code: `FootballLifeModing.Engine/CareerGame.TransferCentre.cs`,
`FootballLifeModing.Ui/career/app/pages/transfer-centre.ts`, `FootballLifeModing.Ui/career/app/shared/transfer-detail.ts`.
Endpoints: `GET /api/career/transfer-centre`, `/transfer-centre/leagues`, `/transfer-centre/clubs`,
`/transfer-centre/leagues/{id}`, `/transfer-centre/clubs/{id}`.
Tests: `FootballLifeModing.Tests/TransferCentreTests.cs`. Mockup: `docs/mockups/transfers-centre.html`.

Every move in the world in one window, on one screen. It is the first page of the **Transfers**
section (Transfer Centre · Transfers · Scouting), and the only one of the three that is there
between jobs: it is about the world, not your club.

## What is on it

Three pages, switched with the tabs under the totals (or LT / RT): **Deals**, **Leagues** and
**Clubs**. The header, the totals and the part of the world you picked stay the same on all three.

### Deals

| | |
|---|---|
| **Header** | Whether a window is open and how many days it has left, and the window you are looking at. |
| **Totals strip** | Spent, deals done (with loans and free moves counted apart), the average fee and the biggest fee of the window. They follow the part of the world you pick. |
| **Headline deals** | The five biggest fees of that part of the world: one large card and four small ones, with the clubs' crests. Clicking one opens the player's card. |
| **Filters** | World or one confederation (each with its number of deals), then a country, then one of its leagues. Then the kind of move, the line he plays in (GK / DEF / MID / ATT), a search on player or club, and your own club. Each filter in use is a chip that removes it. |
| **Table** | Sortable on date, player, either club and fee; 25 deals a page. Your club's deals are marked. Clicking a row opens the deal. |
| **Side panels** | Spending by league and the clubs that spent or took in the most (each opens its league or club, and **See all** opens its page), and how the deals split between transfers, loans and free moves. |

### Leagues

Every league of the part of the world with its clubs' business: spent, received, net, players in
and out, and its biggest buy. Sorted on any column; there are only a few hundred, so the screen
sorts them itself.

### Clubs

Every club of the part of the world, the biggest spender first, with the same columns. There are
thousands, so the engine sorts and pages them, 25 a page, and a search finds a club by name.
Sorting on net starts at the biggest spenders.

## Popups

A deal, a league or a club opens in one popup, and anything in it opens in the same popup, with
**Back** to return:

| | |
|---|---|
| **A deal** | The fee, the date, the kind of move and its tags, both clubs (each opens), and the player's card with its actions: make an offer, shortlist, scout. |
| **A league** | Its totals, its ten biggest buys and ten biggest sales (each opens), and every club of it with its totals (each opens). |
| **A club** | Its totals, its league (opens), and every player in and out (each opens). A club that did nothing in the window still opens, empty. |

Net is what a club or league took in less what it paid: below zero is money spent.

The confederation, country and league are the **part of the world**: they decide the totals, the
headline deals, the side panels and the table. The kind of move, the line, the search and your club
only narrow the table, so the headline deals stay the window's biggest even when you are looking
for goalkeepers.

## The Transfers page

Because the Transfer Centre has every deal, yours included ("My club"), the Transfers page lost its
**History** tab. Its **Search** no longer opens on the world's best 300 players either: it lists
nobody until you type a name or set a filter (the Search button still lists everyone if pressed).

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
