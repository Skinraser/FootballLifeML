# Career UI — Touchline

The career mode's look, as built. It comes from the design canvas **"Career Mode Screens"** —
twenty screen artboards plus the sidebar, top bar and save bar drawn on their own. Every value
here is read from that source or from the code, not approximated from a picture of either.

The database editor keeps its own look. `src/styles.scss` is untouched; the career re-declares
the same token *names* in `career/career.scss`, so a screen written against `--panel`, `--line`
or `--muted` follows Touchline without being rewritten.

---

## Why

The career had grown the editor's clothes: dense panels, a gradient and a border and an inset
highlight on every box, headings the same size as the data under them, and fifteen flat links
sliding sideways across the top. It read as a tool. A career mode is not a tool — it is a season
you live in, and it should look like the sports product it sits beside.

Three things were wrong, and all three are fixed:

1. **Nothing had a loudest thing.** Every panel shouted equally, so the eye had nowhere to land.
2. **Labels outshouted data.** A card's title was 20px bold; the number it was about was 14px.
3. **Navigation was a strip, not a place.** Fifteen links in a row tells you nothing about where
   you are or what else exists.

---

## The three rules

1. **Barlow 900 italic uppercase** for anything that matters — every title, every number you
   read. Not Barlow Condensed: the canvas uses the wider family, and the difference is visible.
2. **Nothing is rounded.** Not one radius outside crests and status dots.
3. **One yellow**, always a fill with near-black on it, never text on navy. One yellow thing per
   screen: the action that moves the career on.

Plus one decision that is not a rule so much as a stance: **paper**. A letter from the board, a
transfer offer, the manager's diary and the press column are cream with dark ink. They are
things the world sent you, and they should not look like the chrome that renders them.

---

## Tokens

All on `html` in `career/career.scss`.

### The frame

| Token | Value | What it is |
|---|---|---|
| `--bar` | `#0a1230` | rail and save bar |
| `--bar-top` | `#0b1433` | top bar |
| `--bar-2` | `#0f1a3f` | a block inside the frame |
| `--bar-3` | `#070d24` | a field sunk into one |
| `--bar-line` | `#22305e` | the frame's hairline |

### The page

| Token | Value | What it is |
|---|---|---|
| `--bg` | `#0e1733` | the page |
| `--bg-band` / `--bg-band-2` | `#111c40` / `#101a3c` | the two leaning bands across it |
| `--panel` | `#121d47` | a card |
| `--panel-head` | `#1a1f4e` | a card's head strip, when it carries no rule |
| `--panel-2` / `--panel-3` | `#16214a` / `#1e2b5c` | a quiet button, and its hover |
| `--inset` | `#0b1433` | an input, a chip, a sunk field |
| `--line` / `--line-strong` | `#22305e` / `#2b3b70` | a card's border; a control's border |
| `--row-line` | `#1b275a` | a table's row rule |
| `--hover` | `#16214a` | a row under the pointer |
| `--text` / `--text-2` / `--muted` / `--faint` | `#ffffff` / `#dce3f5` / `#c5d0ea` / `#9fb0d6` | the four levels of type |

### The accent

| Token | Value |
|---|---|
| `--accent` | `#ffc92e` |
| `--accent-2` | `#ffd659` — hover |
| `--accent-lip` | `#d99a00` — the darker line along a yellow button's bottom edge |
| `--accent-ink` | `#1a1300` — text **on** the accent |
| `--link` / `--link-hover` | `#ffc92e` / `#ffe08a` |

### State

`--win #2fb35a`, `--draw #6b7aa6`, `--loss #e5304a`, `--warning #ff8a2a`, `--info #3b8bff`,
`--good #3dd56d`, `--purple #8b5cff`, `--cyan #2bc6e8`. The same colours are `--zone-1` to
`--zone-5` (what a place in a table leads to) and the six rules a card can carry.

`--spectrum` holds the stops for the ribbon down the rail and across the save bar, in the
canvas's own proportions: red, orange 25%, yellow 45%, green 62%, blue 80%, purple.

### Paper

`--paper #f3ebd8`, `--paper-ink #1b1b1b`, `--paper-2 #e4dac2`, `--paper-line #b9b09a`,
`--paper-muted #5d5540`, `--paper-red #c8102e`. A rule on paper is a 2px **dashed**
`--paper-line`, never a solid hairline.

### Shape and measure

`--radius: 0`, and it stays declared only because the editor's shared components read it.
`--rail-w: 240px`, `--topbar-h: 64px`, `--hints-h: 56px`.

