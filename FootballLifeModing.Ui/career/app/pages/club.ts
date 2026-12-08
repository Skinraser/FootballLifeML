import { Component, computed, inject, signal } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { day, money } from '../core/format';
import { ClubView, Message } from '../core/models';
import { BetweenJobs } from '../shared/between-jobs';
import { CareerPage } from '../shared/career-page';
import { ClubHero, confidenceColour } from '../shared/club-hero';
import { firstValue, openCareerDialog } from '../shared/dialogs';
import { ObjectiveData, ObjectiveDialog } from '../shared/objective-dialog';
import { padFocus, sectionStep } from '../shared/pad-list';

/** The board: what it asked of you, how far each ask has got, and what it has written to you. */
@Component({
  selector: 'fl-club',
  imports: [BetweenJobs, ClubHero],
  template: `
    <div class="screen no-tabs board-screen">
      @if (state.info()?.managing === false) {
        <fl-between-jobs what="A board's asks" />
      } @else if (club(); as c) {
        <div class="scroll-all">
          <fl-club-hero [club]="c" />

          <div class="board-row">
            <!-- what the board asked for, with how far each one has got -->
            <section class="panel objectives-card">
              <div class="head">
                <span class="label">Board objectives</span>
                <span class="spacer"></span>
                <span class="muted" [style.color]="confidenceColour(c.board.confidence)">Confidence {{ c.board.confidence }}%</span>
              </div>
              <div class="asks-list">
                @for (o of objectiveCards(); track o.id) {
                  <button type="button" class="ask-card" data-pad-row [attr.data-obj]="o.id" (click)="why(o.id)">
                    <div class="line"><b>{{ o.title }}</b><span class="pri" [style.background]="o.priorityBg" [style.color]="o.priorityFg">{{ o.priority }}</span></div>
                    <div class="line sub"><span class="muted">{{ o.detail }}</span><span [style.color]="o.colour">{{ o.status }}</span></div>
                    <div class="bar"><i [style.width.%]="o.progress" [style.background]="o.colour"></i></div>
                  </button>
                }
                @if (objectiveCards().length === 0) { <p class="empty-state">The board has asked for nothing yet.</p> }
              </div>
            </section>

            <!-- what the board has actually said to you -->
            <article class="paper letters">
              <header>
                <b class="club">{{ c.name }}</b>
                <span class="office">Board of directors · office of the chairman</span>
              </header>
              <hr />
              <p class="to">To: {{ state.info()?.manager }}</p>
              <h3 class="heading">Messages from the board</h3>
              @for (m of letters(); track m.id) {
                <div class="letter">
                  <p>{{ m.subject }}</p>
                  <span class="when">{{ day(m.date) }}</span>
                </div>
              } @empty {
                <p class="quiet">The board has written nothing yet. It will, when a result or the wage bill gives it reason to.</p>
              }
              <p class="from">The Board</p>
            </article>
          </div>

          <!-- what the board asked for, as it asked for it: written down when the season began
               and not worked out again, so it cannot move while you are not looking -->
          <section class="panel rule-purple objectives">
            <div class="panel-head"><h2 class="title">What the board asked for<span class="sub">{{ season() }}</span></h2></div>
            @if (asked().length) {
              <ul class="asks">
                @for (o of asked(); track o.id) {
                  <li [class.met]="o.outcome === 'met'" [class.missed]="o.outcome === 'missed'">
                    <div class="where"><span class="kind" [class]="'k-' + o.kind">{{ kindName(o.kind) }}</span><b>{{ o.name }}</b></div>
                    <div class="ask">
                      <b class="words">{{ o.text }}</b>
                      <p class="detail">{{ o.detail }}</p>
                      @if (o.reason) { <p class="detail why">{{ o.reason }}</p> }
                    </div>
                    <div class="how">
                      @if (o.outcome === 'met') { <span class="chip good">Met</span> }
                      @else if (o.outcome === 'missed') { <span class="chip bad">Missed</span> }
                      @else { <span class="chip open">Open</span> }
                      @if (o.resultText) { <small>You {{ o.resultText }}</small> }
                    </div>
                  </li>
                }
              </ul>
            } @else {
              <p class="note">The board has not put anything to you yet. It will when the season is drawn, and once
                it has, the ask stays put: it is written down on the day it is made and judged as it was written.</p>
            }
            @if (superseded().length) {
              <p class="note">Earlier this season the board asked for something else, and said why it changed:
                @for (o of superseded(); track o.id) { <em>{{ o.text }}</em><span>. </span> }
              </p>
            }
            <p class="note">Each objective was set from where your squad's strength ranked when the season began, and it is kept as it
              was set: signing or selling a player afterwards does not move it. Every result moves confidence by how it compares with
              what a squad like yours should take; the final league position counts most, and the cups a little.</p>
          </section>
        </div>
      }
    </div>
  `,
  styles: `
    .board-screen { min-height: 0; }
    .board-row { display: grid; grid-template-columns: minmax(0, 1fr) minmax(300px, .75fr); gap: 18px; align-items: start; }
    .board-row > .panel { display: flex; flex-direction: column; gap: 12px; }
    .board-row .head { display: flex; align-items: center; gap: 10px; }
    .board-row .spacer { flex: 1; }
    .board-row .muted { color: var(--faint); font-size: 12px; }

    .asks-list { display: grid; grid-template-columns: repeat(auto-fill, minmax(260px, 1fr)); gap: 10px; }
    .ask-card { padding: 12px 14px; border-radius: 12px; background: rgba(255, 255, 255, .03); border: 1px solid var(--line);
      display: block; width: 100%; text-align: left; color: inherit; font: inherit; cursor: pointer; }
    .ask-card:hover, .ask-card:focus-visible { border-color: var(--accent); background: rgba(245, 184, 61, .07); outline: none; }
    .ask-card .line { display: flex; justify-content: space-between; align-items: baseline; gap: 10px; }
    .ask-card .line b { font-weight: 600; font-size: 14px; }
    .ask-card .line.sub { margin-top: 6px; font-size: 12px; }
    .ask-card .pri { font-size: 10px; font-weight: 700; letter-spacing: .1em; padding: 2px 7px; border-radius: 5px; }
    .ask-card .bar { height: 5px; border-radius: 3px; background: rgba(255, 255, 255, .06); margin-top: 8px; overflow: hidden; }
    .ask-card .bar i { display: block; height: 100%; border-radius: 3px; }

    /* the chairman writes on paper */
    .letters header { display: flex; flex-direction: column; }
    .letters .club { font: 700 23px var(--heading); }
    .letters .office { font: 600 10px var(--body-font); text-transform: uppercase; letter-spacing: .14em; color: var(--paper-muted); }
    .letters .to { margin: 0 0 2px; font-style: italic; }
    .letters .heading { margin: 0 0 10px; color: var(--paper-red); font: 700 17px var(--heading); letter-spacing: .04em; }
    .letters .letter { display: flex; gap: 14px; align-items: baseline; border-bottom: 1px dashed var(--paper-line); padding: 7px 0; }
    .letters .letter p { margin: 0; flex: 1; }
    .letters .when { font-family: var(--serif); font-size: 12.5px; color: var(--paper-muted); white-space: nowrap; }
    .letters .quiet { color: var(--paper-muted); font-style: italic; }
    .letters .from { margin-top: 20px; }

    /* what the board asked for: one row an objective, the ask large and its reasoning under it */
    .objectives .asks { list-style: none; margin: 0; padding: 0; }
    .objectives li { display: grid; grid-template-columns: 200px minmax(0, 1fr) 150px; gap: 16px; align-items: start;
      padding: 13px 0; border-bottom: 1px solid var(--row-line); }
    .objectives li:last-child { border-bottom: 0; }
    .objectives .where { display: flex; flex-direction: column; gap: 5px; }
    .objectives .where b { font: 700 15px var(--heading); text-transform: uppercase; letter-spacing: .02em; }
    .objectives .kind { align-self: start; font: 600 9.5px var(--body-font); text-transform: uppercase; letter-spacing: .1em;
      padding: 2px 7px; color: var(--accent-ink); background: var(--accent); }
    .objectives .kind.k-cup { background: var(--cyan); color: #04202a; }
    .objectives .kind.k-continental { background: var(--purple); color: #fff; }
    .objectives .kind.k-finance { background: var(--good); color: #052612; }
    .objectives .ask b.words { display: block; font: 700 20px/1.2 var(--heading); color: var(--text); }
    .objectives .detail { margin: 5px 0 0; font-size: 13px; color: var(--muted); }
    .objectives .detail.why { color: var(--warning); font-style: italic; }
    .objectives .how { display: flex; flex-direction: column; gap: 6px; align-items: flex-end; text-align: right; }
    .objectives .how small { font-size: 12px; color: var(--faint); }
    .objectives .chip.open { background: var(--panel-3); color: var(--muted); }
    .objectives li.met .ask b.words { color: var(--good); }
    .objectives li.missed .ask b.words { color: var(--loss); }

    @media (max-width: 1200px) { .board-row { grid-template-columns: minmax(0, 1fr); } }
    @media (max-width: 900px) { .objectives li { grid-template-columns: minmax(0, 1fr); } .objectives .how { align-items: flex-start; text-align: left; } }
  `,
})
export class ClubPage extends CareerPage {
  protected override readonly hints = 'A Why they asked · ✥ Objectives · LT / RT Sections';
  private readonly dialog = inject(MatDialog);

