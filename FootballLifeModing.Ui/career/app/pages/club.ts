import { Component, computed, inject, signal } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { day, money, ordinal } from '../core/format';
import { BoardMeetingView, BoardWatchView, ClubView, Message, ObjectiveView } from '../core/models';
import { BoardMeetingData, BoardMeetingDialog, BoardTalkData, BoardTalkDialog } from '../shared/board-dialogs';
import { BetweenJobs } from '../shared/between-jobs';
import { BoardLettersData, BoardLettersDialog } from '../shared/board-letters';
import { CareerPage } from '../shared/career-page';
import { confidenceColour } from '../shared/club-hero';
import { firstValue, openCareerDialog } from '../shared/dialogs';
import { listKey, padFocus } from '../shared/pad-list';

/**
 * The board, on one screen with nothing to open: how much faith it has in you and what moved it,
 * result by result; what it asked for, the one list that takes the focus; and the ask you are on,
 * in full beside it. Y opens its letters; LT / RT go back through the seasons you have had here.
 */
@Component({
  selector: 'fl-club',
  imports: [BetweenJobs],
  template: `
    <div class="screen no-tabs board-screen">
      @if (state.info()?.managing === false) {
        <fl-between-jobs what="A board's asks" />
      } @else if (club(); as c) {
        <div class="bd">
          <!-- left: where you stand with the board, and what moved it -->
          <section class="pn conf-card">
            <span class="k">Board confidence</span>
            <div class="conf">
              <div class="ring" [style.background]="ringFill(c.board.confidence)">
                <div><b [style.color]="confidenceColour(c.board.confidence)">{{ c.board.confidence }}</b><small>of 100</small></div>
              </div>
              <div class="mood"><b>{{ c.board.mood }}</b><small>{{ moodLine() }}</small></div>
            </div>
            @if (line(); as l) {
              <svg class="spark" viewBox="0 0 360 64" preserveAspectRatio="none">
                <line x1="0" [attr.y1]="l.warn" x2="360" [attr.y2]="l.warn" class="warn" />
                <polyline [attr.points]="l.points" fill="none" [attr.stroke]="confidenceColour(c.board.confidence)" stroke-width="2.5" />
              </svg>
            }
            <span class="k">What moved it {{ isNow() ? 'this season' : 'in ' + c.board.seasonLabel }}</span>
            <div class="moves">
              @for (m of moves(); track $index) {
                <div class="mv">
                  <em [class.up]="m.delta > 0" [class.dn]="m.delta < 0">{{ m.delta > 0 ? '+' + m.delta : m.delta === 0 ? '·' : '−' + (-m.delta) }}</em>
                  <div><b>{{ m.what }}</b>@if (m.why) { <small>{{ m.why }}</small> }</div>
                  <span class="d">{{ shortDate(m.date) }}</span>
                </div>
              } @empty {
                <p class="quiet">Nothing has moved it yet. Every result does, against what a squad like yours should take.</p>
              }
            </div>
          </section>

          <!-- middle: the asks, the one list that takes the focus -->
          <section class="mid">
            @if (isNow() && meeting()?.open) {
              <button type="button" class="call" (click)="primary()"><kbd>X</kbd><div><b>The board is sitting until {{ day(meeting()!.closes) }}</b>
                <small>Take each ask as it is, argue it down, or offer more for something. Whatever is not talked about stands.</small></div></button>
            } @else if (isNow() && watch()?.review?.status === 'proposed') {
              <button type="button" class="call" (click)="primary()"><kbd>X</kbd><div><b>The board has put a new ask to you</b>
                <small>{{ watch()!.review!.text }} — take it or push back by {{ day(watch()!.review!.decides) }}.</small></div></button>
            }
            <div class="hdr">
              <span class="k">What the board asked for · Season {{ c.board.seasonLabel }}</span>
              <span class="spacer"></span>
              @if (c.board.seasons.length > 1) { <span class="seasons"><kbd>LT</kbd><kbd>RT</kbd> seasons</span> }
              <span class="muted">judged as written</span>
            </div>
            <div class="asks" data-pad-list>
              @for (o of cards(); track o.id) {
                <button type="button" class="ob" data-pad-row [attr.data-obj]="o.id" [class.on]="o.id === shown().id"
                        (focus)="focused.set(o.id)" (keydown)="listKey($event)" (click)="focused.set(o.id)">
                  <span class="pri" [style.background]="o.stripe"></span>
                  <div><b>{{ o.title }}</b><small>{{ o.detail }}</small></div>
                  <span class="st" [style.color]="o.colour">{{ o.status }}</span>
                  @if (o.progress !== null) { <div class="vb"><i [style.width.%]="o.progress" [style.background]="o.colour"></i></div> }
                </button>
              } @empty {
                <p class="quiet">The board has asked for nothing yet. It will when the season is drawn, and once it has, the ask stays
                  put: it is written down on the day it is made and judged as it was written.</p>
              }
              @if (superseded().length) {
                <p class="note">Earlier that season the board asked for something else, and said why it changed:
                  @for (o of superseded(); track o.id) { <em>{{ o.text }}</em><span>. </span> }
                </p>
              }
            </div>
            @if (isNow() && (watch()?.demands?.length || watch()?.promises?.length)) {
              <div class="insists">
                @if (watch()!.demands.length) {
                  <span class="k">The board insists</span>
                  @for (d of watch()!.demands; track $index) {
                    <div class="dm" [title]="d.detail"><b>{{ d.text }}</b>
                      <span [class]="'ds ' + d.status">{{ demandWord(d.status) }}</span>
                      @if (d.note) { <small>{{ d.note }}</small> }</div>
                  }
                }
                @if (watch()!.promises.length) {
                  <span class="k">Promises between you</span>
                  @for (p of watch()!.promises; track $index) {
                    <div class="dm"><b>{{ p.text }}</b><span [class]="'ds ' + p.status">{{ promiseWord(p.status) }}</span>
                      @if (p.note) { <small>{{ p.note }}</small> }</div>
                  }
                }
              </div>
            }
            @if (letters()[0]; as m) {
              <article class="paper" (click)="secondary()">
                <span class="of">The latest from the board · {{ day(m.date) }}</span>
                <h5>{{ m.subject }}</h5>
                <p>{{ firstLine(m.body) }}</p>
                <span class="sg">The Board<span class="more"><kbd>Y</kbd>All its letters</span></span>
              </article>
            }
          </section>

          <!-- right: the ask you are on, in full; it follows the focus, so A has nothing to open -->
          <section class="pn detail">
            @if (shown(); as o) {
              @let s = standing(o);
              <div class="tag"><span class="pill" [class]="'pill ' + priority(o).tone">{{ priority(o).label }}</span>
                <span class="k">{{ kindName(o.kind) }} · {{ o.name }}</span></div>
              <h4>{{ o.text }}</h4>
              @if (o.reason) { <p class="quote">“{{ o.reason }}”</p> }
              @if (o.detail) { <p class="said">{{ o.detail }}</p> }
              <div class="facts">
                <div><small>Now</small><b [style.color]="s.colour">{{ s.now }}</b></div>
                <div><small>{{ s.gapLabel }}</small><b>{{ s.gap }}</b></div>
                <div><small>Asked</small><b>{{ askedOn(o) }}</b></div>
              </div>
              <div class="box"><span class="rule good"></span><div><b>If it is met</b><small>{{ ifMet(o) }}</small></div></div>
              <div class="box"><span class="rule bad"></span><div><b>If it is missed</b><small>{{ ifMissed(o) }}</small></div></div>
              <p class="note">Each objective was set from where your squad's strength ranked when the season began, and it is kept as it
                was set: signing or selling a player afterwards does not move it. Every result moves confidence by how it compares with
                what a squad like yours should take; the final league position counts most, and every other ask by how hard the board pressed it.</p>
            } @else {
              <p class="quiet">Nothing to show until the board asks for something.</p>
            }
          </section>
        </div>
      }
    </div>
  `,
  styles: `
    .board-screen { min-height: 0; height: 100%; display: flex; flex-direction: column; }
    .spacer { flex: 1; }
    .k { font: 600 10.5px var(--body-font); letter-spacing: .14em; text-transform: uppercase; color: var(--faint); }
    .quiet { color: var(--faint); font-size: 13px; font-style: italic; margin: 4px 0; }
    .note { margin: 0; font-size: 12.5px; color: var(--faint); line-height: 1.5; }
    .note em { color: var(--muted); }
    kbd { min-width: 20px; height: 20px; padding: 0 4px; box-sizing: border-box; border-radius: 6px; display: inline-grid; place-items: center;
      font: 800 10px var(--heading); background: rgba(255, 255, 255, .1); color: var(--muted); }

    .bd { display: grid; grid-template-columns: clamp(340px, 24vw, 420px) minmax(0, 1fr) minmax(0, 1fr); gap: 16px; flex: 1; min-height: 0; }
    .pn { background: var(--panel); border: 1px solid var(--line); border-radius: 18px; padding: 16px 18px;
      display: flex; flex-direction: column; gap: 12px; min-height: 0; overflow: auto; }

    .conf { display: flex; align-items: center; gap: 18px; }
    .ring { width: 118px; height: 118px; border-radius: 50%; flex: none; display: grid; place-items: center; }
    .ring > div { width: 96px; height: 96px; border-radius: 50%; background: #121a2c; display: grid; place-items: center; align-content: center; text-align: center; }
    .ring b { font: 800 34px/1 var(--heading); }
    .ring small { display: block; font-size: 10px; letter-spacing: .12em; color: var(--faint); text-transform: uppercase; margin-top: 2px; }
    .mood b { display: block; font: 800 22px var(--heading); }
    .mood small { color: var(--muted); font-size: 13px; line-height: 1.45; }
    .spark { width: 100%; height: 64px; flex: none; border-bottom: 1px solid var(--line); }
    .spark .warn { stroke: rgba(255, 92, 108, .35); stroke-dasharray: 4 4; }
    .moves { display: flex; flex-direction: column; }
    .mv { display: grid; grid-template-columns: 40px minmax(0, 1fr) auto; gap: 10px; align-items: center; padding: 7px 2px;
      border-bottom: 1px solid var(--line); font-size: 13px; }
    .mv:last-child { border-bottom: 0; }
    .mv em { font: 800 15px var(--heading); font-style: normal; text-align: right; color: var(--faint); }
    .mv em.up { color: var(--good); } .mv em.dn { color: var(--danger); }
    .mv b { display: block; font: 700 14.5px var(--heading); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .mv small { display: block; color: var(--faint); font-size: 12px; }
    .mv .d { color: var(--faint); font-size: 12px; white-space: nowrap; }

    .mid { display: flex; flex-direction: column; gap: 10px; min-height: 0; }
    .hdr { display: flex; align-items: center; gap: 10px; }
    .hdr .muted { font-size: 12.5px; color: var(--faint); }
    .hdr .seasons { display: inline-flex; align-items: center; gap: 4px; font-size: 12px; color: var(--faint); }
    .asks { display: flex; flex-direction: column; gap: 10px; overflow: auto; min-height: 0; padding: 2px; }
    .ob { display: grid; grid-template-columns: auto minmax(0, 1fr) auto; gap: 12px; align-items: center; padding: 12px 14px;
      border-radius: 14px; background: rgba(0, 0, 0, .22); border: 1px solid var(--line); color: inherit; font: inherit; text-align: left; cursor: pointer; }
    .ob b { display: block; font: 700 17px var(--heading); }
    .ob small { color: var(--faint); font-size: 12.5px; }
    .ob .st { font: 700 13px var(--heading); text-align: right; white-space: nowrap; }
    .ob .vb { grid-column: 1 / -1; height: 5px; border-radius: 3px; background: rgba(255, 255, 255, .08); overflow: hidden; }
    .ob .vb i { display: block; height: 100%; border-radius: 3px; }
    .ob.on { border-color: rgba(245, 184, 61, .45); }
    .ob:focus { outline: none; border-color: var(--accent); background: rgba(245, 184, 61, .1); box-shadow: 0 0 0 1px var(--accent) inset; }
    .pri { width: 8px; height: 38px; border-radius: 4px; }

    .paper { margin-top: auto; flex: none; background: #f3eee2; color: #1b1f2a; border: 1px solid #d8cfb9; border-radius: 16px;
      padding: 14px 20px; display: flex; flex-direction: column; gap: 5px; cursor: pointer; }
    .paper .of { font: 700 10.5px var(--body-font); letter-spacing: .14em; color: #8a7d62; text-transform: uppercase; }
    .paper h5 { margin: 0; font: 600 19px Georgia, serif; }
    .paper p { margin: 0; font: 15px/1.5 Georgia, serif; color: #2b2f3a; display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; overflow: hidden; }
    .paper .sg { display: flex; align-items: center; font: italic 14px Georgia, serif; color: #6b6355; margin-top: 2px; }
    .paper .more { margin-left: auto; display: inline-flex; align-items: center; gap: 6px; font: 600 12px var(--body-font); font-style: normal; color: #6b6355; }
    .paper .more kbd { background: #f5b83d; color: #1b1f2a; border-radius: 50%; }

    .call { display: flex; align-items: center; gap: 12px; padding: 12px 14px; border-radius: 14px; border: 1px solid var(--accent-line, rgba(245,184,61,.45));
      background: rgba(245, 184, 61, .1); color: inherit; font: inherit; text-align: left; cursor: pointer; flex: none; }
    .call kbd { background: var(--accent); color: var(--accent-ink); border-radius: 50%; }
    .call b { display: block; font: 700 16px var(--heading); }
    .call small { color: var(--muted); font-size: 12.5px; }
    .insists { flex: none; display: flex; flex-direction: column; gap: 6px; padding: 12px 14px; border-radius: 14px; background: rgba(0, 0, 0, .22);
      border: 1px solid var(--line); max-height: 30%; overflow: auto; }
    .dm { display: grid; grid-template-columns: minmax(0, 1fr) auto; gap: 2px 10px; font-size: 13.5px; }
    .dm b { font: 600 14px var(--heading); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .dm small { grid-column: 1 / -1; color: var(--faint); font-size: 12px; }
    .ds { font: 700 12px var(--heading); color: var(--info); }
    .ds.kept, .ds.set { color: var(--good); } .ds.broken { color: var(--danger); } .ds.dropped { color: var(--faint); }
    .detail { gap: 14px; }
    .detail .tag { display: flex; align-items: center; gap: 10px; }
    .pill { font: 700 11px var(--body-font); letter-spacing: .06em; padding: 3px 10px; border-radius: 999px; text-transform: uppercase; }
    .pill.hot { background: var(--accent); color: var(--accent-ink); }
    .pill.info { background: rgba(90, 169, 255, .16); color: var(--info); }
    .pill.mute { background: rgba(255, 255, 255, .08); color: var(--muted); }
    .detail h4 { margin: 0; font: 800 30px/1.1 var(--heading); }
    .quote { margin: 0; font-size: 17px; line-height: 1.55; color: var(--text); }
    .said { margin: 0; font-size: 14px; line-height: 1.5; color: var(--muted); }
    .facts { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 10px; }
    .facts div { padding: 10px 12px; border-radius: 12px; background: rgba(0, 0, 0, .25); border: 1px solid var(--line); min-width: 0; }
    .facts small { display: block; color: var(--faint); font-size: 11px; letter-spacing: .08em; text-transform: uppercase; }
    .facts b { display: block; font: 800 22px/1.2 var(--heading); margin-top: 2px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .box { display: flex; gap: 12px; padding: 12px 14px; border-radius: 12px; background: rgba(0, 0, 0, .25); border: 1px solid var(--line); }
    .box .rule { width: 4px; border-radius: 2px; flex: none; }
    .box .rule.good { background: var(--good); } .box .rule.bad { background: var(--danger); }
    .box b { display: block; font: 600 11px var(--body-font); color: var(--faint); letter-spacing: .06em; text-transform: uppercase; }
    .box small { display: block; margin-top: 3px; font-size: 14px; color: var(--muted); line-height: 1.45; }
    .detail .note { margin-top: auto; }

    @media (max-width: 1200px) { .bd { grid-template-columns: minmax(0, 1fr); } }
  `,
})
export class ClubPage extends CareerPage {
  protected override readonly hints = '▲ ▼ Objectives · X Talk to the board · Y Letters from the board · LT / RT Seasons';
  protected override readonly hasSecondary = true;
  private readonly dialog = inject(MatDialog);
  protected readonly listKey = listKey;
  protected readonly day = day;
  protected readonly money = money;
  protected readonly confidenceColour = confidenceColour;

