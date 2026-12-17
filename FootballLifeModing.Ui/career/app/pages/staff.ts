import { Component, computed, signal } from '@angular/core';
import { money } from '../core/format';
import { StaffMember, StaffScreen } from '../core/models';
import { BetweenJobs } from '../shared/between-jobs';
import { CareerPage } from '../shared/career-page';

/**
 * The backroom (docs/training-and-staff.md): the seven jobs, who holds each of them, what the
 * club pays him, and — the thing a quality out of 100 never tells you on its own — what having
 * these people instead of nobody actually does to the squad.
 *
 * A staff screen that only lists names is a screen a manager glances at once. The one decision
 * it exists for is whether a man is worth his wage, and that decision needs three numbers beside
 * each other: what he is, what he costs, and what the club has left to spend. So the jobs are the
 * spine of the screen, the market is read one job at a time against the man already doing it, and
 * everything is measured against the wage budget the board set.
 */
@Component({
  selector: 'fl-staff',
  imports: [BetweenJobs],
  template: `
    <div class="staff-screen">
      @if (state.info()?.managing === false) {
        <fl-between-jobs what="Staff" />
      } @else if (staff(); as s) {
        <!-- what the backroom costs, and what it buys -->
        <section class="panel top">
          <div class="cost">
            <div class="k">Backroom</div>
            <div class="h big">{{ money(s.wages) }}<span class="per">/wk</span></div>
            <div class="muted">{{ s.mine.length }} on the staff · {{ share(s) }}% of the club's wage bill</div>
            <div class="budget">
              <div class="line"><span>Wage bill</span><b class="n">{{ money(s.wageBill) }}</b></div>
              <div class="meter" [attr.aria-label]="'Wage bill ' + money(s.wageBill) + ' of ' + money(s.wageBudget)">
                <i [style.width.%]="used(s)" [class.over]="used(s) >= 100"></i>
              </div>
              <div class="line muted"><span>Budget</span><span>{{ money(s.wageBudget) }}</span></div>
            </div>
          </div>
          <div class="effects">
            @for (e of effects(); track e.k) {
              <div class="box effect">
                <div class="k">{{ e.k }}</div>
                <div class="h val" [style.color]="e.c">{{ e.v }}</div>
                <div class="muted small">{{ e.d }}</div>
              </div>
            }
          </div>
        </section>

        <div class="staff-row">
          <!-- the seven jobs, and who is doing them -->
          <section class="panel jobs">
            <div class="head"><span class="k">The jobs</span>
              <span class="muted">against what a club of your standing keeps</span></div>
            <div class="job-list">
              @for (r of s.roles; track r.role) {
                <button class="job" [class.on]="r.role === role()" (click)="role.set(r.role)" [attr.aria-current]="r.role === role()">
                  <div class="job-head">
                    <span class="nm" [style.--pc]="roleColour(r.role)">{{ r.title }}</span>
                    <span class="count" [class.empty]="r.have === 0">{{ r.have }}/{{ r.room }}</span>
                  </div>
                  <div class="bar" [attr.aria-label]="r.title + ' ' + r.effective + ' of 100'">
                    <i [style.width.%]="r.effective" [style.background]="roleColour(r.role)"></i>
                    <!-- where a club of this standing would be: above the mark is a backroom better than the league deserves -->
                    <u [style.left.%]="r.standard"></u>
                  </div>
                  <div class="job-foot">
                    <span class="n">{{ r.effective || '—' }}<i>{{ r.effective > r.quality ? ' with the assistant' : '' }}</i></span>
                    <span class="muted">{{ r.wages ? money(r.wages) + '/wk' : 'nobody paid' }}</span>
                  </div>
                  <p class="what">{{ r.what }}</p>
                </button>
              }
            </div>
          </section>

          <!-- the men doing the chosen job, and the men who would -->
          <section class="panel people">
            <div class="head">
              <span class="k">{{ chosen()?.title }}</span>
              <span class="muted">{{ marketNote() }}</span>
            </div>

            <div class="group">
              <div class="group-head">Yours</div>
              @for (m of mine(); track m.id) {
                <div class="box person">
                  <span class="badge" [style.--pc]="roleColour(m.role)">{{ initials(m.name) }}</span>
                  <div class="about">
                    <div class="line"><span class="nm">{{ m.name }}</span>
                      <span class="stars" [attr.aria-label]="stars(m.quality) + ' of 5 stars'">{{ starText(m.quality) }}</span></div>
                    <div class="sub">{{ m.quality }} · {{ m.age }} · {{ money(m.wage) }}/wk{{ m.contractEnds ? ' · until ' + until(m.contractEnds) : '' }}</div>
                  </div>
                  <button class="small danger" (click)="sack(m)" [disabled]="busy()">Sack</button>
                </div>
              } @empty {
                <p class="empty-state">Nobody does this job here.</p>
              }
            </div>

            <div class="group grow">
              <div class="group-head">Out of work · what each would ask of this club</div>
              <div class="market">
                @for (m of market(); track m.id) {
                  <div class="box person" [class.better]="betterThanMine(m)">
                    <span class="badge" [style.--pc]="roleColour(m.role)">{{ initials(m.name) }}</span>
                    <div class="about">
                      <div class="line"><span class="nm">{{ m.name }}</span>
                        <span class="stars" [attr.aria-label]="stars(m.quality) + ' of 5 stars'">{{ starText(m.quality) }}</span></div>
                      <div class="sub">{{ m.quality }} · {{ m.age }} · {{ money(m.wage) }}/wk{{ affordable(m) ? '' : ' · over the budget' }}</div>
                    </div>
                    <button class="small" (click)="hire(m)" [disabled]="busy() || !room() || !affordable(m)">Hire</button>
                  </div>
                } @empty {
                  <p class="empty-state">Nobody is looking for this job.</p>
                }
              </div>
            </div>
          </section>
        </div>
      } @else {
        <p class="empty-state">No staff.</p>
      }
    </div>
  `,
  styles: `
    .staff-screen { display: flex; flex-direction: column; gap: 18px; height: 100%; min-height: 0; }
    .k { font: 600 11px var(--body-font); letter-spacing: .16em; text-transform: uppercase; color: var(--muted); }
    .h { font-family: var(--heading); font-weight: 700; line-height: 1; margin: 0; }
    .small { font-size: 11px; }
    .box { padding: 12px 14px; border-radius: 12px; background: rgba(255, 255, 255, .03); border: 1px solid var(--line); }
    .head { display: flex; justify-content: space-between; align-items: baseline; padding: 0 4px 10px; }
    .head .muted { font-size: 12px; }

    /* --------------------------------------------------------------- what it costs and what it buys */
    .top { flex: none; flex-direction: row; gap: 18px; padding: 16px 18px; }
    .cost { flex: 0 0 260px; display: flex; flex-direction: column; gap: 8px; }
    .cost .h.big { font-size: 34px; margin-top: 6px; }
    .cost .per { font: 600 14px var(--body-font); color: var(--faint); margin-left: 4px; }
    .cost .muted { font-size: 12px; }
    .budget { margin-top: auto; }
    .budget .line { display: flex; justify-content: space-between; align-items: baseline; font-size: 12px; }
    .budget .meter { height: 6px; border-radius: 3px; background: rgba(255, 255, 255, .07); margin: 6px 0 4px; }
    .budget .meter i { display: block; height: 100%; border-radius: 3px; background: linear-gradient(90deg, #3DD9C1, #5AA9FF); }
    .budget .meter i.over { background: #FF6B7A; }
    .effects { flex: 1; display: grid; grid-template-columns: repeat(auto-fit, minmax(132px, 1fr)); gap: 10px; }
    .effect { display: flex; flex-direction: column; gap: 4px; }
    .effect .val { font-size: 24px; }
    .effect .muted { line-height: 1.35; }

    /* ------------------------------------------------------------------ the jobs and the people */
    .staff-row { flex: 1; min-height: 0; display: grid; grid-template-columns: minmax(0, 1.25fr) minmax(0, 1fr); gap: 18px; }
    .staff-row > .panel { min-height: 0; padding: 16px; }
    .job-list { flex: 1; min-height: 0; overflow-y: auto; display: flex; flex-direction: column; gap: 6px; }
    .job { width: 100%; text-align: left; font: inherit; color: var(--text); cursor: pointer;
      padding: 10px 12px; border-radius: 12px; border: 1px solid var(--line); background: rgba(255, 255, 255, .025); }
    .job:hover { background: var(--hover); }
    .job.on { background: rgba(139, 124, 255, .1); border-color: rgba(139, 124, 255, .35); }
    .job-head { display: flex; justify-content: space-between; align-items: baseline; }
    .job-head .nm { font-weight: 600; font-size: 14px; color: var(--pc); }
    .job-head .count { font-size: 12px; color: var(--muted); }
    .job-head .count.empty { color: var(--danger); }
    .bar { position: relative; height: 6px; border-radius: 3px; background: rgba(255, 255, 255, .07); margin: 8px 0 6px; }
    .bar i { display: block; height: 100%; border-radius: 3px; }
    .bar u { position: absolute; top: -3px; width: 2px; height: 12px; background: rgba(255, 255, 255, .45); }
    .job-foot { display: flex; justify-content: space-between; align-items: baseline; font-size: 12px; }
    .job-foot .n { font-size: 15px; }
    .job-foot .n i { font-size: 11px; font-style: normal; color: var(--faint); }
    .what { margin: 6px 0 0; font-size: 11px; color: var(--faint); line-height: 1.4; }

    .people { display: flex; flex-direction: column; gap: 12px; }
    .group { display: flex; flex-direction: column; gap: 8px; }
    .group.grow { flex: 1; min-height: 0; }
    .group-head { font: 600 10px var(--body-font); letter-spacing: .12em; text-transform: uppercase; color: var(--faint); }
    .market { flex: 1; min-height: 0; overflow-y: auto; display: flex; flex-direction: column; gap: 8px; }
    .person { display: grid; grid-template-columns: 40px minmax(0, 1fr) auto; gap: 12px; align-items: center; }
    .person.better { border-color: rgba(111, 230, 211, .35); }
    .person .badge { width: 40px; height: 40px; border-radius: 12px; display: grid; place-items: center;
      background: color-mix(in srgb, var(--pc) 18%, transparent); color: var(--pc); font: 700 13px var(--body-font); }
    .person .about { min-width: 0; }
    .person .line { display: flex; justify-content: space-between; gap: 8px; }
    .person .nm { font-weight: 600; font-size: 13px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .person .stars { color: var(--accent); font-size: 11px; letter-spacing: 1px; }
    .person .sub { font-size: 11px; color: var(--faint); margin-top: 3px; }
    .person .small { height: 28px; padding: 0 10px; border-radius: 8px; border: 1px solid var(--line);
      background: rgba(255, 255, 255, .04); color: var(--text); font: 600 11px var(--body-font); cursor: pointer; }
    .person .small:disabled { opacity: .4; cursor: default; }
    .person .small.danger { color: var(--danger); border-color: var(--danger-soft); }
  `,
})
export class StaffPage extends CareerPage {
  protected override readonly hints = 'A Open';
  protected readonly staff = signal<StaffScreen | null>(null);
  /** The job being read: the men doing it, and the men who would. */
  protected readonly role = signal('assistant');
  protected readonly busy = signal(false);
  protected readonly money = money;

