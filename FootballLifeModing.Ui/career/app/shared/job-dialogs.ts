import { Component, ElementRef, inject } from '@angular/core';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { Crest } from '@ui/shared/crest';
import { day } from '../core/format';
import { JobOffer, JobsView, Vacancy } from '../core/models';
import { PadDialog } from './pad-dialog';
import { padFocus } from './pad-list';
import { POPUP_STYLES } from './squad-dialogs';

// The job market's decisions as popups (the "Jobs on a pad" mockup): applying for a job, an offer
// made to you, and leaving a job. Each one asks one thing; B always backs out without doing it.

const CHOICE_STYLES = `
  .head { display: flex; align-items: center; gap: 16px; }
  .head fl-crest { --crest-size: 56px; }
  .head .tag { margin-left: auto; white-space: nowrap; padding: 5px 12px; border-radius: 999px; background: var(--accent); color: var(--accent-ink);
    font: 700 13px var(--body-font); }
  .row { display: grid; grid-auto-flow: column; grid-auto-columns: minmax(0, 1fr); gap: 12px; }
  .ch { height: 64px; border-radius: 14px; border: 1px solid var(--line-strong); background: var(--fill); color: var(--text); cursor: pointer;
    display: flex; align-items: center; justify-content: center; gap: 8px; font: 800 19px var(--heading); }
  .ch.main { background: var(--accent); color: var(--accent-ink); border-color: var(--accent); }
  .ch.danger { color: var(--danger); border-color: rgba(255, 92, 108, .45); }
  .ch kbd { font: 800 11px var(--body-font); width: 22px; height: 22px; border-radius: 50%; display: inline-grid; place-items: center; background: rgba(0, 0, 0, .25); }
  .ch:focus, .ch:hover { outline: 3px solid var(--accent); outline-offset: 2px; }
  .say { padding: 13px 16px; border-radius: 12px; background: var(--accent-soft); color: var(--accent); font-weight: 600; font-size: 14.5px; line-height: 1.45; margin: 0; }
  .say.good { background: var(--good-soft); color: var(--good); }
  .say.bad { background: var(--danger-soft); color: var(--danger); }
  .note { margin: 0; color: var(--faint); font-size: 13.5px; line-height: 1.45; }
`;

/** Moves between a row of choices with ◀ ▶. */
function side(host: HTMLElement, e: KeyboardEvent) {
  if (e.key !== 'ArrowLeft' && e.key !== 'ArrowRight') return;
  const all = Array.from(host.querySelectorAll<HTMLElement>('[data-ch]'));
  const i = all.indexOf(e.target as HTMLElement);
  const next = all[Math.max(0, Math.min(all.length - 1, i + (e.key === 'ArrowRight' ? 1 : -1)))];
  e.preventDefault();
  next?.focus();
}

function where(competition: string | null, nation: string | null | undefined, nationTeam: boolean) {
  return nationTeam ? 'National team' : [competition, nation].filter(Boolean).join(' · ');
}

function ordinal(n: number) {
  const t = n % 100;
  return n + (t >= 11 && t <= 13 ? 'th' : ({ 1: 'st', 2: 'nd', 3: 'rd' } as Record<number, string>)[n % 10] ?? 'th');
}

export interface ApplyData { vacancy: Vacancy; jobs: JobsView }

/**
 * Putting your name in for a job: your assistant's read, the day they answer, and for a close call
 * against you the day it would lean your way, so waiting is a choice made knowingly.
 */
@Component({
  selector: 'fl-apply-dialog',
  imports: [MatDialogModule, Crest],
  template: `
    <div class="pop">
      <div class="head">
        <fl-crest kind="clubs" [id]="v.clubId" [name]="v.club" />
        <div><span class="k">Apply for the job · {{ where(v.competition, v.nation, v.kind === 'nation') }}</span><h2>{{ v.club }}</h2></div>
      </div>
      <div class="facts">
        <div><small>Your assistant</small><b [class.good]="v.verdict === 'yes'" [class.gold]="v.verdict === 'close'" [class.bad]="v.verdict === 'no'">{{ word }}</b></div>
        <div><small>They answer</small><b>{{ day(v.decides) }}</b></div>
        @if (v.betterFrom) {
          <div><small>Better from</small><b class="good">{{ day(v.betterFrom) }}</b></div>
        } @else {
          <div><small>They appoint by</small><b>{{ day(v.closes) }}</b></div>
        }
      </div>
      @if (v.read) { <p class="say" [class.good]="v.verdict === 'yes'" [class.bad]="v.verdict === 'no'">{{ v.read }}</p> }
      <p class="note">If they turn you down, they will not read another application from you for three weeks.
        {{ d.jobs.managing ? 'You stay in your job at ' + d.jobs.club + ' while they decide.' : 'You can start the day they say yes.' }}</p>
      <div class="row">
        <button class="ch main" type="button" data-ch="apply" (keydown)="side($event)" (click)="ref.close(true)"><kbd>A</kbd>Apply now</button>
        <button class="ch" type="button" data-ch="wait" (keydown)="side($event)" (click)="ref.close(false)"><kbd>B</kbd>{{ v.betterFrom ? 'Wait for a better day' : 'Not now' }}</button>
      </div>
    </div>
  `,
  styles: POPUP_STYLES + CHOICE_STYLES,
})
export class ApplyDialog extends PadDialog {
  protected readonly d = inject<ApplyData>(MAT_DIALOG_DATA);
  protected readonly v = this.d.vacancy;
  protected readonly ref = inject(MatDialogRef<ApplyDialog, boolean>);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly day = day;
  protected readonly where = where;
  protected readonly word = this.v.verdict === 'yes' ? "They'll have you" : this.v.verdict === 'close' ? 'Close call' : 'Not yet';

