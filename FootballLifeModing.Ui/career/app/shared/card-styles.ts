/**
 * What every inbox card is drawn with: tiles, tracks, pills, faces and the rest. Shared by the two
 * card components (message-card.ts, more-cards.ts), each of which adds what only it draws.
 */
export const CARD_STYLES = `
    :host { display: flex; flex-direction: column; gap: 16px; }
    .h { font-family: var(--heading); font-weight: 700; }
    small { display: block; font-size: 12px; color: var(--faint); }
    .sm { font-size: 18px; }
    .huge { font-size: 44px; line-height: 1; }
    .big { font-size: 52px; line-height: 1; }
    .big span { color: var(--draw); margin: 0 8px; }
    .faint { color: var(--faint); }
    .grow { flex: 1; min-width: 0; }
    .r { text-align: right; }
    .mc-row { display: flex; align-items: center; gap: 12px; }
    .mc-row.end { align-items: flex-end; }
    .mc-row.base { align-items: baseline; gap: 10px; }
    .mc-row.between { justify-content: space-between; }
    .mc-row.small { gap: 8px; font-size: 11px; }
    .up { color: var(--win); font-size: 13px; }
    .down { color: var(--pink); font-size: 13px; }
    .caps { font-size: 11px; font-weight: 700; letter-spacing: .12em; text-transform: uppercase; color: var(--faint); }
    .caps.gold { color: var(--accent); text-align: center; }
    .caps.flat { color: var(--good); } .caps.bonus { color: var(--accent); } .caps.short { color: var(--info); }
    .panel-in { display: flex; flex-direction: column; gap: 8px; padding: 16px 18px; border-radius: 14px; background: var(--inset); border: 1px solid var(--line); }
    .list { display: flex; flex-direction: column; gap: 8px; }
    .grid2 { display: grid; grid-template-columns: repeat(auto-fit, minmax(260px, 1fr)); gap: 12px; }
    .grid3 { display: grid; grid-template-columns: repeat(auto-fit, minmax(130px, 1fr)); gap: 10px; }
    .mc-tiles { display: grid; gap: 12px; }
    .mc-tiles.three { grid-template-columns: repeat(auto-fit, minmax(150px, 1fr)); }
    .mc-tiles.two { grid-template-columns: repeat(auto-fit, minmax(230px, 1fr)); }
    .mc-tiles.split { grid-template-columns: repeat(auto-fit, minmax(260px, 1fr)); }
    .mc-tile { display: flex; flex-direction: column; gap: 2px; padding: 14px 16px; border-radius: 12px; background: var(--fill); border: 1px solid var(--line); }
    .mc-tile.mc-row { flex-direction: row; }
    .mc-tile > * { order: 0; }
    .mc-tile > b.h { font-size: 26px; line-height: 1.1; }
    .mc-tile > b.h small { display: inline; font: 500 13px var(--body-font); }
    .panel-in.mc-row { flex-direction: row; align-items: center; }
    .mc-tile.blue { background: var(--info-soft); border-color: rgba(90, 169, 255, .3); } .mc-tile.blue > small:first-child { color: #8cc4ff; }
    .mc-tile.good { background: var(--good-soft); border-color: rgba(61, 217, 193, .3); } .mc-tile.good > small:first-child { color: var(--good); }
    .mc-tile.bad { background: var(--danger-soft); border-color: rgba(255, 92, 108, .3); } .mc-tile.bad > small:first-child { color: var(--pink); }
    .mc-tile.gold { background: var(--accent-soft); border-color: var(--accent-line); } .mc-tile.gold small:first-child { color: var(--accent); }
    .mc-tile .base b.h { font-size: 26px; }
    .mc-tile.purple-line { background: var(--purple-soft); border-color: rgba(139, 124, 255, .3); }
    .mc-tile.offer > b.h { font-size: 22px; margin-top: 4px; }
    .warn { color: var(--pink); }
    .pill { display: inline-block; padding: 3px 9px; border-radius: 7px; font-size: 11px; font-weight: 700; letter-spacing: .04em; white-space: nowrap;
      background: var(--fill); color: var(--muted); }
    .pill.win { background: rgba(43, 182, 115, .16); color: #5fd49b; }
    .pill.draw { background: rgba(90, 100, 120, .3); color: var(--muted); }
    .pill.loss, .pill.bad { background: var(--danger-soft); color: var(--pink); }
    .pill.warn { background: var(--warning-soft); color: var(--warning); }
    .pill.info { background: var(--info-soft); color: #8cc4ff; }
    .pill.purple { background: var(--purple-soft); color: #b3a8ff; }
    .face { display: grid; place-items: center; width: 44px; height: 44px; border-radius: 50%; background: #1d2640; font-size: 15px; flex: none; }
    .big-face { width: 52px; height: 52px; font-size: 18px; }
    .small-face { width: 32px; height: 32px; font-size: 12px; }
    .level { text-align: center; } .level b { font-size: 30px; color: var(--accent); line-height: 1; }
    .person b.h { font-size: 22px; }
    .duel { display: grid; grid-template-columns: 1fr auto 1fr; align-items: center; gap: 14px; padding: 16px 18px; border-radius: 14px;
      background: var(--inset); border: 1px solid var(--line); }
    .watching > span { color: var(--muted); font-size: 14px; }
    .duel .arrow { color: var(--faint); }
    .side { display: flex; align-items: center; gap: 12px; min-width: 0; }
    .side.right { justify-content: flex-end; text-align: right; }
    .side.col { flex-direction: column; gap: 6px; text-align: center; }
    .side b.h { font-size: 19px; }
    .side > div { min-width: 0; }
    .side fl-crest { flex: none; }
    .crest-line { display: inline-flex; align-items: center; gap: 8px; min-width: 0; }
    .crest-line.right { justify-content: flex-end; }
    .meter-head { display: flex; justify-content: space-between; gap: 8px; font-size: 12px; color: var(--faint); }
    .meter-head b { color: var(--text); }
    .track { position: relative; height: 8px; border-radius: 4px; background: var(--fill); overflow: hidden; }
    .track.thin { height: 6px; margin-top: 6px; }
    .track.rtl { direction: rtl; }
    .track i { display: block; height: 100%; border-radius: 4px; }
    .meter .track { margin-top: 8px; overflow: visible; }
    .meter .track em { position: absolute; right: 0; top: -4px; width: 2px; height: 16px; background: var(--text); }
    .mc-note { display: flex; gap: 12px; padding: 12px 16px; border-radius: 12px; background: var(--info-soft); font-size: 13px; color: var(--muted); }
    .mc-note.bad { background: var(--danger-soft); }
    /* what a match meant beyond its score (docs/history.md): one line each, a dot for good or bad */
    .history { display: flex; flex-wrap: wrap; gap: 6px; margin: 2px 0 4px; }
    .history span { display: inline-flex; align-items: center; gap: 8px; padding: 5px 11px 5px 9px; border-radius: 999px; font-size: 12.5px;
      background: var(--accent-soft); border: 1px solid var(--accent-line); color: var(--text-2); }
    .history span i { width: 7px; height: 7px; border-radius: 50%; background: var(--good); flex: none; }
    .history span.bad i { background: var(--loss); }
    .history.big { flex-direction: column; align-items: flex-start; gap: 8px; }
    .history.big span { font-size: 14px; padding: 8px 14px 8px 12px; }
    .mc-note b { color: var(--text); }
    .board { padding: 18px 20px; border-radius: 14px; background: var(--inset); border: 1px solid var(--line); }
    .mc-score { display: grid; grid-template-columns: 1fr auto 1fr; align-items: center; gap: 16px; }
    .result { display: flex; flex-direction: column; align-items: center; gap: 6px; }
    .goals { display: grid; grid-template-columns: 1fr 1fr; gap: 16px; margin-top: 14px; padding-top: 12px; border-top: 1px solid var(--row-line); font-size: 13px; color: var(--muted); }
    .goals > div { display: flex; flex-direction: column; gap: 5px; }
    .goals .right { text-align: right; }
    .goals b { color: var(--text); margin: 0 6px; }
    .goals em { font-style: normal; color: var(--faint); }
    .stats { display: flex; flex-direction: column; gap: 9px; }
    .stat { display: grid; grid-template-columns: 48px minmax(0, 1fr) 120px minmax(0, 1fr) 48px; gap: 10px; align-items: center; font-size: 13px; }
    .stat span { text-align: center; color: var(--faint); }
    .stat .track { height: 6px; }
    .rating { padding: 4px 10px; border-radius: 8px; background: var(--win); color: #06140c; font-size: 20px; }
    .trend { width: 100%; height: 130px; margin-top: 8px; }
    .letters { display: flex; justify-content: space-around; font-size: 11px; color: var(--faint); }
    .letters .W { color: var(--win); } .letters .L { color: var(--pink); }
    .bars { display: flex; align-items: flex-end; justify-content: space-around; gap: 8px; height: 130px; margin-top: 8px; }
    .bar-col { flex: 1; height: 100%; display: flex; flex-direction: column; align-items: center; justify-content: flex-end; gap: 5px; }
    .bar-col i { display: block; width: 100%; max-width: 44px; min-height: 3px; border-radius: 8px 8px 3px 3px; background: rgba(139, 124, 255, .35); }
    .bar-col i.now { background: var(--purple); }
    .flow { display: grid; grid-template-columns: 70px minmax(0, 1fr) 90px; gap: 10px 12px; align-items: center; margin-top: 6px; font-size: 13px; color: var(--muted); }
    .flow .track { height: 12px; border-radius: 6px; }
    .flow b { text-align: right; color: var(--text); }
    .net { padding-top: 10px; border-top: 1px solid var(--row-line); font-size: 13px; color: var(--muted); }
    .net b { font-size: 18px; }
    .steps { display: grid; grid-template-columns: 1fr 1fr; position: relative; margin-top: 10px; }
    .steps::before { content: ''; position: absolute; left: 25%; right: 25%; top: 6px; height: 2px; background: linear-gradient(90deg, var(--info), var(--danger)); }
    .steps > div { position: relative; display: flex; flex-direction: column; align-items: center; gap: 4px; text-align: center; font-size: 12px; color: var(--faint); }
    .steps i { width: 14px; height: 14px; border-radius: 50%; border: 3px solid var(--panel); }
    .steps b { color: var(--text); }
    .legend { display: flex; justify-content: flex-end; gap: 14px; font-size: 11px; color: var(--faint); }
    .legend span { display: inline-flex; align-items: center; gap: 6px; }
    .legend .now { width: 4px; height: 12px; border-radius: 2px; background: var(--text); }
    .legend .pot { width: 16px; height: 8px; border-radius: 4px; background: rgba(61, 217, 193, .55); }
    .boy { display: grid; grid-template-columns: 48px minmax(0, 180px) 28px minmax(0, 1fr) 70px; gap: 12px; align-items: center;
      padding: 11px 14px; border-radius: 12px; background: var(--fill); border: 1px solid var(--row-line); }
    .pos { display: grid; place-items: center; height: 26px; border-radius: 7px; background: var(--accent-soft); color: var(--accent); font-size: 13px; }
    .scale { position: relative; height: 10px; border-radius: 5px; background: var(--fill); }
    .scale .pot { position: absolute; top: 0; height: 100%; border-radius: 5px; background: rgba(61, 217, 193, .55); }
    .scale .now { position: absolute; top: -3px; width: 4px; height: 16px; margin-left: -2px; border-radius: 2px; background: var(--text); }
    .ticket { display: flex; flex-direction: column; gap: 16px; padding: 22px; border-radius: 16px; background: var(--inset); border: 1px solid var(--accent-line); }
    .dashes { display: flex; justify-content: center; flex-wrap: wrap; gap: 24px; padding-top: 14px; border-top: 1px dashed var(--line-strong); font-size: 13px; color: var(--muted); }
    .dashes b { color: var(--text); }
    .result-card { gap: 10px; }
    .mini { display: grid; grid-template-columns: minmax(0, 1fr) auto minmax(0, 1fr); gap: 10px; align-items: center; }
    .mini .n { font-size: 22px; padding: 0 10px; border-radius: 8px; background: var(--fill); }
    .haul { display: flex; align-items: center; gap: 10px; padding: 8px 10px; border-radius: 10px; background: var(--accent-soft); font-size: 13px; }
    .dots { color: var(--accent); letter-spacing: 2px; }
    .line { margin: 0; font-size: 13px; line-height: 1.45; color: var(--muted); }
    .deal { flex-direction: row; align-items: center; }
    .route { display: flex; align-items: center; flex-wrap: wrap; gap: 8px; margin-top: 6px; font-size: 13px; color: var(--muted); }
    .route b { color: var(--text); }
    .fee { font-size: 22px; padding: 4px 12px; border-radius: 10px; background: var(--info-soft); color: #8cc4ff; }
    .gold-line { border-color: var(--accent-line); }
    .text { margin: 0; white-space: pre-wrap; font-size: 14px; line-height: 1.6; color: #c9d0dc; max-width: 860px; }
    .mc-actions { display: flex; flex-wrap: wrap; justify-content: flex-end; gap: 10px; }
    .mc-actions .danger { color: var(--pink); }
`;
