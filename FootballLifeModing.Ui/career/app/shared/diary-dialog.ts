import { Component, HostListener, effect, inject, signal, untracked } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule } from '@angular/material/dialog';
import { CareerApi } from '../core/career-api';
import { money } from '../core/format';
import { DiaryView } from '../core/models';

/** Which month the diary opens on; none is the latest. */
export interface DiaryData { month?: string | null }

/**
 * The manager's diary (docs/news-and-stories.md, board 81): a month in six parts — the results, who
 * came and went, the supporters, the board, what you said and what came of it, the awards and the
 * stories. Written on the 1st from what the career kept; LB RB (PageUp PageDown) walk the months.
 */
@Component({
  selector: 'fl-diary',
  imports: [MatButtonModule, MatDialogModule],
  template: `
    <header class="head">
      <div class="grow">
        <small class="caps">Your diary</small>
        <h2>{{ d()?.label ?? '…' }}</h2>
        <small>{{ d()?.club ?? '' }}{{ d()?.data?.line ? ' · ' + d()!.data.line : '' }}</small>
      </div>
      @if (d(); as x) {
        <div class="pager">
          <button type="button" class="step" [disabled]="!x.older" (click)="go(x.older)" aria-label="Earlier month">LB</button>
          <button type="button" class="step" [disabled]="!x.newer" (click)="go(x.newer)" aria-label="Later month">RB</button>
        </div>
      }
    </header>
    <mat-dialog-content class="body">
      @if (d(); as x) {
        <div class="grid">
          <section class="card" tabindex="0">
            <span class="label">The results</span>
            @if (x.data.results.items.length) {
              <div class="rec"><b class="h">{{ x.data.results.won }}–{{ x.data.results.drawn }}–{{ x.data.results.lost }}</b>
                <small>{{ x.data.results.goalsFor }}:{{ x.data.results.goalsAgainst }}@if (x.data.results.place) { · {{ ordinal(x.data.results.place) }} in the league }</small></div>
              <div class="form">@for (r of x.data.results.items; track $index) {
                <span class="res" [class]="'res ' + r.result" [title]="r.opponent">{{ r.result }}</span> }</div>
              @for (r of x.data.results.items.slice(0, 6); track $index) {
                <div class="line"><span>{{ r.home ? 'v' : 'at' }} {{ r.opponent }}@if (r.cup) { <em>{{ r.cup }}</em> }</span><b>{{ r.gf }}–{{ r.ga }}</b></div>
              }
            } @else { <p class="faint">No matches this month.</p> }
          </section>
          <section class="card" tabindex="0">
            <span class="label">Who came and went</span>
            @for (m of x.data.moves; track m.playerId) {
              <div class="line"><span><i [class]="m.way"></i>{{ m.name }} <em>{{ m.way === 'in' ? 'from' : 'to' }} {{ m.other }}</em></span>
                <b>{{ m.fee ? money(m.fee) : (m.way === 'in' ? 'Free' : '') }}</b></div>
            } @empty { <p class="faint">Nobody in, nobody out.</p> }
          </section>
          <section class="card" tabindex="0">
            <span class="label">The supporters</span>
            <b class="word">{{ x.data.supporters.word }}</b>
            @for (w of x.data.supporters.why; track $index) { <div class="line"><span>{{ w }}</span></div> }
          </section>
          <section class="card" tabindex="0">
            <span class="label">The board</span>
            <b class="word">{{ x.data.board.word }}</b>
            @for (w of x.data.board.why; track $index) { <div class="line"><span>{{ w }}</span></div> }
          </section>
          <section class="card" tabindex="0">
            <span class="label">What you said</span>
            @for (s of x.data.said.slice(0, 4); track $index) { <p class="quote">{{ s.printed }}</p> }
            @for (j of x.data.judged; track $index) {
              <div class="line"><span>You said you would {{ j.detail }}</span><b [class.good]="j.kept" [class.bad]="!j.kept">{{ j.kept ? 'Kept' : 'Broken' }}</b></div>
            }
            @if (!x.data.said.length && !x.data.judged.length) { <p class="faint">You kept your counsel.</p> }
          </section>
          <section class="card" tabindex="0">
            <span class="label">Awards and stories</span>
            @for (a of x.data.awards; track $index) { <div class="line"><span>{{ a }}</span></div> }
            @for (s of x.data.stories; track $index) { <div class="line"><span>{{ s.headline }}@if (s.ending) { <em>{{ s.ending }}</em> }</span></div> }
            @if (!x.data.awards.length && !x.data.stories.length) { <p class="faint">A month without headlines.</p> }
          </section>
        </div>
      } @else if (failed()) {
        <p class="faint">The diary starts with your first full month in the job.</p>
      } @else {
        <p class="faint">Opening the diary…</p>
      }
    </mat-dialog-content>
    <mat-dialog-actions class="foot">
      <small class="faint">Written on the 1st from what the month held · kept across jobs</small>
      <span class="grow"></span>
      <button matButton="filled" mat-dialog-close cdkFocusInitial>Got it</button>
    </mat-dialog-actions>
  `,
  styles: `
    :host { display: flex; flex-direction: column; max-height: 92vh; }
    .grow { flex: 1; min-width: 0; }
    .faint { color: var(--faint); margin: 0; font-size: 13px; }
    .caps { font-weight: 700; letter-spacing: .12em; text-transform: uppercase; }
    .h { font-family: var(--heading); font-weight: 700; }
    .label { display: block; font: 600 11px var(--body-font); text-transform: uppercase; letter-spacing: .16em; color: var(--faint); margin-bottom: 4px; }
    .head { display: flex; align-items: flex-start; gap: 20px; padding: 22px 28px 14px; border-bottom: 1px solid var(--line); }
    .head h2 { margin: 4px 0 2px; font: 700 30px/1.08 var(--heading); }
    .head small { display: block; font-size: 12px; color: var(--faint); }
    .pager { display: flex; gap: 8px; }
    .step { min-width: 32px; height: 28px; border-radius: 8px; background: var(--fill); border: 1px solid var(--line-strong);
      color: var(--text); font: 700 11px var(--body-font); cursor: pointer; }
    .step:disabled { opacity: .35; cursor: default; }
    .body.mat-mdc-dialog-content { max-height: none; padding: 16px 28px; }
    .grid { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 14px; }
    .card { padding: 12px 14px; border-radius: 12px; background: rgba(255, 255, 255, .03); border: 1px solid var(--line);
      display: flex; flex-direction: column; gap: 4px; min-width: 0; }
    .card:focus { outline: none; border-color: var(--accent); box-shadow: 0 0 0 5px var(--accent-soft); }
    .rec b { font-size: 30px; } .rec small { display: block; color: var(--faint); font-size: 12px; }
    .form { display: flex; gap: 4px; flex-wrap: wrap; margin: 4px 0; }
    .res { width: 22px; height: 22px; border-radius: 6px; display: grid; place-items: center; font: 800 11px var(--heading); }
    .res.W { background: rgba(61, 217, 193, .18); color: #6FE6D3; } .res.D { background: rgba(255, 255, 255, .08); color: var(--muted); }
    .res.L { background: rgba(255, 107, 122, .18); color: #FF8C97; }
    .line { display: flex; justify-content: space-between; gap: 10px; font-size: 13px; padding: 3px 0; color: var(--text-2); }
    .line em { font-style: normal; color: var(--faint); margin-left: 6px; }
    .line b { white-space: nowrap; color: var(--text); } .line b.good { color: #6FE6D3; } .line b.bad { color: #FF8C97; }
    .line i { display: inline-block; width: 8px; height: 8px; border-radius: 50%; margin-right: 8px; }
    .line i.in { background: var(--good); } .line i.out { background: var(--loss); }
    .word { font: 700 20px var(--heading); }
    .quote { margin: 0; font-family: var(--serif); font-size: 13px; line-height: 1.5; color: #c9d0dc; }
    .foot { display: flex; gap: 10px; align-items: center; padding: 12px 28px 18px; border-top: 1px solid var(--line); }
    .foot small { font-size: 12px; }
  `,
})
export class DiaryDialog {
  private readonly api = inject(CareerApi);
  private readonly data = inject<DiaryData>(MAT_DIALOG_DATA);
  private readonly month = signal<string | null>(this.data?.month ?? null);
  protected readonly d = signal<DiaryView | null>(null);
  protected readonly failed = signal(false);
  protected readonly money = money;

  constructor() {
    effect(() => {
      const m = this.month();
      untracked(() => {
        this.failed.set(false);
        void this.api.diary(m ?? undefined)
          .then(v => { if (this.month() === m) this.d.set(v); })
          .catch(() => { if (this.month() === m) this.failed.set(true); });
      });
    });
  }

  @HostListener('keydown.pageup', ['$event']) protected earlier(ev: Event) { ev.preventDefault(); this.go(this.d()?.older ?? null); }
  @HostListener('keydown.pagedown', ['$event']) protected later(ev: Event) { ev.preventDefault(); this.go(this.d()?.newer ?? null); }

  protected go(m: string | null) { if (m) this.month.set(m); }

  protected ordinal(n: number) {
    const s = ['th', 'st', 'nd', 'rd'], v = n % 100;
    return n + (s[(v - 20) % 10] ?? s[v] ?? s[0]);
  }
}
