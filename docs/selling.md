# Putting a player up for sale

Status: 2026-11-09. Code: `FootballLifeModing.Engine/CareerGame.Selling.cs`. Schema 36.
Screen: **Transfers → Selling**. Companion to the buying side in `CareerGame.Market.cs`.

## What this replaced

There was no way to say you did not want somebody. You could **release** him — give him away and
pay off the rest of his contract — or you could wait for a club to happen to bid, which it did
about once a month for one player in your whole squad, chosen at random. A manager with four
strikers and no right back had no move to make.

So: a transfer list. You name a price, and the clubs that want a player of his kind come to you
rather than the other way round.

## The price is the whole decision

```
ListForTransfer(playerId, asking)
```

Naming no price takes **what a club would ask for him** — `TransferRules.Answer`'s own number,
1.1× his value, or **1.5× if he is one of your three best**. That is the same rule every other
club in the world answers a bid with, so it is not a figure you have to guess at, and the screen
shows it beside whatever you have asked.

What happens then depends on where you pitched it:

| you ask | what comes |
|---|---|
| up to **1.3× his value** | a club offers **exactly your price** — there is no reason for it to offer more |
| 1.3× to **2.2×** | now and then a try-on at 0.85–1.05× his value, which you are free to refuse or counter |
| over 2.2× | nothing at all, and you are told so when you list him |

So pricing him at what he is worth moves him quickly; pricing him high means waiting, and pricing
him absurdly means he sits there on the wage bill, which is the thing listing him was meant to
solve. The screen marks a price well over the going rate as **steep**.

## Who comes, and how often

There is no roll (decided 2026-12-17, [world-market-plan.md](world-market-plan.md) item 2). On a
Monday of a window every listed player a club has a place for draws a bid: one of the clubs anywhere
in the world whose eleven puts him in their band, whose transfer budget covers the fee, and whose
squad has room for him as a starter or the cover behind one, biggest first. A club you turned down
does not come back for him in the same window. A bid out of the blue for a man you have not listed
comes the same way, from a club he would be a clear step up for (three levels better than the starter
he would replace) or that is short in his line. A bid can be answered on any day: out of a window the
sale is agreed and he moves when the next one opens. The bid lands in `transfer_offer` like every other, so accepting,
rejecting and haggling are unchanged, and the message says which league it came from.

## Coming off the list

A listed player comes off it when he is **sold**, when he **leaves for any other reason** — a
contract running out, a release — or when you **take him off** yourself. It is one call in
`Move` and one in `LeaveClub`, so there is no way for a sold player to stay listed.

## What is not modelled

Asking a club to take him rather than waiting to be asked, a deadline that forces the issue,
loaning a listed player out instead of selling him, telling a player he can leave (and what that
does to how he feels), and clubs that come back with an improved offer a week later unasked.
Several clubs for one man, his say in where he goes and leaking a bid are in
[negotiation.md](negotiation.md), "Several clubs for one of yours".
