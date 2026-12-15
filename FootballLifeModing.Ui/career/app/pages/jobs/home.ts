import { Component, computed, signal } from '@angular/core';
import { Crest } from '@ui/shared/crest';
import { day } from '../../core/format';
import { JobsView, PitchView, Vacancy, WatchingClub } from '../../core/models';
import { padFocus } from '../../shared/pad-list';
import { CARD_STYLES, TX_STYLES } from '../transfers/common';
import { JOB_STYLES, JobsBar, JobsStep, boardWord, dayMonth, daysTo, ordered, verdictTone, verdictWord, where } from './common';

/**
 * Where every visit to Jobs starts: the open jobs with your best chances on them, whoever is
 * talking to you, your standing, your career, and what the papers are saying about the market.
 */
@Component({
  selector: 'fl-jobs-home',
  imports: [JobsBar, Crest],
  template: `
    <div class="tx">
      <fl-jobs-bar [crumbs]="['Jobs']" [jobs]="jobs()" />
      @if (jobs(); as j) {
        <div class="looking" aria-label="Open to offers">
          <span class="k">Open to offers</span>
          @for (k of kinds; track k.job) {
            <button type="button" class="look" [attr.data-look]="k.job" (click)="toggle(k.job)">
              <b>{{ k.label }}</b>
              <span class="pill" [class.good]="on(j, k.job)" [class.mute]="!on(j, k.job)">{{ on(j, k.job) ? 'Looking' : 'Not looking' }}</span>
            </button>
          }
          <small>{{ lookingLine(j) }}</small>
        </div>
        <div class="home">
          <button type="button" class="hub open" data-first (click)="go('/jobs/open')">
            @if (fresh(); as n) { <span class="badge info">{{ n }} new this week</span> }
            <span class="k">Manager market</span>
            <h2>Open jobs</h2>
            <p>Every job open around the world, a confederation at a time, likeliest first.</p>
            @if (best().length) {
              <span class="k gap">Your best chances today</span>
              @for (v of best(); track v.clubId) {
                <span class="mini">
                  <fl-crest kind="clubs" [id]="v.clubId" [name]="v.club" />
                  <span class="t"><b>{{ v.club }}</b><small>{{ where(v) }}</small></span>
                  <span class="pill" [class]="'pill ' + verdictTone(v)">{{ verdictWord(v) }}</span>
                </span>
              }
            } @else {
              <span class="quiet">No real chance for you just now. A club's job falls open when its season goes badly wrong.</span>
            }
            <span class="big good">{{ j.vacancies.length }}<small>open · {{ within() }} real chances</small></span>
          </button>

          <button type="button" class="hub" [class.hot]="approach()" (click)="go('/jobs/talking')">
            @if (approach(); as a) { <span class="badge hot">An offer</span> }
            <span class="k">Talking</span><h2>Talks</h2>
            @if (approach(); as a) { <p>{{ a.club }} want you. On the table until {{ dayMonth(a.by) }}.</p> }
            @if (applied(); as a) { <p class="muted">You applied to {{ a.club }}: they answer by {{ dayMonth(a.by) }}.</p> }
            @if (!j.talking.length) { <p>You are not talking to anybody.</p> }
            <span class="big">{{ j.talking.length }}<small>open</small></span>
          </button>

          <button type="button" class="hub" [class.hot]="watchOpen()" (click)="go('/jobs/watching')">
            @if (watchOpen()) { <span class="badge hot">Job open</span> }
            <span class="k">Without a job open</span><h2>Watching you</h2>
            @if (watching().length) {
              <p>{{ names(watching()) }}</p>
            } @else { <p>Nobody yet. You can offer yourself to any club from its page.</p> }
            @if (waiting(); as n) { <p class="muted small">{{ n === 1 ? 'One club is' : n + ' clubs are' }} answering your offer.</p> }
            <span class="big">{{ watching().length }}<small>watching</small></span>
          </button>

          <button type="button" class="hub" [class.hot]="j.contract?.stance === 'offer'" (click)="go('/jobs/career')">
            @if (j.contract?.stance === 'offer') { <span class="badge hot">Offer</span> }
            <span class="k">Spells and contract</span><h2>Your career</h2>
            @if (contractLine()) { <p>{{ contractLine() }}</p> }
            @if (j.contract?.club && j.contract?.stanceWords; as words) {
              <p class="small" [class.good]="j.contract?.stance === 'offer'" [class.bad]="j.contract?.stance === 'run'">{{ words }}</p>
            }
            <p class="muted small">{{ spellNames() }} Leave your club{{ j.country ? ' or your country' : '' }} from here.</p>
            <span class="big">{{ played() }}<small>matches{{ played() ? ' · ' + wonShare() + '% won' : '' }}</small></span>
          </button>

          <button type="button" class="hub" (click)="go('/manager')">
            <span class="k">What boards read</span><h2>Your case</h2>
            <p>{{ j.recordRead }}.</p>
            <p class="muted small">{{ j.formRead }}.</p>
            <span class="pills">
              @if (j.managing) { <span class="pill" [class.good]="j.board >= 55" [class.warn]="j.board < 55 && j.board >= 40" [class.bad]="j.board < 40">{{ boardWord(j.board) }}</span> }
              <span class="pill mute">Your record and where you are known ›</span>
            </span>
          </button>

          <div class="hub press" aria-label="In brief">
            <h2>In brief</h2>
            <span class="strap">What the papers say about the market</span>
            @for (v of stories(); track v.clubId) {
              <span class="hl"><small>{{ v.competition ?? (v.kind === 'nation' ? 'International' : 'The wire') }}</small>{{ headline(v, j) }}</span>
            } @empty {
              <span class="quiet">Nothing doing. Every club in the world is happy with its manager — for now.</span>
            }
          </div>
        </div>
      }
    </div>
  `,
  styles: [TX_STYLES, CARD_STYLES, JOB_STYLES, `
    .looking { display: flex; align-items: center; gap: 10px; margin-bottom: 14px; }
    .looking .k { margin-right: 4px; }
    .looking small { color: var(--faint); font-size: 13px; margin-left: 6px; }
    .look { display: inline-flex; align-items: center; gap: 12px; padding: 8px 10px 8px 16px; border-radius: 999px;
      background: var(--panel); border: 1px solid var(--line); color: var(--text); font: inherit; cursor: pointer; }
    .look b { font: 700 15px var(--heading); }
    .look:hover, .look:focus { outline: none; border-color: var(--accent); box-shadow: 0 0 0 2px var(--accent) inset; }
    .home { flex: 1; min-height: 0; display: grid; grid-template-columns: 1.3fr 1fr 1fr 1fr; grid-template-rows: 1fr 1fr; gap: 16px; }
    .press { grid-column: 4; grid-row: 1 / span 2; }
    .hub { position: relative; text-align: left; display: flex; flex-direction: column; gap: 6px; padding: 22px 24px; border-radius: 18px; min-height: 0; overflow: hidden;
      background: linear-gradient(180deg, var(--panel), var(--panel-2)); border: 1px solid var(--line); color: var(--text); cursor: pointer; font: inherit; }
    button.hub:hover, button.hub:focus { outline: none; border-color: var(--accent); box-shadow: 0 0 0 2px var(--accent) inset; }
    .hub h2 { margin: 0; font: 800 30px/1 var(--heading); }
    .hub p { margin: 0; color: var(--muted); font-size: 14px; }
    .hub p.small { font-size: 13px; }
    .hub .big { margin-top: auto; font: 800 54px/1 var(--heading); }
    .hub .big small { font: 600 14px var(--body-font); color: var(--faint); margin-left: 8px; }
    .hub .badge { position: absolute; top: 18px; right: 18px; }
    .hub.hot { border-color: var(--accent-line); }
    .open { grid-row: span 2; background: linear-gradient(160deg, rgba(61, 217, 193, .16), var(--panel) 55%, var(--panel-2)); }
    .open .gap { margin-top: 14px; }
    .mini { display: flex; align-items: center; gap: 12px; padding: 10px 14px; border-radius: 12px; background: rgba(0, 0, 0, .25); border: 1px solid var(--line); }
    .mini fl-crest { --crest-size: 36px; }
    .mini .t { flex: 1; min-width: 0; display: flex; flex-direction: column; }
    .mini .t b { font: 700 18px var(--heading); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .mini .t small { color: var(--faint); font-size: 12.5px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .quiet { color: var(--faint); font-size: 13.5px; font-style: italic; margin-top: 8px; }
    .pills { display: flex; gap: 8px; margin-top: auto; flex-wrap: wrap; }
    .press { cursor: default; background: #ece6da; color: #1b1712; gap: 0; }
    .press h2 { color: #1b1712; font-size: 26px; }
    .press .strap { font: italic 13px Georgia, serif; color: #5c5346; margin-bottom: 6px; }
    .press .hl { font: 700 15px/1.2 var(--heading); text-transform: uppercase; padding: 8px 0; border-bottom: 1px solid rgba(0, 0, 0, .14); }
    .press .hl small { display: block; font: 600 10px var(--body-font); letter-spacing: .12em; color: #b3262f; margin-bottom: 2px; }
    .press .quiet { color: #5c5346; }
  `],
})
export class JobsHomePage extends JobsStep {
  protected override readonly hints = 'A Open · X Open jobs · Y Talks';
  protected readonly watching = signal<WatchingClub[]>([]);
  protected readonly pitches = signal<PitchView[]>([]);
  protected readonly watchOpen = computed(() => this.watching().some(w => w.open));
  protected readonly waiting = computed(() => this.pitches().filter(p => p.status === 'waiting').length);
  protected override readonly hasSecondary = true;
  protected override readonly up = null;
  protected readonly where = where;
  protected readonly verdictWord = verdictWord;
  protected readonly verdictTone = verdictTone;
  protected readonly boardWord = boardWord;
  protected readonly dayMonth = dayMonth;