  /** A on an objective: the board's words for it in full, in a popup. */
  protected async why(id: number) {
    const list = this.asked();
    const at = list.findIndex(o => o.id === id);
    if (at < 0) return;
    const ref = openCareerDialog<ObjectiveDialog, ObjectiveData, void>(this.dialog, ObjectiveDialog,
      { objectives: list, at, season: this.season() }, { width: 'min(760px, 92vw)', autoFocus: '[data-close]' });
    await firstValue(ref.afterClosed());
    padFocus(`.asks-list [data-obj="${id}"]`, { take: true });
  }

  /** LT / RT: the objectives and the letters, then what the board asked for in full. */
  protected override tabStep(step: number) {
    return sectionStep('.board-screen fl-club-hero, .board-screen .board-row, .board-screen .objectives', step);
  }
  protected readonly club = signal<ClubView | null>(null);
  protected readonly inbox = signal<Message[]>([]);
  protected readonly money = money;
  protected readonly day = day;
  protected readonly confidenceColour = confidenceColour;
  protected readonly season = computed(() => this.state.info()?.season ?? '');

  /** Everything still being asked of you, league first, then the cups and Europe. */
  protected readonly asked = computed(() =>
    (this.club()?.board.objectives ?? []).filter(o => o.outcome !== 'superseded'));