  protected readonly club = signal<ClubView | null>(null);
  protected readonly inbox = signal<Message[]>([]);
  /** The season's meeting with the board, and what it insists on (docs/board.md); the season being played only. */
  protected readonly meeting = signal<BoardMeetingView | null>(null);
  protected readonly watch = signal<BoardWatchView | null>(null);
  protected readonly focused = signal<number | null>(null);
  /** The season on screen; null is the one being played. */
  private readonly season = signal<number | null>(null);

  protected readonly isNow = computed(() => { const b = this.club()?.board; return !b || b.season === b.seasons[0]; });

  /** Everything asked, league first, then the cups and Europe. */
  protected readonly asked = computed(() => (this.club()?.board.objectives ?? []).filter(o => o.outcome !== 'superseded'));
  protected readonly superseded = computed(() => (this.club()?.board.objectives ?? []).filter(o => o.outcome === 'superseded'));
  protected readonly shown = computed(() => this.asked().find(o => o.id === this.focused()) ?? this.asked()[0] ?? null);

  protected readonly cards = computed(() => this.asked().map(o => {
    const s = this.standing(o);
    const p = this.priority(o);
    return { id: o.id, title: o.text, detail: s.line || o.name, status: s.status, colour: s.colour, progress: s.progress,
      stripe: p.tone === 'hot' ? 'var(--accent)' : p.tone === 'info' ? 'var(--info)' : 'rgba(255, 255, 255, .3)' };
  }));

