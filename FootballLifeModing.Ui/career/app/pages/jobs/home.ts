import { Component, computed } from '@angular/core';
import { Crest } from '@ui/shared/crest';
import { JobsView, Vacancy } from '../../core/models';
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
                  <span class="t"><b>{{ v.club }}</b><small>{{ where(v) }} · job {{ v.reputation }}</small></span>
                  <span class="pill" [class]="'pill ' + verdictTone(v)">{{ verdictWord(v) }}</span>
                </span>
              }
            } @else {
              <span class="quiet">Nothing in your reach just now. A club's job falls open when its season goes badly wrong.</span>
            }
            <span class="big good">{{ j.vacancies.length }}<small>open · {{ within() }} in your reach</small></span>
          </button>

          <button type="button" class="hub" [class.hot]="approach()" (click)="go('/jobs/talking')">
            @if (approach(); as a) { <span class="badge hot">An offer</span> }
            <span class="k">Talking</span><h2>Talks</h2>
            @if (approach(); as a) { <p>{{ a.club }} want you. On the table until {{ dayMonth(a.by) }}.</p> }
            @if (applied(); as a) { <p class="muted">You applied to {{ a.club }}: they answer by {{ dayMonth(a.by) }}.</p> }
            @if (!j.talking.length) { <p>You are not talking to anybody.</p> }
            <span class="big">{{ j.talking.length }}<small>open</small></span>
          </button>

          <button type="button" class="hub" (click)="go('/jobs/career')">
            <span class="k">Your career</span><h2>Spells</h2>
            <p>{{ spellNames() }}</p>
            <p class="muted small">Leave your club{{ j.country ? ' or your country' : '' }} from here.</p>
            <span class="big">{{ played() }}<small>matches{{ played() ? ' · ' + wonShare() + '% won' : '' }}</small></span>
          </button>

          <button type="button" class="hub" (click)="go('/jobs/open')">
            <span class="k">Your standing</span><h2>Your reach</h2>
            <p>Reputation is most of it. A delighted board and a rising name widen it.</p>
            <span class="reach"><i [style.width.%]="j.reputation"></i><u [style.left.%]="j.ceiling"></u></span>
            <span class="scale"><span>you · {{ j.reputation }}</span><span>reach · {{ j.ceiling }}</span><span>100</span></span>
            <span class="pills">
              @if (j.managing) { <span class="pill" [class.good]="j.board >= 55" [class.warn]="j.board < 55 && j.board >= 40" [class.bad]="j.board < 40">{{ boardWord(j.board) }}</span> }
              <span class="pill" [class.good]="moving() === 'rising'" [class.bad]="moving() === 'slipping'" [class.mute]="moving() === 'steady'">Name {{ moving() }}</span>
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
    .home { flex: 1; min-height: 0; display: grid; grid-template-columns: 1.4fr 1fr 1fr; grid-template-rows: 1fr 1fr; gap: 16px; }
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
    .reach { position: relative; display: block; height: 10px; border-radius: 5px; background: rgba(255, 255, 255, .08); margin: 14px 0 6px; }
    .reach i { position: absolute; inset: 0 auto 0 0; border-radius: 5px; background: var(--accent); }
    .reach u { position: absolute; top: -5px; width: 3px; height: 20px; border-radius: 2px; background: var(--good); }
    .scale { display: flex; justify-content: space-between; font-size: 12.5px; color: var(--faint); }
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
  protected override readonly hasSecondary = true;
  protected override readonly up = null;
  protected readonly where = where;
  protected readonly verdictWord = verdictWord;
  protected readonly verdictTone = verdictTone;
  protected readonly boardWord = boardWord;
  protected readonly dayMonth = dayMonth;

  protected readonly best = computed(() => ordered((this.jobs()?.vacancies ?? []).filter(v => v.within && !v.turnedDownUntil)).slice(0, 3));
  protected readonly within = computed(() => (this.jobs()?.vacancies ?? []).filter(v => v.within).length);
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
  /** How your name is moving, as the record read says it. */
  protected readonly moving = computed(() => {
    const r = this.jobs()?.recordRead ?? '';
    return r.includes('rising') ? 'rising' : r.includes('slipping') ? 'slipping' : 'steady';
  });
  protected readonly stories = computed(() => ordered(this.jobs()?.vacancies ?? []).slice(0, 2));
  private first = true;

  protected async load() {
    this.jobs.set(await this.api.jobs());
    if (this.first) { this.first = false; padFocus('.tx [data-first]'); }
  }

  /** A line of the kind a paper would run about a job being open. */
  protected headline(v: Vacancy, j: JobsView): string {
    if (v.talking) return `${v.club} are talking to ${j.managing ? j.club : 'an out-of-work coach'}`;
    if (v.within) return `${v.club} look for a new manager after ${v.reason}`;
    return `${v.club} want a big name — a manager of ${v.reputation} and up`;
  }

  protected override primary() { this.go('/jobs/open'); }
  protected override secondary() { this.go('/jobs/talking'); }
}
