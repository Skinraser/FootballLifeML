import { Component, computed, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { day, money } from '../core/format';
import { ClubView, SeasonFinance, SponsorsView } from '../core/models';
import { BetweenJobs } from '../shared/between-jobs';
import { CareerPage } from '../shared/career-page';
import { ClubHero } from '../shared/club-hero';

/** The money: what comes in, what goes out, who pays to be here, and what it leaves in the bank. */
@Component({
  selector: 'fl-club-finances',
  imports: [BetweenJobs, MatButtonModule, ClubHero],
  template: `
    <div class="screen no-tabs board-screen">
      @if (state.info()?.managing === false) {
        <fl-between-jobs what="A club's books" />
      } @else if (club(); as c) {
        <div class="scroll-all">
          <fl-club-hero [club]="c" />

          <!-- the books: the figures, the balance over time, and where the money comes from -->
          <section class="panel finance-card">
            <div class="head">
              <span class="label">Finances</span>
              <span class="spacer"></span>
              <div class="periods" role="group" aria-label="Period">
                <button [class.on]="period() === 'season'" (click)="period.set('season')">This season</button>
                <button [class.on]="period() === 'years'" (click)="period.set('years')">Every season</button>
              </div>
            </div>
            <div class="four">
              @for (f of financeTiles(c); track f.key) {
                <div class="tile"><span class="label">{{ f.key }}</span><b class="n" [style.color]="f.colour">{{ f.value }}</b><small>{{ f.sub }}</small></div>
              }
            </div>
            <div class="chart-row">
              <div class="chart">
                <div class="line"><span class="muted">Bank balance · {{ period() === 'season' ? season() : 'every season' }}</span>
                  <span class="n accent">{{ money(c.finances.balance) }}</span></div>
                <svg viewBox="0 0 600 260" preserveAspectRatio="none" role="img" aria-label="Bank balance over time">
                  <g class="grid"><line x1="0" y1="65" x2="600" y2="65" /><line x1="0" y1="130" x2="600" y2="130" /><line x1="0" y1="195" x2="600" y2="195" /></g>
                  <polygon [attr.points]="balance().area" fill="url(#balFill)" />
                  <polyline [attr.points]="balance().line" class="bal" />
                  <defs><linearGradient id="balFill" x1="0" y1="0" x2="0" y2="1">
                    <stop offset="0" stop-color="#F5B83D" stop-opacity=".35" /><stop offset="1" stop-color="#F5B83D" stop-opacity="0" />
                  </linearGradient></defs>
                </svg>
                <div class="x">@for (x of balance().labels; track $index) { <span>{{ x }}</span> }</div>
              </div>
              <div class="split-col">
                <span class="label small">Where the money comes from</span>
                <div class="rev-bar">@for (r of revenue(c); track r.key) { <span [style.width.%]="r.pct" [style.background]="r.colour"></span> }</div>
                @for (r of revenue(c); track r.key) {
                  <div class="rev-row"><i [style.background]="r.colour"></i><span class="muted">{{ r.key }}</span><b class="n">{{ r.value }}</b></div>
                }
                <span class="label small">Wage budget</span>
                <div class="wage-bar"><i [style.width.%]="wagesUsed(c)"></i></div>
                <div class="rev-row plain">
                  <span class="muted">{{ money(c.finances.wageBill) }} / {{ money(c.finances.wageBudget) }} a week</span>
                  <b [style.color]="wagesUsed(c) > 95 ? 'var(--pink)' : 'var(--accent)'">{{ wagesUsed(c) }}%</b>
                </div>
              </div>
            </div>
          </section>

          <div class="two">
            <!-- the money -->
            <section class="panel rule-info">
              <div class="panel-head"><h2 class="title">Club finances<span class="sub">{{ season() }}</span></h2></div>
              <b class="budget">{{ money(c.finances.transferBudget) }} <em>transfer budget</em></b>
              <p class="muted small">This season: <span class="in">+{{ money(c.finances.season.transfersIn) }}</span> in,
                <span class="out">−{{ money(c.finances.season.transfersOut) }}</span> out in fees. Wage bill
                {{ money(c.finances.season.wages) }} so far.</p>

              <table class="plain money-table">
                <thead><tr><th>This season</th><th class="num">In</th><th class="num">Out</th><th class="num">Net</th></tr></thead>
                <tbody>
                  <tr><td>Gate</td><td class="num in">+{{ money(c.finances.season.gate) }}</td><td class="num"></td><td class="num">+{{ money(c.finances.season.gate) }}</td></tr>
                  <tr><td>Broadcasting</td><td class="num in">+{{ money(c.finances.season.tv) }}</td><td class="num"></td><td class="num">+{{ money(c.finances.season.tv) }}</td></tr>
                  <tr><td>Sponsors</td><td class="num in">+{{ money(c.finances.season.commercial) }}</td><td class="num"></td><td class="num">+{{ money(c.finances.season.commercial) }}</td></tr>
                  <tr><td>Prize money</td><td class="num in">+{{ money(c.finances.season.prize) }}</td><td class="num"></td><td class="num">+{{ money(c.finances.season.prize) }}</td></tr>
                  <tr><td>Transfers</td><td class="num in">+{{ money(c.finances.season.transfersIn) }}</td>
                    <td class="num out">−{{ money(c.finances.season.transfersOut) }}</td>
                    <td class="num" [class.out]="c.finances.season.transfersIn < c.finances.season.transfersOut">
                      {{ money(c.finances.season.transfersIn - c.finances.season.transfersOut) }}</td></tr>
                  <tr><td>Wages</td><td class="num"></td><td class="num out">−{{ money(c.finances.season.wages) }}</td><td class="num out">−{{ money(c.finances.season.wages) }}</td></tr>
                  <tr><td>Running the club</td><td class="num"></td><td class="num out">−{{ money(c.finances.season.running) }}</td><td class="num out">−{{ money(c.finances.season.running) }}</td></tr>
                  <tr class="total"><td><b>So far</b></td><td class="num"></td><td class="num"></td>
                    <td class="num" [class.out]="c.finances.season.profit < 0"><b>{{ money(c.finances.season.profit) }}</b></td></tr>
                </tbody>
              </table>
            </section>

            <!-- the standing figures -->
            <section class="panel rule-good">
              <div class="panel-head"><h2 class="title">The club in detail</h2></div>
              <div class="tiles">
                <div class="tile" [class.bad]="c.finances.balance < 0"><span>Balance</span><b>{{ money(c.finances.balance) }}</b></div>
                <div class="tile"><span>Squad value</span><b>{{ money(c.finances.squadValue) }}</b><small>{{ c.squad }} players</small></div>
                <div class="tile"><span>Stadium</span><b>{{ c.finances.stadium.toLocaleString('en-GB') }}</b><small>seats</small></div>
                <div class="tile"><span>A home match</span><b>{{ money(c.finances.gateMatch) }}</b><small>{{ money(c.finances.ticket) }} a head</small></div>
              </div>
              <p class="note">A season is reckoned to bring in {{ money(c.finances.income.total) }}: {{ money(c.finances.income.gate) }} at the
                gate, {{ money(c.finances.income.tv) }} from broadcasting and {{ money(c.finances.income.commercial) }} from sponsors and the
                owner. Wages and what it costs to run the club are paid every Monday; broadcasting and commercial money comes in monthly.</p>
            </section>
          </div>

          <!-- who pays to have their name on the club. The money is the sum of these, so an empty
               slot is money the club is not taking (docs/sponsorship.md) -->
          @if (sponsors(); as sp) {
            <section class="panel rule-cyan sponsors">
              <div class="panel-head">
                <h2 class="title">Who pays to be here</h2>
                <span class="chip">{{ money(sp.total) }} a season</span>
                @if (sp.signed !== sp.total) {
                  <span class="chip" [class.warn]="sp.total < sp.signed" [class.good]="sp.total > sp.signed">
                    {{ sp.total < sp.signed ? 'cut from' : 'up from' }} {{ money(sp.signed) }} by the terms of the deals</span>
                }
              </div>

              @if (sp.offers.length) {
                <p class="note offer-note">A deal has run out and companies want the space. They are shaped
                  differently — pick one, or the board will take the one it likes best when the offers close.</p>
                @for (o of sp.offers; track o.id) {
                  <div class="offer">
                    <div class="who">
                      <span class="kind">{{ o.slotName }}</span>
                      <b>{{ o.sponsor }}</b>
                      <em>{{ o.trade }} · {{ o.years }} {{ o.years === 1 ? 'season' : 'seasons' }} · closes {{ day(o.closes) }}</em>
                    </div>
                    <div class="terms">
                      <b class="shape">{{ o.kindName }}</b>
                      <p>{{ o.pitch }}</p>
                      <p class="clause" [class.hard]="o.downPc < 70">{{ o.clause }}</p>
                      <p class="clause review" [class.fixed]="o.review.startsWith('Nothing')">{{ o.review }}</p>
                    </div>
                    <div class="worth">
                      <b>{{ money(o.annual) }}</b><small>a season</small>
                      @if (o.bonusPc) { <span class="upto">up to {{ money(o.mostPerYear) }}</span> }
                    </div>
                    <button matButton="filled" (click)="take(o.id)">Sign</button>
                  </div>
                }
              }

              @for (d of sp.deals; track d.slot) {
                <div class="deal">
                  <span class="kind">{{ d.slotName }}</span>
                  <div><b>{{ d.sponsor }}</b><em>{{ d.trade }} · {{ d.kindName }} · to {{ d.until }}</em>
                    <em class="terms-line">{{ d.clause }} · {{ d.review }}</em></div>
                  <span class="paid" [class.cut]="d.payable < d.annual" [class.risen]="d.payable > d.annual">
                    {{ money(d.payable) }}
                    @if (d.payable !== d.annual) { <small>signed at {{ money(d.annual) }}</small> }
                    @else if (d.bonusPc) { <small>+{{ d.bonusPc }}% on results</small> }</span>
                </div>
              } @empty {
                <p class="note">Nobody has their name on the club yet.</p>
              }
            </section>
          }

          <section class="panel">
            <div class="panel-head"><h2 class="title">Seasons</h2></div>
            @if (history().length) {
              <table class="plain">
                <thead><tr><th>Season</th><th class="num">Income</th><th class="num">Costs</th><th class="num">Profit</th><th class="num">Balance</th></tr></thead>
                <tbody>
                  @for (f of history(); track f.season) {
                    <tr>
                      <td>{{ f.season }}</td>
                      <td class="num">{{ money(f.income) }}</td>
                      <td class="num">{{ money(f.costs) }}</td>
                      <td class="num" [class.out]="f.profit < 0">{{ money(f.profit) }}</td>
                      <td class="num" [class.out]="f.balance < 0">{{ money(f.balance) }}</td>
                    </tr>
                  }
                </tbody>
              </table>
            } @else {
              <p class="note">The first season you finish will be listed here, with what the club took and what it spent.</p>
            }
          </section>
        </div>
      }
    </div>
  `,
  styles: `
    .board-screen { min-height: 0; }
    .finance-card { display: flex; flex-direction: column; gap: 12px; }
    .finance-card .head { display: flex; align-items: center; gap: 10px; }
    .finance-card .spacer { flex: 1; }
    .finance-card .muted, .split-col .muted { color: var(--faint); font-size: 12px; }
    .label.small { font-size: 10px; }

    .periods { display: flex; gap: 4px; padding: 3px; border-radius: 10px; background: var(--fill); }
    .periods button { padding: 6px 12px; border: 0; border-radius: 8px; cursor: pointer; font: 600 11px var(--body-font);
      background: none; color: var(--faint); }
    .periods button.on { background: rgba(255, 255, 255, .1); color: var(--text); }
    .finance-card .four { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 10px; }
    .finance-card .tile { padding: 12px 14px; border-radius: 12px; background: rgba(255, 255, 255, .03); border: 1px solid var(--line); }
    .finance-card .tile b { display: block; margin-top: 4px; font-size: 24px; }
    .finance-card .tile small { display: block; margin-top: 2px; font-size: 11px; color: var(--faint); }
    .chart-row { display: grid; grid-template-columns: minmax(0, 1fr) 250px; gap: 20px; }
    .chart { display: flex; flex-direction: column; min-width: 0; }
    .chart .line { display: flex; justify-content: space-between; font-size: 12px; }
    .chart .n.accent { color: var(--accent); font-size: 15px; }
    .chart svg { width: 100%; height: 150px; margin-top: 8px; }
    .chart .grid line { stroke: rgba(255, 255, 255, .06); }
    .chart .bal { fill: none; stroke: var(--accent); stroke-width: 3; stroke-linejoin: round; vector-effect: non-scaling-stroke; }
    .chart .x { display: flex; justify-content: space-between; font-size: 10px; color: var(--faint); margin-top: 4px; }
    .split-col { display: flex; flex-direction: column; gap: 10px; }
    .rev-bar { display: flex; height: 14px; border-radius: 7px; overflow: hidden; }
    .rev-row { display: flex; align-items: center; gap: 8px; font-size: 12px; }
    .rev-row i { width: 10px; height: 10px; border-radius: 3px; }
    .rev-row .muted { flex: 1; }
    .rev-row b { font-size: 14px; }
    .rev-row.plain { justify-content: space-between; }
    .wage-bar { height: 10px; border-radius: 5px; background: rgba(255, 255, 255, .06); overflow: hidden; }
    .wage-bar i { display: block; height: 100%; border-radius: 5px; background: linear-gradient(90deg, var(--good), var(--accent)); }

    .two { display: grid; grid-template-columns: minmax(0, 1.2fr) minmax(0, 1fr); gap: 14px; align-items: start; }
    .budget { display: block; font: 700 34px/1 var(--heading); }
    .budget em { font-style: normal; font-size: 15px; color: var(--muted); letter-spacing: .02em; }
    .small { font-size: 12.5px; margin: 6px 0 12px; }
    .in { color: var(--good); }
    .out { color: var(--loss); }
    .money-table td, .money-table th { height: 32px; font-size: 13px; }
    .money-table tr.total td { border-top: 1px solid var(--line-strong); }

    .sponsors .offer-note { margin: 0 0 10px; }
    .sponsors .kind { display: inline-block; padding: 2px 7px; border-radius: 3px; background: var(--cyan); color: #04202a;
      font: 600 9px var(--body-font); text-transform: uppercase; letter-spacing: .08em; }
    .sponsors .offer { display: grid; grid-template-columns: 180px minmax(0, 1fr) 130px auto; gap: 14px; align-items: center;
      padding: 11px 0; border-top: 1px solid var(--line); }
    .sponsors .offer .who b { display: block; margin-top: 4px; font-size: 14px; }
    .sponsors .offer .who em { display: block; margin-top: 1px; font-size: 11px; color: var(--muted); font-style: normal; }
    .sponsors .offer .shape { font: 700 14px var(--heading); text-transform: uppercase; color: var(--accent); }
    .sponsors .offer .terms p { margin: 3px 0 0; font-size: 11.5px; color: var(--muted); line-height: 1.45; }
    .sponsors .offer .worth { text-align: right; }
    .sponsors .offer .worth b { font: 700 19px var(--heading); }
    .sponsors .offer .worth small { display: block; font-size: 10px; color: var(--muted); text-transform: uppercase; letter-spacing: .08em; }
    .sponsors .offer .worth .upto { display: block; margin-top: 2px; font-size: 11px; color: var(--good); }
    .sponsors .deal { display: grid; grid-template-columns: 180px minmax(0, 1fr) auto; gap: 14px; align-items: center;
      padding: 9px 0; border-top: 1px solid var(--line); }
    .sponsors .deal b { font-size: 13.5px; }
    .sponsors .deal em { display: block; margin-top: 1px; font-size: 11px; color: var(--muted); font-style: normal; }
    .sponsors .deal .paid { font: 600 13px var(--body-font); text-align: right; }
    .sponsors .deal .paid small { display: block; font-size: 10px; color: var(--good); }
    .sponsors .deal .paid.cut { color: var(--loss); }
    .sponsors .deal .paid.cut small { color: var(--muted); }
    .sponsors .deal .paid.risen { color: var(--good); }
    .sponsors .offer .clause { margin-top: 4px; font-size: 11px; color: var(--faint); }
    .sponsors .offer .clause.hard { color: var(--warning); }
    .sponsors .offer .clause.review { color: var(--cyan); }
    .sponsors .offer .clause.review.fixed { color: var(--faint); }
    .sponsors .deal .terms-line { margin-top: 2px; color: var(--faint); font-size: 10.5px; }

    @media (max-width: 1400px) {
      .two { grid-template-columns: minmax(0, 1fr); }
      .chart-row { grid-template-columns: minmax(0, 1fr); }
      .finance-card .four { grid-template-columns: repeat(2, minmax(0, 1fr)); }
    }
    @media (max-width: 1100px) {
      .sponsors .offer, .sponsors .deal { grid-template-columns: minmax(0, 1fr); }
      .sponsors .offer .worth { text-align: left; }
    }
  `,
})
export class ClubFinancesPage extends CareerPage {
  protected override readonly hints = '';
  protected readonly club = signal<ClubView | null>(null);
  protected readonly history = signal<SeasonFinance[]>([]);
  protected readonly sponsors = signal<SponsorsView | null>(null);
  protected readonly money = money;
  protected readonly day = day;
  protected readonly season = computed(() => this.state.info()?.season ?? '');

  /** Which stretch the balance chart covers: this season's months, or every season played. */
  protected readonly period = signal<'season' | 'years'>('season');

  /** The four figures the canvas leads the books with. */
  protected financeTiles(c: ClubView) {
    const s = c.finances.season;
    const income = s.gate + s.tv + s.commercial + s.prize + s.transfersIn;
    const costs = s.wages + s.running + s.transfersOut;
    return [
      { key: 'Transfer budget', value: money(c.finances.transferBudget), colour: '#8CC4FF', sub: 'to spend now' },
      { key: 'Income', value: money(income), colour: '#6FE6D3', sub: 'season to date' },
      { key: 'Spending', value: money(costs), colour: '#FF8C97', sub: `wages ${income ? Math.round((s.wages / Math.max(1, costs)) * 100) : 0}%` },
      { key: 'Profit', value: money(s.profit), colour: s.profit >= 0 ? '#F5B83D' : '#FF8C97', sub: 'season to date' },
    ];
  }

  /** The balance line: every season played, or the months of this one as the ledger has them. */
  protected readonly balance = computed(() => {
    const list = this.history();
    const points = this.period() === 'years'
      ? list.map(h => ({ label: h.season.slice(0, 4), value: h.balance }))
      : list.slice(-6).map(h => ({ label: h.season.slice(2), value: h.balance }));
    const now = this.club()?.finances.balance ?? 0;
    const all = [...points, { label: 'Now', value: now }];
    const values = all.map(p => p.value);
    const top = Math.max(...values, 1);
    const bottom = Math.min(...values, 0);
    const span = Math.max(1, top - bottom);
    const line = all.map((p, i) =>
      `${Math.round((i * 600) / Math.max(1, all.length - 1))},${Math.round(250 - ((p.value - bottom) / span) * 230)}`).join(' ');
    return { line, area: `0,260 ${line} 600,260`, labels: all.map(p => p.label) };
  });

  /** Where the money comes from, as the season's ledger has taken it. */
  protected revenue(c: ClubView) {
    const s = c.finances.season;
    const rows: [string, number, string][] = [
      ['Matchday', s.gate, '#F5B83D'],
      ['TV rights', s.tv, '#5AA9FF'],
      ['Commercial', s.commercial, '#8B7CFF'],
      ['Prize money', s.prize, '#3DD9C1'],
      ['Transfers', s.transfersIn, '#5A6478'],
    ];
    const total = Math.max(1, rows.reduce((n, [, v]) => n + Math.max(0, v), 0));
    return rows.map(([key, v, colour]) => ({ key, colour, value: money(v), pct: Math.round((Math.max(0, v) / total) * 100) }));
  }

  protected wagesUsed(c: ClubView): number {
    return c.finances.wageBudget > 0 ? Math.round((c.finances.wageBill / c.finances.wageBudget) * 100) : 0;
  }

  protected async load() {
    const [club, history, sponsors] = await Promise.all([
      this.api.club(), this.api.clubFinances(), this.api.sponsors(),
    ]);
    this.club.set(club);
    this.history.set(history);
    this.sponsors.set(sponsors);
  }

  /** Takes one of the proposals: the others go, and the club's commercial money moves at once. */
  protected async take(id: number) {
    await this.notify.guard(async () => {
      const r = await this.api.acceptSponsor(id);
      this.notify.info(r.message);
      await this.load();
    });
  }
}