  /** Newest first, as the list reads. */
  protected readonly moves = computed(() => [...(this.club()?.board.moves ?? [])].reverse());

  /** The season's line, left to right, with the 25 the board starts to lose patience at drawn under it. */
  protected readonly line = computed(() => {
    const ms = this.club()?.board.moves ?? [];
    if (ms.length < 2) return null;
    const y = (v: number) => (64 - (v / 100) * 60 - 2).toFixed(1);
    const points = ms.map((m, i) => `${((i / (ms.length - 1)) * 360).toFixed(1)},${y(m.value)}`).join(' ');
    return { points, warn: y(25) };
  });

  /** A sentence under the mood: how far it has come this season, and where the danger starts. */
  protected readonly moodLine = computed(() => {
    const b = this.club()?.board;
    if (!b) return '';
    const first = b.moves[0];
    const since = first ? new Date(first.date + 'T12:00:00').toLocaleDateString('en-GB', { month: 'long' }) : null;
    const moved = first ? b.confidence - first.value + first.delta : 0;
    const trend = !since || !this.isNow() ? '' : moved > 0 ? `Up ${moved} since ${since}. ` : moved < 0 ? `Down ${-moved} since ${since}. ` : `Where it was in ${since}. `;
    const risk = b.confidence < 25 ? 'It is below 25: the board is thinking about your job.'
      : b.confidence < 40 ? 'Below 25, the board starts thinking about your job.'
      : 'Your job is safe while it stays well above 25.';
    return trend + risk;
  });