  protected readonly best = computed(() => ordered((this.jobs()?.vacancies ?? []).filter(v => v.verdict !== 'no' && !v.turnedDownUntil)).slice(0, 3));
  protected readonly within = computed(() => (this.jobs()?.vacancies ?? []).filter(v => v.verdict !== 'no').length);
  protected readonly fresh = computed(() => (this.jobs()?.vacancies ?? []).filter(v => {
    const n = daysTo(v.opened, this.state.info()?.date);
    return n !== null && n <= 7;
  }).length);
  protected readonly approach = computed(() => this.jobs()?.talking.find(o => o.kind === 'approach') ?? null);
  protected readonly applied = computed(() => this.jobs()?.talking.find(o => o.kind === 'application') ?? null);
  protected readonly played = computed(() => (this.jobs()?.spells ?? []).reduce((n, s) => n + s.record.played, 0));
  protected readonly wonShare = computed(() => {
    const p = this.played();
    return p ? Math.round(100 * (this.jobs()?.spells ?? []).reduce((n, s) => n + s.record.won, 0) / p) : 0;
  });
  protected readonly spellNames = computed(() => {
    const s = this.jobs()?.spells ?? [];
    if (!s.length) return 'No spells yet.';
    const names = [...s].reverse().map(x => x.club);
    return `${s.length === 1 ? 'One spell' : s.length + ' spells'}: ${names.slice(-4).join(', ')}.`;
  });
  /** Your contract in one line: the club, its end, and how long that is. */
  protected readonly contractLine = computed(() => {
    const k = this.jobs()?.contract;
    if (!k?.club || !k.expires) return '';
    const left = k.monthsLeft === null ? '' : k.monthsLeft <= 0 ? ' · weeks left' : k.monthsLeft === 1 ? ' · one month left' : ` · ${k.monthsLeft} months left`;
    return `${k.club} to ${day(k.expires)}${left}`;
  });
  protected readonly stories = computed(() => ordered(this.jobs()?.vacancies ?? []).slice(0, 2));
  protected readonly kinds = [
    { job: 'club' as const, label: 'Club jobs' },
    { job: 'nation' as const, label: 'National teams' },
  ];
  private first = true;

