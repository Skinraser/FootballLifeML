import { Component, computed, input, signal } from '@angular/core';
import { Crest } from '@ui/shared/crest';
import { day } from '../../core/format';
import { Vacancy } from '../../core/models';
import { padFocus } from '../../shared/pad-list';
import { CARD_STYLES, TX_STYLES } from '../transfers/common';
import { JOB_STYLES, JobsBar, JobsStep, verdictTone, verdictWord, where } from './common';

/**
 * One open job, read in full: why it is open, the things the board will weigh with which way each
 * pulls, your assistant's read, and the shortlist it is choosing from. X applies, or answers the
 * interview once you have; LT / RT step to the job before or after in the list it was opened from.
 */
@Component({
  selector: 'fl-job',
  imports: [JobsBar, Crest],
  template: `
    <div class="tx">
      <fl-jobs-bar [crumbs]="['Jobs', 'Open jobs', v()?.club ?? 'A job']" [jobs]="jobs()" />
      @if (jobs(); as j) {
        @if (v(); as v) {
          <div class="banner" [class.nation]="v.kind === 'nation'">
            <fl-crest kind="clubs" [id]="v.clubId" [name]="v.club" />
            <div class="t">
              <span class="k">{{ v.confederation ? v.confederation + ' · ' : '' }}{{ where(v) }}</span>
              <h2>{{ v.club }}</h2>
              <p>{{ v.reason }}.</p>
            </div>
            <span class="verd" [class]="'verd ' + verdictTone(v)">{{ verdictWord(v) }}</span>
          </div>
          <div class="cols">
            <div class="left">
              @if (v.needTitle) {
                <div class="need" [attr.data-need]="v.need">
                  <span class="k">What they want</span>
                  <b>{{ v.needTitle }}</b>
                  <p>{{ v.wants }}</p>
                </div>
              }
              <span class="k">What the board will weigh, what matters most to them first</span>
              @for (f of v.factors ?? []; track f.label) {
                <div class="fac" [attr.data-tone]="f.tone" [attr.data-weight]="f.weight">
                  <span class="key">{{ f.label }}</span><span>{{ f.read }}</span>
                  <span class="wt"><i></i><i></i><i></i>{{ weightWord(f.weight) }}</span>
                  <em>{{ f.tone === 'good' ? 'For' : f.tone === 'bad' ? 'Against' : 'Even' }}</em>
                </div>
              }
              @if (v.read) { <p class="say" [class.good]="v.verdict === 'yes'" [class.bad]="v.verdict === 'no'">Your assistant: “{{ v.read }}”</p> }
            </div>
            <div class="card jside">
              <h3>The shortlist</h3>
              <p class="muted small">{{ v.talking ? 'You are on it. Where the board leans today:' : 'Who they are looking at, and where you would stand if you applied.' }}</p>
              <div class="list">
                @for (c of v.shortlist ?? []; track c.name) {
                  <div class="cand" [class.me]="c.you">
                    <div class="top"><b>{{ c.you ? 'You' : c.name }}</b>
                      <span class="lean" [attr.data-lean]="c.lean">{{ c.lean }}</span></div>
                    @if (!c.you) {
                      <small>{{ c.line }}</small>
                      <span class="tags">@for (t of c.tags; track t) {<i>{{ t }}</i>}<i class="known">{{ c.known }}</i></span>
                    } @else {
                      <small>{{ c.why }}</small>
                    }
                  </div>
                }
              </div>
              <div class="dates">
                <div><span class="k">{{ v.talking ? 'You are' : 'They would answer' }}</span><b>{{ v.talking ? 'talking' : day(v.decides) }}</b></div>
                <div><span class="k">They appoint by</span><b>{{ day(v.closes) }}</b></div>
              </div>
              <div class="acts">
                @if (applyable(v)) {
                  <button type="button" class="big-btn primary" data-first (click)="applyHere()"><kbd>X</kbd>Apply for this job</button>
                } @else if (v.interview && unanswered()) {
                  <button type="button" class="big-btn primary" data-first (click)="interviewHere()"><kbd>X</kbd>The interview · {{ unanswered() }} to answer</button>
                } @else {
                  <p class="why-not">{{ whyNot() }}</p>
                }
                <button type="button" class="big-btn" [attr.data-first]="applyable(v) || (v.interview && unanswered()) ? null : ''" (click)="club()"><kbd>Y</kbd>{{ v.kind === 'nation' ? 'Their team' : 'Their club page' }}</button>
              </div>
            </div>
          </div>
        } @else {
          <p class="empty">This job is no longer open: somebody has been appointed.</p>
        }
      }
    </div>
  `,
  styles: [TX_STYLES, CARD_STYLES, JOB_STYLES, `
    .banner { display: flex; align-items: center; gap: 20px; padding: 18px 24px; border-radius: 18px; flex: none;
      background: linear-gradient(100deg, #1d3f2c, #16233f 72%); }
    .banner.nation { background: linear-gradient(100deg, #1b2f4f, #16233f 72%); }
    .banner fl-crest { --crest-size: 76px; }
    .banner .t { min-width: 0; }
    .banner h2 { margin: 2px 0 0; font: 800 44px/1 var(--heading); }
    .banner p { margin: 6px 0 0; color: var(--muted); }
    .verd { margin-left: auto; padding: 10px 18px; border-radius: 12px; border: 2px solid currentColor; font: 800 21px var(--heading);
      text-transform: uppercase; letter-spacing: .04em; white-space: nowrap; }
    .verd.good { color: var(--good); } .verd.warn { color: var(--accent); } .verd.bad { color: var(--danger); }
    .verd.talk { color: var(--purple); } .verd.mute { color: var(--faint); }
    .cols { flex: 1; min-height: 0; display: grid; grid-template-columns: minmax(0, 1fr) 420px; gap: 18px; }
    .left { display: flex; flex-direction: column; gap: 6px; min-height: 0; overflow: auto; }
    .need { padding: 12px 16px; border-radius: 12px; background: rgba(90, 169, 255, .1); border: 1px solid rgba(90, 169, 255, .35);
      display: grid; grid-template-columns: auto 1fr; column-gap: 14px; align-items: baseline; flex: none; }
    .need .k { grid-column: 1 / -1; }
    .need b { font: 800 22px var(--heading); color: #8cc4ff; white-space: nowrap; }
    .need p { margin: 0; color: var(--muted); font-size: 14px; line-height: 1.4; }
    .need[data-need='survival'] { background: var(--danger-soft); border-color: rgba(255, 107, 107, .4); } .need[data-need='survival'] b { color: var(--danger); }
    .need[data-need='honours'] { background: var(--accent-soft); border-color: rgba(245, 198, 61, .4); } .need[data-need='honours'] b { color: var(--accent); }
    .need[data-need='promotion'] { background: var(--good-soft); border-color: rgba(70, 211, 154, .4); } .need[data-need='promotion'] b { color: var(--good); }
    .wt { display: inline-flex; align-items: center; gap: 3px; font-size: 12px; color: var(--faint); white-space: nowrap; }
    .wt i { width: 6px; height: 14px; border-radius: 2px; background: rgba(255, 255, 255, .12); }
    .wt i:last-of-type { margin-right: 6px; }
    .fac[data-weight='most'] .wt i, .fac[data-weight='some'] .wt i:nth-child(-n+2), .fac[data-weight='little'] .wt i:first-child { background: var(--text); }
    .fac[data-weight='most'] .wt { color: var(--text); font-weight: 700; }
    .fac[data-weight='little'] { opacity: .72; }
    .fac { display: grid; grid-template-columns: 150px 1fr 130px 64px; gap: 14px; align-items: center; padding: 8px 16px; border-radius: 12px;
      background: rgba(0, 0, 0, .25); border: 1px solid var(--line); font-size: 14.5px; }
    .fac .key { font: 700 17px var(--heading); }
    .fac em { font-style: normal; text-align: right; font: 700 13px var(--body-font); color: var(--faint); }
    .fac[data-tone='good'] { box-shadow: inset 4px 0 0 var(--good); } .fac[data-tone='good'] em { color: var(--good); }
    .fac[data-tone='bad'] { box-shadow: inset 4px 0 0 var(--danger); } .fac[data-tone='bad'] em { color: var(--danger); }
    .say { margin: 6px 0 0; padding: 14px 18px; border-radius: 14px; background: var(--accent-soft); color: var(--accent); font-size: 15px; font-weight: 600; line-height: 1.45; }
    .say.good { background: var(--good-soft); color: var(--good); }
    .say.bad { background: var(--danger-soft); color: var(--danger); }
    .list { display: flex; flex-direction: column; gap: 8px; flex: 1 1 0; min-height: 150px; overflow: auto; }
    .cand .tags i:not(.known) { display: none; }
    .cand:first-child .tags i:not(.known) { display: inline; }
    .cand { display: flex; flex-direction: column; gap: 4px; padding: 10px 14px; border-radius: 12px; background: rgba(0, 0, 0, .22);
      border: 1px solid var(--line); }
    .cand.me { border-color: rgba(245, 184, 61, .5); }
    .cand .top { display: flex; align-items: center; gap: 10px; }
    .cand .top b { font: 800 16px/1.2 var(--heading); }
    .cand small { color: var(--muted); font-size: 12.5px; line-height: 1.4; }
    .lean { margin-left: auto; white-space: nowrap; font: 700 11.5px var(--body-font); padding: 3px 9px; border-radius: 999px;
      background: rgba(255, 255, 255, .06); color: var(--faint); }
    .lean[data-lean='Front-runner'] { background: var(--good-soft); color: var(--good); }
    .lean[data-lean='In with a chance'] { background: var(--accent-soft); color: var(--accent); }
    .tags { display: flex; flex-wrap: wrap; gap: 5px; }
    .tags i { font-style: normal; font-size: 11.5px; padding: 2px 8px; border-radius: 999px; background: var(--fill); color: var(--muted); }
    .tags i.known { background: rgba(140, 196, 255, .12); color: #8cc4ff; }
    .small { margin: 0; font-size: 13px; line-height: 1.45; }
    .dates { display: grid; grid-template-columns: 1fr 1fr; gap: 10px; }
    .dates div { padding: 12px 14px; border-radius: 12px; background: rgba(0, 0, 0, .25); display: flex; flex-direction: column; gap: 3px; }
    .dates b { font: 700 19px var(--heading); }
    .acts { margin-top: auto; display: flex; flex-direction: column; gap: 10px; }
    .acts .big-btn { display: flex; align-items: center; justify-content: center; gap: 8px; }
    .acts .big-btn:focus { outline: 3px solid var(--accent); outline-offset: 2px; }
    .acts kbd { font: 800 11px var(--body-font); width: 22px; height: 22px; border-radius: 50%; display: inline-grid; place-items: center; background: rgba(0, 0, 0, .25); }
    .why-not { margin: 0; padding: 12px 14px; border-radius: 12px; background: var(--fill); color: var(--muted); font-size: 13.5px; line-height: 1.45; }
  `],
})
export class JobPage extends JobsStep {
  readonly id = input<string>();
  protected override readonly hints = 'X Apply / interview · Y Club page · LT / RT Other jobs · B Back';
  protected override readonly hasSecondary = true;
  protected override readonly up = '/jobs/open';
  protected readonly where = where;
  protected readonly verdictWord = verdictWord;
  protected readonly weightWord = (w: string) => w === 'most' ? 'Matters most' : w === 'little' ? 'Matters little' : 'Matters';
  protected readonly verdictTone = verdictTone;
  protected readonly day = day;

