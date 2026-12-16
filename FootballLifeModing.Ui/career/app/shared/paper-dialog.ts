import { Component, HostListener, computed, effect, inject, signal, untracked } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { Router } from '@angular/router';
import { Crest } from '@ui/shared/crest';
import { CareerApi } from '../core/career-api';
import { Edition, PaperPart } from '../core/models';

type Part<K extends PaperPart['section']> = Extract<PaperPart, { section: K }>;

/** Which edition the paper opens on; none is the latest. */
export interface PaperData { editionId?: number | null }

/**
 * The paper (docs/news-and-stories.md, boards 73–74): one edition a week, on Monday, and a midweek
 * one after a cup or European night that gave it something. Your club first, then your country,
 * then the world: the lead, around the world, the game of the week, the rumours, the storylines,
 * what you said and the week's awards. LB RB (PageUp PageDown) walk the archive.
 */
@Component({
  selector: 'fl-paper',
  imports: [Crest, MatButtonModule, MatDialogModule],
  template: `
    <header class="head">
      <div class="grow">
        <small class="caps">The paper · {{ e()?.kind === 'midweek' ? 'Midweek edition' : 'Monday edition' }}</small>
        <h2>{{ e() ? day(e()!.date) : '…' }}</h2>
        <small>{{ e()?.covers ?? '' }}</small>
      </div>
      @if (e(); as x) {
        <div class="pager">
          <button type="button" class="step" [disabled]="!x.older" (click)="go(x.older)" aria-label="Earlier edition">LB</button>
          <span>{{ x.number }} <em>of {{ x.of }}</em></span>
          <button type="button" class="step" [disabled]="!x.newer" (click)="go(x.newer)" aria-label="Later edition">RB</button>
        </div>
      }
    </header>

    <mat-dialog-content class="body">
      @if (e(); as x) {
        <div class="paper">
          <div class="pcol">
            @if (lead(); as l) {
              <button type="button" class="story lead" (click)="openMatch(l.fixtureId, true)">
                <span class="kick"><span class="gold">The lead</span>· {{ l.kicker }}</span>
                <h3>{{ l.headline }}</h3>
                @if (l.score; as s) {
                  <span class="sc"><fl-crest kind="clubs" [id]="s.home.id" [name]="s.home.name" style="--crest-size: 26px" />{{ s.home.name }}
                    <b>{{ s.homeGoals }}–{{ s.awayGoals }}</b>{{ s.away.name }}<fl-crest kind="clubs" [id]="s.away.id" [name]="s.away.name" style="--crest-size: 26px" /></span>
                }
                @if (l.text) { <p>{{ l.text }}</p> }
                @if (l.notes.length) {
                  <span class="notes">@for (n of l.notes; track $index) {
                    <span class="note" [class.news]="n.news" [class.bad]="!n.good"><i></i>{{ n.text }}</span> }</span>
                }
              </button>
            }
            @if (world(); as w) {
              <div class="story"><span class="kick">{{ x.kind === 'midweek' ? 'The rest of the night' : 'Around the world' }}</span>
                <div class="brief">@for (i of w.items; track $index) {
                  <div><em [class.brk]="i.breaking">{{ i.tag }}</em><span><b>{{ i.headline }}</b>@if (i.text) { · {{ i.text }} }</span></div> }</div>
              </div>
            }
          </div>
          <div class="pcol">
            @if (gotw(); as g) {
              <button type="button" class="story" (click)="openMatch(g.fixtureId, false)">
                <span class="kick"><span class="gold">Game of the week</span>· {{ short(g.date) }}</span>
                <span class="gw">
                  <span class="c"><fl-crest kind="clubs" [id]="g.home.id" [name]="g.home.name" style="--crest-size: 40px" />{{ g.home.name }}<small>{{ g.homeLine ?? '' }}</small></span>
                  <span class="v">VS</span>
                  <span class="c"><fl-crest kind="clubs" [id]="g.away.id" [name]="g.away.name" style="--crest-size: 40px" />{{ g.away.name }}<small>{{ g.awayLine ?? '' }}</small></span>
                </span>
                <span class="stake">@for (s of g.stakes; track s) { <span>{{ s }}</span> }</span>
              </button>
            }
            @if (rumours(); as r) {
              <div class="story"><span class="kick">The rumours</span>
                @for (i of r.items; track $index) {
                  <button type="button" class="rum" (click)="openPlayer(i.playerId)"><b>{{ i.headline }}</b><small>{{ i.text }}</small>
                    <span class="src" [class.bid]="i.source === 'bid'" [class.want]="i.source !== 'bid'">{{ i.tag }}</span></button>
                }
              </div>
            }
            @if (!gotw() && !rumours()) { <div class="story quiet"><span class="kick">The week</span><p>Nothing at stake big enough for a game of the week, and nobody talking about anybody.</p></div> }
          </div>
          <div class="pcol">
            @if (stories(); as s) {
              <div class="story"><span class="kick">Storylines</span>
                @for (i of s.items; track $index) {
                  <div class="st"><i [class.over]="i.over"></i><b>{{ i.headline }}</b><small>{{ i.tag }} · {{ i.text }}</small></div>
                }
              </div>
            }
            @if (said(); as s) {
              <div class="story"><span class="kick">What he said</span>
                <p class="said">“{{ s.quote }}.”<em>{{ s.when }}@if (s.followed) { · {{ s.followed }} }</em></p>
              </div>
            }
            @if (awards(); as a) {
              <div class="story"><span class="kick">The week's awards</span>
                @for (i of a.items; track $index) { <div class="aw">{{ i.label }}<span class="fig">{{ i.value }}</span></div> }
              </div>
            }
          </div>
        </div>
      } @else if (failed()) {
        <p class="faint">There is no paper yet. The first edition is out on Monday.</p>
      } @else {
        <p class="faint">Fetching the paper…</p>
      }
    </mat-dialog-content>

    <mat-dialog-actions class="foot">
      <small class="faint">Your club first, then your country, then the world</small>
      <span class="grow"></span>
      @if (e()?.newer) { <button matButton="outlined" type="button" (click)="latest()">Latest edition</button> }
      <button matButton="filled" mat-dialog-close cdkFocusInitial>Got it</button>
    </mat-dialog-actions>
  `,
  styles: `
    :host { display: flex; flex-direction: column; max-height: 92vh; }
    .grow { flex: 1; min-width: 0; }
    .faint { color: var(--faint); }
    .caps { font-weight: 700; letter-spacing: .12em; text-transform: uppercase; }
    .head { display: flex; align-items: flex-start; gap: 20px; padding: 22px 28px 14px; border-bottom: 1px solid var(--line); }
    .head h2 { margin: 4px 0 2px; font: 700 30px/1.08 var(--heading); }
    .head small { display: block; font-size: 12px; color: var(--faint); }
    .pager { display: flex; align-items: center; gap: 10px; font-size: 14px; color: var(--muted); }
    .pager em { font-style: normal; color: var(--faint); }
    .step { min-width: 32px; height: 28px; border-radius: 8px; background: var(--fill); border: 1px solid var(--line-strong);
      color: var(--text); font: 700 11px var(--body-font); cursor: pointer; }
    .step:disabled { opacity: .35; cursor: default; }
    .body.mat-mdc-dialog-content { max-height: none; padding: 16px 28px; }
    .paper { display: grid; grid-template-columns: minmax(0, 1.5fr) minmax(0, 1fr) minmax(0, 1fr); gap: 18px; }
    .pcol { display: flex; flex-direction: column; gap: 12px; min-width: 0; }
    .story { padding: 12px 14px; border-radius: 12px; background: rgba(255, 255, 255, .03); border: 1px solid var(--line);
      display: flex; flex-direction: column; gap: 6px; min-width: 0; font: inherit; color: inherit; text-align: left; }
    button.story { cursor: pointer; }
    button.story:focus, .rum:focus { outline: none; border-color: var(--accent); background: rgba(245, 184, 61, .08); box-shadow: 0 0 0 5px var(--accent-soft); }
    .kick { display: flex; align-items: center; gap: 8px; font: 700 10px var(--body-font); letter-spacing: .12em; text-transform: uppercase; color: var(--faint); }
    .kick .gold { color: var(--accent); }
    .story h3 { margin: 0; font: 700 19px/1.15 var(--heading); }
    .story p { margin: 0; font-family: var(--serif); font-size: 12.5px; line-height: 1.6; color: #c9d0dc; }
    .lead h3 { font-size: 34px; line-height: 1.04; }
    .lead p { font-size: 13.5px; line-height: 1.7; }
    .sc { display: flex; align-items: center; gap: 10px; font: 700 15px var(--heading); }
    .sc b { font: 800 26px var(--heading); color: var(--accent); }
    .notes { display: flex; flex-wrap: wrap; gap: 8px; }
    .note { display: flex; align-items: center; gap: 9px; padding: 6px 12px 6px 10px; border-radius: 999px; font-size: 12.5px;
      background: rgba(255, 255, 255, .04); border: 1px solid var(--line); color: var(--text-2); }
    .note i { width: 8px; height: 8px; border-radius: 50%; flex: none; background: var(--good); }
    .note.bad i { background: var(--loss); }
    .note.news { background: var(--accent-soft); border-color: var(--accent-line); }
    .brief { display: flex; flex-direction: column; gap: 2px; }
    .brief div { display: grid; grid-template-columns: auto minmax(0, 1fr); gap: 10px; align-items: baseline; padding: 6px 0;
      border-top: 1px solid rgba(255, 255, 255, .05); font-size: 12.5px; color: var(--text-2); }
    .brief div:first-child { border-top: 0; }
    .brief em { font: 700 10px var(--body-font); font-style: normal; letter-spacing: .1em; text-transform: uppercase; padding: 2px 6px;
      border-radius: 5px; background: rgba(255, 255, 255, .06); color: var(--muted); white-space: nowrap; }
    .brief em.brk { background: var(--danger-soft); color: #FF8C97; }
    .gw { display: grid; grid-template-columns: 1fr auto 1fr; align-items: center; gap: 8px; text-align: center; padding: 4px 0; }
    .gw .c { display: flex; flex-direction: column; align-items: center; gap: 6px; font: 700 14px var(--heading); }
    .gw .c small { font: 500 11px var(--body-font); color: var(--faint); }
    .gw .v { font: 800 14px var(--heading); color: var(--faint); }
    .stake { display: flex; flex-wrap: wrap; gap: 6px; }
    .stake span { font: 700 10px var(--body-font); letter-spacing: .08em; text-transform: uppercase; padding: 3px 8px; border-radius: 999px;
      background: rgba(90, 169, 255, .14); color: #8CC4FF; }
    .rum { display: grid; grid-template-columns: minmax(0, 1fr) auto; gap: 2px 10px; padding: 7px 6px; border: 1px solid transparent; border-radius: 8px;
      border-top-color: rgba(255, 255, 255, .05); background: none; font: inherit; color: inherit; text-align: left; cursor: pointer; }
    .rum b { font: 700 15px var(--heading); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .rum small { grid-column: 1; font-size: 11.5px; color: var(--faint); }
    .src { grid-row: 1 / span 2; grid-column: 2; align-self: center; font: 700 10px var(--body-font); letter-spacing: .08em; text-transform: uppercase;
      padding: 3px 8px; border-radius: 999px; }
    .src.bid { background: rgba(139, 124, 255, .16); color: #B3A8FF; } .src.want { background: rgba(61, 217, 193, .14); color: #6FE6D3; }
    .st { display: grid; grid-template-columns: 8px minmax(0, 1fr); gap: 4px 10px; padding: 7px 0; border-top: 1px solid rgba(255, 255, 255, .05);
      font-size: 12.5px; color: var(--text-2); }
    .st:first-of-type { border-top: 0; }
    .st i { width: 8px; height: 8px; border-radius: 50%; margin-top: 5px; background: var(--accent); }
    .st i.over { background: var(--faint); }
    .st b { font: 700 15px var(--heading); color: var(--text); }
    .st small { grid-column: 2; font-size: 11.5px; color: var(--faint); }
    .said { font-family: var(--serif); font-size: 13px; line-height: 1.6; color: var(--text); }
    .said em { display: block; font: 500 11.5px var(--body-font); font-style: normal; color: var(--faint); margin-top: 4px; }
    .aw { display: flex; align-items: center; gap: 10px; padding: 6px 0; border-top: 1px solid rgba(255, 255, 255, .05); font-size: 12.5px; color: var(--muted); }
    .aw:first-of-type { border-top: 0; }
    .aw .fig { margin-left: auto; font: 800 15px var(--heading); color: var(--accent); }
    .foot { display: flex; gap: 10px; align-items: center; padding: 12px 28px 18px; border-top: 1px solid var(--line); }
    .foot small { font-size: 12px; }
  `,
})
export class PaperDialog {
  private readonly api = inject(CareerApi);
  private readonly router = inject(Router);
  private readonly ref = inject(MatDialogRef<PaperDialog>);
  private readonly data = inject<PaperData>(MAT_DIALOG_DATA);
  private readonly id = signal<number | null>(this.data?.editionId ?? null);
  protected readonly e = signal<Edition | null>(null);
  protected readonly failed = signal(false);