  protected async load() {
    const [jobs, watching, pitches] = await Promise.all([this.api.jobs(), this.api.watching(), this.api.pitches()]);
    this.jobs.set(jobs);
    this.watching.set(watching);
    this.pitches.set(pitches);
    if (this.first) { this.first = false; padFocus('.tx [data-first]'); }
  }

  protected on(j: JobsView, job: 'club' | 'nation'): boolean {
    return job === 'club' ? j.lookingForClub : j.lookingForNation;
  }

  /** What the switches mean today. */
  protected lookingLine(j: JobsView): string {
    if (j.lookingForClub && j.lookingForNation) return 'Clubs and countries with a job open may call you.';
    if (!j.lookingForClub && !j.lookingForNation) return 'Nobody calls — only a club you told you would listen to. You can always apply.';
    return j.lookingForClub ? 'Clubs may call you; no country will.' : 'Countries may call you; only clubs you told you would listen to will.';
  }

  /** A on a switch: looking, or not. */
  protected async toggle(job: 'club' | 'nation') {
    const j = this.jobs();
    if (!j) return;
    await this.notify.guard(async () => this.jobs.set(await this.api.setLooking(job, !this.on(j, job))));
    requestAnimationFrame(() => padFocus(`.tx [data-look="${job}"]`, { take: true }));
  }

  protected names(ws: WatchingClub[]): string {
    const n = ws.map(w => w.club);
    return n.length <= 3 ? n.join(', ') + '.' : `${n.slice(0, 3).join(', ')} and ${n.length - 3} more.`;
  }

  /** A line of the kind a paper would run about a job being open. */
  protected headline(v: Vacancy, j: JobsView): string {
    if (v.talking) return `${v.club} are talking to ${j.managing ? j.club : 'an out-of-work coach'}`;
    return `${v.club} look for a new manager after ${v.reason}`;
  }

  protected override primary() { this.go('/jobs/open'); }
  protected override secondary() { this.go('/jobs/talking'); }
}
