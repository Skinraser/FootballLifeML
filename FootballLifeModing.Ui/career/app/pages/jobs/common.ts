import { Component, Directive, HostListener, Injectable, inject, input, signal } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { Location } from '@angular/common';
import { Router } from '@angular/router';
import { JobOffer, JobsView, JobTermsView, Vacancy } from '../../core/models';
import { JobTermsAnswer, JobTermsData, JobTermsDialog } from '../../shared/board-dialogs';
import { firstValue, openCareerDialog } from '../../shared/dialogs';
import { ApplyDialog, ApplyData, InterviewData, InterviewDialog, OfferDialog, OfferData, OfferAnswer } from '../../shared/job-dialogs';
import { CareerPage } from '../../shared/career-page';

// Jobs on a pad (the "Jobs on a pad" mockup): the screen that held job cards, the job being read,
// the talks, the spells and the papers side by side is now a home and a run of screens, each
// asking one thing. A goes a step deeper, B a step back, X applies or takes, Y the second thing.

/** What the steps share, so that B lands you where you were. */
@Injectable({ providedIn: 'root' })
export class JobsFlow {
  /** Only the jobs that will look at you. */
  readonly onlyMine = signal(false);
  /** The confederation the open jobs were on ("All" for every one). */
  readonly section = signal('All');
  /** The job the list was on. */
  readonly focused = signal<number | null>(null);
  /** The jobs in the order the list showed them, for stepping through them on a job's page. */
  readonly list = signal<number[]>([]);
}

/** A step of the run: B goes back to wherever you came from, or up to the Jobs home. */
@Directive()
export abstract class JobsStep extends CareerPage {
  protected readonly router = inject(Router);
  protected readonly location = inject(Location);
  protected readonly flow = inject(JobsFlow);
  protected readonly jobs = signal<JobsView | null>(null);
  /** Where B goes when there is no step to go back to; null on the home itself. */
  protected readonly up: string | null = '/jobs';

  @HostListener('document:keydown.escape', ['$event'])
  protected escape(e: Event) {
    if (document.querySelector('.cdk-overlay-pane') || this.up === null) return;
    e.preventDefault();
    if (this.router.lastSuccessfulNavigation()?.previousNavigation) this.location.back();
    else void this.router.navigateByUrl(this.up);
  }

  protected readonly dialog = inject(MatDialog);

  protected go(path: string) { void this.router.navigateByUrl(path); }

  /** Whether you may put your name in for a job today. */
  protected canApply(v: Vacancy | null | undefined): v is Vacancy {
    return !!v && v.within && !v.talking && !v.turnedDownUntil;
  }

  /** The apply popup: your assistant's read and the dates, then apply now or wait. True when you applied. */
  protected async apply(v: Vacancy): Promise<boolean> {
    const j = this.jobs();
    if (!j || !this.canApply(v)) return false;
    const ref = openCareerDialog<ApplyDialog, ApplyData, boolean>(this.dialog, ApplyDialog, { vacancy: v, jobs: j },
      { width: 'min(780px, 92vw)', autoFocus: false });
    if (!(await firstValue(ref.afterClosed()))) return false;
    if (!(await this.act(() => this.api.applyForJob(v.clubId)))) return false;
    // the board asks to see you straight away
    const fresh = await this.api.jobs();
    this.jobs.set(fresh);
    const id = fresh.vacancies.find(x => x.clubId === v.clubId)?.interview;
    if (id) await this.interview(id);
    return true;
  }

  /** The interview for an application: the questions not yet answered, one at a time. */
  protected async interview(offerId: number) {
    const ref = openCareerDialog<InterviewDialog, InterviewData, void>(this.dialog, InterviewDialog, { offerId },
      { width: 'min(880px, 92vw)', autoFocus: false });
    await firstValue(ref.afterClosed());
    await this.state.changed();
  }