  private part<K extends PaperPart['section']>(k: K) {
    return computed(() => (this.e()?.items.find(p => p.section === k) ?? null) as Part<K> | null);
  }
  protected readonly lead = this.part('lead');
  protected readonly world = this.part('world');
  protected readonly gotw = this.part('gotw');
  protected readonly rumours = this.part('rumours');
  protected readonly stories = this.part('stories');
  protected readonly said = this.part('said');
  protected readonly awards = this.part('awards');

  constructor() {
    effect(() => {
      const id = this.id();
      untracked(() => {
        this.failed.set(false);
        void this.api.paper(id ?? undefined)
          .then(v => { if (this.id() === id) this.e.set(v); })
          .catch(() => { if (this.id() === id) this.failed.set(true); });
      });
    });
  }

  /** LB RB reach a dialog as PageUp PageDown (@ui/core/pad): earlier, later. */
  @HostListener('keydown.pageup', ['$event']) protected earlier(ev: Event) { ev.preventDefault(); this.go(this.e()?.older ?? null); }
  @HostListener('keydown.pagedown', ['$event']) protected later(ev: Event) { ev.preventDefault(); this.go(this.e()?.newer ?? null); }

  protected go(id: number | null) { if (id) this.id.set(id); }
  protected latest() { this.id.set(null); }

  /** A played match opens its report; the game of the week still to come opens the fixtures. */
  protected openMatch(fixture: number | undefined, played: boolean) {
    if (!fixture) return;
    this.ref.close();
    void (played ? this.router.navigate(['/match/report'], { queryParams: { fixture } }) : this.router.navigate(['/fixtures']));
  }

  protected openPlayer(id: number) {
    this.ref.close();
    void this.router.navigate(['/transfers/player', id]);
  }

  protected day(iso: string) {
    return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { weekday: 'long', day: 'numeric', month: 'long', year: 'numeric' });
  }
  protected short(iso: string) {
    return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { weekday: 'short', day: 'numeric', month: 'short' });
  }
}
