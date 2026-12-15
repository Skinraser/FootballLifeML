import { Component, computed, inject, input, signal } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { Crest } from '@ui/shared/crest';
import { ClubRecords, HonourEntry, HonourRow, TrophiesView, TrophyView } from '../core/models';
import { CareerPage } from '../shared/career-page';
import { padFocus, sectionStep } from '../shared/pad-list';
import { PageHead } from '../shared/page-head';
import { openCareerDialog } from '../shared/dialogs';
import { SeasonDetailData, SeasonDetailDialog } from '../shared/season-detail-dialog';
import { ReviewSeason, SeasonReviewData, SeasonReviewDialog } from '../shared/season-review-dialog';

/** The four kinds of competition, as the screen heads them, in the order it shows them. */
const KINDS: { kind: HonourRow['kind']; title: string; colour: string }[] = [
  { kind: 'league', title: 'League', colour: '#F5B83D' },
  { kind: 'cup', title: 'Domestic cups', colour: '#3DD9C1' },
  { kind: 'continental', title: 'Continental', colour: '#5AA9FF' },
  { kind: 'international', title: 'International', colour: '#8B7CFF' },
];

/** The confederations in the order the cabinet shows them; FIFA's own last, anything unplaced after. */
const CONFEDERATIONS = ['UEFA', 'CONMEBOL', 'CONCACAF', 'CAF', 'AFC', 'FIFA'];

/** Whether the shelves show every trophy there is, or only the ones won: remembered between visits. */
const SHOW_ALL_KEY = 'fl26.trophies.showAll';

/** A result as a grid cell says it, and how good it was: won, final, deep run, the rest. */
function cell(e: HonourEntry): { code: string; tier: 'won' | 'final' | 'deep' | 'mid' | 'low' } {
  const r = e.result.toLowerCase();
  if (e.won) return { code: '★', tier: 'won' };
  if (r.startsWith('runners-up')) return { code: 'F', tier: 'final' };
  const place = /^(\d+)(st|nd|rd|th)/.exec(r);
  if (place) {
    const p = +place[1];
    return { code: place[1] + place[2], tier: p === 2 ? 'final' : p <= 4 ? 'deep' : p <= 8 ? 'mid' : 'low' };
  }
  // "first qualifying round" reads as Q1, "second round" as R2
  const words: Record<string, string> = { first: '1', second: '2', third: '3', fourth: '4', fifth: '5', sixth: '6' };
  const stage = r.replace(/^in the /, '').replace(/\b(first|second|third|fourth|fifth|sixth)\b/g, w => words[w]);
  if (stage.includes('final') && stage.includes('semi')) return { code: 'SF', tier: 'deep' };
  if (stage.includes('quarter')) return { code: 'QF', tier: 'deep' };
  if (stage.includes('final')) return { code: 'F', tier: 'final' };
  const of = /round of (\d+)/.exec(stage);
  if (of) return { code: 'R' + of[1], tier: 'mid' };
  if (stage.includes('group') || stage.includes('league phase') || stage.includes('league stage')) return { code: 'GS', tier: 'mid' };
  if (stage.includes('play-off') || stage.includes('playoff')) return { code: 'PO', tier: 'low' };
  const n = /(\d+)/.exec(stage);
  if (stage.includes('qualif')) return { code: 'Q' + (n ? n[1] : ''), tier: 'low' };
  if (stage.includes('round')) return { code: 'R' + (n ? n[1] : ''), tier: 'low' };
  return { code: stage.split(/\s+/).map(w => w[0]).join('').toUpperCase().slice(0, 3), tier: 'low' };
}

/** The year a season label starts in: "2026/27" and "2026" are both 2026. */
const yearOf = (season: string) => parseInt(season.slice(0, 4), 10);

/**
 * The manager's honours (CareerGame.Trophies), laid out for a long career: the cabinet keeps one
 * trophy per competition with how many times it was won and the years, and every competition is
 * one row of a season-by-season grid, so twenty seasons of five competitions still read at a
 * glance. Only what happened inside his own spells counts.
 */
