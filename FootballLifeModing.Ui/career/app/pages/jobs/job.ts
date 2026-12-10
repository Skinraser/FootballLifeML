import { Component, computed, input } from '@angular/core';
import { Crest } from '@ui/shared/crest';
import { day } from '../../core/format';
import { padFocus } from '../../shared/pad-list';
import { CARD_STYLES, TX_STYLES } from '../transfers/common';
import { JOB_STYLES, JobsBar, JobsStep, verdictTone, verdictWord, where } from './common';

/**
 * One open job, read in full: why it is open, the five things the board will weigh with which way
 * each pulls, your assistant's read, and the job's size against your reach. X applies; LT / RT
 * step to the job before or after in the list it was opened from.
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
              <h3>The size of it</h3>
              <div class="scale">
                <i [style.width.%]="j.reputation"></i>
                <u class="job" [style.left.%]="v.reputation"></u>
                <u class="reach" [style.left.%]="j.ceiling"></u>
              </div>
              <div class="legend">
                <span><b class="gold">{{ j.reputation }}</b> you</span>
                <span><b>{{ v.reputation }}</b> the job</span>
                <span><b class="good">{{ j.ceiling }}</b> your reach</span>
              </div>
              <p class="muted small">{{ sizeNote() }}</p>
              <div class="dates">
                <div><span class="k">{{ v.talking ? 'You are' : 'They would answer' }}</span><b>{{ v.talking ? 'talking' : day(v.decides) }}</b></div>
                <div><span class="k">They appoint by</span><b>{{ day(v.closes) }}</b></div>
              </div>
              <div class="acts">
                @if (canApply(v)) {
                  <button type="button" class="big-btn primary" data-first (click)="applyHere()"><kbd>X</kbd>Apply for this job</button>
                } @else {
                  <p class="why-not">{{ whyNot() }}</p>
                }
                <button type="button" class="big-btn" [attr.data-first]="canApply(v) ? null : ''" (click)="club()"><kbd>Y</kbd>{{ v.kind === 'nation' ? 'Their team' : 'Their club page' }}</button>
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
    .scale { position: relative; height: 12px; border-radius: 6px; background: rgba(255, 255, 255, .08); margin-top: 8px; }
    .scale i { position: absolute; inset: 0 auto 0 0; border-radius: 6px; background: var(--accent); }
    .scale u { position: absolute; top: -7px; width: 4px; height: 26px; border-radius: 2px; transform: translateX(-2px); }
    .scale u.job { background: #fff; } .scale u.reach { background: var(--good); }
    .legend { display: flex; justify-content: space-between; font-size: 12.5px; color: var(--faint); }
    .legend b { font: 700 17px var(--heading); color: var(--text); margin-right: 3px; }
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
  protected override readonly hints = 'X Apply · Y Club page · LT / RT Other jobs · B Back';
  protected override readonly hasSecondary = true;
  protected override readonly up = '/jobs/open';
  protected readonly where = where;
  protected readonly verdictWord = verdictWord;
  protected readonly weightWord = (w: string) => w === 'most' ? 'Matters most' : w === 'little' ? 'Matters little' : 'Matters';
  protected readonly verdictTone = verdictTone;
  protected readonly day = day;

  protected readonly v = computed(() => this.jobs()?.vacancies.find(x => x.clubId === Number(this.id())) ?? null);

  protected readonly sizeNote = computed(() => {
    const j = this.jobs(), v = this.v();
    if (!j || !v) return '';
    if (v.reputation > j.ceiling) return `Out of your reach for now: a job of ${v.reputation} against your ${j.ceiling}. Reputation is most of that reach, and a board that is delighted with you and a name that is rising widen it.`;
    return v.reputation > j.reputation ? 'Inside your reach. A board looks for a manager of about the job\'s size; you would be stepping up.'
      : 'Inside your reach, and no bigger than your name.';
  });

  protected readonly whyNot = computed(() => {
    const v = this.v();
    if (!v) return '';
    if (v.talking) return 'You are already talking to them: see Talks.';
    if (v.turnedDownUntil) return `They turned you down lately and will not read another application from you before ${day(v.turnedDownUntil)}.`;
    return 'Out of your reach: come back to this one when your name has grown.';
  });

  private shownFor = '';

  protected async load() {
    this.jobs.set(await this.api.jobs());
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

  protected club() {
    const v = this.v();
    if (v) void this.router.navigate(['/team'], { queryParams: { id: v.clubId } });
  }

  protected override primary() { void this.applyHere(); }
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
