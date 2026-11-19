import { Component, computed, signal } from '@angular/core';
import { money } from '../core/format';
import { AcademyPlayer, AcademyScreen } from '../core/models';
import { BetweenJobs } from '../shared/between-jobs';
import { CareerPage } from '../shared/career-page';

/**
 * The academy (docs/youth-and-potential.md): the boys at the club who are not footballers yet,
 * and the two things you can do about each of them.
 *
 * Until the split they were all in one list with the first team, which is why a club here carried
 * thirty-four names where a real one carries twenty-three. Giving them a screen of their own is
 * most of the point: a boy you cannot see is a boy you never promote, and a club that promotes
 * nobody ages out and dies. So the screen is built around the one judgement that matters — is he
 * ready, and can you afford him — and says plainly what each answer costs.
 */
@Component({
  selector: 'fl-academy',
  imports: [BetweenJobs],
  template: `
    <div class="academy-screen">
      @if (state.info()?.managing === false) {
        <fl-between-jobs what="The academy" />
      } @else if (screen(); as s) {
        <section class="panel head-panel">
          <div class="who">
            <div class="k">Academy</div>
            <h1 class="h big">{{ s.players.length }}<span class="unit">boys</span></h1>
            <p class="muted">{{ readyCount() }} of them are already better than somebody in your eighteen ·
              {{ s.senior }} in the senior squad</p>
          </div>
          <div class="budget">
            <div class="line"><span>Wage bill</span><b class="n">{{ money(s.wageBill) }}</b></div>
            <div class="meter"><i [style.width.%]="used(s)" [class.over]="used(s) >= 100"></i></div>
            <div class="line muted"><span>Budget</span><span>{{ money(s.wageBudget) }}</span></div>
            <p class="note small">A boy costs nothing until you promote him. From that day he is on a
              {{ s.years }}-year contract and on this bill like anybody else.</p>
          </div>
          <div class="plan">
            <div class="line"><span>Academy</span><b class="n">{{ s.rating }}</b></div>
            <p class="note small">{{ trend(s) }}</p>
            <div class="k sub">A season's spending</div>
            <div class="chips">
              @for (o of spends(s); track o.label) {
                <button class="chip" [class.on]="o.amount === s.spend" [disabled]="busy()" (click)="plan(o.amount, s.focus)"
                        [title]="money(o.amount) + ' a season'">{{ o.label }}</button>
              }
            </div>
            <div class="k sub">Your head of youth looks for</div>
            <div class="chips">
              <button class="chip" [class.on]="!s.focus" [disabled]="busy()" (click)="plan(s.spend, null)">What the squad needs</button>
              @for (f of s.focuses; track f) {
                <button class="chip" [class.on]="f === s.focus" [disabled]="busy()" (click)="plan(s.spend, f)">{{ f === 'Abroad' ? 'Boys from abroad' : f }}</button>
              }
            </div>
          </div>
        </section>

        <section class="panel list-panel">
          <div class="head-row"><span></span><span>PLAYER</span><span>NOW → COULD BE</span><span>FIRST CONTRACT</span><span class="end">ACTIONS</span></div>
          <div class="rows">
            @for (p of players(); track p.id) {
              <div class="row" [class.ready]="p.ready">
                <span class="ini" [style.--pc]="lineColour(p.line)">{{ initials(p.name) }}</span>
                <span class="who-cell">
                  <b>{{ p.name }}</b>
                  <small>{{ p.position }} · {{ p.age }}{{ p.ready ? ' · ready for the first team' : '' }}</small>
                </span>
                <span class="ovr"><b class="n">{{ p.level }}</b><i>→</i><b class="n to">{{ p.potential }}</b></span>
                <span class="wage">{{ money(p.wage) }}<small>/wk</small></span>
                <span class="acts">
                  <button class="small go" (click)="promote(p)" [disabled]="busy() || !affordable(p)"
                          [title]="affordable(p) ? 'Give him his first professional contract' : 'Over the wage budget'">Promote</button>
                  <button class="small danger" (click)="release(p)" [disabled]="busy()">Release</button>
                </span>
              </div>
            } @empty {
              <p class="empty-state">Nobody is in the academy. Every boy at the club is already in the senior squad.</p>
            }
          </div>
        </section>
      }
    </div>
  `,
  styles: `
    .academy-screen { display: flex; flex-direction: column; gap: 18px; height: 100%; min-height: 0; }
    .k { font: 600 11px var(--body-font); letter-spacing: .16em; text-transform: uppercase; color: var(--muted); }
    .h { font-family: var(--heading); font-weight: 700; line-height: 1; margin: 0; }
    .small { font-size: 11px; }

    .head-panel { flex: none; flex-direction: row; gap: 24px; padding: 16px 18px; align-items: flex-start; }
    .who { flex: 1; min-width: 0; }
    .h.big { font-size: 40px; margin-top: 6px; }
    .h.big .unit { font: 600 13px var(--body-font); color: var(--faint); margin-left: 8px; }
    .who .muted { font-size: 12px; margin-top: 8px; }
    .budget { flex: 0 0 300px; }
    .budget .line { display: flex; justify-content: space-between; align-items: baseline; font-size: 12px; }
    .budget .meter { height: 6px; border-radius: 3px; background: rgba(255, 255, 255, .07); margin: 6px 0 4px; }
    .budget .meter i { display: block; height: 100%; border-radius: 3px; background: linear-gradient(90deg, #3DD9C1, #5AA9FF); }
    .budget .meter i.over { background: #FF6B7A; }
    .budget .note { margin: 10px 0 0; color: var(--faint); line-height: 1.45; }
    .plan { flex: 0 0 320px; }
    .plan .line { display: flex; justify-content: space-between; align-items: baseline; font-size: 12px; }
    .plan .line b { font-size: 22px; }
    .plan .note { margin: 6px 0 0; color: var(--faint); line-height: 1.45; }
    .plan .sub { margin-top: 12px; }
    .chips { display: flex; flex-wrap: wrap; gap: 6px; margin-top: 6px; }
    .chip { height: 28px; padding: 0 10px; border-radius: 9px; border: 1px solid var(--line); background: rgba(255, 255, 255, .04);
      color: var(--text); font: 600 11px var(--body-font); cursor: pointer; }
    .chip.on { color: #6FE6D3; border-color: rgba(111, 230, 211, .45); background: rgba(111, 230, 211, .08); }
    .chip:disabled { opacity: .5; cursor: default; }

    .list-panel { flex: 1; min-height: 0; padding: 16px 12px 12px; }
    .head-row, .row { display: grid; grid-template-columns: 40px minmax(0, 1fr) 130px 120px 190px; gap: 12px; align-items: center; }
    .head-row { padding: 0 10px 8px; font: 600 10px var(--body-font); letter-spacing: .12em; color: var(--faint); }
    .head-row .end { text-align: right; }
    .rows { flex: 1; min-height: 0; overflow-y: auto; display: flex; flex-direction: column; gap: 4px; }
    .row { padding: 8px 10px; border-radius: 11px; border: 1px solid transparent; }
    .row:hover { background: var(--hover); }
    .row.ready { border-color: rgba(111, 230, 211, .3); background: rgba(111, 230, 211, .05); }
    .ini { width: 40px; height: 40px; border-radius: 50%; background: #1A2234; box-shadow: inset 0 0 0 2px var(--pc, var(--line-strong));
      display: grid; place-items: center; font: 700 12px var(--body-font); }
    .who-cell { min-width: 0; }
    .who-cell b { display: block; font-weight: 600; font-size: 14px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .who-cell small { display: block; font-size: 12px; color: var(--faint); margin-top: 2px; }
    .ovr { display: flex; align-items: center; gap: 6px; font-size: 17px; }
    .ovr i { color: var(--faint); font-style: normal; }
    .ovr .to { color: #B3A8FF; font-size: 15px; }
    .wage { font-size: 14px; }
    .wage small { color: var(--faint); font-size: 11px; }
    .acts { display: flex; gap: 6px; justify-content: flex-end; }
    .acts .small { height: 30px; padding: 0 12px; border-radius: 9px; border: 1px solid var(--line);
      background: rgba(255, 255, 255, .04); color: var(--text); font: 600 11px var(--body-font); cursor: pointer; }
    .acts .small:disabled { opacity: .4; cursor: default; }
    .acts .small.go { color: #6FE6D3; border-color: rgba(111, 230, 211, .35); }
    .acts .small.danger { color: var(--danger); border-color: var(--danger-soft); }
  `,
})
export class AcademyPage extends CareerPage {
  protected override readonly hints = 'A Open';
  protected readonly screen = signal<AcademyScreen | null>(null);
  protected readonly busy = signal(false);
  protected readonly money = money;

