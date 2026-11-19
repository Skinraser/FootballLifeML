import { Component, inject, input } from '@angular/core';
import { Crest } from '@ui/shared/crest';
import { money, ordinal } from '../core/format';
import { CareerState } from '../core/career-state';
import { ClubView } from '../core/models';

/**
 * The club across the top of every one of its screens: who you are managing, and the five
 * figures that say where it stands. Board, Finances and Supporters each lead with it, so the
 * screens read as three views of one club rather than three unrelated pages.
 */
@Component({
  selector: 'fl-club-hero',
  imports: [Crest],
  template: `
    @if (club(); as c) {
      <section class="panel hero">
        <fl-crest kind="clubs" [id]="c.id" [name]="c.name" style="--crest-size: 72px" />
        <div class="who">
          <h1>{{ c.name }}</h1>
          <p>{{ c.nation }} · {{ c.competition }} · {{ state.info()?.manager }} in charge</p>
        </div>
        <span class="spacer"></span>
        @for (f of facts(c); track f.key) {
          <div class="fact"><span class="label">{{ f.key }}</span><b class="n" [style.color]="f.colour">{{ f.value }}</b></div>
        }
      </section>
    }
  `,
  styles: `
    /* .panel is a column elsewhere in the app, so the hero says plainly that it is a row */
    .hero { display: flex; flex-direction: row; align-items: center; gap: 24px;
      background: linear-gradient(90deg, rgba(91, 58, 41, .5), var(--panel-2) 45%), var(--card-face); }
    .hero .who h1 { font-size: 36px; }
    .hero .who p { margin: 6px 0 0; font-size: 13px; color: #d8c6b2; }
    .hero .spacer { flex: 1; }
    .hero .fact { padding: 0 20px; border-left: 1px solid var(--line); }
    .hero .fact b { display: block; margin-top: 4px; font-size: 26px; }
    @media (max-width: 1200px) { .hero .fact:nth-last-child(-n + 2) { display: none; } }
  `,
})
export class ClubHero {
  protected readonly state = inject(CareerState);
  readonly club = input<ClubView | null>(null);

  protected facts(c: ClubView) {
    return [
      { key: 'Board', value: c.board.confidence + '%', colour: confidenceColour(c.board.confidence) },
      { key: 'League', value: c.board.position ? ordinal(c.board.position) : '—', colour: 'var(--accent)' },
      { key: 'Squad', value: money(c.finances.squadValue), colour: '#8CC4FF' },
      { key: 'Ground', value: c.finances.stadium.toLocaleString('en-GB'), colour: '#B3A8FF' },
      { key: 'Players', value: String(c.squad), colour: '#6FE6D3' },
    ];
  }
}

/** How much faith the board has, in the three colours the screens read it by. */
export function confidenceColour(value: number): string {
  return value >= 60 ? '#6FE6D3' : value >= 25 ? '#F5B83D' : '#FF8C97';
}
