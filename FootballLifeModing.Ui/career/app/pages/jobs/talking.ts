import { Component, computed } from '@angular/core';
import { Crest } from '@ui/shared/crest';
import { day } from '../../core/format';
import { JobOffer } from '../../core/models';
import { confirm } from '../../shared/dialogs';
import { listKey, padFocus } from '../../shared/pad-list';
import { CARD_STYLES, TX_STYLES } from '../transfers/common';
import { JOB_STYLES, JobsBar, JobsStep, daysTo, ordinal, where } from './common';

/**
 * Who is talking to you: offers a club made you first (yours to take or turn down), then the
 * applications you made, then the clubs that said no lately and when they will read you again.
 */
@Component({
  selector: 'fl-jobs-talking',
  imports: [JobsBar, Crest],
  template: `
    <div class="tx">
      <fl-jobs-bar [crumbs]="['Jobs', 'Talks']" [jobs]="jobs()" />
      @if (jobs(); as j) {
        <div class="scroll">
          <div class="one" data-pad-list>
            <div class="sec"><h3>Offered to you</h3><small>a club asked for you: yours to take or turn down</small></div>
            @for (o of offers(); track o.id) {
              <button type="button" class="talk offer" data-pad-row [attr.data-id]="o.id" (keydown)="listKey($event)" (click)="open(o)">
                <fl-crest kind="clubs" [id]="o.clubId" [name]="o.club" />
                <span class="t"><b>{{ o.club }}</b><small>{{ place(o) }} · job {{ o.reputation }}</small>@if (o.note) {<span class="line">“{{ o.note }}”</span>}</span>
                <span class="n"><span class="k">On the table until</span><b>{{ day(o.by) }}</b></span>
                <span class="ft"><span class="pill hot">{{ left(o.by) }}</span><span class="hint"><kbd>A</kbd>Answer</span></span>
              </button>
            } @empty { <p class="none">No club has asked for you. One comes when your case clears its bar by a distance.</p> }

            <div class="sec gap"><h3>Your applications</h3><small>you asked them: they answer on their own day</small></div>
            @for (o of applications(); track o.id) {
              <button type="button" class="talk" data-pad-row [attr.data-id]="o.id" (keydown)="listKey($event)" (click)="job(o)">
                <fl-crest kind="clubs" [id]="o.clubId" [name]="o.club" />
                <span class="t"><b>{{ o.club }}</b><small>{{ place(o) }} · job {{ o.reputation }}</small>@if (read(o); as r) {<span class="line">{{ r }}</span>}</span>
                <span class="n"><span class="k">They answer by</span><b>{{ day(o.by) }}</b></span>
                <span class="ft"><span class="pill info">Waiting</span><span class="hint"><kbd>A</kbd>The job · <kbd>X</kbd>Withdraw</span></span>
              </button>
            } @empty { <p class="none">You have no application in. Open jobs has every job you could ask for.</p> }

            @if (j.refused?.length) {
              <div class="sec gap"><h3>Turned you down</h3><small>they will not read you again before the day shown</small></div>
              @for (o of j.refused!; track o.id) {
                <button type="button" class="talk dim" data-pad-row tabindex="0" (keydown)="listKey($event)">
                  <fl-crest kind="clubs" [id]="o.clubId" [name]="o.club" />
                  <span class="t"><b>{{ o.club }}</b><small>{{ place(o) }} · job {{ o.reputation }}</small><span class="line">Said no on {{ day(o.date) }}.</span></span>
                  <span class="n"><span class="k">Reads you again</span><b>{{ day(o.by) }}</b></span>
                  <span class="ft"><span class="pill bad">Turned down</span></span>
                </button>
              }
            }
          </div>
        </div>
      }
    </div>
  `,
  styles: [TX_STYLES, CARD_STYLES, JOB_STYLES, `
    .one { width: min(1200px, 100%); margin: 0 auto; display: flex; flex-direction: column; gap: 10px; }
    .sec.gap { margin-top: 14px; }
    .talk { display: grid; grid-template-columns: 56px minmax(0, 1fr) 200px 190px; gap: 18px; align-items: center; padding: 16px 22px; border-radius: 16px;
      background: linear-gradient(180deg, var(--panel), var(--panel-2)); border: 1px solid var(--line); color: var(--text); text-align: left; font: inherit; cursor: pointer; }
    .talk fl-crest { --crest-size: 52px; }
    .talk.offer { background: linear-gradient(160deg, rgba(245, 184, 61, .14), var(--panel-2) 60%); }
    .talk.dim { opacity: .7; cursor: default; }
    .talk:focus, .talk:hover { outline: none; border-color: var(--accent); box-shadow: 0 0 0 2px var(--accent) inset; opacity: 1; }
    .talk .t { display: flex; flex-direction: column; min-width: 0; }
    .talk .t b { font: 800 23px/1.1 var(--heading); }
    .talk .t small { color: var(--faint); font-size: 13px; }
    .talk .line { margin-top: 6px; color: var(--muted); font-size: 13.5px; }
    .talk .n { display: flex; flex-direction: column; gap: 2px; }
    .talk .n b { font: 700 20px var(--heading); }
    .talk .ft { display: flex; flex-direction: column; align-items: flex-end; gap: 8px; font-size: 13px; color: var(--muted); }
    .talk .hint { display: inline-flex; align-items: center; gap: 6px; }
    .talk kbd { font: 800 10px var(--body-font); width: 20px; height: 20px; border-radius: 50%; display: inline-grid; place-items: center; background: var(--fill); color: var(--muted); }
    .talk:focus kbd { background: var(--accent); color: var(--accent-ink); }
    .none { margin: 0; color: var(--faint); font-size: 14px; }
  `],
})
export class JobsTalkingPage extends JobsStep {
  protected override readonly hints = 'A Answer or read · X Withdraw · ▲ ▼ Talks · B Back';
  protected readonly day = day;
  protected readonly listKey = listKey;
  protected readonly offers = computed(() => (this.jobs()?.talking ?? []).filter(o => o.kind === 'approach').sort((a, b) => a.by.localeCompare(b.by)));
  protected readonly applications = computed(() => (this.jobs()?.talking ?? []).filter(o => o.kind === 'application').sort((a, b) => a.by.localeCompare(b.by)));
  private first = true;

