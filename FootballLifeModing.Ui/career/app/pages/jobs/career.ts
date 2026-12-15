import { Component, computed, signal } from '@angular/core';
import { Crest } from '@ui/shared/crest';
import { day } from '../../core/format';
import { Spell } from '../../core/models';
import { firstValue, openCareerDialog } from '../../shared/dialogs';
import { ResignData, ResignDialog } from '../../shared/job-dialogs';
import { ContractData, ContractOfferDialog } from '../../shared/board-dialogs';
import { padFocus } from '../../shared/pad-list';
import { CARD_STYLES, TX_STYLES } from '../transfers/common';
import { JOB_STYLES, JobsBar, JobsStep } from './common';

/** Your spells, latest first, with their records; and leaving the job you hold, behind a popup. */
@Component({
  selector: 'fl-jobs-career',
  imports: [JobsBar, Crest],
  template: `
    <div class="tx">
      <fl-jobs-bar [crumbs]="['Jobs', 'Your career']" [jobs]="jobs()" />
      @if (jobs(); as j) {
        <div class="sum">
          <div><span class="k">Matches</span><b>{{ total().played }}</b></div>
          <div><span class="k">Won · drawn · lost</span><b>{{ total().won }} · {{ total().drawn }} · {{ total().lost }}</b></div>
          <div><span class="k">Won</span><b class="good">{{ share(total()) }}%</b></div>
          <div><span class="k">Biggest job held</span><b>{{ j.biggest }}</b></div>
        </div>
        <div class="cols">
          <div class="scroll">
            <span class="k">Your spells, latest first</span>
            @for (s of j.spells; track s.started + s.club; let i = $index) {
              <div class="sp" tabindex="0" [attr.data-first]="i === 0 ? '' : null">
                <fl-crest kind="clubs" [id]="s.clubId" [name]="s.club" />
                <span class="t"><b>{{ s.club }}</b><small>{{ s.kind === 'nation' ? 'National team · ' : '' }}{{ day(s.started) }} – {{ s.ended ? day(s.ended) : 'now' }}</small></span>
                <span class="rec"><span class="k">P {{ s.record.played }} · W {{ s.record.won }} · D {{ s.record.drawn }} · L {{ s.record.lost }}</span>
                  <span class="wdl"><i class="w" [style.width.%]="part(s, 'won')"></i><i class="d" [style.width.%]="part(s, 'drawn')"></i><i class="l" [style.width.%]="part(s, 'lost')"></i></span></span>
                <span class="pc2"><span class="k">Won</span><b>{{ share(s.record) }}%</b></span>
                <span class="end" [class.now]="!s.ended">{{ s.ended ? ended(s.why) : 'In the job' }}</span>
              </div>
            } @empty { <p class="muted">No spells yet.</p> }
          </div>
          <div class="side">
            @if (j.contract; as k) {
              <span class="k">Your contract</span>
              @if (k.club) {
                <div class="ct">
                  <b>{{ k.club }} · to {{ k.expires ? day(k.expires) : '' }}</b>
                  <small>{{ k.seasons === 1 ? 'One season' : k.seasons + ' seasons' }} from {{ k.signed ? day(k.signed) : '' }}{{ k.monthsLeft !== null ? ' · ' + monthsWord(k.monthsLeft) + ' left' : '' }}</small>
                  @if (k.relegation) { <small class="warn">{{ k.relegation }}</small> }
                  <p [class.good]="k.stance === 'offer'" [class.bad]="k.stance === 'run'">{{ k.stanceWords }}</p>
                </div>
                @if (k.stance === 'offer') {
                  <button type="button" class="leave go" data-contract (click)="answerOffer()">
                    <b>Answer the board's offer</b><small>Sign it, name a length of your own, or turn it down.</small>
                  </button>
                } @else {
                  <button type="button" class="leave go" data-contract [disabled]="!k.canAsk || busy()" (click)="askForContract()">
                    <b>Ask for a new contract</b><small>{{ k.askRead }}</small>
                  </button>
                }
              }
              @if (k.nation) { <p class="muted nat">{{ k.nation }}</p> }
            }
            <span class="k">Leave a job</span>
            <button type="button" class="leave" data-leave="club" [disabled]="!j.managing" (click)="resign('club')">
              <b>{{ j.managing ? 'Resign at ' + j.club : 'Resign at your club' }}</b>
              <small>{{ j.managing ? 'You are out of work until another club takes you. The world plays on without you.' : 'You have no club to leave.' }}</small>
            </button>
            <button type="button" class="leave" data-leave="nation" [disabled]="!j.country" (click)="resign('nation')">
              <b>{{ j.country ? 'Resign as manager of ' + j.country : 'Resign as a national manager' }}</b>
              <small>{{ j.country ? 'Hands ' + j.country + ' back to its association. Your club job is not touched.' : 'You have no country to leave.' }}</small>
            </button>
          </div>
        </div>
      }
    </div>
  `,
  styles: [TX_STYLES, CARD_STYLES, JOB_STYLES, `
    .cols { flex: 1; min-height: 0; display: grid; grid-template-columns: minmax(0, 1fr) 340px; gap: 18px; }
    .scroll { gap: 8px; }
    .sp { display: grid; grid-template-columns: 48px minmax(0, 1fr) 230px 80px 170px; gap: 16px; align-items: center; padding: 14px 18px; border-radius: 14px;
      background: linear-gradient(180deg, var(--panel), var(--panel-2)); border: 1px solid var(--line); flex: none; }
    .sp:focus { outline: none; border-color: var(--accent); box-shadow: 0 0 0 2px var(--accent) inset; }
    .sp fl-crest { --crest-size: 44px; }
    .sp .t { display: flex; flex-direction: column; min-width: 0; }
    .sp .t b { font: 800 21px/1.1 var(--heading); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .sp .t small { color: var(--faint); font-size: 12.5px; }
    .rec { display: flex; flex-direction: column; gap: 6px; }
    .wdl { display: flex; height: 8px; border-radius: 4px; overflow: hidden; background: rgba(255, 255, 255, .06); }
    .wdl .w { background: var(--good); } .wdl .d { background: var(--faint); } .wdl .l { background: var(--danger); }
    .pc2 b { display: block; font: 700 21px var(--heading); }
    .end { font-size: 13.5px; color: var(--muted); }
    .end.now { color: var(--good); font-weight: 600; }
    .side { display: flex; flex-direction: column; gap: 10px; }
    .leave { display: flex; flex-direction: column; gap: 3px; padding: 15px 18px; border-radius: 14px; text-align: left; font: inherit; cursor: pointer;
      background: linear-gradient(180deg, var(--panel), var(--panel-2)); border: 1px solid rgba(255, 92, 108, .3); color: var(--text); }
    .leave b { font: 700 19px var(--heading); color: var(--danger); }
    .leave small { color: var(--faint); font-size: 13px; }
    .leave:focus, .leave:hover { outline: none; border-color: var(--danger); box-shadow: 0 0 0 2px var(--danger) inset; }
    .leave:disabled { opacity: .5; border-color: var(--line); cursor: default; }
    .leave:disabled b { color: var(--faint); }
    .ct { display: flex; flex-direction: column; gap: 4px; padding: 14px 18px; border-radius: 14px; background: linear-gradient(180deg, var(--panel), var(--panel-2)); border: 1px solid var(--line); }
    .ct b { font: 700 18px var(--heading); }
    .ct small { color: var(--faint); font-size: 12.5px; }
    .ct .warn { color: var(--danger); }
    .ct p { margin: 4px 0 0; font-size: 13.5px; line-height: 1.45; color: var(--muted); }
    .ct p.good { color: var(--good); } .ct p.bad { color: var(--danger); }
    .leave.go { border-color: rgba(245, 184, 61, .35); }
    .leave.go b { color: var(--accent); }
    .leave.go:focus, .leave.go:hover { border-color: var(--accent); box-shadow: 0 0 0 2px var(--accent) inset; }
    .nat { font-size: 13px; margin: 0; }
  `],
})
export class JobsCareerPage extends JobsStep {
  protected override readonly hints = '✚ Spells, contract and leaving · A Choose · B Back';
  protected readonly day = day;
  protected readonly total = computed(() => (this.jobs()?.spells ?? []).reduce((t, s) => ({
    played: t.played + s.record.played, won: t.won + s.record.won, drawn: t.drawn + s.record.drawn, lost: t.lost + s.record.lost,
  }), { played: 0, won: 0, drawn: 0, lost: 0 }));
  private first = true;