@Component({
  selector: 'fl-trophies',
  imports: [Crest, PageHead],
  template: `
    @if (t(); as t) {
      <div class="screen trophies">
        <fl-page-head eyebrow="Manager" heading="Trophies"
                      [text]="t.trophies.length ? t.trophies.length + (t.trophies.length === 1 ? ' trophy' : ' trophies') + ' in ' + years().length + (years().length === 1 ? ' season' : ' seasons') + '.' : 'Your best in every competition you have been in. The shelf is waiting.'">
        </fl-page-head>

        <div class="scroll-all">
          <!-- the totals, one figure each -->
          <div class="totals">
            <div class="total all"><b>{{ t.trophies.length }}</b><small>Trophies</small></div>
            @for (k of counts(); track k.title) {
              <div class="total" [style.--c]="k.colour"><b>{{ k.won }}</b><small>{{ k.title }}</small></div>
            }
            <div class="total"><b>{{ finals() }}</b><small>Runners-up</small></div>
            <div class="total"><b>{{ years().length }}</b><small>Seasons</small></div>
          </div>

          <!-- the club's records since the career began (docs/history.md); ◀ ▶ the clubs you have managed -->
          @if (records(); as rc) {
            <section class="panel recs" tabindex="0" data-read (keydown)="recordsKey($event)">
              <div class="rec-head">
                <span class="label strong">Club records</span>
                <span class="faint">{{ rc.club }} · since the career began, {{ since(rc.since) }} · {{ rc.matches }} matches</span>
                @if (clubs().length > 1) {
                  <span class="club-tabs">@for (c of clubs(); track c.id) {
                    <button type="button" tabindex="-1" [class.on]="c.id === rc.clubId" (click)="showRecords(c.id)"><fl-crest kind="clubs" [id]="c.id" [name]="c.name" style="--crest-size: 14px" />{{ c.name }}</button>
                  }</span>
                }
              </div>
              <div class="rec-grid">
                @for (r of rc.records; track r.key) {
                  <div class="rec" [class.live]="r.live" [class.bad]="r.key === 'defeat'">
                    <small>{{ r.title }}</small>
                    <b>{{ recordFigure(r.key, r.value) }}</b>
                    <span>{{ recordLine(r) }}</span>
                    @if (r.live) { <em>Still going</em> }
                  </div>
                } @empty { <p class="muted">Nothing played yet to set a record.</p> }
              </div>
            </section>
          }

          <!-- the cabinet, confederation by confederation and country by country: what you have won,
               and, with the tick, every trophy there is still to win -->
          <section class="panel" tabindex="0" data-read>
            <div class="cab-head">
              <span class="label">Trophy cabinet</span>
              <label class="tick"><input type="checkbox" tabindex="-1" [checked]="showAll()" (change)="setShowAll($any($event.target).checked)" />
                Show trophies not yet won (Y)</label>
            </div>
            @for (g of shelves(); track g.confederation) {
              <details class="conf" open>
                <summary><b>{{ g.confederation }}</b><span class="tally">{{ g.won }} won{{ showAll() ? ' of ' + g.total : '' }}</span></summary>
                @for (c of g.countries; track c.country) {
                  <div class="country">
                    <span class="where">{{ c.country }}@if (showAll()) { <small>{{ c.won }}/{{ c.items.length }}</small> }</span>
                    <div class="shelf">
                      @for (t of c.items; track t.competition) {
                        <div class="cup" [class.ghost]="!t.wins.length" [style.--c]="colour(t.kind)"
                             [title]="t.wins.length ? t.competition + ': ' + yearsOf(t.wins) : t.competition + ': not won yet'">
                          <svg viewBox="0 0 34 40" aria-hidden="true">
                            @if (t.wins.length) {
                              <path d="M8 3h18v9c0 6-4 11-9 11S8 18 8 12z" fill="var(--c)" />
                              <path d="M8 6H3c0 6 3 9 6 9M26 6h5c0 6-3 9-6 9" stroke="var(--c)" stroke-width="2.5" fill="none" />
                              <rect x="14" y="23" width="6" height="8" fill="var(--c)" /><rect x="9" y="31" width="16" height="5" rx="1.5" fill="var(--c)" />
                            } @else {
                              <path d="M8 3h18v9c0 6-4 11-9 11S8 18 8 12zM14 23h6v8h-6zM9 31h16v5H9z" fill="none" stroke="currentColor" stroke-width="1.6" stroke-dasharray="3 3" />
                            }
                          </svg>
                          <span class="nm">{{ t.competition }}</span>
                          @if (t.wins.length > 1) { <span class="times">×{{ t.wins.length }}</span> }
                          @if (t.wins.length) {
                            <span class="yrs">@for (w of t.wins; track $index) {<span class="year"><fl-crest kind="clubs" [id]="w.clubId" [name]="w.club" style="--crest-size: 12px" />{{ w.season }}</span>}</span>
                          }
                        </div>
                      }
                    </div>
                  </div>
                }
              </details>
            } @empty {
              <div class="empty">
                <svg viewBox="0 0 34 40" aria-hidden="true"><path d="M8 3h18v9c0 6-4 11-9 11S8 18 8 12zM14 23h6v8h-6zM9 31h16v5H9z" fill="none" stroke="#3A4458" stroke-width="1.6" stroke-dasharray="3 3" /></svg>
                <div><b>Nothing on the shelf yet</b>
                  <p class="muted">@if (closest(); as c) { Closest so far: <b>{{ c.best }}</b> in the {{ c.competition }}. } @else { Your first season decides what goes here. }
                    Tick <b>Show trophies not yet won</b> to see everything there is to win.</p></div>
              </div>
            }
          </section>

          <!-- every competition, season by season -->
          @if (rows().length) {
            <section class="panel grid-panel">
              <div class="grid-head">
                <span class="label">Season by season</span>
                <span class="key">
                  <span><i class="k won">★</i>Won</span><span><i class="k final">F</i>Final / 2nd</span>
                  <span><i class="k deep">SF</i>Deep run / top 4</span><span><i class="k mid">QF</i>Middle</span><span><i class="k low">R1</i>Early</span>
                </span>
              </div>
              <div class="grid-scroll">
                <table class="grid" [style.--cols]="columns().length">
                  <thead>
                    <tr>
                      <th class="comp"></th>
                      <th class="best-h">Best</th>
                      @for (col of columns(); track col.key) { <th class="yr" [class.span]="col.label.includes('/')">{{ shortSeason(col.label) }}</th> }
                    </tr>
                    <tr class="clubs">
                      <th class="comp"><small>Club</small></th><th></th>
                      @for (col of columns(); track col.key) {
                        <th><span class="club-dot" [class.change]="col.change" [title]="col.label + ' · ' + col.club"><fl-crest kind="clubs" [id]="col.clubId" [name]="col.club" style="--crest-size: 18px" /></span></th>
                      }
                    </tr>
                  </thead>
                  @for (g of groups(); track g.key) {
                    <tbody>
                      <tr class="kind"><th [attr.colspan]="columns().length + 2"><i [style.background]="g.colour"></i><span class="conf-name">{{ g.confederation }}</span>{{ g.area }}</th></tr>
                      @for (r of g.rows; track r.competition) {
                        <tr>
                          <th class="comp"><b class="link" (click)="open(r, r.seasons[0])">{{ r.competition }}</b><small>{{ r.entered }} season{{ r.entered === 1 ? '' : 's' }}{{ r.titles ? ' · ' + r.titles + ' won' : '' }}</small></th>
                          <td class="best" [class.won]="r.won">{{ r.best }}@if (r.titles > 1) { <em>×{{ r.titles }}</em> }</td>
                          @for (col of columns(); track col.key) {
                            <td>
                              @if (at(r, col); as e) {
                                <button type="button" class="c" [class]="'c ' + e.tier" [class.live]="e.entry.live" (click)="open(r, e.entry)"
                                      [title]="e.entry.season + ' · ' + e.entry.result + ' · ' + e.entry.club + (e.entry.note ? ' · ' + e.entry.note : '') + ' — open the season'">
                                  {{ e.code }}@if (e.entry.note) { <i [class.up]="e.entry.note === 'Promoted'">{{ e.entry.note === 'Promoted' ? '▲' : '▼' }}</i> }
                                </button>
                              }
                            </td>
                          }
                        </tr>
                      }
                    </tbody>
                  }
                </table>
              </div>
            </section>
          } @else {
            <section class="panel"><p class="muted">No competition finished under you yet. Each one you take a side into is written here as you play it.</p></section>
          }
        </div>
      </div>
    }
  `,
  styles: `
    .trophies .scroll-all { display: flex; flex-direction: column; gap: 18px; }

    .totals { display: grid; grid-template-columns: repeat(auto-fit, minmax(130px, 1fr)); gap: 12px; }
    .total { --c: var(--muted); padding: 14px 16px; border-radius: 14px; background: var(--panel); border: 1px solid var(--line);
      border-top: 3px solid var(--c); }
    .total b { display: block; font: 700 32px/1 var(--heading); color: var(--c); }
    .total small { display: block; margin-top: 6px; font-size: 12px; color: var(--faint); }
    .total.all { --c: var(--accent); background: linear-gradient(180deg, rgba(245, 184, 61, .12), transparent), var(--panel); }

    .recs .rec-head { display: flex; align-items: center; gap: 12px; margin-bottom: 12px; flex-wrap: wrap; }
    .recs .label.strong { color: var(--text); }
    .recs .faint { font-size: 12px; color: var(--faint); }
    .club-tabs { margin-left: auto; display: flex; gap: 4px; padding: 3px; border-radius: 10px; background: rgba(255, 255, 255, .04); }
    .club-tabs button { display: flex; align-items: center; gap: 6px; font: 600 11px var(--body-font); padding: 6px 12px; border: 0; border-radius: 8px;
      background: transparent; color: var(--muted); cursor: pointer; }
    .club-tabs button.on { background: rgba(255, 255, 255, .1); color: var(--text); }
    .rec-grid { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 10px; }
    .rec { display: flex; flex-direction: column; gap: 4px; min-height: 88px; padding: 12px 14px; border-radius: 12px;
      background: rgba(255, 255, 255, .03); border: 1px solid var(--line); }
    .rec small { font: 600 10px var(--body-font); letter-spacing: .14em; text-transform: uppercase; color: var(--faint); }
    .rec b { font: 700 26px/1.05 var(--heading); }
    .rec span { font-size: 12px; color: var(--muted); }
    .rec.live { border-color: var(--accent-line); background: var(--accent-soft); }
    .rec.live em { font: 700 10px var(--body-font); font-style: normal; color: var(--accent); letter-spacing: .12em; text-transform: uppercase; }
    .rec.bad b { color: #FF8C97; }
    .cab-head { display: flex; justify-content: space-between; align-items: center; gap: 12px; flex-wrap: wrap; }
    .tick { display: inline-flex; align-items: center; gap: 8px; font-size: 13px; color: var(--muted); cursor: pointer; }
    .tick input { accent-color: var(--accent); width: 16px; height: 16px; }
    .conf { margin-top: 14px; border-top: 1px solid var(--line); padding-top: 10px; }
    .conf summary { cursor: pointer; display: flex; align-items: baseline; gap: 12px; font: 700 15px var(--heading); list-style: none; }
    .conf summary::-webkit-details-marker { display: none; }
    .conf summary::before { content: '▸'; color: var(--faint); font-size: 12px; }
    .conf[open] summary::before { content: '▾'; }
    .tally { font: 500 12px var(--body-font, inherit); color: var(--faint); }
    .country { display: grid; grid-template-columns: 170px minmax(0, 1fr); gap: 12px; align-items: start; padding: 8px 0; }
    .country + .country { border-top: 1px dashed rgba(255, 255, 255, .05); }
    .where { font-size: 13px; font-weight: 600; padding-top: 8px; }
    .where small { display: block; font-size: 11px; font-weight: 400; color: var(--faint); }
    .shelf { display: flex; flex-wrap: wrap; gap: 8px; }
    .cup { --c: var(--accent); position: relative; display: inline-flex; align-items: center; gap: 8px; padding: 6px 10px 6px 8px; border-radius: 10px;
      background: radial-gradient(90% 120% at 0% 0%, color-mix(in srgb, var(--c) 16%, transparent), transparent 70%), rgba(255, 255, 255, .03);
      border: 1px solid color-mix(in srgb, var(--c) 35%, transparent); max-width: 100%; }
    .cup svg { width: 18px; height: 22px; flex: none; }
    .cup .nm { font-size: 12.5px; font-weight: 600; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .cup .times { padding: 0 6px; border-radius: 8px; font: 700 11px var(--heading); background: var(--c); color: #111; }
    .cup .yrs { display: inline-flex; flex-wrap: wrap; gap: 4px; }
    .year { display: inline-flex; align-items: center; gap: 3px; padding: 1px 6px 1px 3px; border-radius: 6px; font-size: 11px; font-weight: 600;
      background: rgba(255, 255, 255, .05); color: var(--c); }
    .cup.ghost { background: transparent; border: 1px dashed rgba(255, 255, 255, .12); color: var(--faint); }
    .cup.ghost .nm { font-weight: 500; color: var(--faint); }
    @media (max-width: 700px) { .country { grid-template-columns: minmax(0, 1fr); gap: 4px; } .where { padding-top: 0; } }
    .empty { grid-column: 1 / -1; display: flex; align-items: center; gap: 18px; padding: 10px 4px; }
    .empty svg { width: 46px; height: 54px; flex: none; }
    .empty b { font: 700 18px var(--heading); }
    .empty p { margin: 4px 0 0; }

    .grid-head { display: flex; justify-content: space-between; align-items: center; gap: 12px; flex-wrap: wrap; }
    .key { display: flex; flex-wrap: wrap; gap: 14px; font-size: 11px; color: var(--faint); }
    .key span { display: inline-flex; align-items: center; gap: 6px; }
    .grid-scroll { overflow-x: auto; margin-top: 12px; }
    .grid { border-collapse: separate; border-spacing: 4px; }
    .grid th, .grid td { padding: 0; text-align: center; }
    .grid .comp { position: sticky; left: 0; z-index: 1; min-width: 220px; max-width: 260px; padding: 6px 12px 6px 0; text-align: left;
      background: var(--panel); }
    .grid .comp b { display: block; font: 700 15px/1.2 var(--heading); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .grid .comp small { display: block; font-size: 11px; color: var(--faint); font-weight: 400; }
    .yr { min-width: 40px; font: 700 12px var(--heading); color: var(--faint); white-space: nowrap; }
    /* a season across two years ("29/30"); not .split, which the app uses for its two-panel screens */
    .yr.span { font-size: 11px; }
    .best-h { font-size: 10px; font-weight: 700; letter-spacing: .1em; text-transform: uppercase; color: var(--faint); }
    .clubs th { height: 26px; }
    .club-dot { display: inline-grid; place-items: center; opacity: .55; }
    .club-dot.change { opacity: 1; }
    .kind th { padding: 14px 0 4px; text-align: left; font-size: 11px; font-weight: 700; letter-spacing: .12em; text-transform: uppercase; color: var(--faint); }
    .kind i { display: inline-block; width: 9px; height: 9px; border-radius: 3px; margin-right: 8px; }
    .kind .conf-name { color: var(--muted); margin-right: 8px; }
    .kind .conf-name::after { content: ' /'; color: var(--faint); }
    button.c { cursor: pointer; padding: 0; font-family: var(--heading); transition: transform .12s, box-shadow .12s; }
    button.c:hover { transform: translateY(-1px); box-shadow: 0 0 0 2px rgba(255, 255, 255, .25); }
    .comp b.link { cursor: pointer; } .comp b.link:hover { color: var(--accent); }
    td.best { min-width: 120px; padding: 0 12px; border-radius: 9px; font: 700 14px var(--heading); white-space: nowrap;
      background: rgba(255, 255, 255, .04); border: 1px solid var(--line); height: 36px; }
    td.best.won { color: var(--accent); background: rgba(245, 184, 61, .1); border-color: rgba(245, 184, 61, .4); }
    td.best em { font-style: normal; margin-left: 6px; color: var(--accent); }
    .c, .k { position: relative; display: grid; place-items: center; width: 40px; height: 36px; border-radius: 9px; font: 700 13px var(--heading);
      font-style: normal; border: 1px solid transparent; }
    .k { display: inline-grid; width: 26px; height: 22px; font-size: 11px; border-radius: 6px; }
    .won { background: linear-gradient(180deg, #F5B83D, #D9952A); color: #1a1205; font-size: 16px; box-shadow: 0 0 0 1px rgba(245, 184, 61, .4), 0 4px 12px rgba(245, 184, 61, .25); }
    .final { background: rgba(184, 192, 207, .22); color: #e2e7ef; border-color: rgba(184, 192, 207, .35); }
    .deep { background: rgba(61, 217, 193, .15); color: #6fe6d3; }
    .mid { background: rgba(90, 169, 255, .12); color: #8cc4ff; }
    .low { background: rgba(255, 255, 255, .04); color: var(--faint); }
    .c.live { border: 1px dashed rgba(255, 255, 255, .35); }
    .c i { position: absolute; top: -5px; right: -4px; font-size: 9px; font-style: normal; color: var(--pink); }
    .c i.up { color: var(--win); }
  `,
})
export class TrophiesPage extends CareerPage {
  protected readonly t = signal<TrophiesView | null>(null);
  protected override readonly hints = 'A Open the season · ✥ Seasons · LT / RT Sections · Y Trophies not yet won';
  protected override readonly hasSecondary = true;

