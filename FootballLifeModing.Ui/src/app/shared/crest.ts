import { ChangeDetectionStrategy, Component, computed, input, signal } from '@angular/core';

/**
 * A club crest, league badge or country flag from data/badges, drawn by our own id. When there
 * is no picture — nothing downloaded, or nothing found for that club — the initials are drawn
 * instead, in a colour of the name's own, so a list never has holes in it.
 */
@Component({
  selector: 'fl-crest',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (src(); as src) {
      <img [src]="src" [alt]="name()" (error)="failed.set(key() + '@' + version())" loading="lazy" [class.flag]="kind() === 'nations'" />
    } @else {
      <span class="initials" [style.background]="colour()" [title]="name()">{{ initials() }}</span>
    }
  `,
  styles: `
    :host { display: inline-flex; align-items: center; justify-content: center; width: var(--crest-size, 22px); height: var(--crest-size, 22px); flex: none; }
    img { max-width: 100%; max-height: 100%; object-fit: contain; }
    img.flag { border-radius: 2px; box-shadow: 0 0 0 1px rgba(255, 255, 255, .15); }
    .initials { display: flex; align-items: center; justify-content: center; width: 100%; height: 100%; border-radius: 50%;
      font: 700 calc(var(--crest-size, 22px) * .4) var(--heading, inherit); color: #fff; letter-spacing: -.02em; text-shadow: 0 1px 1px rgba(0,0,0,.35); }
  `,
})
export class Crest {
  readonly kind = input.required<'nations' | 'competitions' | 'clubs' | 'cups'>();
  readonly id = input.required<number | null | undefined>();
  readonly name = input('');
  /** Bumped after new pictures are downloaded, so the browser asks for them again. */
  readonly version = input(0);

  protected readonly failed = signal('');
  protected readonly key = computed(() => `${this.kind()}/${this.id()}`);
  protected readonly src = computed(() => {
    const id = this.id();
    const v = this.version();
    return id && this.failed() !== `${this.key()}@${v}` ? `/api/badges/${this.kind()}/${id}${v ? `?v=${v}` : ''}` : null;
  });

  protected readonly initials = computed(() => {
    const words = this.name().replace(/[^\p{L}\p{N} ]/gu, ' ').split(' ').filter(w => w.length > 1);
    return (words.length > 1 ? words[0][0] + words[1][0] : (words[0] ?? '?').slice(0, 2)).toUpperCase();
  });

  /** A steady colour per name, so the same club is always the same shade. */
  protected readonly colour = computed(() => {
    let hash = 0;
    for (const ch of this.name()) hash = (hash * 31 + ch.charCodeAt(0)) | 0;
    const hue = Math.abs(hash) % 360;
    return `linear-gradient(145deg, hsl(${hue} 55% 42%), hsl(${(hue + 28) % 360} 52% 28%))`;
  });
}
