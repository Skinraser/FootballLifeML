import { Component, computed } from '@angular/core';
import { Crest } from '@ui/shared/crest';
import { Vacancy } from '../../core/models';
import { padFocus } from '../../shared/pad-list';
import { CARD_STYLES, TX_STYLES } from '../transfers/common';
import {
  CONFEDERATIONS, JOB_STYLES, JobsBar, JobsStep, dayMonth, daysTo, inDays, ordered, verdictTone, verdictWord, where,
} from './common';

/**
 * Every job open around the world as cards, a confederation at a time (LT / RT), likeliest first.
 * Each card leads with your assistant's read and the five things the board weighs; A reads the
 * job, X applies for it, Y narrows the list to the jobs that will look at you.
 */
@Component({
  selector: 'fl-jobs-open',
  imports: [JobsBar, Crest],
  template: `
    <div class="tx">
      <fl-jobs-bar [crumbs]="['Jobs', 'Open jobs']" [jobs]="jobs()" />
      @if (jobs(); as j) {
        <div class="jbar">
          <div class="secs">
            <span class="pad-btn wide">LT</span>
            @for (s of sections(); track s.name) {
              <button type="button" class="sec-tab" tabindex="-1" [class.on]="s.name === section()" (click)="pick(s.name)">{{ s.name }}<em>{{ s.count }}</em></button>
            }
            <span class="pad-btn wide">RT</span>
          </div>
          <button type="button" class="tog" tabindex="-1" [class.on]="flow.onlyMine()" (click)="toggle()">
            <kbd>Y</kbd>Only jobs I can get<i></i>
          </button>
        </div>
        <p class="lead">{{ lead() }}</p>
        <div class="scroll">
          <div class="cards">
            @for (v of shown(); track v.clubId; let i = $index) {
              <button type="button" class="pc" data-card [attr.data-club]="v.clubId" [attr.data-first]="i === 0 ? '' : null"
                      [class.nation]="v.kind === 'nation'" [class.out]="!v.within" (focus)="flow.focused.set(v.clubId)" (click)="read(v)">
                <div class="hd">
                  <fl-crest kind="clubs" [id]="v.clubId" [name]="v.club" />
                  <div class="who"><b>{{ v.club }}</b><small>{{ where(v) }}</small></div>
                  <span class="pill" [class]="'pill ' + verdictTone(v)">{{ verdictWord(v) }}</span>
                </div>
                <div class="fig">
                  <div><span class="k">Job size</span><b>{{ v.reputation }}</b></div>
                  @if (!v.within) {
                    <div><span class="k">Your reach</span><b>{{ j.ceiling }}</b></div>
                  } @else if (v.talking) {
                    <div><span class="k">Talking</span><b>now</b></div>
                  } @else {
                    <div><span class="k">Answer in</span><b>{{ inDays(daysTo(state.info()?.date, v.decides)) }}</b></div>
                  }
                  <div><span class="k">Appoint by</span><b>{{ dayMonth(v.closes) }}</b></div>
                </div>
                <p class="why">{{ v.reason }}</p>
                <div class="fx">
                  @for (f of v.factors ?? []; track f.label) {
                    <span><i [class]="f.tone"></i>{{ f.label }}</span>
                  }
                </div>
              </button>
            } @empty {
              <p class="empty">{{ flow.onlyMine() ? 'None of the jobs open here will look at you yet. Y shows them all.'
                : 'No jobs are open here just now. A club\\'s falls open when its season goes badly wrong, a country\\'s when it keeps losing to sides it should beat.' }}</p>
            }
          </div>
        </div>
      }
    </div>
  `,
  styles: [TX_STYLES, CARD_STYLES, JOB_STYLES, `
    .jbar { display: flex; align-items: center; gap: 12px; flex: none; }
    .secs { display: flex; align-items: center; gap: 6px; flex-wrap: wrap; }
    .sec-tab { padding: 8px 16px; border-radius: 999px; border: 1px solid transparent; background: none; color: var(--faint); font: 600 14px var(--body-font); cursor: pointer; }
    .sec-tab em { font-style: normal; margin-left: 6px; font-size: 12px; opacity: .8; }
    .sec-tab.on { background: var(--fill); color: var(--text); border-color: var(--line-strong); }
    .tog { margin-left: auto; display: inline-flex; align-items: center; gap: 10px; padding: 6px 14px; border-radius: 999px; background: var(--fill);
      border: 1px solid var(--line-strong); color: var(--muted); font: 600 13px var(--body-font); cursor: pointer; }
    .tog kbd { font: 800 10px var(--body-font); width: 20px; height: 20px; border-radius: 50%; display: inline-grid; place-items: center; background: #f5c63d; color: #0b0f18; }
    .tog i { width: 30px; height: 18px; border-radius: 9px; background: #2a3247; position: relative; }
    .tog i::after { content: ''; position: absolute; top: 3px; left: 3px; width: 12px; height: 12px; border-radius: 50%; background: var(--faint); }
    .tog.on { color: var(--text); }
    .tog.on i { background: var(--accent); }
    .tog.on i::after { left: 15px; background: #0b1220; }
    .lead { margin: 0; color: var(--muted); font-size: 14px; flex: none; }
    .pc.nation { background: linear-gradient(165deg, rgba(90, 169, 255, .12), var(--panel-2) 60%); }
    .pc.out { opacity: .62; }
    .pc.out:focus { opacity: 1; }
    .fig { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 8px; }
    .fig div { padding: 8px 10px; border-radius: 10px; background: rgba(0, 0, 0, .25); display: flex; flex-direction: column; gap: 2px; }
    .fig b { font: 700 20px var(--heading); white-space: nowrap; }
    .why { margin: 0; color: var(--muted); font-size: 13px; line-height: 1.4; display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; overflow: hidden; }
    .empty { grid-column: 1 / -1; }
  `],
})
export class JobsOpenPage extends JobsStep {
  protected override readonly hints = 'A Read it · X Apply · Y Only jobs I can get · LT / RT Confederation · B Back';
  protected override readonly hasSecondary = true;
  protected readonly where = where;
  protected readonly verdictWord = verdictWord;
  protected readonly verdictTone = verdictTone;
  protected readonly dayMonth = dayMonth;
  protected readonly daysTo = daysTo;
  protected readonly inDays = inDays;
  protected readonly section = this.flow.section;

