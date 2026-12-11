import { Component, computed } from '@angular/core';
import { Crest } from '@ui/shared/crest';
import { Vacancy } from '../../core/models';
import { padFocus } from '../../shared/pad-list';
import { CARD_STYLES, TX_STYLES } from '../transfers/common';
import {
  CONFEDERATIONS, JOB_STYLES, JobsBar, JobsStep, dayMonth, daysTo, inDays, ordered, verdictTone, verdictWord, where,
} from './common';

/** The tab of every national team, beside the confederations. */
const NATIONS = 'National teams';

function conf(v: Vacancy) { return v.confederation || 'Elsewhere'; }

/** The country a job is in: a club's nation, or the country itself for its national team. */
function country(v: Vacancy) { return v.nation || (v.kind === 'nation' ? v.club : '') || 'Elsewhere'; }

/** A confederation's jobs a country at a time, A to Z, each country's likeliest first. */
function byCountry(jobs: Vacancy[]) {
  return [...new Set(jobs.map(country))].sort((a, b) => a.localeCompare(b))
    .map(name => ({ name, jobs: ordered(jobs.filter(v => country(v) === name)) }));
}

function byConf(a: string, b: string) {
  const rank = (c: string) => { const i = CONFEDERATIONS.indexOf(c); return i < 0 ? CONFEDERATIONS.length : i; };
  return rank(a) - rank(b) || a.localeCompare(b);
}