---

## Type

Five faces, all bundled through `@fontsource` so the app still works offline. Nothing in
`career/` asks for Inter any more; it stays in the bundle because the career imports the
editor's `src/styles.scss`, which sets it as the document default before Touchline overrides it.

| Family | Where | Token |
|---|---|---|
| **Barlow** | everything in the app chrome | `--heading` |
| **Libre Baskerville** | paper prose | `--serif` |
| **Courier Prime** | anything typed or stamped on paper | `--typed` |
| **Kalam** | a signature or a diary hand (Caveat behind it) | `--hand` |
| **Oswald** | a newspaper masthead and headline | `--paper-head` |

| Role | Setting |
|---|---|
| Page title | Barlow 900 **italic**, 50px, uppercase, `.01em` |
| Card title | Barlow 900 italic, 15px, uppercase, `.04em` |
| A number that matters | Barlow 900 italic, 22px, tabular |
| Label | Barlow 700, 11px, uppercase, `.14em`, `--faint` |
| Column heading | Barlow 800 italic, 11px, `.12em`, **`--accent`**, over a 2px `--warning` rule |
| Button | Barlow 900 italic, 15px, uppercase, `.06em`, 44px tall |
| Body | Barlow 400–600, 13–15px |
| Paper body | Libre Baskerville, 14px/1.6 |

**The inversion.** A card is titled in a quiet label and holds big numbers, not the other way
round. The one exception is a card that is *about* a thing — a player's card — where the name is
the data and takes the display size.

---

## The frame

```
┌────────────┬──────────────────────────────────────────────┐
│            │  top bar  64px   date · next · budget | logo │
│   rail     ├──────────────────────────────────────────────┤
│   240px    │                                              │
│            │  the screen                                  │
│            │                                              │
│            ├──────────────────────────────────────────────┤
│            │  save bar 56px   pad hints       | Continue  │
└────────────┴──────────────────────────────────────────────┘
```

`app.ts` draws all three; `app.scss` lays them out as a CSS grid with named areas.

**The rail** lists all fourteen screens at once (`CAREER_RAIL` in `app.routes.ts`); the four
sub-screens — Tactics, Development, Fixtures, Country — are indented under the one they belong
to. The current screen is a white tab with a red tongue down its left edge and **a notch cut
from its right** (`clip-path`). The spectrum runs down the rail's right edge as a 3px
`border-image`, and again as a hairline across the top of the save bar. Below the list: a
**Career** card with the linked game folder, the save, a re-scan button and a link to the FL26
screen; then Saves and New career; then the wordmark.

Between jobs the rail drops the screens that belong to a club (`CLUB_SECTIONS`), because the
engine answers those with nothing anyway.

**The top bar** carries three facts that are true everywhere — the date, the next match, the
transfer budget — the wordmark in the middle, and the inbox bell with its unread count. The
facts come from the home view and reload whenever the career moves on.

**The save bar** says what the pad's buttons do on this screen and holds **Continue**, the
yellow primary.

**The start screens** (`/new`, `/saves`) have no rail and no bars: `app.ts` renders only the
content area, and each screen draws its own chrome.

### What the frame deliberately lacks

Two pieces of the canvas are absent, because the app has nothing behind them and a control that
does nothing is worse than its absence:

- the top bar's **search box** — there is no search;
- the save bar's **Revert / Save to career / Save & launch FL26** — the career autosaves and has
  no revert. Continue takes that slot instead, which is the real verb.

---

## A screen

Every screen opens with `fl-page-head`: an eyebrow, the name very large, one line saying what
the screen is for, and a coloured rule down the left of all three with the eyebrow tinted to
match (`tone` = `info`, `good`, `purple`, or the yellow default).

Under it, where it earns its place, a strip of figures:

| Class | Shape |
|---|---|
| `.tiles` | a wrapping grid of boxes, figure first and its name under, a coloured band down the left |
| `.tiles.kpi` | taller boxes with a real 3px rule across the top — Transfers' money row |
| `.tiles.inline` | label and figure on one line, a rule across the top — a row of counts above a list |
| `.tile-strip` | one joined bar, a cell per figure, a coloured rule on each top edge |

Then the screen's own layout: `.split` (a list and a detail), `.grid-2`, `.grid-3`, `.stack`, or
`.scroll-all` for a screen that scrolls as one piece.

### A card

```scss
.stage .panel {
  background: var(--panel);
  border: 1px solid var(--line);
  border-radius: 0;
  padding: 16px 18px;
}
```