  /** What was asked before the league changed shape under it, kept so the season reads straight. */
  protected readonly superseded = computed(() =>
    (this.club()?.board.objectives ?? []).filter(o => o.outcome === 'superseded'));

  /** The board's asks as cards: how far each has got, and how hard it is pressing. */
  protected readonly objectiveCards = computed(() =>
    this.asked().map(o => {
      const met = o.outcome === 'met';
      const missed = o.outcome === 'missed';
      // a place objective is measured against the place; a money one against the money
      const progress = met ? 100
        : missed ? 100
        : o.result != null && o.target > 0 ? Math.max(4, Math.min(100, Math.round((o.result / o.target) * 100)))
        : 8;
      const colour = met ? '#3DD9C1' : missed ? '#FF8C97' : progress >= 70 ? '#3DD9C1' : progress >= 40 ? '#F5B83D' : '#FFA27A';
      const priority = o.kind === 'league' ? 'HIGH' : o.kind === 'finance' ? 'HIGH' : 'MEDIUM';
      const tint: Record<string, [string, string]> = {
        HIGH: ['rgba(255,107,122,.15)', '#FF8C97'], MEDIUM: ['rgba(245,184,61,.15)', '#F5B83D'],
      };
      return {
        id: o.id, title: o.text, detail: o.detail || o.name,
        status: met ? 'Done' : missed ? 'Missed' : o.resultText ?? 'Open',
        progress, colour, priority, priorityBg: tint[priority][0], priorityFg: tint[priority][1],
      };
    }));

  protected kindName(kind: string): string {
    return kind === 'league' ? 'League' : kind === 'cup' ? 'Cup' : kind === 'finance' ? 'Money' : 'Europe';
  }

  /** What the board itself has said, which is the letter on the desk rather than the whole inbox. */
  protected readonly letters = computed(() =>
    this.inbox().filter(m => m.kind === 'board' || m.kind === 'finance').slice(0, 8));

  protected async load() {
    const [club, inbox] = await Promise.all([this.api.club(), this.api.inbox()]);
    this.club.set(club);
    this.inbox.set(inbox);
    padFocus('.asks-list [data-pad-row]');
  }
}