/**
 * Every job open around the world as cards, a confederation at a time (LT / RT) and a country at a
 * time inside it, likeliest first.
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
            <kbd>Y</kbd>Only real chances<i></i>
          </button>
        </div>
        <p class="lead">{{ lead() }}</p>
        <div class="scroll">
          <div class="cards">
            @for (g of groups(); track g.name) {
              @if (g.name) {
                <h3 class="conf">{{ g.name }}<small>{{ g.jobs.length }} open{{ g.nations && section() !== NATIONS ? ' · ' + g.nations + ' national' : '' }}</small></h3>
              }
            @for (k of g.countries; track k.name) {
              @if (k.name) { <h4 class="ctry">{{ k.name }}<small>{{ k.jobs.length }}</small></h4> }
            @for (v of k.jobs; track v.clubId) {
              <button type="button" class="pc" data-card [attr.data-club]="v.clubId" [attr.data-first]="v.clubId === shown()[0]?.clubId ? '' : null"
                      [class.nation]="v.kind === 'nation'" [class.out]="!v.within" (focus)="flow.focused.set(v.clubId)" (click)="read(v)">
                <div class="hd">
                  <fl-crest kind="clubs" [id]="v.clubId" [name]="v.club" />
                  <div class="who"><b>{{ v.club }}</b><small>{{ where(v) }}</small></div>
                  <span class="pill" [class]="'pill ' + verdictTone(v)">{{ verdictWord(v) }}</span>
                </div>
                <div class="fig">
                  <div><span class="k">They want</span><b>{{ v.needTitle ?? '—' }}</b></div>
                  @if (v.talking) {
                    <div><span class="k">Talking</span><b>now</b></div>
                  } @else {
                    <div><span class="k">Answer in</span><b>{{ inDays(daysTo(state.info()?.date, v.decides)) }}</b></div>
                  }
                  <div><span class="k">Appoint by</span><b>{{ dayMonth(v.closes) }}</b></div>
                </div>
                <p class="why">{{ v.reason }}</p>
                <div class="fx">
                  @if (v.needTitle) { <b class="need" [attr.data-need]="v.need">{{ v.needTitle }}</b> }
                  @for (f of v.factors ?? []; track f.label) {
                    @if (f.weight !== 'little') { <span [class.most]="f.weight === 'most'"><i [class]="f.tone"></i>{{ f.label }}</span> }
                  }
                </div>
              </button>
            }
            }
            } @empty {
              <p class="empty">{{ emptyText() }}</p>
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
    .fx .need { font: 800 12px var(--body-font); text-transform: uppercase; letter-spacing: .05em; color: #8cc4ff; margin-right: 2px; }
    .fx .need[data-need='survival'] { color: var(--danger); } .fx .need[data-need='honours'] { color: var(--accent); }
    .fx .need[data-need='promotion'] { color: var(--good); }
    .fx span.most { color: var(--text); font-weight: 700; }
    .conf { grid-column: 1 / -1; display: flex; align-items: baseline; gap: 10px; margin: 8px 0 -4px;
      font: 800 20px var(--heading); text-transform: uppercase; letter-spacing: .06em; }
    .conf:first-child { margin-top: 0; }
    .ctry { grid-column: 1 / -1; display: flex; align-items: baseline; gap: 8px; margin: 4px 0 -6px; padding-bottom: 4px;
      border-bottom: 1px solid var(--line); font: 700 15px var(--heading); color: var(--muted); }
    .ctry small { font: 500 12px var(--body-font); color: var(--faint); }
    .conf small { font: 500 12.5px var(--body-font); text-transform: none; letter-spacing: 0; color: var(--faint); }
  `],
})
export class JobsOpenPage extends JobsStep {
  protected override readonly hints = 'A Read it · X Apply · Y Only jobs I can get · LT / RT Tabs · B Back';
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
    return this.flow.onlyMine() ? all.filter(v => v.verdict !== 'no') : all;
  });

  protected readonly NATIONS = NATIONS;

  /** All, the national teams, then each confederation that has a job open, in the world's order. */
  protected readonly sections = computed(() => {
    const pool = this.pool();
    const names = [...new Set(pool.map(conf))].sort(byConf);
    const nations = pool.filter(v => v.kind === 'nation').length;
    return [
      { name: 'All', count: pool.length },
      // always there, empty or not: where to look for a country's job is part of the screen
      { name: NATIONS, count: nations },
      ...names.map(name => ({ name, count: pool.filter(v => conf(v) === name).length })),
    ];
  });

  /**
   * What the cards show, in blocks: All and National teams a confederation at a time under its
   * heading, a confederation's own tab as one block. Inside a confederation the clubs go a country
   * at a time (A to Z), each country likeliest first; the national teams, one to a country, are
   * one list, likeliest first.
   */
  protected readonly groups = computed(() => {
    const s = this.section();
    const pool = s === NATIONS ? this.pool().filter(v => v.kind === 'nation') : this.pool();
    const split = (jobs: Vacancy[]) => s === NATIONS ? [{ name: '', jobs: ordered(jobs) }] : byCountry(jobs);
    const block = (name: string, jobs: Vacancy[]) => {
      const countries = split(jobs);
      return { name, nations: jobs.filter(v => v.kind === 'nation').length, countries, jobs: countries.flatMap(k => k.jobs) };
    };
    if (s !== 'All' && s !== NATIONS) return [{ ...block('', pool.filter(v => conf(v) === s)), nations: 0 }];
    return [...new Set(pool.map(conf))].sort(byConf).map(name => block(name, pool.filter(v => conf(v) === name)));
  });

  /** What an empty tab says. */
  protected readonly emptyText = computed(() => {
    const mine = this.flow.onlyMine();
    if (this.section() === NATIONS) return mine
      ? 'No national team that would look at you is looking for a manager. Y shows them all.'
      : "No national team is looking for a manager just now. A country's job falls open when its board judges a campaign a failure.";
    return mine
      ? 'None of the jobs open here will look at you yet. Y shows them all.'
      : "No jobs are open here just now. A club's falls open when its season goes badly wrong.";
  });

  /** The cards in the order they are drawn. */
  protected readonly shown = computed(() => this.groups().flatMap(g => g.jobs));

  protected readonly lead = computed(() => {
    const v = this.shown();
    const nations = v.filter(x => x.kind === 'nation').length;
    const s = this.section();
    if (s === NATIONS) return `National teams · ${v.length} open, a confederation at a time. A country's job falls open when it keeps losing to sides it should beat.`;
    const where = s === 'All' ? 'Around the world, a confederation at a time' : s;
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
