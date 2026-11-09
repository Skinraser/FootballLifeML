import { Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { Notify } from '@ui/core/notify';
import { CareerApi } from '../core/career-api';
import { CareerState } from '../core/career-state';
import { TalkView } from '../core/models';

/** The four things there are to say, in the order they escalate. */
const TONES = [
  { key: 'calm', label: 'Say nothing much' },
  { key: 'encourage', label: 'Tell them they can win it' },
  { key: 'demand', label: 'Tell them what you expect' },
  { key: 'blast', label: 'Tear into them' },
] as const;

/**
 * What you say to them before kick-off (docs/dressing-room.md). It reaches the pitch through
 * morale, which the duels already read, so a talk that lands is felt the way good form is.
 *
 * It is said once per match, and once it has been said this shows who took it how — which is the
 * only way to learn what your squad answers to.
 */
@Component({
  selector: 'fl-team-talk',
  imports: [MatButtonModule],
  template: `
    <h3 class="section">Before kick-off</h3>
    @if (said(); as t) {
      <p class="note">You have spoken to them: <b>{{ t.title }}</b>.</p>
      @if (t.reactions.length > 0) {
        <p class="note">{{ summary() }}</p>
        <div class="took">
          @for (r of moved(); track r.playerId) {
            <span class="one" [class]="r.took">{{ r.player }}<i>{{ r.person }}</i></span>
          }
        </div>
      }
    } @else {
      <p class="note">
        A word before they go out. It is worth a point or two of mood either way, and which way
        depends on the man — the young need telling they are good enough, a professional hears a
        standard where anybody else hears a complaint, and tearing into them only works on a squad
        built to take it. It is said once.
      </p>
      <div class="actions">
        @for (tone of tones; track tone.key) {
          <button matButton="tonal" [disabled]="busy()" (click)="say(tone.key)">{{ tone.label }}</button>
        }
      </div>
    }
  `,
  styles: `
    .took { display: flex; flex-wrap: wrap; gap: 6px; padding: 4px 0 2px; }
    .one {
      display: inline-flex; flex-direction: column; padding: 4px 9px; border-radius: 7px; font-size: 12px;
      background: var(--panel-2, rgba(255, 255, 255, 0.04)); border: 1px solid rgba(255, 255, 255, 0.08);
    }
    .one i { font-style: normal; font-size: 10.5px; opacity: .6; }
    .one.lifted { color: var(--win); border-color: color-mix(in srgb, var(--win) 40%, transparent); }
    .one.stung { color: var(--loss); border-color: color-mix(in srgb, var(--loss) 40%, transparent); }
  `,
})
export class TeamTalk {
  private readonly api = inject(CareerApi);
  private readonly notify = inject(Notify);
  private readonly state = inject(CareerState);

  /** The match it is about; changing it loads what was said about that one. */
  readonly fixtureId = input.required<number>();

  protected readonly tones = TONES;
  protected readonly said = signal<TalkView | null>(null);
  protected readonly busy = signal(false);

  /** The men it moved, either way; the unmoved are the majority and say nothing worth drawing. */
  protected readonly moved = computed(() => (this.said()?.reactions ?? []).filter(r => r.took !== 'unmoved'));

  protected readonly summary = computed(() => {
    const all = this.said()?.reactions ?? [];
    const count = (took: string) => all.filter(r => r.took === took).length;
    return `${count('lifted')} lifted, ${count('stung')} stung, ${count('unmoved')} unmoved.`;
  });

  constructor() {
    effect(() => {
      const id = this.fixtureId();
      // the career moving on can only make a talk stale, never change which match this is
      this.state.version();
      untracked(() => void this.load(id));
    });
  }

  private async load(fixtureId: number) {
    // who took it how is worked out as it is said and never written down, so a reload of the same
    // match would throw away the only part worth reading. It is kept until the match changes.
    const have = this.said();
    if (have?.fixtureId === fixtureId && have.reactions.length > 0) return;
    this.said.set(null);
    await this.notify.guard(async () => this.said.set(await this.api.talkFor(fixtureId)));
  }

  protected async say(tone: string) {
    if (this.busy()) return;
    this.busy.set(true);
    try {
      await this.notify.guard(async () => {
        this.said.set(await this.api.teamTalk(this.fixtureId(), tone));
        // their mood is what it changed, and the squad screens read that
        await this.state.changed();
      });
    } finally {
      this.busy.set(false);
    }
  }
}