  private readonly pool = computed(() => {
    const all = this.jobs()?.vacancies ?? [];
    return this.flow.onlyMine() ? all.filter(v => v.within) : all;
  });

  /** All, then each confederation that has a job open, in the world's order. */
  protected readonly sections = computed(() => {
    const pool = this.pool();
    const rank = (c: string) => { const i = CONFEDERATIONS.indexOf(c); return i < 0 ? CONFEDERATIONS.length : i; };
    const names = [...new Set(pool.map(v => v.confederation || 'Elsewhere'))].sort((a, b) => rank(a) - rank(b) || a.localeCompare(b));
    return [{ name: 'All', count: pool.length }, ...names.map(name => ({ name, count: pool.filter(v => (v.confederation || 'Elsewhere') === name).length }))];
  });

  protected readonly shown = computed(() => {
    const s = this.section();
    return ordered(s === 'All' ? this.pool() : this.pool().filter(v => (v.confederation || 'Elsewhere') === s));
  });

  protected readonly lead = computed(() => {
    const v = this.shown();
    const nations = v.filter(x => x.kind === 'nation').length;
    const where = this.section() === 'All' ? 'Around the world' : this.section();
    return `${where} · ${v.length} open${nations ? `, ${nations} of them national teams` : ''}. Likeliest first: the board decides on your case, not a roll.`;
  });

  private first = true;

  protected async load() {
    this.jobs.set(await this.api.jobs());
    // a confederation emptied since (its jobs filled) falls back to all of them
    if (!this.sections().some(s => s.name === this.section())) this.section.set('All');
    this.flow.list.set(this.shown().map(v => v.clubId));
    if (this.first) {
      this.first = false;
      const was = this.flow.focused();
      padFocus([was ? `.tx [data-club="${was}"]` : '.tx [data-first]', '.tx [data-first]']);
    }
  }

  protected pick(name: string) {
    this.section.set(name);
    this.flow.list.set(this.shown().map(v => v.clubId));
    requestAnimationFrame(() => padFocus('.tx [data-first]', { take: true }));
  }

  protected toggle() {
    this.flow.onlyMine.set(!this.flow.onlyMine());
    if (!this.sections().some(s => s.name === this.section())) this.section.set('All');
    this.flow.list.set(this.shown().map(v => v.clubId));
    const was = this.flow.focused();
    requestAnimationFrame(() => padFocus([`.tx [data-club="${was}"]`, '.tx [data-first]'], { take: true }));
  }

  protected read(v: Vacancy) {
    this.flow.focused.set(v.clubId);
    this.flow.list.set(this.shown().map(x => x.clubId));
    void this.router.navigate(['/jobs/open', v.clubId]);
  }

  /** The job the pad is on, or the first. */
  private here(): Vacancy | undefined {
    const id = Number((document.activeElement as HTMLElement | null)?.getAttribute('data-club'));
    return this.shown().find(v => v.clubId === id) ?? undefined;
  }

  protected override async primary() {
    const v = this.here();
    if (!v) return;
    if (!this.canApply(v)) { this.read(v); return; }
    await this.apply(v);
    requestAnimationFrame(() => padFocus([`.tx [data-club="${v.clubId}"]`, '.tx [data-first]'], { take: true }));
  }

  protected override secondary() { this.toggle(); }

  protected override tabStep(step: number): boolean {
    const s = this.sections();
    const i = Math.max(0, s.findIndex(x => x.name === this.section()));
    this.pick(s[(i + step + s.length) % s.length].name);
    return true;
  }
}