  /** The board's own letters, newest first: the paper under the list, and Y's popup. */
  protected readonly letters = computed(() =>
    this.inbox().filter(m => m.kind === 'board' || m.kind === 'finance').sort((a, b) => b.date.localeCompare(a.date) || b.id - a.id));

  protected firstLine(body: string) {
    const t = (body ?? '').trim();
    const m = t.match(/^.+?[.!?](\s|$)/);
    return m ? m[0].trim() : t;
  }

  protected shortDate(iso: string) {
    return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { day: 'numeric', month: 'short' });
  }

  protected ringFill(v: number) {
    return `conic-gradient(${confidenceColour(v)} 0 ${v}%, rgba(255,255,255,.08) ${v}% 100%)`;
  }

  /** How hard the board presses an ask, as it wrote it down (docs/board.md). */
  protected priority(o: ObjectiveView) {
    return o.weight === 'must' ? { label: 'Must', tone: 'hot' }
      : o.weight === 'like' ? { label: 'Would like', tone: 'mute' } : { label: 'Should', tone: 'info' };
  }

  protected kindName(kind: string) {
    switch (kind) {
      case 'league': return 'League';
      case 'cup': return 'Cup';
      case 'finance': return 'Money';
      case 'continental': return 'Europe';
      case 'youth': return 'Youth';
      case 'sales': return 'Transfers';
      case 'homegrown': return 'Home players';
      case 'rival': return 'Derby';
      case 'wages': return 'Wages';
      default: return '';
    }
  }

  /** What meeting or missing an ask moves confidence by: its weight. */
  private worth(o: ObjectiveView) {
    return o.weight === 'must' ? 'four' : o.weight === 'like' ? 'one' : 'two';
  }

  /** Where an ask stands: its word and colour, a line for the card, the three facts, and a bar when there is one to draw. */
  protected standing(o: ObjectiveView) {
    const pos = this.isNow() ? this.club()?.board.position ?? null : null;
    const clubs = this.club()?.board.clubs ?? 0;
    const judged = (met: boolean) => ({
      status: met ? 'Met' : 'Missed', colour: met ? 'var(--good)' : 'var(--danger)', line: o.resultText ? 'You ' + o.resultText : '',
      now: o.resultText ? cap(o.resultText) : met ? 'Met' : 'Missed', gapLabel: 'Judged', gap: met ? 'Met' : 'Missed', progress: 100 as number | null,
    });
    if (o.outcome === 'met') return judged(true);
    if (o.outcome === 'missed') return judged(false);
    if (o.kind === 'league' && pos && clubs > 1) {
      const ok = pos <= o.target;
      const off = pos - o.target;
      const progress = ok ? Math.min(100, Math.round(80 + 20 * (o.target - pos + 1) / o.target))
        : Math.max(6, Math.round(80 * (clubs - pos) / Math.max(1, clubs - o.target)));
      return {
        status: ok ? 'On course' : off <= 2 ? 'Close' : 'Behind',
        colour: ok ? 'var(--good)' : off <= 2 ? 'var(--info)' : 'var(--accent)',
        line: `${ordinal(pos)} now` + (ok ? '' : `, ${off} place${off === 1 ? '' : 's'} short`),
        now: ordinal(pos), gapLabel: ok ? 'Margin' : 'Short by',
        gap: ok ? (o.target - pos === 0 ? 'on the line' : `${o.target - pos} place${o.target - pos === 1 ? '' : 's'}`) : `${off} place${off === 1 ? '' : 's'}`,
        progress: progress as number | null,
      };
    }
    // a cup, Europe or the money is only known when it is judged
    return { status: 'Open', colour: 'var(--info)', line: '', now: 'Open', gapLabel: 'Judged', gap: o.kind === 'continental' ? 'when the run ends' : 'at the season’s end', progress: null as number | null };
  }

  /** The month the board wrote it down: "July 2026". */
  protected askedOn(o: ObjectiveView) {
    if (!o.setOn) return this.club()?.board.seasonLabel ?? '';
    return new Date(o.setOn + 'T12:00:00').toLocaleDateString('en-GB', { month: 'long', year: 'numeric' });
  }

  /** What each outcome does, as the season's write-up and a run's end actually judge it. */
  protected ifMet(o: ObjectiveView) {
    return o.kind === 'league'
      ? 'The league finish counts most of anything the board judges: finishing on the target holds confidence, and each place above it adds four.'
      : `Confidence up by ${this.worth(o)} when it is judged — at the season’s end, or when a European run is over.`;
  }
  protected ifMissed(o: ObjectiveView) {
    return o.kind === 'league'
      ? 'Down by four a place below it, the biggest fall of anything the board judges; going down costs twenty.'
      : `Confidence down by ${this.worth(o)} when it is judged. The league finish weighs more.`;
  }

  protected demandWord(s: string) {
    return s === 'open' ? 'Watched' : s === 'kept' ? 'Kept' : s === 'broken' ? 'Broken' : 'Dropped';
  }
  protected promiseWord(s: string) {
    return s === 'agreed' ? 'Agreed' : s === 'set' ? 'Asked of you' : s === 'kept' ? 'Kept' : 'Broken';
  }

  /** X: sit with the board while it sits; otherwise ask it for something, or answer its halfway review. */
  protected override async primary() {
    if (!this.isNow() || this.state.info()?.managing === false) return;
    const m = this.meeting();
    if (m?.open) {
      const ref = openCareerDialog<BoardMeetingDialog, BoardMeetingData, boolean>(this.dialog, BoardMeetingDialog, { meeting: m },
        { width: 'min(1100px, 94vw)', autoFocus: false });
      await firstValue(ref.afterClosed());
    } else {
      const asks = await this.api.boardAsks();
      if (!asks) return;
      const ref = openCareerDialog<BoardTalkDialog, BoardTalkData, boolean>(this.dialog, BoardTalkDialog, { asks, watch: this.watch() },
        { width: 'min(860px, 92vw)', autoFocus: false });
      await firstValue(ref.afterClosed());
    }
    await this.state.changed();
  }

  /** Y: every letter the board has sent, each in full. */
  protected override async secondary() {
    const letters = this.letters();
    if (!letters.length) return;
    const ref = openCareerDialog<BoardLettersDialog, BoardLettersData, void>(this.dialog, BoardLettersDialog,
      { letters, club: this.club()?.name ?? '' }, { width: 'min(1100px, 94vw)', autoFocus: '[data-letter]' });
    await firstValue(ref.afterClosed());
    void this.api.inbox().then(i => this.inbox.set(i));
    padFocus(`.board-screen [data-obj="${this.shown()?.id}"]`, { take: true });
  }

  /** LT / RT: the seasons you have had here, newest first. */
  protected override tabStep(step: number) {
    const b = this.club()?.board;
    if (!b || b.seasons.length < 2) return false;
    const i = b.seasons.indexOf(b.season);
    // RT goes back in time, LT towards today, as a list read newest first
    const next = b.seasons[Math.max(0, Math.min(b.seasons.length - 1, i + step))];
    if (next === b.season) return true;
    this.season.set(next === b.seasons[0] ? null : next);
    void this.notify.guard(() => this.load(true));
    return true;
  }

  protected async load(take = false) {
    const now = this.season() === null;
    const [club, inbox, meeting, watch] = await Promise.all([this.api.club(this.season() ?? undefined), this.api.inbox(),
      now ? this.api.boardMeeting() : Promise.resolve(null), now ? this.api.boardWatch() : Promise.resolve(null)]);
    this.club.set(club);
    this.inbox.set(inbox);
    this.meeting.set(meeting);
    this.watch.set(watch);
    this.focused.set(null);
    padFocus('.board-screen [data-obj]', { take });
  }
}

function cap(s: string) {
  return s.length ? s[0].toUpperCase() + s.slice(1) : s;
}
