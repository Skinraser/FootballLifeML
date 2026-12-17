import { Component, computed, input } from '@angular/core';

/**
 * A facility's level as a ring cut into ten parts, one for each level, the lit parts its level,
 * with a gold tick on the rim for the league's average (docs/facilities-plan.md, part 4). For the
 * ground, `fill` lights the ring to how full it is instead. What goes in the middle is the caller's.
 */
@Component({
  selector: 'fl-facility-ring',
  template: `
    <svg [attr.viewBox]="'0 0 ' + size() + ' ' + size()" [attr.width]="size()" [attr.height]="size()" aria-hidden="true">
      <g [attr.transform]="'rotate(-90 ' + c() + ' ' + c() + ')'">
        @for (s of parts(); track s.i) {
          <circle [attr.cx]="c()" [attr.cy]="c()" [attr.r]="r()" fill="none" stroke="rgba(255,255,255,.08)" [attr.stroke-width]="thick()"
                  [attr.stroke-dasharray]="s.track" [attr.stroke-dashoffset]="s.offset" />
          @if (s.lit > 0) {
            <circle [attr.cx]="c()" [attr.cy]="c()" [attr.r]="r()" fill="none" [attr.stroke]="colour()" [attr.stroke-width]="thick()"
                    [attr.stroke-dasharray]="s.lit + ' ' + circumference()" [attr.stroke-dashoffset]="s.offset" />
          }
        }
      </g>
      @if (tick(); as t) {
        <line [attr.x1]="t.x1" [attr.y1]="t.y1" [attr.x2]="t.x2" [attr.y2]="t.y2" stroke="#f5b83d" stroke-width="3" stroke-linecap="round" />
      }
    </svg>
    <div class="in"><ng-content /></div>
  `,
  styles: `
    :host { position: relative; display: inline-block; flex: none; }
    svg { display: block; }
    .in { position: absolute; inset: 0; display: flex; flex-direction: column; align-items: center; justify-content: center; }
  `,
})
export class FacilityRing {
  readonly level = input(0);
  readonly colour = input('#3DD9C1');
  readonly size = input(140);
  /** The league's average level, marked on the rim; none for no mark. */
  readonly average = input<number | null>(null);
  /** 0–1: light the ring to a share instead of a level (the ground, how full it is). */
  readonly fill = input<number | null>(null);

  protected readonly c = computed(() => this.size() / 2);
  protected readonly thick = computed(() => this.size() > 100 ? 12 : 8);
  protected readonly r = computed(() => this.size() / 2 - (this.size() > 100 ? 16 : 10));
  protected readonly circumference = computed(() => 2 * Math.PI * this.r());

  protected readonly parts = computed(() => {
    const C = this.circumference();
    const seg = C / 10;
    const gap = this.size() > 100 ? 6 : 4;
    const fill = this.fill();
    return Array.from({ length: 10 }, (_, i) => {
      const share = fill != null ? Math.max(0, Math.min(1, fill * 10 - i)) : i < this.level() ? 1 : 0;
      return { i, track: `${seg - gap} ${C - seg + gap}`, offset: -i * seg - gap / 2, lit: (seg - gap) * share };
    });
  });

  protected readonly tick = computed(() => {
    const avg = this.average();
    if (avg == null) return null;
    const a = (avg / 10) * 2 * Math.PI - Math.PI / 2;
    const r1 = this.r() + this.thick() / 2 + 1;
    const r2 = this.r() + this.thick() / 2 + 8;
    const c = this.c();
    return { x1: c + r1 * Math.cos(a), y1: c + r1 * Math.sin(a), x2: c + r2 * Math.cos(a), y2: c + r2 * Math.sin(a) };
  });
}
