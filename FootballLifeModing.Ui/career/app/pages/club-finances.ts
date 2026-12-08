import { Component, computed, inject, signal } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { MatButtonModule } from '@angular/material/button';
import { day, money, ordinal } from '../core/format';
import { ClubView, FinanceOutlook, SeasonBooks, SeasonFinance, SponsorsView } from '../core/models';
import { BetweenJobs } from '../shared/between-jobs';
import { CareerPage } from '../shared/career-page';
import { ClubHero } from '../shared/club-hero';
import { firstValue, openCareerDialog } from '../shared/dialogs';
import { ListPickData, ListPickDialog } from '../shared/list-pick-dialog';
import { padFocus, sectionStep } from '../shared/pad-list';

/** The money: what comes in, what goes out, who pays to be here, and what it leaves in the bank. */
@Component({
  selector: 'fl-club-finances',
  imports: [BetweenJobs, MatButtonModule, ClubHero],
  template: `
    <div class="screen no-tabs board-screen">
      @if (state.info()?.managing === false) {
        <fl-between-jobs what="A club's books" />
      } @else if (club(); as c) {
        @let f = figures(c);
        <div class="scroll-all">
          <fl-club-hero [club]="c" />

          <!-- the books: the headline figures, the balance as it went and where it is heading, each
               season in and out, how the season being read got from its start to its end, and what
               each competition earned (docs/economy.md) -->
          <div class="fin-head">
            <span class="label">Finances</span>
            <span class="spacer"></span>
            @if (books().length > 1) {
              <label class="season-pick">
                <span class="muted">Season (View)</span>
                <select tabindex="-1" [value]="'' + (year() ?? books()[0].year)" (change)="pick($any($event.target).value)" aria-label="Season">
                  @for (b of books(); track b.year) {
                    <option [value]="'' + b.year">{{ b.figures.season }}{{ b.current ? ' · now' : '' }}</option>
                  }
                </select>
              </label>
            }
            <div class="periods" role="group" aria-label="Balance chart">
              <button type="button" tabindex="-1" [class.on]="period() === 'season'" (click)="period.set('season')">Months</button>
              <button type="button" tabindex="-1" [class.on]="period() === 'years'" (click)="period.set('years')">Seasons</button>
            </div>
          </div>

          <div class="kpis">
            @for (k of kpis(c); track k.key) {
              <div class="kpi" tabindex="0" data-read [style.--c]="k.colour">
                <span class="label">{{ k.key }}</span>
                <b class="n">{{ k.value }}@if (k.unit) { <small> {{ k.unit }}</small> }</b>
                @if (k.meter !== null) { <div class="meter"><i [style.width.%]="k.meter"></i></div> }
                <small [class.up]="k.tone === 'up'" [class.down]="k.tone === 'down'">{{ k.sub }}</small>
              </div>
            }
          </div>

          @if (chart(); as ch) {
            <section tabindex="0" data-read class="panel chart-panel">
              <div class="panel-top">
                <div><span class="label">Bank balance</span><h3 class="h">{{ ch.title }}</h3></div>
                <div class="legend">
                  <span><i class="ln"></i>Balance</span>
                  @if (ch.proj) { <span><i class="ln dash"></i>Projection</span> }
                  <span><i class="sq red"></i>Overdrawn</span>
                </div>
              </div>
              <svg viewBox="0 0 1000 262" role="img" [attr.aria-label]="ch.aria">
                <defs>
                  <clipPath id="fin-above"><rect x="0" y="0" width="1000" [attr.height]="ch.zero"></rect></clipPath>
                  <clipPath id="fin-below"><rect x="0" [attr.y]="ch.zero" width="1000" height="262"></rect></clipPath>
                </defs>
                @for (b of ch.bands; track $index) { <rect [attr.x]="b.x" y="10" [attr.width]="b.w" height="210" class="band"></rect> }
                @for (t of ch.ticks; track t.y) {
                  <line x1="56" [attr.y1]="t.y" x2="990" [attr.y2]="t.y" [class.zero]="t.zero" class="gl"></line>
                  <text x="50" [attr.y]="t.y + 4" class="tk end">{{ t.label }}</text>
                }
                @for (sl of ch.seasons; track $index) {
                  @if (sl.line !== null) { <line [attr.x1]="sl.line" y1="10" [attr.x2]="sl.line" y2="220" class="sep"></line> }
                  <text [attr.x]="sl.mid" y="252" class="tk mid">{{ sl.label }}</text>
                }
                <polygon [attr.points]="ch.area" class="area-up" clip-path="url(#fin-above)"></polygon>
                <polygon [attr.points]="ch.area" class="area-down" clip-path="url(#fin-below)"></polygon>
                <polyline [attr.points]="ch.line" class="bal"></polyline>
                @if (ch.proj) { <polyline [attr.points]="ch.proj" class="proj"></polyline> }
                @for (mk of ch.marks; track $index) {
                  <circle [attr.cx]="mk.x" [attr.cy]="mk.y" [attr.r]="mk.big ? 5.5 : 4.5" [class]="'dot ' + mk.tone"></circle>
                  <text [attr.x]="mk.lx" [attr.y]="mk.ly" [class]="'tk ' + mk.anchor + (mk.big ? ' strong' : '')">{{ mk.label }}</text>
                }
              </svg>
            </section>
          }

          <div class="pair">
            @if (bars(); as bs) {
              <section tabindex="0" data-read class="panel">
                <span class="label">Income and spending by season</span>
                <h3 class="h">Money in above the line, money out below</h3>
                <div class="legend wrap">
                  @for (k of KEYS; track k.key) { <span><i class="sq" [style.background]="k.colour"></i>{{ k.title }}</span> }
                  <span><i class="sq round" style="background: var(--text)"></i>Profit</span>
                </div>
                <svg viewBox="0 0 600 262" role="img" [attr.aria-label]="bs.aria">
                  @for (t of bs.ticks; track t.y) {
                    <line x1="56" [attr.y1]="t.y" x2="590" [attr.y2]="t.y" [class.zero]="t.zero" class="gl"></line>
                    <text x="50" [attr.y]="t.y + 4" class="tk end">{{ t.label }}</text>
                  }
                  @for (col of bs.cols; track col.label) {
                    @for (r of col.rects; track $index) {
                      <rect [attr.x]="col.x" [attr.y]="r.y" [attr.width]="bs.w" [attr.height]="r.h" [attr.fill]="r.colour"><title>{{ r.title }}</title></rect>
                    }
                    @if (col.open) { <rect [attr.x]="col.x - 3" y="12" [attr.width]="bs.w + 6" height="206" class="open"></rect> }
                    <circle [attr.cx]="col.x + bs.w / 2" [attr.cy]="col.profitY" r="5" class="dot profit"></circle>
                    <text [attr.x]="col.x + bs.w + 8" [attr.y]="col.profitY + 4" class="tk" [class.pos]="col.profit >= 0" [class.neg]="col.profit < 0">{{ col.profitLabel }}</text>
                    <text [attr.x]="col.x + bs.w / 2" y="252" class="tk mid">{{ col.label }}</text>
                  }
                </svg>
              </section>
            }
            @if (waterfall(); as wf) {
              <section tabindex="0" data-read class="panel">
                <span class="label">How {{ wf.season }} {{ wf.open ? 'is going' : 'went' }}</span>
                <h3 class="h">{{ wf.title }}</h3>
                <svg viewBox="0 0 600 272" role="img" [attr.aria-label]="wf.aria" class="wf">
                  @for (t of wf.ticks; track t.y) {
                    <line x1="46" [attr.y1]="t.y" x2="590" [attr.y2]="t.y" [class.zero]="t.zero" class="gl"></line>
                    <text x="40" [attr.y]="t.y + 4" class="tk end">{{ t.label }}</text>
                  }
                  @for (b of wf.bars; track b.label) {
                    <rect [attr.x]="b.x" [attr.y]="b.y" width="34" [attr.height]="b.h" rx="3" [attr.fill]="b.colour"></rect>
                    <text [attr.x]="b.x + 17" [attr.y]="b.vy" class="tk mid strong" [attr.fill]="b.text">{{ b.value }}</text>
                    <text [attr.x]="b.x + 17" y="262" class="tk mid">{{ b.label }}</text>
                  }
                </svg>
              </section>
            }
          </div>

          <div class="pair">
            <section tabindex="0" data-read class="panel">
              <span class="label">Key figures · {{ f.season }}</span>
              <div class="facts">
                @for (k of facts(c); track k.key) {
                  <div class="fact"><span>{{ k.key }}@if (k.note) { <em> — {{ k.note }}</em> }</span><b class="n" [class.pos]="k.tone === 'up'" [class.neg]="k.tone === 'down'">{{ k.value }}</b></div>
                }
              </div>
            </section>
            <section tabindex="0" data-read class="panel">
              @for (sp of splits(c); track sp.title) {
                <span class="label" [class.second]="!$first">{{ sp.title }} · {{ f.season }}</span>
                <div class="split-bar">@for (r of sp.rows; track r.key) { <i [style.flex-grow]="r.share" [style.background]="r.colour" [title]="r.key"></i> }</div>
                @for (r of sp.rows; track r.key) {
                  <div class="split-row"><i [style.background]="r.colour"></i><span>{{ r.key }}</span><em>{{ r.pct }}%</em><b class="n">{{ money(r.value) }}</b></div>
                }
              }
            </section>
          </div>

          <!-- what each competition earned: the gate at its home matches and the prize money it paid -->
          @if (picked(); as b) {
            <section tabindex="0" data-read class="panel earned">
              <div class="panel-top">
                <div><span class="label">Earned in competitions · {{ b.figures.season }}</span>
                  <h3 class="h">{{ money(earnedTotal(b)) }} from the league, the cups{{ b.continental.length ? ' and Europe' : '' }}</h3></div>
              </div>
              @if (b.earned.length) {
                <div class="earn-table">
                  <div class="earn-row head"><span>Competition</span><span>Result</span><span class="num">Home games</span><span class="num">Gate</span><span class="num">Prize money</span><span class="num">Total</span></div>
                  @for (e of b.earned; track e.name) {
                    <div class="earn-row">
                      <span class="comp"><i [style.background]="kindColour(e.kind)"></i><b>{{ e.name }}</b></span>
                      <span class="outcome">{{ e.result ?? (b.current ? 'Still playing' : '—') }}</span>
                      <span class="num">{{ e.homeMatches || '—' }}</span>
                      <span class="num">{{ e.gate ? money(e.gate) : '—' }}</span>
                      <span class="num">{{ e.prize ? money(e.prize) : (e.kind === 'league' && b.current ? 'at the end' : '—') }}</span>
                      <span class="num total"><b class="n">{{ money(e.total) }}</b>
                        <span class="earn-bar"><i [style.width.%]="earnedShare(b, e)" [style.background]="kindColour(e.kind)"></i></span></span>
                    </div>
                  }
                </div>
                @if (b.continental.length) { <p class="note">Europe's money is counted with broadcasting in the books, as UEFA pays it.</p> }
              } @else {
                <p class="note">Nothing earned in a competition yet this season. The league pays for where you finish, the cups for every round you win.</p>
              }
            </section>
          }

          <div class="two">
            <!-- the money -->
            <section tabindex="0" data-read class="panel rule-info">
              <div class="panel-head"><h2 class="title">Club finances<span class="sub">{{ f.season }}</span></h2></div>
              <b class="budget">{{ money(c.finances.transferBudget) }} <em>transfer budget</em></b>
              <p class="muted small">{{ open() ? 'This season' : f.season }}: <span class="in">+{{ money(f.transfersIn) }}</span> in,
                <span class="out">−{{ money(f.transfersOut) }}</span> out in fees. Wage bill
                {{ money(f.wages) }}{{ open() ? ' so far' : '' }}.</p>

              <table class="plain money-table">
                <thead><tr><th>{{ open() ? 'This season' : f.season }}</th><th class="num">In</th><th class="num">Out</th><th class="num">Net</th></tr></thead>
                <tbody>
                  <tr><td>Gate</td><td class="num in">+{{ money(f.gate) }}</td><td class="num"></td><td class="num">+{{ money(f.gate) }}</td></tr>
                  <tr><td>Broadcasting</td><td class="num in">+{{ money(f.tv) }}</td><td class="num"></td><td class="num">+{{ money(f.tv) }}</td></tr>
                  <tr><td>Sponsors</td><td class="num in">+{{ money(f.commercial) }}</td><td class="num"></td><td class="num">+{{ money(f.commercial) }}</td></tr>
                  <tr><td>Prize money</td><td class="num in">+{{ money(f.prize) }}</td><td class="num"></td><td class="num">+{{ money(f.prize) }}</td></tr>
                  <tr><td>Transfers</td><td class="num in">+{{ money(f.transfersIn) }}</td>
                    <td class="num out">−{{ money(f.transfersOut) }}</td>
                    <td class="num" [class.out]="f.transfersIn < f.transfersOut">
                      {{ money(f.transfersIn - f.transfersOut) }}</td></tr>
                  <tr><td>Wages</td><td class="num"></td><td class="num out">−{{ money(f.wages) }}</td><td class="num out">−{{ money(f.wages) }}</td></tr>
                  <tr><td>Running the club</td><td class="num"></td><td class="num out">−{{ money(f.running) }}</td><td class="num out">−{{ money(f.running) }}</td></tr>
                  <tr class="total"><td><b>{{ open() ? 'So far' : 'The season' }}</b></td><td class="num"></td><td class="num"></td>
                    <td class="num" [class.out]="f.profit < 0"><b>{{ money(f.profit) }}</b></td></tr>
                </tbody>
              </table>

            </section>

            <!-- the standing figures -->
            <section tabindex="0" data-read class="panel rule-good">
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
            <section tabindex="0" data-read class="panel rule-cyan sponsors">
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

          <section tabindex="0" data-read class="panel">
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
    .fin-head { display: flex; flex-wrap: wrap; align-items: center; gap: 12px; }
    .fin-head .spacer { flex: 1; }
    .fin-head .muted { color: var(--faint); font-size: 12px; }
    .season-pick { display: flex; align-items: center; gap: 8px; }
    .season-pick select { padding: 7px 12px; border-radius: 10px; border: 1px solid var(--line-strong); background: var(--panel);
      color: var(--text); font: 600 12px var(--body-font); cursor: pointer; }
    .periods { display: flex; gap: 2px; padding: 3px; border-radius: 10px; background: var(--panel); border: 1px solid var(--line); }
    .periods button { padding: 7px 14px; border: 0; border-radius: 8px; cursor: pointer; font: 600 12px var(--body-font); background: none; color: var(--muted); }
    .periods button.on { background: var(--accent-soft); color: var(--accent); }

    .kpis { display: grid; grid-template-columns: repeat(auto-fit, minmax(220px, 1fr)); gap: 12px; }
    .kpi { --c: var(--text); padding: 16px 18px; background: var(--panel); border: 1px solid var(--line); border-top: 3px solid var(--c); }
    .kpi b { display: block; margin-top: 6px; font-size: 34px; line-height: 1.1; color: var(--c); }
    .kpi b small { font-size: 15px; color: var(--faint); }
    .kpi > small { display: block; margin-top: 4px; font-size: 12px; color: var(--faint); }
    .kpi > small.up { color: var(--good); } .kpi > small.down { color: var(--pink); }
    .meter { height: 6px; border-radius: 3px; background: rgba(255, 255, 255, .07); margin-top: 10px; overflow: hidden; }
    .meter i { display: block; height: 100%; background: var(--c); }

    .panel h3.h { margin: 4px 0 0; font-size: 22px; }
    .panel-top { display: flex; flex-wrap: wrap; justify-content: space-between; align-items: baseline; gap: 12px; }
    .legend { display: flex; flex-wrap: wrap; gap: 14px; font-size: 12px; color: var(--muted); }
    .legend.wrap { margin-top: 10px; gap: 12px; }
    .legend span { display: inline-flex; align-items: center; gap: 6px; }
    .legend .ln { width: 16px; height: 3px; border-radius: 2px; background: var(--accent); }
    .legend .ln.dash { height: 0; background: none; border-top: 2px dashed var(--faint); }
    .legend .sq { width: 10px; height: 10px; border-radius: 2px; }
    .legend .sq.red { background: rgba(255, 92, 108, .4); }
    .legend .sq.round { border-radius: 50%; }
    .chart-panel svg, .pair svg { width: 100%; height: auto; display: block; margin-top: 10px; }
    .pair svg.wf { margin-top: 24px; }
    svg .gl { stroke: rgba(255, 255, 255, .05); } svg .gl.zero { stroke: rgba(255, 255, 255, .25); }
    svg .sep { stroke: rgba(255, 255, 255, .08); }
    svg .band { fill: rgba(255, 255, 255, .02); }
    svg .tk { font: 11px var(--body-font); fill: var(--faint); }
    svg .tk.end { text-anchor: end; } svg .tk.mid { text-anchor: middle; } svg .tk.start { text-anchor: start; }
    svg .tk.strong { font: 700 13px var(--heading); fill: var(--text); }
    svg .tk.pos { fill: var(--good); } svg .tk.neg { fill: var(--pink); }
    svg .area-up { fill: rgba(245, 184, 61, .14); } svg .area-down { fill: rgba(255, 92, 108, .3); }
    svg .bal { fill: none; stroke: var(--accent); stroke-width: 2.5; stroke-linejoin: round; stroke-linecap: round; }
    svg .proj { fill: none; stroke: var(--faint); stroke-width: 2; stroke-dasharray: 6 5; }
    svg .dot { stroke: var(--panel); stroke-width: 2; }
    svg .dot.gold { fill: var(--accent); } svg .dot.red { fill: var(--danger); } svg .dot.grey { fill: var(--faint); }
    svg .dot.profit { fill: var(--text); }
    svg .open { fill: none; stroke: rgba(255, 255, 255, .16); stroke-dasharray: 4 4; }

    .pair { display: flex; flex-wrap: wrap; gap: 18px; }
    .pair > .panel { flex: 1 1 520px; min-width: 0; }
    .facts { display: flex; flex-direction: column; margin-top: 8px; }
    .fact { display: flex; justify-content: space-between; gap: 12px; padding: 10px 0; border-bottom: 1px solid var(--row-line); font-size: 13.5px; }
    .fact:last-child { border-bottom: 0; }
    .fact em { font-style: normal; color: var(--faint); }
    .fact b { font-size: 17px; white-space: nowrap; } .fact b.pos { color: var(--good); } .fact b.neg { color: var(--pink); }
    .label.second { display: block; margin-top: 20px; }
    .split-bar { display: flex; gap: 2px; height: 14px; border-radius: 7px; overflow: hidden; margin: 12px 0 10px; }
    .split-bar i { display: block; flex-basis: 0; min-width: 2px; }
    .split-row { display: flex; align-items: center; gap: 8px; font-size: 13px; padding: 3px 0; }
    .split-row i { width: 10px; height: 10px; border-radius: 2px; flex: none; }
    .split-row span { flex: 1; color: var(--muted); }
    .split-row em { font-style: normal; color: var(--faint); width: 44px; text-align: right; }
    .split-row b { width: 76px; text-align: right; }

    .earned .earn-table { display: flex; flex-direction: column; margin-top: 12px; overflow-x: auto; }
    .earn-row { display: grid; grid-template-columns: minmax(200px, 2fr) minmax(110px, 1.2fr) 90px 90px 110px minmax(150px, 1.4fr);
      gap: 12px; align-items: center; padding: 10px 0; border-bottom: 1px solid var(--row-line); font-size: 13.5px; min-width: 760px; }
    .earn-row.head { font-size: 11px; font-weight: 700; letter-spacing: .1em; text-transform: uppercase; color: var(--faint); padding-top: 0; }
    .earn-row .num { text-align: right; font-variant-numeric: tabular-nums; }
    .earn-row .comp { display: flex; align-items: center; gap: 8px; min-width: 0; }
    .earn-row .comp i { width: 10px; height: 10px; border-radius: 2px; flex: none; }
    .earn-row .comp b { white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .earn-row .outcome { color: var(--muted); }
    .earn-row .total { display: flex; flex-direction: column; align-items: flex-end; gap: 4px; }
    .earn-row .total b { font-size: 16px; }
    .earn-bar { width: 100%; height: 4px; border-radius: 2px; background: rgba(255, 255, 255, .06); overflow: hidden; }
    .earn-bar i { display: block; height: 100%; }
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
  protected override readonly hints = '✥ Figures and charts · LT / RT Sections · View Season · Y Months or seasons';
  private readonly dialog = inject(MatDialog);
  protected override readonly hasSecondary = true;
  protected override readonly hasThird = true;

  /** LT / RT: the headline figures, the balance, in and out, the key figures, what was earned, the sponsors. */
  protected override tabStep(step: number) {
    return sectionStep('.board-screen .scroll-all > :not(.fin-head)', step);
  }

  /** Y: the balance chart by months or by seasons. */
  protected override secondary() {
    this.period.set(this.period() === 'season' ? 'years' : 'season');
  }

  /** View: which season's books, from a popup list. */
  protected override async third() {
    const list = this.books();
    if (list.length < 2) return;
    const ref = openCareerDialog<ListPickDialog<number>, ListPickData<number>, number[] | undefined>(this.dialog, ListPickDialog, {
      title: 'Season', sub: 'Whose books to read', multi: false, anyLabel: 'This season',
      picked: this.year() !== null ? [this.year()!] : [], options: list.map(b => ({ key: b.year, label: b.figures.season + (b.current ? ' · now' : '') })),
    }, { width: 'min(640px, 92vw)', autoFocus: false });
    const r = await firstValue(ref.afterClosed());
    if (r !== undefined) this.year.set(r[0] ?? list[0].year);
    padFocus('.kpis [data-read]', { take: true });
  }
  protected readonly club = signal<ClubView | null>(null);
  protected readonly history = signal<SeasonFinance[]>([]);
  protected readonly sponsors = signal<SponsorsView | null>(null);
  protected readonly money = money;
  protected readonly day = day;
  protected readonly season = computed(() => this.state.info()?.season ?? '');

  /** Every season's books, the one under way first, and the one being read. */
  protected readonly books = signal<SeasonBooks[]>([]);
  protected readonly year = signal<number | null>(null);
  protected readonly picked = computed(() => this.books().find(b => b.year === this.year()) ?? this.books()[0] ?? null);
  /** Whether the season being read is the one under way, whose books are still open. */
  protected readonly open = computed(() => this.picked()?.current ?? true);
  protected readonly ordinal = ordinal;

  protected pick(value: string) {
    const year = Number(value);
    if (Number.isFinite(year)) this.year.set(year);
  }

  /** The figures of the season being read: its books, or the ledger as it stands. */
  protected figures(c: ClubView): SeasonFinance {
    const b = this.picked();
    if (b) return b.figures;
    const s = c.finances.season;
    return {
      season: this.season(), income: s.gate + s.tv + s.commercial + s.prize + s.transfersIn, gate: s.gate, tv: s.tv,
      commercial: s.commercial, prize: s.prize, transfersIn: s.transfersIn, costs: s.wages + s.running + s.transfersOut,
      wages: s.wages, running: s.running, transfersOut: s.transfersOut, profit: s.profit, balance: c.finances.balance,
    };
  }

  /** Which stretch the balance chart covers: months (week by week, the last seasons) or one point a season. */
  protected readonly period = signal<'season' | 'years'>('season');

  /** The balance week by week and where the season is heading (CareerGame.FinanceOutlook). */
  protected readonly outlook = signal<FinanceOutlook | null>(null);

  /** The colours each source and cost is drawn in, everywhere on the screen. */
  protected readonly KEYS = [
    { key: 'gate', title: 'Gate', colour: '#F5B83D' },
    { key: 'tv', title: 'TV and Europe', colour: '#5AA9FF' },
    { key: 'commercial', title: 'Sponsors', colour: '#8B7CFF' },
    { key: 'prize', title: 'Prize money', colour: '#3DD9C1' },
    { key: 'transfersIn', title: 'Player sales', colour: '#8A94A8' },
    { key: 'wages', title: 'Wages', colour: '#FFA27A' },
    { key: 'running', title: 'Running the club', colour: '#FF8C97' },
    { key: 'transfersOut', title: 'Signings', colour: '#FF5C6C' },
  ] as const;
  private readonly IN = ['gate', 'tv', 'commercial', 'prize', 'transfersIn'] as const;
  private readonly OUT = ['wages', 'running', 'transfersOut'] as const;
  private colourOf(k: string) { return this.KEYS.find(x => x.key === k)!.colour; }
  private titleOf(k: string) { return this.KEYS.find(x => x.key === k)!.title; }

  /** Money with its sign in front of the euro: −€364k, not €-364k. */
  protected eur(v: number) { return (v < 0 ? '−' : '') + money(Math.abs(v)); }
  private signed(v: number) { return (v > 0 ? '+' : v < 0 ? '−' : '') + money(Math.abs(v)); }

  /** Gridlines for a range of money: about five, on round numbers, zero always among them. */
  private ticks(lo: number, hi: number, y: (v: number) => number) {
    const raw = Math.max(1, (hi - lo) / 5);
    const mag = Math.pow(10, Math.floor(Math.log10(raw)));
    const step = [1, 2, 2.5, 5, 10].map(f => f * mag).find(f => f >= raw) ?? raw;
    const out: { y: number; label: string; zero: boolean }[] = [];
    for (let v = Math.ceil(lo / step) * step; v <= hi + 1e-6; v += step)
      out.push({ y: y(v), label: Math.abs(v) < 1e-6 ? '0' : this.eur(v), zero: Math.abs(v) < 1e-6 });
    return out;
  }
  private range(values: number[]) {
    const lo = Math.min(0, ...values), hi = Math.max(0, ...values);
    const pad = (hi - lo || 1) * 0.08;
    return { lo: lo < 0 ? lo - pad : 0, hi: hi + pad };
  }

  /** The four figures the screen leads with. */
  protected kpis(c: ClubView) {
    const o = this.outlook();
    const now = this.books().find(b => b.current);
    const start = now ? now.figures.balance - now.figures.profit : c.finances.balance;
    const moved = c.finances.balance - start;
    const f = this.figures(c);
    const operating = f.income - f.transfersIn;
    const ratio = operating > 0 ? Math.round((f.wages / operating) * 100) : null;
    const before = this.books()[this.books().indexOf(this.picked()!) + 1]?.figures;
    const beforeOp = before ? before.income - before.transfersIn : 0;
    const beforeRatio = before && beforeOp > 0 ? Math.round((before.wages / beforeOp) * 100) : null;
    const used = c.finances.wageBudget > 0 ? Math.round((c.finances.wageBill / c.finances.wageBudget) * 100) : 0;
    return [
      { key: 'Bank balance', value: this.eur(c.finances.balance), unit: '', colour: c.finances.balance < 0 ? 'var(--pink)' : 'var(--accent)', meter: null,
        sub: `${moved >= 0 ? '▲' : '▼'} ${money(Math.abs(moved))} since the season began`, tone: moved >= 0 ? 'up' : 'down' },
      { key: 'Projected at season end', value: o ? this.eur(o.projected) : '—', unit: '', colour: 'var(--text)', meter: null,
        sub: o ? `${o.projected >= o.balance ? '▲' : '▼'} ${money(Math.abs(o.projected - o.balance))} on the money coming in now · ${day(o.seasonEnds)}` : '',
        tone: o && o.projected < o.balance ? 'down' : 'up' },
      { key: 'Wages to income', value: ratio === null ? '—' : `${ratio}%`, unit: '', meter: null,
        colour: ratio === null ? 'var(--text)' : ratio <= 70 ? 'var(--good)' : ratio <= 100 ? 'var(--accent)' : 'var(--pink)',
        sub: `${f.season} · healthy at 70% or less${beforeRatio !== null ? ` · ${beforeRatio}% the season before` : ''}`, tone: '' },
      { key: 'Wage bill', value: money(c.finances.wageBill), unit: '/ wk', colour: used > 95 ? 'var(--pink)' : 'var(--info)', meter: Math.min(100, used),
        sub: `${used}% of the ${money(c.finances.wageBudget)} budget · ${money(Math.max(0, c.finances.wageBudget - c.finances.wageBill))} room`, tone: '' },
    ];
  }

  /**
   * The balance chart. Months: every week the books have kept, the closing balance of the seasons
   * before them, today, and a dashed line to the season's end. Seasons: one point a season, today,
   * and where this one is heading.
   */
  protected readonly chart = computed(() => {
    const o = this.outlook();
    const club = this.club();
    if (!o || !club) return null;
    const t = (iso: string) => new Date(iso + 'T12:00:00').getTime();
    const today = this.state.info()?.date ?? o.weeks.at(-1)?.date ?? o.seasonEnds;
    let real: { at: number; v: number }[];
    const years = this.period() === 'years';
    if (years) {
      real = o.closes.map(x => ({ at: t(x.date), v: x.balance }));
    } else {
      const firstWeek = o.weeks.length ? t(o.weeks[0].date) : Infinity;
      // the last three seasons' closes before the weeks begin, then the weeks
      real = [...o.closes.filter(x => t(x.date) < firstWeek).slice(-3).map(x => ({ at: t(x.date), v: x.balance })),
              ...o.weeks.map(w => ({ at: t(w.date), v: w.balance }))];
    }
    real.push({ at: t(today), v: o.balance });
    real = real.filter((p, i, a) => i === a.length - 1 || p.at < a[i + 1].at);
    const proj = [{ at: t(today), v: o.balance }, ...(years ? o.projection.slice(-1) : o.projection).map(p => ({ at: t(p.date), v: p.balance }))];
    const all = [...real, ...proj];
    const x0 = Math.min(...all.map(p => p.at)), x1 = Math.max(...all.map(p => p.at), x0 + 1);
    const { lo, hi } = this.range(all.map(p => p.v));
    const X = (at: number) => +(60 + ((at - x0) / (x1 - x0)) * 920).toFixed(1);
    const Y = (v: number) => +(10 + ((hi - v) / (hi - lo)) * 210).toFixed(1);
    const pts = (ps: { at: number; v: number }[]) => ps.map(p => `${X(p.at)},${Y(p.v)}`).join(' ');
    const zero = Y(0);
    const line = pts(real);
    const area = `${X(real[0].at)},${zero} ${line} ${X(real.at(-1)!.at)},${zero}`;

    // the seasons along the bottom: a divider where each closed, its name in the middle
    const closes = o.closes.map(x => ({ at: t(x.date), season: x.season })).filter(x => x.at > x0 && x.at < x1);
    const seasons: { line: number | null; mid: number; label: string }[] = [];
    let from = x0;
    for (const cl of closes) {
      seasons.push({ line: X(cl.at), mid: (X(from) + X(cl.at)) / 2, label: cl.season });
      from = cl.at;
    }
    seasons.push({ line: null, mid: (X(from) + X(x1)) / 2, label: `${o.season}${proj.length > 1 ? ' · projected' : ''}` });
    // every other season shaded, so a season reads as one stretch
    const edges = [60, ...closes.map(cl => X(cl.at)), 980];
    const bands = edges.slice(0, -1).map((x, i) => ({ x, w: edges[i + 1] - x })).filter((_, i) => i % 2 === 1);

    const low = real.reduce((a, b) => (b.v < a.v ? b : a));
    const end = proj.at(-1)!;
    const marks = [
      ...(low.v < 0 ? [{ x: X(low.at), y: Y(low.v), tone: 'red', big: false, label: `${this.eur(low.v)} lowest`, lx: X(low.at), ly: Math.min(240, Y(low.v) + 20), anchor: 'mid' }] : []),
      { x: X(t(today)), y: Y(o.balance), tone: 'gold', big: true, label: `Now ${this.eur(o.balance)}`, lx: X(t(today)), ly: Math.max(14, Y(o.balance) - 12), anchor: 'mid' },
      ...(proj.length > 1 ? [{ x: X(end.at), y: Y(end.v), tone: 'grey', big: false, label: this.eur(end.v), lx: X(end.at) - 4, ly: Math.max(14, Y(end.v) - 12), anchor: 'end' }] : []),
    ];
    const first = real[0];
    const title = low.v < 0 && o.balance > 0
      ? `From ${this.eur(low.v)} to ${this.eur(o.balance)}`
      : `${this.eur(first.v)} to ${this.eur(o.balance)}${proj.length > 1 ? `, heading for ${this.eur(end.v)}` : ''}`;
    return {
      line, area, zero, bands, seasons, marks, title,
      proj: proj.length > 1 ? pts(proj) : null,
      ticks: this.ticks(lo, hi, Y),
      aria: `Bank balance over time, now ${this.eur(o.balance)}, projected ${this.eur(end.v)} at the end of the season${low.v < 0 ? `, lowest ${this.eur(low.v)}` : ''}`,
    };
  });

  /** Each season's takings stacked above the line and its spending below, with its profit; the last six. */
  protected readonly bars = computed(() => {
    const list = this.books().slice(0, 6).reverse();
    if (!list.length) return null;
    const ins = list.map(b => this.IN.reduce((n, k) => n + Math.max(0, b.figures[k]), 0));
    const outs = list.map(b => this.OUT.reduce((n, k) => n + Math.max(0, b.figures[k]), 0));
    const { lo, hi } = this.range([...ins, ...outs.map(v => -v), ...list.map(b => b.figures.profit)]);
    const Y = (v: number) => +(10 + ((hi - v) / (hi - lo)) * 210).toFixed(1);
    const slot = 530 / list.length, w = Math.min(70, slot * 0.45);
    const cols = list.map((b, i) => {
      const rects: { y: number; h: number; colour: string; title: string }[] = [];
      let up = 0, down = 0;
      for (const k of this.IN) {
        const v = Math.max(0, b.figures[k]);
        if (!v) continue;
        rects.push({ y: Y(up + v), h: Math.max(0.6, Y(up) - Y(up + v)), colour: this.colourOf(k), title: `${this.titleOf(k)} ${money(v)}` });
        up += v;
      }
      for (const k of this.OUT) {
        const v = Math.max(0, b.figures[k]);
        if (!v) continue;
        rects.push({ y: Y(down), h: Math.max(0.6, Y(down - v) - Y(down)), colour: this.colourOf(k), title: `${this.titleOf(k)} ${money(v)}` });
        down -= v;
      }
      return { x: 60 + i * slot + (slot - w) / 2 - 20, rects, open: b.current, label: b.current ? `${b.figures.season} so far` : b.figures.season,
               profit: b.figures.profit, profitY: Y(b.figures.profit), profitLabel: this.signed(b.figures.profit) };
    });
    return { cols, w, ticks: this.ticks(lo, hi, Y),
             aria: list.map(b => `${b.figures.season}: in ${money(b.figures.income)}, out ${money(b.figures.costs)}, profit ${this.eur(b.figures.profit)}`).join('; ') };
  });

  /** How the season being read got from its opening balance to its closing one, step by step. */
  protected readonly waterfall = computed(() => {
    const b = this.picked();
    if (!b) return null;
    const f = b.figures;
    const start = f.balance - f.profit;
    const steps: { label: string; v: number; abs?: boolean; key?: string }[] = [
      { label: 'Start', v: start, abs: true },
      { label: 'Gate', v: f.gate, key: 'gate' }, { label: 'TV, Europe', v: f.tv, key: 'tv' }, { label: 'Sponsors', v: f.commercial, key: 'commercial' },
      { label: 'Prizes', v: f.prize, key: 'prize' }, { label: 'Sales', v: f.transfersIn, key: 'transfersIn' },
      { label: 'Wages', v: -f.wages, key: 'wages' }, { label: 'Running', v: -f.running, key: 'running' }, { label: 'Signings', v: -f.transfersOut, key: 'transfersOut' },
      { label: b.current ? 'Now' : 'End', v: f.balance, abs: true },
    ];
    let run = 0;
    const spans = steps.map(st => {
      const [a, z] = st.abs ? [0, st.v] : [run, run + st.v];
      run = st.abs ? st.v : run + st.v;
      return { ...st, a, z };
    });
    const { lo, hi } = this.range(spans.flatMap(s => [s.a, s.z]));
    const Y = (v: number) => +(10 + ((hi - v) / (hi - lo)) * 220).toFixed(1);
    const bars = spans.map((st, i) => {
      const top = Y(Math.max(st.a, st.z)), h = Math.max(2, Y(Math.min(st.a, st.z)) - top);
      const colour = st.abs ? (st.v < 0 ? '#FF5C6C' : '#F5B83D') : this.colourOf(st.key!);
      const neg = st.abs ? st.v < 0 : st.v < 0;
      return { x: 54 + i * 54, y: top, h, colour, label: st.label,
               value: st.abs ? this.eur(st.v).replace('€', '') : this.signed(st.v).replace('€', ''),
               vy: neg && !st.abs ? top + h + 14 : top - 6, text: neg ? '#FF8C97' : st.abs ? '#F5B83D' : '#E8ECF4' };
    });
    return { bars, ticks: this.ticks(lo, hi, Y), season: f.season, open: b.current,
             title: `${this.eur(start)} at the start, ${this.eur(f.balance)} ${b.current ? 'now' : 'at the end'}`,
             aria: `${f.season}: start ${this.eur(start)}, ` + spans.slice(1, -1).filter(s => s.v).map(s => `${s.label} ${this.signed(s.v)}`).join(', ') + `, end ${this.eur(f.balance)}` };
  });

  /** The figures behind the figures, for the season being read. */
  protected facts(c: ClubView) {
    const f = this.figures(c);
    const b = this.picked();
    const o = this.outlook();
    const operating = f.income - f.transfersIn - f.wages - f.running;
    const homes = b?.earned.reduce((n, e) => n + e.homeMatches, 0) ?? 0;
    const tvShare = f.income > 0 ? Math.round((f.tv / f.income) * 100) : 0;
    const weeks = o && o.weeklyCosts > 0 ? Math.floor(Math.max(0, c.finances.balance) / o.weeklyCosts) : null;
    return [
      { key: 'Result without transfers', note: 'what the club earns by itself', value: this.signed(operating), tone: operating >= 0 ? 'up' : 'down' },
      { key: 'Transfer net', note: `sold ${money(f.transfersIn)}, bought ${money(f.transfersOut)}`, value: this.signed(f.transfersIn - f.transfersOut),
        tone: f.transfersIn >= f.transfersOut ? 'up' : 'down' },
      { key: 'Income from TV and Europe', note: tvShare >= 50 ? 'gone if the European nights stop' : '', value: `${tvShare}%`, tone: '' },
      { key: 'Gate per home match', note: `${c.finances.stadium.toLocaleString('en-GB')} seats`, value: homes ? money(Math.round(f.gate / homes)) : money(c.finances.gateMatch), tone: '' },
      { key: 'Wages a week', note: b?.current ? 'the bill now' : 'average over the season', value: money(b?.current ? c.finances.wageBill : Math.round(f.wages / 52)), tone: '' },
      { key: 'Weeks the bank covers', note: 'wages and running, with nothing coming in', value: weeks === null ? '—' : `${weeks}`, tone: weeks !== null && weeks < 10 ? 'down' : '' },
      { key: 'Squad value', note: `${c.squad} players`, value: money(c.finances.squadValue), tone: '' },
    ];
  }

  /** Where the money came from and where it went, as shares, for the season being read. */
  protected splits(c: ClubView) {
    const f = this.figures(c);
    const make = (keys: readonly string[]) => {
      const rows = keys.map(k => ({ key: this.titleOf(k), value: Math.max(0, (f as unknown as Record<string, number>)[k]), colour: this.colourOf(k) }))
        .filter(r => r.value > 0).sort((a, b) => b.value - a.value);
      const total = Math.max(1, rows.reduce((n, r) => n + r.value, 0));
      return rows.map(r => ({ ...r, share: r.value / total, pct: Math.round((r.value / total) * 100) }));
    };
    return [{ title: 'Where the money comes from', rows: make(this.IN) }, { title: 'Where it goes', rows: make(this.OUT) }]
      .filter(s => s.rows.length);
  }

  protected earnedTotal(b: SeasonBooks) { return b.earned.reduce((n, e) => n + e.total, 0); }
  protected earnedShare(b: SeasonBooks, e: SeasonBooks['earned'][number]) {
    const top = Math.max(1, ...b.earned.map(x => x.total));
    return Math.round((e.total / top) * 100);
  }
  protected kindColour(kind: string) { return kind === 'league' ? '#F5B83D' : kind === 'cup' ? '#3DD9C1' : '#5AA9FF'; }

  protected async load() {
    const [club, history, sponsors, books, outlook] = await Promise.all([
      this.api.club(), this.api.clubFinances(), this.api.sponsors(), this.api.clubFinanceSeasons(), this.api.financeOutlook().catch(() => null),
    ]);
    this.outlook.set(outlook);
    this.club.set(club);
    this.history.set(history);
    this.books.set(books);
    this.sponsors.set(sponsors);
    padFocus('.kpis [data-read]');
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