No gradient, no inset highlight, no shadow; separation comes from the page behind it. Its head
is a strip of its own, pulled out to the card's edges, carrying a 4px rule down its left edge —
and **the head takes its colour from that rule**:

| Class | Rule | Head ground / line |
|---|---|---|
| `.rule-accent`, `.rule-warning` | yellow, orange | `#3a2a10` / `#6a4a16` |
| `.rule-good` | green | `#0f3320` / `#1f6a3f` |
| `.rule-info` | blue | `#102a4e` / `#1f4a80` |
| `.rule-loss` | red | `#3a1430` / `#5a2048` |
| `.rule-purple` | purple | `#241a4e` / `#3f2f7a` |

### Tables and lists

A column heading is yellow italic capitals over a 2px orange rule; rows are separated by
`--row-line` with no zebra and no vertical lines; numbers are tabular and right-aligned. Your
own row takes a green wash and a 4px green edge. `app-data-list` — the virtual-scrolling list
the editor shares — wears the same head, so a long list and a short table look alike.

### Buttons

Two, and only two. The yellow one is the action that moves the career on and carries a darker
lip along its bottom edge; the navy one is everything else. Both are 44px, square, and set in
the same italic capitals. Material's `filled` and `outlined` are restyled into them, so a screen
writes `matButton="filled"` and gets the right thing.

### Filters

One shared row, `.filter-bar`: a `.search` box, `.segments` of chips (the current one filled
yellow, or white in the `.plain` variant that names a list rather than filtering one), a spacer,
and whatever the screen sorts by.

### Paper

`.stage .paper` turns a block into a sheet: cream ground, dark ink, Libre Baskerville prose,
dashed rules, Courier Prime for a stamp, Kalam for a signature. Used on exactly four screens,
for content that was *sent* rather than rendered — the message you are reading in the Inbox, the
chairman's letter on Board & Club, the manager's diary, and the press column on Jobs.

---

## Dialogs and overlays

A dialog is the career stopping you, which is different from you opening something, so it says
so: a 3px yellow rule along its top edge and nothing else.

- `backdropClass: 'career-scrim'` stops the scrim at the save bar, so the line explaining the
  pad stays readable at the moment a pad user needs it.
- MDC caps a dialog surface at 560px and would silently undo a wider `width`, so
  `--mat-dialog-container-max-width: none` and `.mat-mdc-dialog-surface { max-width: none }`.

**Focus.** Any dialog whose first tabbable control is not the one A should press needs
`cdkFocusInitial` on the right one: `autoFocus: 'first-tabbable'` sends the CDK through
`focusInitialElement`, which looks for that marker *before* it looks for the first tabbable
control. The alerts dialog already has it.

---

## Pad and focus

The rail keeps the class `.sections`, because `pad.ts` focuses `.sections a.active` for the View
button. `CAREER_SECTIONS` is derived from `CAREER_RAIL`, so LB/RB walk the rail top to bottom and
the grouping costs no presses. In pad mode the focus ring is a 2px yellow outline with a 6px
soft halo — on navy the accent is the most findable colour across a room.

---

## Screen by screen