  constructor() {
    super();
    // a close call against you starts on waiting: applying is still one press away
    padFocus(this.v.betterFrom ? '[data-ch="wait"]' : '[data-ch="apply"]', { root: this.host.nativeElement, take: true });
  }

  protected side(e: KeyboardEvent) { side(this.host.nativeElement, e); }
  protected padHints() { return '◀ ▶ Choose · A Take it · X Apply now · B Back'; }
  protected main() { this.ref.close(true); }
}

export interface OfferData { offer: JobOffer; jobs: JobsView }
export type OfferAnswer = 'take' | 'decline' | undefined;

/** A club asking for you: the job you would leave beside the one you would take. */
@Component({
  selector: 'fl-offer-dialog',
  imports: [MatDialogModule, Crest],
  template: `
    <div class="pop">
      <div class="head">
        <fl-crest kind="clubs" [id]="o.clubId" [name]="o.club" />
        <div><span class="k">{{ o.club }} want you</span><h2>Take the job?</h2></div>
        <span class="tag">Until {{ day(o.by) }}</span>
      </div>
      @if (o.note) { <p class="quote">“{{ o.note }}”</p> }
      <div class="vs">
        @if (o.job === 'club' && j.managing) {
          <div class="s"><span class="k">You leave</span><b>{{ j.club }}</b>
            <div class="ln"><span>Job size</span><span>{{ j.clubSize }}</span></div>
            <div class="ln"><span>League</span><span>{{ j.clubPlace ? ordinal(j.clubPlace) + ', ' : '' }}{{ j.league ?? '—' }}</span></div>
            <div class="ln"><span>Your board</span><span>{{ board }}</span></div>
          </div>
          <i aria-hidden="true">›</i>
        } @else {
          <div class="s"><span class="k">{{ o.job === 'nation' ? 'Your club job' : 'You are' }}</span>
            <b>{{ o.job === 'nation' ? (j.club ?? 'No club') : 'Between jobs' }}</b>
            <div class="ln"><span>{{ o.job === 'nation' ? 'It is not touched' : 'You can start' }}</span><span>{{ o.job === 'nation' ? 'you do both' : 'tomorrow' }}</span></div>
          </div>
          <i aria-hidden="true">+</i>
        }
        <div class="s new"><span class="k">You join</span><b class="gold">{{ o.club }}</b>
          <div class="ln"><span>Job size</span><span>{{ o.reputation }}</span></div>
          <div class="ln"><span>{{ o.job === 'nation' ? 'Kind' : 'League' }}</span><span>{{ o.job === 'nation' ? 'National team' : (o.place ? ordinal(o.place) + ', ' : '') + (o.competition ?? '—') }}</span></div>
          <div class="ln"><span>Against your reach</span><span>{{ o.reputation > j.ceiling ? 'above it' : 'within it' }}</span></div>
        </div>
      </div>
      <p class="note">{{ o.job === 'club' && j.managing ? 'Taking it ends your spell at ' + j.club + ' today.' : '' }}
        {{ o.reputation > j.ceiling ? 'A job above your reach (' + j.ceiling + ') comes only this way: they asked for you.' : '' }}</p>
      <div class="row">
        <button class="ch main" type="button" data-ch="take" (keydown)="side($event)" (click)="ref.close('take')"><kbd>A</kbd>Take the job</button>
        <button class="ch danger" type="button" data-ch="decline" (keydown)="side($event)" (click)="ref.close('decline')">Turn it down</button>
        <button class="ch" type="button" data-ch="later" (keydown)="side($event)" (click)="ref.close()"><kbd>B</kbd>Think it over</button>
      </div>
    </div>
  `,
  styles: POPUP_STYLES + CHOICE_STYLES + `
    .quote { margin: 0; font: italic 15px/1.5 Georgia, serif; color: var(--muted); }
    .vs { display: grid; grid-template-columns: 1fr 36px 1fr; gap: 10px; }
    .vs .s { padding: 14px 16px; border-radius: 14px; background: var(--inset); border: 1px solid var(--line); display: flex; flex-direction: column; gap: 6px; }
    .vs .s.new { border-color: var(--accent-line); }
    .vs .s b { font: 800 22px var(--heading); }
    .vs .ln { display: flex; justify-content: space-between; gap: 10px; font-size: 13.5px; color: var(--muted); }
    .vs .ln span:last-child { color: var(--text); font-weight: 600; text-align: right; }
    .vs i { align-self: center; text-align: center; font-style: normal; color: var(--faint); font-size: 24px; }
    .gold { color: var(--accent); }
  `,
})
export class OfferDialog extends PadDialog {
  protected readonly d = inject<OfferData>(MAT_DIALOG_DATA);
  protected readonly o = this.d.offer;
  protected readonly j = this.d.jobs;
  protected readonly ref = inject(MatDialogRef<OfferDialog, OfferAnswer>);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly day = day;
  protected readonly ordinal = ordinal;
  protected readonly board = this.j.board >= 75 ? 'Delighted' : this.j.board >= 55 ? 'Pleased' : this.j.board >= 40 ? 'Content'
    : this.j.board >= 25 ? 'Has doubts' : 'Losing patience';