  protected readonly chosen = computed(() => this.staff()?.roles.find(r => r.role === this.role()) ?? null);

  protected readonly mine = computed(() => (this.staff()?.mine ?? []).filter(m => m.role === this.role()));

  protected readonly market = computed(() => (this.staff()?.market ?? [])
    .filter(m => m.role === this.role())
    .sort((a, b) => b.quality - a.quality));

  /**
   * What the staff do to the squad, against a club with nobody at all. Growth is the headline:
   * it is the whole reason a manager pays coaches, and it is invisible everywhere else in the
   * game until a season has gone by.
   */
  protected readonly effects = computed(() => {
    const e = this.staff()?.effect;
    if (!e) return [];
    const tone = (v: number) => (v >= 120 ? '#6FE6D3' : v >= 100 ? '#B3A8FF' : '#FF8C97');
    return [
      { k: 'Outfield growth', v: `${e.growth}%`, c: tone(e.growth), d: 'how fast they come on against a club with no coaches' },
      { k: 'Keepers', v: `${e.growthKeeper}%`, c: tone(e.growthKeeper), d: 'the same, in the goalkeeping coach’s hands' },
      { k: 'Under 21s', v: `${e.growthYoung}%`, c: tone(e.growthYoung), d: 'the young ones, where the head of youth counts too' },
      { k: 'Fitness a night', v: `${e.recovery}%`, c: '#3DD9C1', d: 'of what a tired player is short of, back overnight' },
      { k: 'Hurt in training', v: `${(e.injuryRisk / 10).toFixed(2)}%`, c: e.injuryRisk > 8 ? '#FF8C97' : '#3DD9C1',
        d: 'the chance a week that one of them breaks down' },
      { k: 'Injuries last', v: `${e.injuryWeeks}%`, c: e.injuryWeeks <= 100 ? '#6FE6D3' : '#FF8C97',
        d: 'of what the injury itself was worth, once the physio has him' },
      { k: 'Potential read', v: `±${e.potentialSpread}`, c: e.potentialSpread <= 2 ? '#6FE6D3' : '#FF8C97',
        d: 'how near the truth the range your assistant shows you is' },
    ];
  });

