import { Component, computed, signal } from '@angular/core';
import { Crest } from '@ui/shared/crest';
import { ordinal } from '../core/format';
import { PitchView, WatchingClub } from '../core/models';
import { JobsBar, JobsStep } from './jobs/common';
import { TX_STYLES } from './transfers/common';
import { padFocus } from '../shared/pad-list';

/**
 * The clubs keeping an eye on you (board 44): clubs with no job open whose case for you would carry
 * the day if one came open. Your agent hears it; nobody tells you. ▲ ▼ picks a club, X lets it know
 * you would listen (or takes that back). When its job comes open, it calls you first.
 */
@Component({
  selector: 'fl-watching',
  imports: [Crest, JobsBar],
  template: `
    <div class="tx watching">
      <fl-jobs-bar [crumbs]="['Jobs', 'Watching you']" [jobs]="jobs()" />
      <div class="two">
        <section class="panel list">
          <h2 class="title">Who is watching you</h2>
          <p class="muted">Clubs with no job open that keep you on a list. Nobody tells you this; your agent hears it.</p>
          @for (w of clubs(); track w.clubId) {
            <button type="button" class="it" data-row [class.on]="w.clubId === picked()?.clubId" (focus)="pick.set(w.clubId)"
                    (click)="pick.set(w.clubId)" (keydown)="updown($event)">
              <fl-crest kind="clubs" [id]="w.clubId" [name]="w.club" />
              <span class="t"><b>{{ w.club }}</b><small>{{ w.hook }}</small></span>
              @if (w.open) { <em class="hot">Job open</em> } @else if (w.told) { <em class="told">Knows you'd listen</em> }
              @else { <em [class]="w.read.fitTone">{{ w.read.fit.split(':')[0] }}</em> }
            </button>
          } @empty {
            <p class="none">Nobody is watching you yet. A club starts to when your record is the kind it would want, in a country
              that knows your name. A good season changes it; so does a bad one.</p>
          }
          @if (pitches().length) {
            <span class="label">Clubs you offered yourself to</span>
            @for (p of pitches(); track p.clubId + p.date!) {
              <div class="lab pitch" [attr.data-o]="p.outcome ?? 'waiting'">
                <b>{{ p.club }} <em>{{ p.outcome === 'no' ? 'Said no' : p.outcome === 'move' ? 'Made room for you'
                  : p.outcome === 'list' ? 'Keeping you in mind' : 'Answer by ' + short(p.answersOn!) }}</em></b>
                @if (p.said) { <small>{{ p.said }}</small> }
              </div>
            }
          }
          <p class="say">You can offer yourself to any club from its page (X). Your agent checks on the first of every month. A club stops watching when it would no longer have you.</p>
        </section>

        @if (picked(); as w) {
          <section class="panel detail">
            <div class="head">
              <fl-crest kind="clubs" [id]="w.clubId" [name]="w.club" />
              <div><h2>{{ w.club }}</h2>
                <small class="muted">{{ w.league ?? '' }}{{ w.place ? ' · ' + ordinal(w.place) + ' this season' : '' }}{{ w.league ? ' · ' : '' }}{{ w.country }}</small></div>
              <span class="since">Watching since {{ month(w.since) }}</span>
            </div>
            <span class="label">What they have seen</span>
            @for (x of w.seen; track x.title) {
              <div class="lab" [attr.data-tone]="x.tone"><b>{{ x.title }}</b><small>{{ x.detail }}</small></div>
            }
            <span class="label">What they want next time</span>
            <div class="lab"><b>{{ w.needTitle }}</b><small>{{ w.wants }}</small></div>
            <p class="mgr">{{ w.manager }}</p>
            <span class="label">How you fit</span>
            <div class="say fit" [attr.data-tone]="w.read.fitTone">
              <b>{{ w.read.fit }}.</b>
              @if (w.read.likes.length) { <span class="for">They like that {{ joinAnd(w.read.likes) }}.</span> }
              @if (w.read.worries.length) { <span class="against">What holds them back: {{ w.read.worries.join('; and ') }}.</span> }
            </div>
            @if (w.open) {
              <p class="say hot">Their job is open now. It is on the Jobs screen.</p>
            }
            <div class="acts">
              <button type="button" class="big-btn" [class.primary]="!w.told" data-act (click)="toggle(w)">
                <kbd>X</kbd>{{ w.told ? 'Tell them you are not looking after all' : 'Let them know you would listen' }}</button>
            </div>
            <small class="muted">{{ w.told
              ? 'They know you would listen: when their job comes open, they call you first and need less convincing.'
              : 'Letting them know moves you up their list. They call you first when their job comes open.' }}</small>
          </section>
        }
      </div>
    </div>
  `,
  styles: [TX_STYLES, `
    .watching .two { display: grid; grid-template-columns: minmax(340px, 470px) minmax(0, 1fr); gap: 18px; min-height: 0; flex: 1; }
    .panel { display: flex; flex-direction: column; gap: 10px; min-height: 0; overflow: auto; }
    .muted { color: var(--faint); font-size: 13px; margin: 0; }
    .it { display: flex; align-items: center; gap: 12px; padding: 10px 14px; border-radius: 12px; border: 1px solid var(--line);
      background: rgba(0, 0, 0, .2); color: var(--text); cursor: pointer; text-align: left; }
    .it fl-crest { --crest-size: 40px; }
    .it .t { flex: 1; min-width: 0; }
    .it b { display: block; font: 700 16px var(--heading); }
    .it small { color: var(--faint); font-size: 12px; }
    .it em { font-style: normal; font-size: 12px; color: var(--muted); white-space: nowrap; }
    .it em.hot { color: var(--good); font-weight: 700; } .it em.told { color: var(--accent); }
    .it.on, .it:focus { outline: none; border-color: var(--accent); background: rgba(245, 184, 61, .09); }
    .none { color: var(--muted); font-size: 14px; line-height: 1.5; }
    .say { margin: 0; padding: 12px 14px; border-radius: 12px; background: rgba(90, 169, 255, .07); border: 1px solid rgba(90, 169, 255, .25);
      font-size: 14px; line-height: 1.45; color: var(--muted); }
    .say.hot { background: var(--good-soft); border-color: transparent; color: var(--good); font-weight: 600; }
    .list .say { margin-top: auto; }
    .head { display: flex; align-items: center; gap: 14px; }
    .head fl-crest { --crest-size: 64px; }
    .head h2 { margin: 0; font: 800 28px var(--heading); }
    .since { margin-left: auto; padding: 5px 12px; border-radius: 999px; background: rgba(140, 196, 255, .12); color: #8cc4ff;
      font: 600 12px var(--body-font); white-space: nowrap; }
    .lab { display: flex; flex-direction: column; gap: 3px; padding: 10px 14px; border-radius: 12px; background: rgba(0, 0, 0, .22);
      border: 1px solid var(--line); flex: none; }
    .lab b { font: 700 16px var(--heading); }
    .lab small { color: var(--muted); font-size: 13px; line-height: 1.4; }
    .lab[data-tone='good'] { box-shadow: inset 4px 0 0 var(--good); }
    .lab[data-tone='mute'] { opacity: .75; }
    .pitch b { display: flex; justify-content: space-between; gap: 10px; font-size: 15px; }
    .pitch em { font: 600 12px var(--body-font); font-style: normal; color: #8cc4ff; white-space: nowrap; }
    .pitch[data-o='no'] em { color: var(--danger); } .pitch[data-o='move'] em, .pitch[data-o='list'] em { color: var(--good); }
    .mgr { margin: 0; font-size: 13.5px; line-height: 1.45; color: var(--muted); font-style: italic; }
    .fit { display: flex; flex-direction: column; gap: 6px; flex: none; }
    .fit b { color: var(--text); font: 700 16px var(--heading); }
    .fit[data-tone='good'] b { color: var(--good); } .fit[data-tone='bad'] b { color: var(--danger); }
    .fit .against { color: var(--muted); }
    .it em.good { color: var(--good); } .it em.even { color: var(--accent); } .it em.bad { color: var(--faint); }
    .acts { margin-top: auto; display: flex; gap: 10px; }
    .acts .big-btn { display: flex; align-items: center; gap: 8px; }
    .acts .big-btn:focus { outline: 3px solid var(--accent); outline-offset: 2px; }
    .acts kbd { font: 800 11px var(--body-font); width: 22px; height: 22px; border-radius: 50%; display: inline-grid; place-items: center;
      background: rgba(0, 0, 0, .25); }
  `],
})
export class WatchingPage extends JobsStep {
  protected override readonly hints = '▲ ▼ Clubs · X Let them know · B Back';
  protected readonly clubs = signal<WatchingClub[]>([]);
  protected readonly pitches = signal<PitchView[]>([]);
  protected readonly pick = signal<number | null>(null);
  protected readonly picked = computed(() => this.clubs().find(c => c.clubId === this.pick()) ?? this.clubs()[0] ?? null);
  protected readonly ordinal = ordinal;