  protected async load() {
    this.jobs.set(await this.api.jobs());
    if (this.first) { this.first = false; padFocus('.tx [data-first]'); }
  }

  protected share(r: { played: number; won: number }) { return r.played ? Math.round(100 * r.won / r.played) : 0; }
  protected part(s: Spell, k: 'won' | 'drawn' | 'lost') { return s.record.played ? 100 * s.record[k] / s.record.played : 0; }

  protected ended(why: string) {
    if (!why) return 'Ended';
    return why.charAt(0).toUpperCase() + why.slice(1);
  }

  protected readonly busy = signal(false);

  protected monthsWord(m: number) { return m <= 0 ? 'Weeks' : m === 1 ? 'One month' : `${m} months`; }

  protected async answerOffer() {
    const k = this.jobs()?.contract;
    if (!k) return;
    const ref = openCareerDialog<ContractOfferDialog, ContractData, boolean>(this.dialog, ContractOfferDialog, { contract: k },
      { width: 'min(760px, 92vw)', autoFocus: false });
    if (await firstValue(ref.afterClosed())) await this.load();
    requestAnimationFrame(() => padFocus(['.tx [data-contract]:not([disabled])', '.tx [data-first]'], { take: true }));
  }

  protected async askForContract() {
    if (this.busy()) return;
    this.busy.set(true);
    try {
      await this.act(async () => {
        const r = await this.api.askForContract();
        return { message: r.said };
      });
    } finally {
      this.busy.set(false);
    }
    requestAnimationFrame(() => padFocus(['.tx [data-contract]:not([disabled])', '.tx [data-first]'], { take: true }));
  }

  protected async resign(kind: 'club' | 'nation') {
    const j = this.jobs();
    const name = kind === 'club' ? j?.club : j?.country;
    if (!j || !name) return;
    const ref = openCareerDialog<ResignDialog, ResignData, boolean>(this.dialog, ResignDialog, { kind, name },
      { width: 'min(720px, 92vw)', autoFocus: false });
    if (await firstValue(ref.afterClosed())) await this.act(() => this.api.resign(kind));
    requestAnimationFrame(() => padFocus([`.tx [data-leave="${kind}"]:not([disabled])`, '.tx [data-first]'], { take: true }));
  }
}