  /** What the backroom is of the whole bill: a few percent at a big club, a good deal more at a small one. */
  protected share(s: StaffScreen) {
    return s.wageBill ? Math.round((s.wages / s.wageBill) * 100) : 0;
  }

  protected used(s: StaffScreen) {
    return s.wageBudget ? Math.min(100, Math.round((s.wageBill / s.wageBudget) * 100)) : 0;
  }

  /** Whether the club may take anyone else on at this job at all. */
  protected room() {
    const r = this.chosen();
    return !!r && r.have < r.room;
  }

  /** Whether his wage fits under the budget, which is the same thing the engine checks when you ask. */
  protected affordable(m: StaffMember) {
    const s = this.staff();
    return !!s && s.wageBill + m.wage <= s.wageBudget;
  }

  /** Worth looking at: better than anyone already doing the job, or the job is going begging. */
  protected betterThanMine(m: StaffMember) {
    const have = this.mine();
    return have.length === 0 || m.quality > Math.max(...have.map(x => x.quality));
  }

  protected marketNote() {
    const r = this.chosen();
    if (!r) return '';
    const free = this.market().length;
    const room = r.room - r.have;
    return `${free} out of work · ${room > 0 ? `room for ${room}` : 'no room for another'}`;
  }

  protected until(iso: string) {
    return new Date(Date.parse(iso + 'T12:00:00')).toLocaleDateString('en-GB', { month: 'short', year: 'numeric' });
  }

