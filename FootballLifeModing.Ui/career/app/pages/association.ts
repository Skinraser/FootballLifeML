import { Component, computed, signal } from '@angular/core';
import { day } from '../core/format';
import { NationBoardView, NationObjective } from '../core/models';
import { CareerPage } from '../shared/career-page';
import { confidenceColour } from '../shared/club-hero';
import { padFocus, sectionStep } from '../shared/pad-list';

/**
 * Your country's board: the association. Like a club's board it says what it expects before each
 * campaign — a qualifying campaign, a finals tournament, a Nations League — a month before it
 * starts, and judges the campaign against that when it is over (CareerGame.NationBoard).
 */
@Component({
  selector: 'fl-association',
  template: `
    <div class="screen no-tabs association">
      @if (board(); as b) {
        <div class="scroll-all">
          <section class="panel standing">
            <div class="who">
              <span class="k">The association</span>
              <h1>{{ b.name }}</h1>
              <p class="muted">In charge since {{ day(b.since) }}</p>
            </div>
            <div class="conf">
              <span class="k">Confidence</span>
              <b [style.color]="colour(b.confidence)">{{ b.confidence }}%</b>
              <span class="mood" [style.color]="colour(b.confidence)">{{ b.mood }}</span>
              <div class="bar"><i [style.width.%]="b.confidence" [style.background]="colour(b.confidence)"></i></div>
            </div>
            <div class="held">
              <span class="k">Held against you</span>
              <b>{{ heldText(b) }}</b>
              <p class="muted">It changes its manager when the campaigns held against him reach {{ b.patience }}. Each fades by half a year on.</p>
            </div>
          </section>

          <section class="panel rule-purple asks ahead">
            <div class="panel-head"><h2 class="title">What the association expects<span class="sub">campaigns ahead and under way</span></h2></div>
            @for (o of ahead(); track o.id) {
              <button type="button" class="ask" data-pad-row>
                <span class="kind" [class]="'k-' + o.kind">{{ kindName(o.kind) }}</span>
                <div class="what"><b class="name">{{ o.name }}</b><b class="words">{{ o.text }}</b><p class="detail">{{ o.detail }}</p>
                  @if (o.stakes) { <p class="detail stakes" [class.hot]="o.stakes.includes('cost you the job')">{{ o.stakes }}</p> }</div>
                <div class="how"><span class="chip open">Open</span><small>Asked {{ day(o.setOn) }}</small></div>
              </button>
            } @empty {
              <p class="note">Nothing is under way. The association says what it expects of a campaign a month before its first match.</p>
            }
          </section>

          <section class="panel asks judged">
            <div class="panel-head"><h2 class="title">How your campaigns were judged</h2></div>
            @for (o of judged(); track o.id) {
              <button type="button" class="ask" data-pad-row [class.met]="o.outcome === 'met'" [class.missed]="o.outcome === 'missed'">
                <span class="kind" [class]="'k-' + o.kind">{{ kindName(o.kind) }}</span>
                <div class="what"><b class="name">{{ o.name }}</b><b class="words">{{ o.text }}</b>
                  @if (o.resultText) { <p class="detail">{{ b.name }} {{ o.resultText }}.</p> }</div>
                <div class="how">
                  @if (o.outcome === 'met') { <span class="chip good">Met</span> } @else { <span class="chip bad">Missed</span> }
                  <small>{{ weightText(o) }}</small>
                </div>
              </button>
            } @empty {
              <p class="note">No campaign of yours has been judged yet.</p>
            }
          </section>
        </div>
      } @else if (loaded()) {
        <p class="empty-state">You are not managing a country.</p>
      }
    </div>
  `,
  styles: `
    .association { min-height: 0; }
    .k { font: 600 10px var(--body-font); text-transform: uppercase; letter-spacing: .14em; color: var(--faint); }
    .muted { color: var(--faint); font-size: 12.5px; margin: 4px 0 0; }
    .standing { display: grid; grid-template-columns: minmax(0, 1.2fr) minmax(0, 1fr) minmax(0, 1.2fr); gap: 24px; align-items: start; }
    .standing h1 { margin: 4px 0 0; font: 700 28px var(--heading); text-transform: uppercase; }
    .conf, .held, .who { display: flex; flex-direction: column; gap: 4px; }
    .conf b { font: 700 34px var(--heading); line-height: 1; }
    .conf .mood { font-weight: 600; font-size: 13px; }
    .conf .bar { height: 6px; border-radius: 3px; background: rgba(255, 255, 255, .06); overflow: hidden; margin-top: 6px; }
    .conf .bar i { display: block; height: 100%; }
    .held b { font: 700 20px var(--heading); }
    .asks { display: flex; flex-direction: column; margin-top: 18px; }
    .ask { display: grid; grid-template-columns: 120px minmax(0, 1fr) 170px; gap: 16px; align-items: start; text-align: left;
      padding: 13px 10px; border: 0; border-bottom: 1px solid var(--row-line); background: none; color: inherit; font: inherit; }
    .ask:last-child { border-bottom: 0; }
    .ask:focus-visible, .ask:hover { background: rgba(245, 184, 61, .07); outline: none; }
    .kind { align-self: start; justify-self: start; font: 600 9.5px var(--body-font); text-transform: uppercase; letter-spacing: .1em;
      padding: 2px 7px; color: var(--accent-ink); background: var(--accent); }
    .kind.k-finals { background: var(--purple); color: #fff; }
    .kind.k-nations-league { background: var(--cyan); color: #04202a; }
    .what .name { display: block; font: 700 13px var(--heading); text-transform: uppercase; letter-spacing: .03em; color: var(--muted); }
    .what .words { display: block; font: 700 20px/1.2 var(--heading); margin-top: 2px; }
    .detail { margin: 5px 0 0; font-size: 13px; color: var(--muted); }
    .how { display: flex; flex-direction: column; gap: 6px; align-items: flex-end; text-align: right; }
    .how small { font-size: 12px; color: var(--faint); }
    .detail.stakes { color: var(--warning); font-weight: 600; }
    .detail.stakes.hot { color: var(--loss); }
    .chip.open { background: var(--panel-3); color: var(--muted); }
    .ask.met .words { color: var(--good); }
    .ask.missed .words { color: var(--loss); }
    .note { color: var(--faint); font-size: 13px; }
    @media (max-width: 1100px) { .standing { grid-template-columns: minmax(0, 1fr); } .ask { grid-template-columns: minmax(0, 1fr); } .how { align-items: flex-start; text-align: left; } }
  `,
})
export class AssociationPage extends CareerPage {
  protected override readonly hints = '✥ Campaigns · LT / RT Sections';
  protected readonly board = signal<NationBoardView | null>(null);
  protected readonly loaded = signal(false);
  protected readonly day = day;
  protected readonly colour = confidenceColour;