  /** Y: the cabinet with every trophy still to win, or only what was won. */
  protected override secondary() {
    this.setShowAll(!this.showAll());
  }

  /** LT / RT: the totals, the cabinet, the season-by-season grid. */
  protected override tabStep(step: number) {
    return sectionStep('.trophies .scroll-all > *', step);
  }

  private readonly dialog = inject(MatDialog);

  /**
   * The grid's sections: confederation, then where — each country for its league and cups, then
   * the confederation's own club competitions ("Continental") and its national teams' ("National").
   * Confederations in the cabinet's order; within one, the countries you managed in most recently first.
   */
  protected readonly groups = computed(() => {
    const rows = this.t()?.competitions ?? [];
    const own = ['Continental', 'Clubs', 'National'];
    const latest = (rs: HonourRow[]) => Math.max(...rs.flatMap(r => r.seasons.map(s => yearOf(s.season))));
    const by = new Map<string, HonourRow[]>();
    for (const r of rows) {
      const key = `${r.confederation || 'Elsewhere'}|${r.area || 'Other'}`;
      by.set(key, [...(by.get(key) ?? []), r]);
    }
    const confRank = (c: string) => { const i = CONFEDERATIONS.indexOf(c); return i < 0 ? CONFEDERATIONS.length : i; };
    const kinds = KINDS.map(k => k.kind as string);
    return [...by.entries()].map(([key, rs]) => {
      const [confederation, area] = key.split('|');
      const ownIndex = own.indexOf(area);
      return {
        key, confederation, area, ownIndex,
        colour: area === 'National' ? '#8B7CFF' : ownIndex >= 0 ? '#5AA9FF' : '#F5B83D',
        latest: latest(rs),
        rows: [...rs].sort((a, b) => kinds.indexOf(a.kind) - kinds.indexOf(b.kind) || b.titles - a.titles),
      };
    }).sort((a, b) => confRank(a.confederation) - confRank(b.confederation)
      || (a.ownIndex >= 0 ? 1 : 0) - (b.ownIndex >= 0 ? 1 : 0)
      || a.ownIndex - b.ownIndex
      || b.latest - a.latest || a.area.localeCompare(b.area));
  });