  protected roleColour(role: string) {
    return role === 'coach' ? '#8B7CFF' : role === 'goalkeeping' ? '#F5B83D' : role === 'fitness' ? '#3DD9C1'
      : role === 'physio' ? '#6FE6D3' : role === 'youth' ? '#5AA9FF' : role === 'scout' ? '#B3A8FF' : '#9AA4B6';
  }

  /** A quality out of 100 as the stars a staff screen draws, 1 to 5. */
  protected stars(quality: number) {
    return Math.max(1, Math.min(5, Math.round(quality / 20)));
  }

  protected starText(quality: number) {
    const n = this.stars(quality);
    return '★'.repeat(n) + '☆'.repeat(5 - n);
  }

  protected initials(name: string): string {
    const words = name.split(' ').filter(w => w.length > 1);
    return (words.length > 1 ? words[0][0] + words[words.length - 1][0] : name.slice(0, 2)).toUpperCase();
  }

  protected async load() {
    this.staff.set(await this.api.staff());
  }

  protected async hire(m: StaffMember) {
    this.busy.set(true);
    await this.notify.guard(async () => {
      this.staff.set(await this.api.hireStaff(m.id));
      this.notify.info(`${m.name} joins as ${m.title.toLowerCase()}`);
      await this.state.changed();
    });
    this.busy.set(false);
  }

  protected async sack(m: StaffMember) {
    this.busy.set(true);
    await this.notify.guard(async () => {
      this.staff.set(await this.api.sackStaff(m.id));
      this.notify.info(`${m.name} has left`);
      await this.state.changed();
    });
    this.busy.set(false);
  }
}
