import { Component, HostListener, computed, effect, inject, signal, untracked } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule } from '@angular/material/dialog';
import { Crest } from '@ui/shared/crest';
import { CareerApi } from '../core/career-api';
import { WorldAwardLine, WorldAwards } from '../core/models';

export interface WorldAwardsData { season?: number | null }

/** What each part of a season is called beside its bar. */
const PARTS: [string, string][] = [
  ['form', 'Form'], ['output', 'Goals and goals made'], ['club', 'Club trophies'], ['league', 'The league'],
  ['continental', 'The run in Europe'], ['international', 'His country'], ['honours', 'Named at home'], ['minutes', 'Minutes'], ['profile', 'Profile'],
];

/**
 * The world's awards of the year (docs/news-and-stories.md, board 83): the Ballon d'Or podium with
 * why each man is there, the shortlist of thirty, Keeper of the year and Manager of the year. Before
 * the night the shortlists are in no order. LB RB (PageUp PageDown) walk the years.
 */
@Component({
  selector: 'fl-world-awards',
  imports: [Crest, MatButtonModule, MatDialogModule],
  template: `
    <header class="head">
      <div class="grow">
        <small class="caps">Ballon d'Or · {{ a()?.label ?? '' }}</small>
        <h2>{{ a()?.revealed ? (podium()[0]?.name ?? '') : 'The shortlist' }}</h2>
        <small>{{ a()?.revealed ? 'Named on 1 December' : 'The winners are named on 1 December' }}</small>
      </div>
      @if (a(); as x) {
        @if (x.seasons.length > 1) {
          <div class="pager">
            <button type="button" class="step" [disabled]="!older()" (click)="go(older())" aria-label="Earlier year">LB</button>
            <button type="button" class="step" [disabled]="!newer()" (click)="go(newer())" aria-label="Later year">RB</button>
          </div>
        }
      }
    </header>
    <mat-dialog-content class="body">
      @if (a(); as x) {
        <div class="cols" [class.pre]="!x.revealed">
          @if (x.revealed) {
          <section class="col">
              <div class="podium">
                @for (p of podium(); track p.place) {
                  <div class="pod" [class.first]="p.place === 1" [class.yours]="p.yours" tabindex="0">
                    <span class="pl h">{{ p.place }}</span>
                    @if (p.clubId) { <fl-crest kind="clubs" [id]="p.clubId" [name]="p.club ?? ''" style="--crest-size: 34px" /> }
                    <b class="h">{{ p.name }}</b><small>{{ p.club }}</small>
                    <p>{{ p.why }}</p>
                  </div>
                }
              </div>
              @if (podium().length && podium()[0].parts; as parts) {
                <span class="label">What won it</span>
                @for (part of PARTS; track part[0]) {
                  <div class="bar"><span>{{ part[1] }}</span><i><em [style.width.%]="(parts[part[0]] ?? 0) * 100"></em></i></div>
                }
              }
          </section>
          }
          <section class="col">
            <span class="label">The shortlist{{ x.revealed ? '' : ' · thirty names, in no order until the night' }}</span>
            <div class="list">
              @for (p of x.ballon; track $index) {
                <div class="row" [class.yours]="p.yours" tabindex="0">
                  <span class="n">{{ x.revealed ? p.place : '' }}</span><b>{{ p.name }}</b><small>{{ p.club }}</small>
                </div>
              }
            </div>
          </section>
          <section class="col">
            @for (block of [{ t: 'Keeper of the year', l: x.keeper }, { t: 'Manager of the year', l: x.manager }]; track block.t) {
              <div class="card">
                <span class="label">{{ block.t }}</span>
                @if (x.revealed && block.l[0]; as w) {
                  <b class="h big">{{ w.name }}</b><small>{{ w.club }}</small><p>{{ w.why }}</p>
                  @for (o of block.l.slice(1, 4); track $index) { <div class="line"><span>{{ o.place }}. {{ o.name }}</span><small>{{ o.club }}</small></div> }
                } @else {
                  @for (o of block.l.slice(0, 6); track $index) { <div class="line"><span>{{ o.name }}</span><small>{{ o.club }}</small></div> }
                  @if (!block.l.length) { <p class="faint">Nobody this year.</p> }
                }
              </div>
            }
          </section>
        </div>
      } @else if (failed()) {
        <p class="faint">The first shortlist comes out on 20 September after your first season.</p>
      } @else {
        <p class="faint">Opening the envelopes…</p>
      }
    </mat-dialog-content>
    <mat-dialog-actions class="foot">
      <small class="faint">Judged on form, goals, trophies, the league, Europe, his country, honours and minutes — never the rating alone</small>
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
    .cols { display: grid; grid-template-columns: minmax(0, 1.4fr) minmax(0, .9fr) minmax(0, 1fr); gap: 18px; }
    .cols.pre { grid-template-columns: minmax(0, 2.3fr) minmax(0, 1fr); }
    .cols.pre .list { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 2px 12px; max-height: none; }
    .cols.pre .row { grid-template-columns: minmax(0, 1fr); gap: 0; } .cols.pre .row .n { display: none; }
    .col { display: flex; flex-direction: column; gap: 10px; min-width: 0; }
    .podium { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 10px; align-items: end; }
    .pod { display: flex; flex-direction: column; align-items: center; gap: 4px; padding: 12px 10px; border-radius: 12px; text-align: center;
      background: rgba(255, 255, 255, .03); border: 1px solid var(--line); }
    .pod.first { border-color: var(--accent-line); background: var(--accent-soft); order: -1; }
    .pod:focus, .row:focus { outline: none; border-color: var(--accent); box-shadow: 0 0 0 5px var(--accent-soft); }
    .pod .pl { font-size: 26px; color: var(--accent); }
    .pod b { font-size: 17px; } .pod small { color: var(--faint); font-size: 11.5px; }
    .pod p { margin: 4px 0 0; font-family: var(--serif); font-size: 12px; line-height: 1.5; color: #c9d0dc; }
    .bar { display: grid; grid-template-columns: 150px minmax(0, 1fr); gap: 10px; align-items: center; font-size: 12.5px; color: var(--text-2); }
    .bar i { height: 8px; border-radius: 4px; background: rgba(255, 255, 255, .06); overflow: hidden; }
    .bar em { display: block; height: 100%; background: var(--accent); border-radius: 4px; }
    .list { display: flex; flex-direction: column; gap: 2px; max-height: 58vh; overflow: auto; }
    .row { display: grid; grid-template-columns: 26px minmax(0, 1fr) auto; gap: 8px; align-items: baseline; padding: 5px 8px; border-radius: 8px;
      border: 1px solid transparent; font-size: 13px; }
    .row .n { font: 800 13px var(--heading); color: var(--faint); } .row b { font: 700 14px var(--heading); }
    .row small { color: var(--faint); font-size: 11.5px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; max-width: 130px; }
    .row.yours b, .pod.yours b { color: var(--accent); }
    .card { padding: 12px 14px; border-radius: 12px; background: rgba(255, 255, 255, .03); border: 1px solid var(--line); display: flex; flex-direction: column; gap: 4px; }
    .card .big { font-size: 22px; } .card small { color: var(--faint); font-size: 12px; }
    .card p { margin: 2px 0 4px; font-family: var(--serif); font-size: 12.5px; line-height: 1.5; color: #c9d0dc; }
    .line { display: flex; justify-content: space-between; gap: 10px; font-size: 13px; padding: 2px 0; color: var(--text-2); }
    .foot { display: flex; gap: 10px; align-items: center; padding: 12px 28px 18px; border-top: 1px solid var(--line); }
    .foot small { font-size: 12px; }
  `,
})
export class WorldAwardsDialog {
  private readonly api = inject(CareerApi);
  private readonly data = inject<WorldAwardsData>(MAT_DIALOG_DATA);
  private readonly season = signal<number | null>(this.data?.season ?? null);
  protected readonly a = signal<WorldAwards | null>(null);
  protected readonly failed = signal(false);
  protected readonly PARTS = PARTS;
  protected readonly podium = computed<WorldAwardLine[]>(() => (this.a()?.ballon ?? []).slice(0, 3));
  /** Seasons come newest first. */
  protected readonly older = computed(() => { const x = this.a(); return x ? x.seasons[x.seasons.indexOf(x.season) + 1] ?? null : null; });
  protected readonly newer = computed(() => { const x = this.a(); return x ? x.seasons[x.seasons.indexOf(x.season) - 1] ?? null : null; });

  constructor() {
    effect(() => {
      const s = this.season();
      untracked(() => {
        this.failed.set(false);
        void this.api.worldAwards(s ?? undefined)
          .then(v => { if (this.season() === s) { this.a.set(v); if (!v) this.failed.set(true); } })
          .catch(() => { if (this.season() === s) this.failed.set(true); });
      });
    });
  }

  @HostListener('keydown.pageup', ['$event']) protected earlier(ev: Event) { ev.preventDefault(); this.go(this.older()); }
  @HostListener('keydown.pagedown', ['$event']) protected later(ev: Event) { ev.preventDefault(); this.go(this.newer()); }

  protected go(s: number | null) { if (s) this.season.set(s); }
}