  /** The best prospects first: what he could become matters more here than what he is. */
  protected readonly players = computed(() => this.screen()?.players ?? []);

  protected readonly readyCount = computed(() => this.players().filter(p => p.ready).length);

  protected used(s: AcademyScreen) {
    return s.wageBudget ? Math.min(100, Math.round((s.wageBill / s.wageBudget) * 100)) : 0;
  }

  /** Whether his first contract fits under the budget, which is what the engine checks when you ask. */
  protected affordable(p: AcademyPlayer) {
    const s = this.screen();
    return !!s && s.wageBill + p.wage <= s.wageBudget;
  }

  protected lineColour(line: string) {
    return line === 'Goalkeepers' ? '#F5B83D' : line === 'Defenders' ? '#5AA9FF'
      : line === 'Midfielders' ? '#3DD9C1' : '#FF6B7A';
  }

  protected initials(name: string): string {
    const words = name.split(' ').filter(w => w.length > 1);
    return (words.length > 1 ? words[0][0] + words[words.length - 1][0] : name.slice(0, 2)).toUpperCase();
  }

  /** What you can put into the academy a season, against what a club like yours ordinarily does. */
  protected spends(s: AcademyScreen) {
    return [
      { label: 'Nothing', amount: 0 },
      { label: 'Ordinary', amount: s.ordinary },
      { label: 'Generous', amount: s.ordinary * 2 },
      { label: 'Lavish', amount: s.ordinary * 4 },
    ];
  }