  protected readonly v = computed(() => this.jobs()?.vacancies.find(x => x.clubId === Number(this.id())) ?? null);

  /** canApply without narrowing, so the template's else branches still see the job. */
  protected applyable(v: Vacancy): boolean { return this.canApply(v); }

  /** Your interview's questions still to answer, read off the job's application. */
  protected readonly unanswered = signal(0);

  protected readonly whyNot = computed(() => {
    const v = this.v();
    if (!v) return '';
    if (v.talking) return 'You are already talking to them: see Talks.';
    if (v.turnedDownUntil) return `They turned you down lately and will not read another application from you before ${day(v.turnedDownUntil)}.`;
    return 'They are not reading applications from you just now.';
  });

  private shownFor = '';

  protected async load() {
    this.jobs.set(await this.api.jobs());
    const id = this.v()?.interview;
    this.unanswered.set(id ? (await this.api.interview(id)).questions.filter(q => q.answer === null).length : 0);
    this.flow.focused.set(Number(this.id()));
    if (this.shownFor !== this.id()) {
      this.shownFor = this.id() ?? '';
      padFocus('.tx [data-first]', { take: true });
    }
  }

  protected async applyHere() {
    const v = this.v();
    if (v) await this.apply(v);
    requestAnimationFrame(() => padFocus('.tx [data-first]', { take: true }));
  }

  protected async interviewHere() {
    const id = this.v()?.interview;
    if (id) await this.interview(id);
    requestAnimationFrame(() => padFocus('.tx [data-first]', { take: true }));
  }

  protected club() {
    const v = this.v();
    if (v) void this.router.navigate(['/team'], { queryParams: { id: v.clubId } });
  }

  protected override primary() { void (this.canApply(this.v()) ? this.applyHere() : this.interviewHere()); }
  protected override secondary() { this.club(); }

  /** The job before or after in the list it was opened from. */
  protected override tabStep(step: number): boolean {
    const list = this.flow.list();
    const i = list.indexOf(Number(this.id()));
    if (list.length < 2 || i < 0) return true;
    const next = list[(i + step + list.length) % list.length];
    this.flow.focused.set(next);
    void this.router.navigate(['/jobs/open', next], { replaceUrl: true })
      .then(() => requestAnimationFrame(() => padFocus('.tx [data-first]', { take: true })));
    return true;
  }
}