  /** ?review=<season>&club=<id>: the season-end card's Season review, opened over the cabinet. */
  readonly review = input<string | undefined>();
  readonly club = input<string | undefined>();

  /** The clubs you have managed, newest first, for the records panel. */
  protected readonly clubs = computed(() => {
    const seen = new Map<number, { id: number; name: string; since: string }>();
    for (const e of this.rows().flatMap(r => r.seasons))
      if (!seen.has(e.clubId) || seen.get(e.clubId)!.since < e.since) seen.set(e.clubId, { id: e.clubId, name: e.club, since: e.since });
    return [...seen.values()].sort((a, b) => b.since.localeCompare(a.since));
  });
  protected readonly records = signal<ClubRecords | null>(null);

  protected showRecords(club?: number) {
    void this.api.clubRecords(club).then(r => this.records.set(r)).catch(() => undefined);
  }

  /** ◀ ▶ on the records panel: the other clubs you have managed. */
  protected recordsKey(e: KeyboardEvent) {
    if (e.key !== 'ArrowLeft' && e.key !== 'ArrowRight') return;
    const list = this.clubs();
    const at = list.findIndex(c => c.id === this.records()?.clubId);
    const next = list[at + (e.key === 'ArrowRight' ? 1 : -1)];
    if (!next) return;
    e.preventDefault();
    e.stopPropagation();
    this.showRecords(next.id);
  }