  protected joinAnd(xs: string[]): string {
    return xs.length <= 1 ? xs.join('') : xs.slice(0, -1).join(', ') + ' and ' + xs[xs.length - 1];
  }

  protected short(iso: string): string {
    return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { day: 'numeric', month: 'long' });
  }

  protected month(iso: string): string {
    return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { month: 'long', year: 'numeric' });
  }

  protected async load() {
    // the bar's counts come from the whole jobs list, which takes longer: the clubs do not wait for it
    const jobs = this.api.jobs().then(j => this.jobs.set(j)).catch(() => undefined);
    const [clubs, pitches] = await Promise.all([this.api.watching(), this.api.pitches()]);
    this.clubs.set(clubs);
    this.pitches.set(pitches);
    void jobs;
    padFocus('.watching [data-row]');
  }

  /** ▲ ▼ through the clubs. */
  protected updown(e: KeyboardEvent) {
    if (e.key !== 'ArrowUp' && e.key !== 'ArrowDown') return;
    const all = Array.from(document.querySelectorAll<HTMLElement>('.watching [data-row]'));
    const i = all.indexOf(e.target as HTMLElement);
    e.preventDefault();
    all[Math.max(0, Math.min(all.length - 1, i + (e.key === 'ArrowDown' ? 1 : -1)))]?.focus();
  }

  /** A on a club: let it know you would listen, or take that back. */
  protected async toggle(w: WatchingClub) {
    await this.notify.guard(async () => {
      this.notify.info((await this.api.letKnow(w.clubId, !w.told)).message);
      this.clubs.set(await this.api.watching());
    });
  }

  protected override primary() {
    const w = this.picked();
    if (w) void this.toggle(w);
  }
}