  /** An offer made to you: take it, turn it down, or think it over. */
  protected async answer(o: JobOffer): Promise<OfferAnswer> {
    const j = this.jobs();
    if (!j || o.kind !== 'approach') return undefined;
    const ref = openCareerDialog<OfferDialog, OfferData, OfferAnswer>(this.dialog, OfferDialog, { offer: o, jobs: j },
      { width: 'min(880px, 92vw)', autoFocus: false });
    let a = await firstValue(ref.afterClosed());
    // a club's board shows what it will ask of you and answers what you ask of it before you sign
    // (docs/board.md, part 5); backing out of that leaves the offer on the table
    if (a === 'take' && o.job === 'club') {
      const got: { terms?: JobTermsView } = {};
      await this.notify.guard(async () => { got.terms = await this.api.jobTerms(o.id); });
      if (got.terms) {
        const t = openCareerDialog<JobTermsDialog, JobTermsData, JobTermsAnswer>(this.dialog, JobTermsDialog, { terms: got.terms },
          { width: 'min(1100px, 94vw)', autoFocus: false });
        if ((await firstValue(t.afterClosed())) !== 'sign') a = undefined;
      }
    }
    if (a === 'take') await this.act(() => this.api.acceptJob(o.id));
    else if (a === 'decline') await this.act(() => this.api.declineJob(o.id));
    return a;
  }

  /** Says what was done, then reloads everything that hangs on it. */
  protected async act(call: () => Promise<{ message: string }>): Promise<boolean> {
    let said = '';
    const ok = await this.notify.guard(async () => { said = (await call()).message; });
    if (ok && said) this.notify.info(said);
    await this.state.changed();
    return !!ok;
  }
}

/** The bar over every step: where you are, the job you hold, and how many conversations are open. */
@Component({
  selector: 'fl-jobs-bar',
  template: `
    <header class="tx-bar">
      <nav class="crumbs" aria-label="Where you are">
        @for (c of crumbs(); track $index; let last = $last) {
          @if (last) { <b>{{ c }}</b> } @else { <span>{{ c }}</span><i>›</i> }
        }
      </nav>
      @if (jobs(); as j) {
        <span class="window" [class.shut]="!j.managing">{{ j.managing ? 'Manager of ' + j.club : 'Between jobs' }}</span>
        @if (j.country) { <span class="window">Manager of {{ j.country }}</span> }
        <div class="money">
          <div><small>Open jobs</small><b>{{ j.vacancies.length }}</b></div>
          <div><small>In talks</small><b class="gold">{{ j.talking.length }}</b></div>
        </div>
      }
    </header>
  `,
  styles: `
    .tx-bar { display: flex; align-items: center; gap: 16px; min-height: 52px; padding: 0 4px 10px; border-bottom: 1px solid var(--line); }
    .crumbs { display: flex; align-items: baseline; gap: 9px; min-width: 0; margin-right: auto; font: 600 15px var(--heading); color: var(--faint); }
    .crumbs b { font: 800 26px/1 var(--heading); color: var(--text); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .crumbs span { white-space: nowrap; }
    .crumbs i { font-style: normal; opacity: .55; }
    .window { padding: 5px 12px; border-radius: 999px; background: var(--good-soft); color: var(--good); font: 600 12px var(--body-font); white-space: nowrap; }
    .window.shut { background: var(--warning-soft); color: var(--warning); }
    .money { display: flex; gap: 22px; }
    .money div { display: flex; flex-direction: column; align-items: flex-end; }
    .money small { font: 600 9.5px var(--body-font); letter-spacing: .14em; text-transform: uppercase; color: var(--faint); }
    .money b { font: 700 20px/1.1 var(--heading); white-space: nowrap; }
    .gold { color: var(--accent); }
  `,
})
export class JobsBar {
  readonly crumbs = input<string[]>([]);
  readonly jobs = input<JobsView | null>(null);
}

