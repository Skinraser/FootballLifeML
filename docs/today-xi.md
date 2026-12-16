# Today's XI

The XI and the bench for **your next match only**, picked on match day. The tactics sheet is never
touched. Design canvas "Squad and Tactics on a pad", screens 86–88.

## On screen

- **Match day.** The first row of *Before you send them out* is **Today's XI**. It reads "as your
  sheet" until something changes, then "N changes from your sheet" with the first changes named.
  The pitch and the bench box show today's side, and a man changed for today has a gold name.
  A on the row opens the popup.
- **The popup** (`shared/today-xi-dialog.ts`) is the Tactics pitch and pick list:
  - The D-pad walks the eleven places and the twelve bench places. A on a place lists the men for
    it, best there first, with the man there now set beside him; A puts him in.
  - A man taken out of the XI for someone from outside the eighteen goes to a free bench place.
  - Every pick is saved as it is made. **Y** puts the sheet back for this match, **X** closes, and
    **B** steps back from a list, then closes.
- Formation, instructions and the plan are the sheet's and can't be changed here. When nothing is
  being picked, the side panel shows today's captain and takers.
- Once a match watched here has kicked off, the popup refuses changes: they are made from the
  touchline.

## Rules

- Only your side's next unplayed match can have a pick. One pick is kept per side (club, country),
  in `career_match_lineup`, with its fixture.
- The pick plays only while that fixture is unplayed and dated today:
  - `SavedLineup`, `NationSavedLineup` and `SavedBench` read it instead of the sheet then.
  - So watching it here, the FL26 export, a simulated score and an entered score all get the same
    side.
  - After the match, or if it moves to another day, the pick is no longer read.
- Tactics, saving the sheet and the squad list's XI markers always read the sheet (`OnSheet`).
- A pick that comes out the same as the sheet (same XI by place, same bench) is deleted.
- A man in the pick who is injured, banned, sold or loaned out before kick-off is replaced with the
  best player left, as the sheet's man would be.
- Captain and takers stay the sheet's. A chosen man left out today is covered by the best on the
  pitch, as after a substitution, and the choice stands for the next match.

## API

- `GET /api/career/fixtures/{id}/xi`: `TodayXiView`, which holds:
  - `side`: today's `TacticsView`.
  - `sheetXi` and `sheetBench`: the sheet's, to tell the changes by.
  - `picked`: whether a pick is kept for this match.
  - `started`: whether a match watched here has kicked off.
- `PUT /api/career/fixtures/{id}/xi` `{ players, bench }`: the eleven by place (null = best left)
  and the twelve in order.
- `DELETE /api/career/fixtures/{id}/xi`: back to the sheet.

Tests: `TodayXiTests`.