  protected async load() {
    this.jobs.set(await this.api.jobs());
    if (this.first) { this.first = false; padFocus('.tx [data-pad-row]'); }
  }

  protected place(o: JobOffer): string {
    if (o.job === 'nation') return 'National team';
    return (o.place ? ordinal(o.place) + ' in ' : '') + (where(o) || 'no league');
  }

  protected left(by: string): string {
    const n = daysTo(this.state.info()?.date, by);
    return n === null ? 'open' : n <= 0 ? 'last day' : `${n} day${n === 1 ? '' : 's'} left`;
  }

  /** Your assistant's read of an application, from the job it is for. */
  protected read(o: JobOffer): string | null {
    const v = this.jobs()?.vacancies.find(x => x.clubId === o.clubId);
    return v?.read ?? null;
  }

  protected async open(o: JobOffer) {
    const a = await this.answer(o);
    if (a !== 'take') requestAnimationFrame(() => padFocus([`.tx [data-id="${o.id}"]`, '.tx [data-pad-row]'], { take: true }));
  }

  protected job(o: JobOffer) {
    this.flow.list.set((this.jobs()?.talking ?? []).filter(x => x.kind === 'application').map(x => x.clubId));
    void this.router.navigate(['/jobs/open', o.clubId]);
  }

  protected async withdraw(o: JobOffer) {
    if (o.kind !== 'application') return;
    const yes = await confirm(this.dialog, {
      title: `Withdraw from ${o.club}?`,
      text: 'They will not answer it. You can apply again while the job is open.',
      confirm: 'Withdraw', cancel: 'Leave it in',
    });
    if (yes) await this.act(() => this.api.withdrawApplication(o.id));
    requestAnimationFrame(() => padFocus([`.tx [data-id="${o.id}"]`, '.tx [data-pad-row]'], { take: true }));
  }

  /** X: withdraw the application the pad is on, or answer the offer. */
  protected override primary() {
    const id = Number((document.activeElement as HTMLElement | null)?.getAttribute('data-id'));
    const o = this.jobs()?.talking.find(x => x.id === id);
    if (o?.kind === 'application') void this.withdraw(o);
    else if (o) void this.open(o);
  }
}