/** The confederations in the order the world lists them; a job with none goes last. */
export const CONFEDERATIONS = ['UEFA', 'CONMEBOL', 'CONCACAF', 'CAF', 'AFC'];

/** How likely a job is, for sorting: talking first, then theirs to give, then close calls, then not yet, then out of reach. */
export function likelihood(v: Vacancy): number {
  if (v.talking) return 0;
  if (!v.within) return 5;
  if (v.turnedDownUntil) return 4;
  return v.verdict === 'yes' ? 1 : v.verdict === 'close' ? 2 : 3;
}

/** The open jobs to show, likeliest first, biggest first within that. */
export function ordered(vs: Vacancy[]): Vacancy[] {
  return [...vs].sort((a, b) => likelihood(a) - likelihood(b) || b.reputation - a.reputation || a.club.localeCompare(b.club));
}

/** Your assistant's read, in a word or two. */
export function verdictWord(v: Vacancy): string {
  if (v.talking) return 'Talking';
  if (v.turnedDownUntil) return 'Turned you down';
  return v.verdict === 'yes' ? "They'll have you" : v.verdict === 'close' ? 'Close call' : 'Not yet';
}

/** The pill's colour for that read. */
export function verdictTone(v: Vacancy): 'good' | 'warn' | 'bad' | 'talk' | 'mute' {
  if (v.talking) return 'talk';
  if (v.turnedDownUntil || v.verdict === 'no') return 'bad';
  return v.verdict === 'yes' ? 'good' : 'warn';
}

/** Where a job is: a club's league and country, or just "National team". */
export function where(v: { kind?: string; job?: string; competition: string | null; nation?: string | null }): string {
  if (v.kind === 'nation' || v.job === 'nation') return 'National team';
  return [v.competition, v.nation].filter(Boolean).join(' · ');
}

/** "12 Jan". */
export function dayMonth(iso: string | null | undefined): string {
  if (!iso) return '—';
  return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { day: 'numeric', month: 'short' });
}

/** Days from the career's today to a date; null when either is missing. */
export function daysTo(today: string | null | undefined, until: string | null | undefined): number | null {
  if (!today || !until) return null;
  const a = Date.parse(today.slice(0, 10)), b = Date.parse(until.slice(0, 10));
  return isNaN(a) || isNaN(b) ? null : Math.round((b - a) / 86_400_000);
}

/** "in 6 days", "tomorrow", "today". */
export function inDays(n: number | null): string {
  if (n === null) return '—';
  return n <= 0 ? 'today' : n === 1 ? 'tomorrow' : `${n} days`;
}

/** A board's confidence in a word. */
export function boardWord(confidence: number): string {
  return confidence >= 75 ? 'Board delighted' : confidence >= 55 ? 'Board pleased' : confidence >= 40 ? 'Board content'
    : confidence >= 25 ? 'Board has doubts' : 'Board losing patience';
}

/** 1st, 2nd, 3rd. */
export function ordinal(n: number): string {
  const t = n % 100;
  return n + (t >= 11 && t <= 13 ? 'th' : ({ 1: 'st', 2: 'nd', 3: 'rd' } as Record<number, string>)[n % 10] ?? 'th');
}

/** The pills and dots every jobs screen uses, on top of the transfer screens' look. */
export const JOB_STYLES = `
  .pill.warn { background: var(--accent-soft); color: var(--accent); }
  .pill.bad { background: var(--danger-soft); color: var(--danger); }
  .pill.talk { background: var(--purple-soft); color: var(--purple); }
  .fx { display: flex; gap: 6px 12px; flex-wrap: wrap; padding-top: 10px; border-top: 1px solid var(--line); }
  .fx span { display: inline-flex; align-items: center; gap: 6px; font-size: 12px; color: var(--muted); }
  .fx i { width: 9px; height: 9px; border-radius: 50%; background: var(--faint); }
  .fx i.good { background: var(--good); } .fx i.bad { background: var(--danger); }
`;
