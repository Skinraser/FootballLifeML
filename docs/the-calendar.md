# The calendar, and what stops it

Continue runs the world forward until something of yours happens. Most of that is matches: your
own, and your country's. The rest is news — and news is the part a career gets wrong by running
straight past it, so that a month goes by and a player you meant to keep has left on a free.

Nothing here is a list of special days. **Every message says for itself what it is worth**, and
the day loop reads that and nothing else.

## The three levels

`CareerGame.Importance`, stored on `message.importance`:

| Level | What it means |
|---|---|
| `normal` | The inbox, and no more. The calendar goes straight past it. |
| `stop` | Big enough that the career stops on the day it happened and the line says what it was. |
| `alert` | A warning there is no missing: it stops the career **and** the screen puts it in front of you. |

A message is given its level where it is sent — `Send(..., importance: Importance.Alert)` — so a
new event joins in by being sent that way. There is nothing else to change.

## How the day loop reads it

`CareerGame.Days` notes the last message written before each day (`LastMessage`), plays the day
out, and then asks what that day raised (`RaisedSince`). Anything above `normal` and the career
stops there, with the day's subjects as its line and the warnings among them in
`ContinueResult.Alerts`. This replaced three hand-written checks — a job offer, the window
opening, a contract running out — that each had to be remembered separately.

`SimulateTo` is the same calendar, so a run to a date stops on all of this too.

## What is an alert

The things you would be angry to have missed: something that lapses if you do not answer it, or
bad news about your job or your squad.

- A club wants to talk to you, or has offered you the job — both expire.
- Your club or your country has sacked you.
- The board is losing patience.
- A contract of yours is running out (every week of its last month).
- A club has bid for one of your players.
- One of your players was hurt in training, or on international duty — while the world played on
  and you were not watching.

## What merely stops

Big, but nothing is lost by reading it a moment later: a transfer window opening or closing, your
club going up or down, your players called up, a club you applied to appointing somebody else or
turning you down, an offer of yours withdrawn, players retiring out of your squad or leaving on a
free, loans ending, the season's awards.

## What stays in the inbox

Everything else: match reports, the month's finances, the development report, prize money, the
world's transfers and its promotions and relegations, player of the month, staff coming and
going, and your own doing — the players you signed, released or renewed.

## Showing a warning

Warnings are raised wherever they happen — a day the world played through, your own match, a
window — so rather than threading them through every answer, the screen asks for them after
anything that moves time on:

- `GET /api/career/alerts` — every `alert` message not yet seen.
- `POST /api/career/alerts/seen` — the ids the screen has shown.

`CareerState.changed()` (the career UI) asks after every change and opens `AlertsDialog` with
whatever came back, once; closing it marks them seen, which is the same flag as the inbox's read.
A warning that points somewhere — a bid, a job, a player — can be acted on from the dialog, by
the same rule the inbox follows (`core/message-link.ts`).

Because the flag is `read`, a warning you have seen in the dialog is no longer unread in the
inbox. It is still there to read again.