  protected since(iso: string) {
    return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { day: 'numeric', month: 'long', year: 'numeric' });
  }

  /** The big figure of a record: "5–0", "14", "21,480". */
  protected recordFigure(key: string, value: string) {
    return key === 'win' || key === 'defeat' ? value.split(' ')[0] : value.replace(/ (matches|goals)$/, '');
  }

  /** The line under it: who, against whom, when. */
  protected recordLine(r: ClubRecords['records'][number]) {
    const when = r.date && /^\d{4}-\d{2}-\d{2}$/.test(r.date) ? this.since(r.date) : r.date;
    switch (r.key) {
      case 'win': case 'defeat': return [r.value.split(' ').slice(1).join(' '), when].filter(Boolean).join(' · ');
      case 'unbeaten': case 'winning': return ['matches', r.live ? null : when].filter(Boolean).join(' · ');
      case 'crowd': return [r.holder, when].filter(Boolean).join(' · ');
      case 'scorer': return `goals · ${r.holder}`;
      case 'season': return [r.holder, r.date].filter(Boolean).join(' · ');
      default: return r.holder ?? '';
    }
  }

  /** Every league season of yours, newest first: what the season review walks with LT RT. */
  protected reviewSeasons(): ReviewSeason[] {
    return this.rows().filter(r => r.kind === 'league').flatMap(r => r.seasons)
      .map(e => ({ season: Number(e.ref.split(':')[2]), clubId: e.clubId, since: e.since }))
      .filter(x => !isNaN(x.season))
      .sort((a, b) => b.season - a.season || b.since.localeCompare(a.since))
      .map(({ season, clubId }) => ({ season, clubId }));
  }

  /** The season review of one season, over the cabinet. */
  protected openReview(season: number, club: number) {
    const seasons = this.reviewSeasons();
    let index = seasons.findIndex(s => s.season === season && s.clubId === club);
    if (index < 0) { seasons.unshift({ season, clubId: club }); index = 0; }
    openCareerDialog<SeasonReviewDialog, SeasonReviewData, void>(this.dialog, SeasonReviewDialog, { seasons, index },
      { width: 'min(1240px, 94vw)', maxWidth: '94vw', maxHeight: '92vh', panelClass: ['career-dialog', 'stop-card'] });
  }

  /** Opens a season of a competition: its matches, record, players and table. */
  protected open(row: HonourRow, entry: HonourEntry) {
    const ref = openCareerDialog<SeasonDetailDialog, SeasonDetailData, HonourEntry | undefined>(this.dialog, SeasonDetailDialog,
      { row, index: Math.max(0, row.seasons.indexOf(entry)) },
      { width: 'min(1120px, 94vw)', maxWidth: '94vw', maxHeight: '90vh', panelClass: ['career-dialog', 'stop-card'] });
    // a league season's Season review button closes the detail with the season it was on
    ref.afterClosed().subscribe(e => {
      const season = e ? Number(e.ref.split(':')[2]) : NaN;
      if (e && !isNaN(season)) this.openReview(season, e.clubId);
    });
  }
  protected readonly rows = computed(() => this.t()?.competitions ?? []);

  /** Every season of the career that has a result in it, oldest first: the grid's columns. */
  protected readonly years = computed(() =>
    [...new Set(this.rows().flatMap(r => r.seasons.map(s => yearOf(s.season))))].filter(y => !isNaN(y)).sort((a, b) => a - b));

  protected readonly counts = computed(() => {
    const won = this.t()?.trophies ?? [];
    return KINDS.map(k => ({ title: k.title, colour: k.colour, won: won.filter(x => x.kind === k.kind).length }))
      .filter(k => this.rows().some(r => KINDS.find(x => x.kind === r.kind)?.title === k.title));
  });

  protected readonly finals = computed(() =>
    this.rows().flatMap(r => r.seasons).filter(s => !s.won && cell(s).tier === 'final').length);

  protected readonly showAll = signal(this.readShowAll());

  /**
   * The cabinet's shelves: confederation, then country (its leagues by level, then its cups), with
   * a confederation's own and FIFA's competitions under the confederation itself. Without the tick
   * only what was won is there; with it, every trophy in the world, the ones still to win empty.
   * A trophy the catalogue does not know (a play-off, say) goes under "Elsewhere" rather than vanish.
   */
  protected readonly shelves = computed(() => {
    const t = this.t();
    if (!t) return [];
    const key = (kind: string, name: string) => `${kind}|${name}`;
    const wins = new Map<string, TrophyView[]>();
    for (const w of [...t.trophies].sort((a, b) => a.date.localeCompare(b.date)))
      wins.set(key(w.kind, w.competition), [...(wins.get(key(w.kind, w.competition)) ?? []), w]);
    const items = t.world.map(w => ({ ...w, wins: wins.get(key(w.kind, w.competition)) ?? [] }));
    const known = new Set(t.world.map(w => key(w.kind, w.competition)));
    for (const [k, list] of wins)
      if (!known.has(k)) items.push({ competition: list[0].competition, kind: list[0].kind, confederation: '', country: null, order: 0, wins: list });

    const all = this.showAll();
    const confRank = (c: string) => { const i = CONFEDERATIONS.indexOf(c); return i < 0 ? CONFEDERATIONS.length : i; };
    const byConf = new Map<string, typeof items>();
    for (const i of items) {
      const c = i.confederation || 'Elsewhere';
      byConf.set(c, [...(byConf.get(c) ?? []), i]);
    }
    return [...byConf.entries()]
      .sort(([a], [b]) => confRank(a) - confRank(b) || a.localeCompare(b))
      .map(([confederation, list]) => {
        const byCountry = new Map<string, typeof items>();
        for (const i of list) {
          // a confederation's own competitions split as the season grid splits them: its clubs' and its countries'
          const c = i.country ?? (confederation === 'Elsewhere' ? 'Other' : i.kind === 'international' ? 'National' : confederation === 'FIFA' ? 'Clubs' : 'Continental');
          byCountry.set(c, [...(byCountry.get(c) ?? []), i]);
        }
        const countries = [...byCountry.entries()]
          .map(([country, cs]) => ({
            country, own: cs.every(x => x.country === null),
            won: cs.filter(x => x.wins.length).length,
            items: cs.filter(x => all || x.wins.length)
              .sort((a, b) => a.order - b.order || b.wins.length - a.wins.length || a.competition.localeCompare(b.competition)),
          }))
          .filter(c => c.items.length)
          // the confederation's own competitions first, then its countries A to Z
          .sort((a, b) => Number(b.own) - Number(a.own) || a.country.localeCompare(b.country));
        return { confederation, countries, won: list.filter(x => x.wins.length).length, total: list.length };
      })
      .filter(g => g.countries.length);
  });

  protected setShowAll(on: boolean) {
    this.showAll.set(on);
    try { localStorage.setItem(SHOW_ALL_KEY, on ? '1' : '0'); } catch { /* a private window keeps nothing */ }
  }

  private readShowAll() {
    try { return localStorage.getItem(SHOW_ALL_KEY) === '1'; } catch { return false; }
  }

  protected yearsOf(wins: TrophyView[]) { return wins.map(w => `${w.season} (${w.club})`).join(', '); }

  /** With nothing won, the nearest miss: the best result anywhere. */
  protected readonly closest = computed(() => {
    const rows = this.rows();
    const best = (r: HonourRow) => Math.max(...r.seasons.map(s => s.rank));
    return rows.length ? rows.reduce((a, b) => best(b) > best(a) ? b : a) : null;
  });

  /**
   * The grid's columns: a season at a club. A year you changed clubs in has one for each, in the
   * order you managed them, each headed by that club's own season — "2029" at a club playing the
   * calendar year, "2029/30" at the one you went to. A national team's results sit in its year's
   * club column; it has columns of its own only in years with no club.
   */
  protected readonly columns = computed(() => {
    const all = this.rows().flatMap(r => r.seasons.map(s => ({ s, kind: r.kind })))
      .filter(e => !isNaN(yearOf(e.s.season)));
    const cols = new Map<string, { key: string; year: number; club: string; clubId: number; since: string; label: string; league: boolean }>();
    const add = (e: typeof all[number]) => {
      const year = yearOf(e.s.season);
      const key = `${year}|${e.s.clubId}`;
      const col = cols.get(key);
      const league = e.kind === 'league';
      if (!col) cols.set(key, { key, year, club: e.s.club, clubId: e.s.clubId, since: e.s.since ?? '', label: e.s.season, league });
      else {
        // the column is headed by its league's season; failing that, by the shortest span in it
        if (league && !col.league || !col.league && e.s.season.length < col.label.length) { col.label = e.s.season; col.league = league; }
        if (e.s.since && (!col.since || e.s.since < col.since)) col.since = e.s.since;
      }
    };
    all.filter(e => e.kind !== 'international').forEach(add);
    const clubYears = new Set([...cols.values()].map(c => c.year));
    all.filter(e => e.kind === 'international' && !clubYears.has(yearOf(e.s.season))).forEach(add);
    let last: number | null = null;
    return [...cols.values()]
      .sort((a, b) => a.year - b.year || a.since.localeCompare(b.since))
      .map(c => { const change = c.clubId !== last; last = c.clubId; return { ...c, change }; });
  });

  /** A competition's result in a column, as a cell; the better one if it was played twice there. */
  protected at(r: HonourRow, col: { year: number; clubId: number; key: string }) {
    const cols = this.columns();
    // a national team's result goes in the last column of its year, whoever's that is
    const lastOfYear = cols.filter(c => c.year === col.year).at(-1)?.key === col.key;
    const e = r.seasons
      .filter(s => yearOf(s.season) === col.year && (s.clubId === col.clubId || r.kind === 'international' && lastOfYear
        && !cols.some(c => c.year === col.year && c.clubId === s.clubId)))
      .sort((a, b) => b.rank - a.rank)[0];
    return e ? { entry: e, ...cell(e) } : null;
  }

  /** "2029" as 29, "2029/30" as 29/30. */
  protected shortSeason(label: string) {
    const m = /^\d{2}(\d{2})(?:\/(\d{2}))?/.exec(label);
    return m ? (m[2] ? `${m[1]}/${m[2]}` : m[1]) : label;
  }
  protected colour(kind: string) { return KINDS.find(k => k.kind === kind)?.colour ?? '#F5B83D'; }

  protected async load() {
    this.t.set(await this.api.trophies());
    this.showRecords(this.records()?.clubId);
    padFocus(['.grid-panel button.c', '.trophies [data-read]']);
    const season = Number(this.review()), club = Number(this.club());
    if (season && club) this.openReview(season, club);
  }
}