  constructor() {
    super();
    padFocus('[data-ch="take"]', { root: this.host.nativeElement, take: true });
  }

  protected side(e: KeyboardEvent) { side(this.host.nativeElement, e); }
  protected padHints() { return '◀ ▶ Choose · A Answer · X Take the job · B Think it over'; }
  protected main() { this.ref.close('take'); }
}

export interface ResignData { kind: 'club' | 'nation'; name: string }

/**
 * Leaving a job. The pad sends presses, not how long a button is held, so instead of a hold the
 * popup opens on Stay: resigning takes a deliberate move across to it and a press.
 */
@Component({
  selector: 'fl-resign-dialog',
  imports: [MatDialogModule],
  template: `
    <div class="pop danger-pop">
      <div><span class="k">{{ d.kind === 'club' ? 'Leave your club' : 'Leave your country' }}</span><h2 class="red">Resign at {{ d.name }}?</h2></div>
      <div class="lst">
        @if (d.kind === 'club') {
          <div><b>Your job</b><span>Ends today. {{ d.name }} look for somebody else.</span></div>
          <div><b>You</b><span>Out of work. The world plays on; you take a job when one comes.</span></div>
        } @else {
          <div><b>Your job</b><span>Ends today. {{ d.name }} go back to their association.</span></div>
          <div><b>Your club</b><span>Not touched: you keep your club job.</span></div>
        }
        <div><b>Your record</b><span>The spell ends as resigned, not sacked: no mark against your name.</span></div>
      </div>
      <div class="row">
        <button class="ch" type="button" data-ch="stay" (keydown)="side($event)" (click)="ref.close(false)"><kbd>B</kbd>Stay</button>
        <button class="ch danger" type="button" data-ch="go" (keydown)="side($event)" (click)="ref.close(true)">Resign</button>
      </div>
    </div>
  `,
  styles: POPUP_STYLES + CHOICE_STYLES + `
    .red { color: var(--danger); }
    .lst { display: flex; flex-direction: column; gap: 8px; }
    .lst div { display: flex; gap: 12px; align-items: baseline; padding: 10px 14px; border-radius: 12px; background: var(--inset); font-size: 14.5px; color: var(--muted); }
    .lst b { color: var(--text); font: 700 16px var(--heading); min-width: 100px; }
    .ch.danger:focus { background: var(--danger); color: #fff; outline-color: var(--danger); }
  `,
})
export class ResignDialog extends PadDialog {
  protected readonly d = inject<ResignData>(MAT_DIALOG_DATA);
  protected readonly ref = inject(MatDialogRef<ResignDialog, boolean>);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  constructor() {
    super();
    padFocus('[data-ch="stay"]', { root: this.host.nativeElement, take: true });
  }

  protected side(e: KeyboardEvent) { side(this.host.nativeElement, e); }
  protected padHints() { return '◀ ▶ Choose · A Take it · B Stay'; }
  /** X does nothing here: resigning is never a shortcut. */
  protected main() {}
}