  protected readonly ahead = computed(() => (this.board()?.objectives ?? []).filter(o => o.outcome === null));
  protected readonly judged = computed(() => (this.board()?.objectives ?? []).filter(o => o.outcome !== null));

  protected override tabStep(step: number) {
    return sectionStep('.association .standing, .association .ahead, .association .judged', step);
  }

  protected kindName(kind: string): string {
    return kind === 'qualifying' ? 'Qualifying' : kind === 'finals' ? 'Finals' : 'Nations League';
  }

  protected heldText(b: NationBoardView): string {
    if (b.disappointment <= 0.005) return b.disappointment < -0.005 ? `Nothing — ${(-b.disappointment).toFixed(2)} in credit` : 'Nothing yet';
    return `${b.disappointment.toFixed(2)} of the ${b.patience} it will stand`;
  }

  protected weightText(o: NationObjective): string {
    if (o.weight === null) return 'Before your time';
    if (Math.abs(o.weight) < 0.005) return 'Counts for nothing';
    return o.weight > 0 ? `Counts ${o.weight.toFixed(2)} against you` : `Counts ${(-o.weight).toFixed(2)} in your favour`;
  }

  protected async load() {
    this.board.set(await this.api.countryBoard());
    this.loaded.set(true);
    padFocus('.association [data-pad-row]');
  }
}