  /** Where the academy is heading: it drifts a few points a season, and never far above the club. */
  protected trend(s: AcademyScreen) {
    if (s.spend === 0) return `With nothing put in it slides below the club's standing (${s.standing}), a few points a season.`;
    if (s.spend < s.ordinary) return `Less than a club like yours usually spends: it slips towards ${s.standing} and below.`;
    if (s.spend === s.ordinary) return `An ordinary year's spending keeps it near the club's standing (${s.standing}).`;
    return `More than usual lifts it a little above the club's standing (${s.standing}), a few points a season at most. Paid each summer.`;
  }

  protected async plan(spend: number, focus: string | null) {
    this.busy.set(true);
    await this.notify.guard(async () => {
      this.screen.set(await this.api.academyPlan(spend, focus));
      await this.state.changed();
    });
    this.busy.set(false);
  }

  protected async load() {
    this.screen.set(await this.api.academy());
  }

  protected async promote(p: AcademyPlayer) {
    this.busy.set(true);
    await this.notify.guard(async () => {
      this.screen.set(await this.api.promoteYouth(p.id));
      this.notify.info(`${p.name} signs his first professional contract`);
      await this.state.changed();
    });
    this.busy.set(false);
  }

  protected async release(p: AcademyPlayer) {
    this.busy.set(true);
    await this.notify.guard(async () => {
      this.screen.set(await this.api.releaseYouth(p.id));
      this.notify.info(`${p.name} has been released`);
      await this.state.changed();
    });
    this.busy.set(false);
  }
}
