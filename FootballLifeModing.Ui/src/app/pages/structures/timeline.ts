import { Component, computed, input } from '@angular/core';

export type SpanKind = 'league' | 'playoff' | 'window' | 'elsewhere';
export interface TimelineSpan { from: string; to: string; kind: SpanKind; text: string; }
export interface TimelineDot { date: string; title: string; big?: boolean; }
export interface TimelineRow { label: string; sub?: string; spans: TimelineSpan[]; dots?: TimelineDot[]; }

const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];
const day = (d: string) => Date.parse(d + 'T00:00:00Z');

/**
 * A season drawn month by month: one row per competition, a bar for each part of it played over
 * time (a group, a phase, a transfer window), a dot for each one-day event (a cup round). Bars and
 * dots are placed by their dates between the season's start and end.
 */
@Component({
  selector: 'app-timeline',
  template: `
    <div class="scroll">
      <div class="tl">
        <div class="months">
          <span class="label"></span>
          <div class="track">
            @for (m of months(); track m.at) { <span class="month" [style.left.%]="m.at">{{ m.name }}</span> }
          </div>
        </div>
        @for (r of placed(); track $index) {
          <div class="row">
            <span class="label">{{ r.label }}@if (r.sub) { <small>{{ r.sub }}</small> }</span>
            <div class="track">
              @for (m of months(); track m.at) { <i class="tick" [style.left.%]="m.at"></i> }
              @for (s of r.spans; track $index) {
                <span class="span" [attr.data-kind]="s.kind" [style.left.%]="s.left" [style.width.%]="s.width" [title]="s.title">{{ s.text }}</span>
              }
              @for (d of r.dots; track $index) {
                <span class="dot" [class.big]="d.big" [style.left.%]="d.left" [title]="d.title"></span>
              }
            </div>
          </div>
        }
      </div>
    </div>
  `,
  styles: `
    :host { display: block; }
    .scroll { overflow-x: auto; }
    .tl { min-width: 720px; display: flex; flex-direction: column; gap: 7px; }
    .months, .row { display: grid; grid-template-columns: 170px minmax(0, 1fr); align-items: center; gap: 10px; }
    .label { font-size: 13px; font-weight: 600; display: flex; flex-direction: column; min-width: 0;
      small { font-weight: 400; color: var(--muted); font-size: 11px; } }
    .track { position: relative; height: 30px; }
    .months .track { height: 18px; }
    .month { position: absolute; top: 0; font-size: 11px; color: var(--muted); }
    .tick { position: absolute; top: 0; bottom: 0; width: 1px; background: var(--line); }
    .span { position: absolute; top: 2px; bottom: 2px; border-radius: 7px; padding: 0 8px; font-size: 12px; line-height: 26px;
      white-space: nowrap; overflow: hidden; text-overflow: ellipsis; min-width: 6px; box-sizing: border-box;
      background: rgba(96, 165, 250, .16); border: 1px solid rgba(96, 165, 250, .45); color: #dbeafe; }
    .span[data-kind='playoff'] { background: rgba(251, 146, 60, .16); border-color: rgba(251, 146, 60, .6); color: #fed7aa; }
    .span[data-kind='window'] { background: rgba(167, 139, 250, .16); border-color: rgba(167, 139, 250, .5); color: #ede9fe; }
    .span[data-kind='elsewhere'] { background: rgba(96, 165, 250, .06); border: 1px dashed #60a5fa; color: #bfdbfe; }
    .dot { position: absolute; top: 50%; width: 12px; height: 12px; margin: -6px 0 0 -6px; border-radius: 50%;
      background: var(--warning); border: 2px solid var(--panel); }
    .dot.big { width: 16px; height: 16px; margin: -8px 0 0 -8px; background: #fde047; }
  `,
})
export class Timeline {
  readonly start = input.required<string>();
  readonly end = input.required<string>();
  readonly rows = input.required<TimelineRow[]>();

  private readonly range = computed(() => {
    const a = day(this.start()), b = day(this.end());
    return { a, len: Math.max(1, b - a) };
  });

  private at(d: string) {
    const { a, len } = this.range();
    return Math.min(100, Math.max(0, ((day(d) - a) / len) * 100));
  }

  /** The first day of each month in the season, where its label goes. */
  protected readonly months = computed(() => {
    const out: { name: string; at: number }[] = [];
    const start = new Date(this.start() + 'T00:00:00Z');
    const end = day(this.end());
    const d = new Date(Date.UTC(start.getUTCFullYear(), start.getUTCMonth(), 1));
    if (d.getTime() < start.getTime()) d.setUTCMonth(d.getUTCMonth() + 1);
    while (d.getTime() <= end) {
      out.push({ name: MONTHS[d.getUTCMonth()], at: this.at(d.toISOString().slice(0, 10)) });
      d.setUTCMonth(d.getUTCMonth() + 1);
    }
    return out;
  });

  protected readonly placed = computed(() => this.rows().map(r => ({
    ...r,
    spans: r.spans.filter(s => s.from && s.to).map(s => {
      const left = this.at(s.from);
      // a one-day span still shows as a short bar
      const width = Math.max(1.4, this.at(s.to) - left);
      return { ...s, left: Math.min(left, 100 - width), width, title: `${s.text}: ${s.from} – ${s.to}` };
    }),
    dots: (r.dots ?? []).filter(d => d.date).map(d => ({ ...d, left: this.at(d.date), title: `${d.title}: ${d.date}` })),
  })));
}
