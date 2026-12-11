import { Component, computed, inject, input } from '@angular/core';
import { Router } from '@angular/router';
import { Crest } from '@ui/shared/crest';
import { Dugout, Wdl } from '../core/models';

/** "W2 D0 L1", the way a record against you is read. */
export function wdl(r: Wdl | null | undefined): string {
  return r ? `W${r.w} D${r.d} L${r.l}` : '—';
}

/** A man's initials for his disc: "Lukas Verbeeck" → "LV". */
export function initials(name: string | null | undefined): string {
  const words = (name ?? '').split(/\s+/).filter(Boolean);
  if (words.length === 0) return '?';
  return ((words[0][0] ?? '') + (words.length > 1 ? words[words.length - 1][0] : '')).toUpperCase();
}

/** "Jul 2024" from an ISO day. */
export function monthYear(iso: string | null | undefined): string {
  if (!iso) return '—';
  return new Date(iso.slice(0, 10) + 'T12:00:00').toLocaleDateString('en-GB', { month: 'short', year: 'numeric' });
}

/** Opens a manager's own page. */
export function openManager(router: Router, id: number | null | undefined) {
  if (id) void router.navigate(['/world/manager'], { queryParams: { id } });
}

/** The tag colours the manager screens share. */
export const MANAGER_STYLES = `
  .face { display: grid; flex: none; width: 56px; height: 56px; padding: 2px; border-radius: 50%;
    background: conic-gradient(from 220deg, #5AA9FF, rgba(255,255,255,.25), #5AA9FF); }
  .face > span { border-radius: 50%; display: grid; place-items: center; background: radial-gradient(circle at 35% 30%, #26304a, #121a2c);
    font: 700 19px var(--heading); color: var(--text); }
  .face.ex { background: conic-gradient(from 220deg, #8B7CFF, rgba(255,255,255,.25), #8B7CFF); }
  .kk { font: 600 10.5px var(--body-font); letter-spacing: .14em; text-transform: uppercase; color: var(--faint); }
  .style-tile { padding: 12px 14px; border-radius: 12px; background: var(--info-soft); border: 1px solid rgba(90, 169, 255, .3); }
  .style-tile .kk { color: #8cc4ff; }
  .style-tile b { display: block; font: 700 20px var(--heading); margin: 2px 0; }
  .style-tile p { margin: 0; color: var(--muted); font-size: 12.5px; }
  .tiles2 { display: grid; grid-template-columns: 1fr 1fr; gap: 8px; }
  .tiles2 > div { padding: 10px 12px; border-radius: 10px; background: var(--fill); border: 1px solid var(--line); min-width: 0; }
  .tiles2 b { display: block; font: 700 17px var(--heading); margin-top: 2px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
  .tag { display: inline-block; padding: 3px 9px; border-radius: 7px; font-size: 11px; font-weight: 700; letter-spacing: .04em; white-space: nowrap;
    background: var(--fill); color: var(--muted); }
  .tag.good { background: var(--good-soft); color: var(--good); }
  .tag.gold { background: var(--accent-soft); color: var(--accent); }
  .tag.bad { background: var(--danger-soft); color: #ff8c97; }
  .tag.warn { background: var(--accent-soft); color: var(--accent); }
  .tag.info { background: var(--info-soft); color: #8cc4ff; }
  .tag.purple { background: var(--purple-soft, rgba(139,124,255,.16)); color: #b3a8ff; }
  .tags { display: flex; gap: 6px; flex-wrap: wrap; }
`;

/**
 * The man in a club's dugout, as a panel: who he is, how his sides play, and what he has done
 * against you. On a club's page it says how long he has had the job and what the board thinks;
 * on match day it says how to play him.
 */
@Component({
  selector: 'fl-manager-card',
  imports: [Crest],
  template: `
    @if (m(); as m) {
      <div class="head">
        <span class="kk">{{ match() ? 'The other dugout' : 'The dugout' }}</span>
        <span class="spacer"></span>
        @if (!match() && m.board) { <span class="tag" [class]="'tag ' + (m.boardTone ?? '')">Board {{ m.board }}</span> }
      </div>
      @if (m.managerId) {
        <button class="name" (click)="open()" title="His page">
          <span class="face" [class.ex]="m.exPlayer"><span>{{ initials(m.name) }}</span></span>
          <div>
            <b>{{ m.name }}</b>
            <small>
              @if (m.nationId) { <fl-crest kind="nations" [id]="m.nationId" [name]="m.nation ?? ''" style="--crest-size: 13px" /> }
              {{ line() }}
            </small>
          </div>
        </button>
      } @else {
        <p class="muted">Between managers: a caretaker keeps the last man's way of playing.</p>
      }
      @if (!match()) {
        <div class="style-tile"><span class="kk">How his sides play</span><b>{{ m.style }} · {{ m.formation }}</b><p>{{ m.how }}</p></div>
      }
      @if (m.managerId) {
        <div class="tiles2">
          @if (match()) {
            <div><span class="kk">Against you</span><b>{{ wdl(m.against) }}</b></div>
            <div><span class="kk">Last time</span><b [title]="m.lastTime ?? ''">{{ m.lastTime ?? 'Never met' }}</b></div>
          } @else {
            <div><span class="kk">In charge</span><b>since {{ monthYear(m.since) }}</b></div>
            <div><span class="kk">Record here</span><b>{{ wdl(m.record) }}</b></div>
            <div><span class="kk">Titles here</span><b>{{ m.titlesHere }}</b></div>
            <div><span class="kk">Against you</span><b>{{ wdl(m.against) }}</b></div>
          }
        </div>
      }
      @if (match() && m.read) { <p class="read">{{ m.read }}</p> }
    }
  `,
  styles: `
    :host { display: flex; flex-direction: column; gap: 12px; }
    .head { display: flex; align-items: center; gap: 8px; }
    .spacer { flex: 1; }
    .name { all: unset; cursor: pointer; display: flex; align-items: center; gap: 14px; border-radius: 12px; }
    .name:focus-visible { outline: 2px solid var(--accent); outline-offset: 3px; }
    .name b { display: block; font: 700 22px/1.1 var(--heading); }
    .name small { display: flex; align-items: center; gap: 6px; color: var(--muted); font-size: 12.5px; margin-top: 4px; }
    .muted { color: var(--muted); font-size: 12.5px; margin: 0; }
    .read { margin: 0; color: var(--muted); font-size: 12.5px; line-height: 1.45; }
    ${MANAGER_STYLES}
  `,
})
export class ManagerCard {
  private readonly router = inject(Router);
  readonly dugout = input<Dugout | null>(null);
  /** On match day: the opponent's man, with the last meeting and how to play him. */
  readonly match = input(false);
  protected readonly m = computed(() => this.dugout());
  /** The line under his name: where he is from and his age and past, or on match day his style and shape. */
  protected readonly line = computed(() => {
    const m = this.m();
    if (!m) return '';
    const parts = this.match() ? [m.nation, m.style, 'plays a ' + m.formation] : [m.nation, m.age, m.was];
    return parts.filter(x => x !== null && x !== undefined && x !== '').join(' · ');
  });
  protected readonly wdl = wdl;
  protected readonly initials = initials;
  protected readonly monthYear = monthYear;

  open() {
    openManager(this.router, this.m()?.managerId);
  }
}