| Screen | What it holds |
|---|---|
| **Home** | A greeting hero with the manager's surname and a gradient rule under it, club/league/season, position–points–GD–form pills and pitch-line art; a six-cell strip (today, next match, window, budget, board, unread); the next match as a versus block; the table with the latest messages under it. |
| **Squad** | Seven tiles (size, value, wages, age, level, unavailable, contracts ending), a filter row (search, GK/DEF/MID/ATT, three views), the list with a line-coloured edge band and status badges, the player card beside it. |
| **Tactics** | Three columns: Starting XI (formation chips; a striped pitch with ringed rating discs, initials and an OVR badge; a ratings key), Substitutes grouped by line, My tactics (mentality segments, tick meters, build-up and counter boxes, shape). |
| **Development** | An automatic-training banner, a row of inline counts, a maroon player list, and a detail pane with his plan, who coaches him, and his 25 abilities in coloured groups with a bar each. |
| **Transfers** | Four KPI cards (budget big in yellow, wages with a bar, squad value, open bids), chip tabs with counts, a one-line filter bar, the results list, the player card. |
| **Calendar** | Page head, five-cell strip, a next-match band, then the month and the day pane. |
| **Fixtures** | Page head, a six-cell season strip, and on match day a three-step band — export to FL26, play it, enter the result — with big accent-ringed score boxes in step three. |
| **Match** | A full-bleed scoreboard (club colours either side, a LIVE chip, the score on a dark plate, scorers under each name), then four columns: timeline, stats with two-sided bars, your eleven with event badges and fitness bands, and substitutions as off/on columns. |
| **Competition** | One banner holding the badge, the name and four facts: for a league leader / best attack / best defence / goals per game; for a cup holders / clubs left / your path / next round. |
| **World** | Four continental hero cards with a leaning band cut across each; a confederation chip row counting countries, with a search beside it; then one card per country — its competitions and where each has got to, a strip of the country's own flag down the left edge, and "your club plays here" on the one that is yours. |
| **World competition** | A banner with the four league facts, then the table, results, schedule, bracket or group tables, depending on what kind of competition it is. |
| **Country** | A flag banner with top tier and how many divisions are settled, the league pyramid as stepped bars, then the division tables, all in one scroller. |
| **National team** | A flag banner with rank, squad size and window; the pool as position-grouped call-up cards you tick; recent results beside it. |
| **Inbox** | Folders with counts, urgent above ordinary, and the message you are reading **on paper** with a stamp, a dashed rule and a signature. |
| **Board & club** | Three objective tiles with a confidence meter and its scale; the chairman's letter on paper; the season's money as an in/out/net table. |
| **Manager** | A plate with your initials and a five-step reputation ladder; six record tiles; the **manager's diary** on paper, a dated entry per match. |
| **Jobs** | Three columns: the open jobs with a fit badge, the one you are reading with four tiles, and **In brief** — a newspaper column of rumours — on paper. |
| **FL26 link** | A linked/not-linked state banner, the two slot cards (Career Home / Career Away), the setup form, and the results as a last-export block plus an export history with result-in / failed badges. |
| **Saves** | The save you played last as a big two-part hero card, the rest as a grid of cards. |
| **New career** | A four-step bar across the top, then country / league / club cards with OVR and stars / the chosen club with the Start button. |

---

## Scrolling

Three rules, each learned from a screen that got it wrong:

- **One scroller per screen, and it should be the obvious one.** A thousand-pixel bracket in a
  320px panel gives a cramped window inside a window. On the bracket tab the screen grows to the
  bracket's height and the page scrolls (`fl-bracket [scrolls]="false"`); sideways scrolling
  stays inside the bracket, so the banner and tabs do not slide off with it.
- **Content that owns the scroll must not be squeezed.** Adding a block above a child that has
  `overflow: auto` makes the child *shrink*, not push — the Up & down tab's divisions once
  collapsed to a 57px sliver holding 1266px of content. Put both in one `.tab-body` scroller.
- **Give a grid a floor rather than letting it flatten.** A calendar day needs 64px; below that
  its match marker clips. `grid-auto-rows: minmax(64px, 1fr)` plus a `min-height` on the area,
  and the page scrolls when the window is too short.

A scrolling CSS grid also needs `grid-auto-rows: min-content`, or it stretches its rows against
an indefinite height and collapses them — that is why the World country cards once drew 24px
tall with their contents clipped.

---

## What is not built

Named here so nobody goes looking for it in the code:

- **The newspaper on Home** ("The Touchline Post"), the match debrief and the scout report —
  there is no such data.
- **Kit illustrations** on the next-match card, head-to-head records, press conferences.
- **The transfers scout card on paper** — Squad and Transfers share one player card, and it is
  navy on both. Two implementations of the same card was the worse trade.
- **A global search box** and the save bar's three buttons, for the reasons above.
- **Per-attribute training *progress*** on Development — which ability a month's training is
  moving, and how close it is to the next point. The abilities themselves are shown (the player
  card carries all 25 of FL26's own, `Schemas.Abilities`, grouped into technical, physical and
  defending, or goalkeeping and physical for a keeper); what the engine does not record is the
  part-way progress towards the next point.
- **Top scorers, next matchday and past champions** beside a league table, and **player ratings
  during a live match** — the API answers none of them for an arbitrary competition or a match
  in progress. The league page shows the four facts the table itself can prove instead.
- **A leader beside each competition** on the World cards ("MD10 · Bayern"). The world calendar
  answers with a competition's round but not who is top of it, so a card's right-hand column
  says the round alone.

### Where the implementation differs from the canvas on purpose

- World's country cards take their left strip from the **actual flag image** rather than three
  hand-picked colour bands: same effect, real data, and it works for all 130 countries in the
  save rather than the sixteen the artboard drew.
- Squad, Development and the lists use crests and initials from the badge store rather than the
  artboards' coloured circles.
