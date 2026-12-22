import { Component, computed, inject, signal } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { Router } from '@angular/router';
import { day, money } from '../core/format';
import { ClubView, FinanceMonth, FinanceOutlook, MoneyRuleView, OwedView, SeasonBooks, SponsorDeal, SponsorOffer, SponsorsView } from '../core/models';
import { BetweenJobs } from '../shared/between-jobs';
import { CareerPage } from '../shared/career-page';
import { confirm, firstValue, openCareerDialog } from '../shared/dialogs';
import { MoneyRuleDialog, MoneyRuleResult } from '../shared/money-rule-dialog';
import { OwedDialog } from '../shared/owed-dialog';
import { listKey, padFocus } from '../shared/pad-list';
import { TabBar } from '../shared/tab-bar';

const IN = [
  { key: 'gate', name: 'Gate', colour: '#5aa9ff' },
  { key: 'tv', name: 'TV', colour: '#8b7bff' },
  { key: 'commercial', name: 'Sponsors', colour: '#3dd9c1' },
  { key: 'prize', name: 'Prize money', colour: '#f5b83d' },
  { key: 'sales', name: 'Player sales', colour: '#9fb1c9' },
] as const;
const OUT = [
  { key: 'wages', name: 'Wages', colour: '#ff8c97' },
  { key: 'running', name: 'Running the club', colour: '#ffb47a' },
  { key: 'signings', name: 'Signings', colour: '#c98cff' },
] as const;
type Part = { name: string; colour: string; value: number };

/** −€0.2m, +€1.1m */
function signed(v: number) {
  return (v < 0 ? '−' : '+') + money(Math.abs(v));
}

/**
 * The money, to read: four tabs on LT / RT and nothing to change but a sponsor to sign. Overview
 * is the four numbers that matter, the season so far, the balance and what each competition has
 * earned; In and out the season month by month; Seasons the club's years side by side; Sponsors
 * who pays to be here (docs/economy.md, docs/sponsorship.md).
 */
@Component({
  selector: 'fl-club-finances',
  imports: [BetweenJobs, TabBar],
  template: `
    <div class="screen no-tabs fin-screen">
      @if (state.info()?.managing === false) {
        <fl-between-jobs what="A club's books" />
      } @else if (club(); as c) {
        @let f = c.finances;
        <div class="tabsrow">
          <fl-tab-bar [tabs]="tabs" [selected]="tab()" (pick)="selectTab($event)" />
          <span class="season">Season {{ seasonLabel() }} · as it stands</span>
        </div>

        @switch (tab()) {
          @case (0) {
            <!-- the four numbers that matter -->
            <div class="f4">
              <div class="kp"><span class="k">Balance</span><b [class.neg]="f.balance < 0">{{ money(f.balance) }}</b>
                @if (outlook(); as o) { <span class="sub" [class.up]="soFar() >= 0" [class.dn]="soFar() < 0">{{ signed(soFar()) }} this season · {{ money(o.projected) }} by the end</span> }</div>
              <div class="kp"><span class="k">Transfer budget</span><b class="gold">{{ money(f.transferBudget) }}</b>
                <span class="sub">{{ money(f.season.transfersIn) }} in from sales, {{ money(f.season.transfersOut) }} spent</span></div>
              <div class="kp"><span class="k">Wages</span><b>{{ money(f.wageBill) }} <small>a week</small></b>
                <div class="mt"><i [style.width.%]="wageShare()" [style.background]="wageShare() > 95 ? 'var(--danger)' : wageShare() > 85 ? 'var(--accent)' : 'var(--good)'"></i></div>
                <span class="sub">{{ wageShare() }}% of the {{ money(f.wageBudget) }} budget@if (f.reserveWages) { · {{ money(f.reserveWages) }} of it {{ state.info()?.reserve ?? 'the B team' }} }</span></div>
              <div class="kp"><span class="k">Season profit</span>
                <b [class.pos]="expectedProfit() >= 0" [class.neg]="expectedProfit() < 0">{{ signed(expectedProfit()) }}</b>
                <span class="sub">expected by the end · {{ signed(f.season.profit) }} so far</span></div>
            </div>

            <div class="g3">
              <!-- the season so far, as two bars -->
              <section class="pn">
                <div class="hdr"><span class="k">This season so far</span></div>
                <div class="io"><small>Coming in</small><b class="pos">{{ money(inParts().total) }}</b></div>
                <div class="stack">@for (p of inParts().parts; track p.name) { <i [style.flex-grow]="p.value" [style.background]="p.colour"></i> }</div>
                <div class="lg">@for (p of inParts().parts; track p.name) { <span><i [style.background]="p.colour"></i>{{ p.name }}<b>{{ money(p.value) }}</b></span> }</div>
                <div class="io gapped"><small>Going out</small><b class="neg">{{ money(outParts().total) }}</b></div>
                <div class="stack">@for (p of outParts().parts; track p.name) { <i [style.flex-grow]="p.value" [style.background]="p.colour"></i> }</div>
                <div class="lg">@for (p of outParts().parts; track p.name) { <span><i [style.background]="p.colour"></i>{{ p.name }}<b>{{ money(p.value) }}</b></span> }</div>
                <div class="sofar"><span class="k">Profit so far</span><b [class.pos]="f.season.profit >= 0" [class.neg]="f.season.profit < 0">{{ signed(f.season.profit) }}</b></div>
              </section>

              <!-- the bank balance, with where it is heading -->
              <section class="pn">
                <div class="hdr"><span class="k">Bank balance</span><span class="spacer"></span>
                  <span class="lgd"><span><i class="line"></i>So far</span><span><i class="line dash"></i>If nothing changes</span></span></div>
                @if (outlook(); as o) { <h4>{{ money(f.balance) }} now, {{ money(o.projected) }} by {{ monthName(o.seasonEnds) }}</h4> }
                @if (balanceChart(); as ch) {
                  <svg [attr.viewBox]="'0 0 ' + ch.w + ' ' + ch.h" class="chart">
                    <defs><linearGradient id="fin-bal" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#f5b83d" stop-opacity=".35" /><stop offset="1" stop-color="#f5b83d" stop-opacity="0" /></linearGradient></defs>
                    @for (t of ch.ticks; track t.y) {
                      <line [attr.x1]="ch.l" [attr.x2]="ch.w - 14" [attr.y1]="t.y" [attr.y2]="t.y" [class.zero]="t.zero" class="gl" />
                      <text [attr.x]="ch.l - 8" [attr.y]="t.y + 4" class="tk end">{{ t.label }}</text>
                    }
                    <path [attr.d]="ch.area" fill="url(#fin-bal)" />
                    <polyline [attr.points]="ch.line" class="bal" />
                    <polyline [attr.points]="ch.proj" class="proj" />
                    <line [attr.x1]="ch.now.x" [attr.x2]="ch.now.x" [attr.y1]="ch.t" [attr.y2]="ch.h - ch.b" class="today" />
                    <circle [attr.cx]="ch.now.x" [attr.cy]="ch.now.y" r="7" class="dot" />
                    <rect [attr.x]="ch.now.x - 56" [attr.y]="ch.now.y - 44" width="112" height="26" rx="8" class="badge" />
                    <text [attr.x]="ch.now.x" [attr.y]="ch.now.y - 26" class="badge-t">{{ money(f.balance) }} today</text>
                    <circle [attr.cx]="ch.end.x" [attr.cy]="ch.end.y" r="5" class="dot end" />
                    <text [attr.x]="ch.end.x - 8" [attr.y]="ch.end.y - 14" class="tk end gold">{{ money(ch.end.v) }}</text>
                    @for (m of ch.months; track m.x) { <text [attr.x]="m.x" [attr.y]="ch.h - 10" class="tk mid" [class.gold]="m.now">{{ m.label }}</text> }
                  </svg>
                }
              </section>

              <!-- what each competition has earned -->
              <section class="pn">
                <div class="hdr"><span class="k">Earned in competitions</span><span class="spacer"></span><b class="big">{{ money(earnedTotal()) }}</b></div>
                @for (e of current()?.earned ?? []; track e.name) {
                  <div class="er"><i [style.background]="kindColour(e.kind)"></i>
                    <div><b>{{ e.name }}</b><small>{{ e.result ?? 'still playing' }} · {{ e.homeMatches }} home {{ e.homeMatches === 1 ? 'game' : 'games' }}{{ e.kind === 'league' && !e.prize ? ' · prize at the end' : '' }}</small></div>
                    <em>{{ money(e.total) }}</em></div>
                } @empty { <p class="quiet">Nothing earned in a competition yet. The league pays for where you finish, the cups for every round you win.</p> }
                <p class="note">The gate at each competition's home games, plus the prize money it paid. Europe's money is counted with TV, as UEFA pays it.</p>
              </section>
            </div>

            <div class="club-line">
              <span>Ground <b>{{ f.stadium.toLocaleString('en-GB') }}</b></span>
              <span>Ticket <b>{{ money(f.ticket) }}</b></span>
              <span>A home gate <b>{{ money(f.gateMatch) }}</b></span>
              <span>Squad value <b>{{ money(f.squadValue) }}</b> · {{ c.squad }} players</span>
              <span>A season is reckoned to bring in <b>{{ money(f.income.total) }}</b></span>
            </div>

            <div class="rules" data-pad-list>
            <!-- where money beyond the season's plan and sale fees go (docs/economy.md); A changes it -->
            @if (rule(); as r) {
              <button type="button" class="rule" data-pad-row (keydown)="listKey($event)" (click)="changeRule(r)">
                <span class="k">Money beyond the plan</span>
                <span>Transfers <b>{{ r.toTransfers }}%</b></span>
                <span>Wages <b>{{ r.toWages }}%</b></span>
                <span>Kept <b>{{ 100 - r.toTransfers - r.toWages }}%</b></span>
                <span>Of a sale fee <b>{{ r.salePc }}%</b></span>
                <span class="spacer"></span>
                <span>{{ money(r.beyondPlan) }} beyond the plan this season, {{ money(r.shared) }} shared out</span>
                <kbd>A</kbd>
              </button>
            }
            <!-- fees paid over seasons, add-ons and shares of the next sale (docs/transfer-deals-plan.md); A lists them -->
            @if (owed(); as o) {
              <button type="button" class="rule" data-pad-row (keydown)="listKey($event)" (click)="openOwed(o)">
                <span class="k">Owed on transfers</span>
                <span>You owe <b>{{ money(o.owe) }}</b></span>
                <span>You may owe <b>{{ money(o.mayOwe) }}</b></span>
                <span>Owed to you <b>{{ money(o.owed) }}</b></span>
                <span class="spacer"></span>
                <span>{{ o.nextDue ? signed(o.nextSeason) + ' to the transfer budget on ' + day(o.nextDue) : 'nothing due' }}</span>
                <kbd>A</kbd>
              </button>
            }
            </div>
          }

          @case (1) {
            <div class="two">
              <section class="pn">
                <div class="hdr"><span class="k">Month by month</span><h4>Money in above the line, money out below</h4></div>
                @if (monthChart(); as ch) {
                  <svg [attr.viewBox]="'0 0 ' + ch.w + ' ' + ch.h" class="chart">
                    <defs><pattern id="fin-hatch" width="6" height="6" patternUnits="userSpaceOnUse" patternTransform="rotate(45)">
                      <line x1="0" y1="0" x2="0" y2="6" stroke="rgba(255,255,255,.06)" stroke-width="2" /></pattern></defs>
                    @if (ch.future) { <rect [attr.x]="ch.future.x" [attr.y]="ch.t - 8" [attr.width]="ch.future.w" [attr.height]="ch.h - ch.t - ch.b + 16" rx="10" fill="url(#fin-hatch)" />
                      <text [attr.x]="ch.future.x + 10" [attr.y]="ch.t + 6" class="tk caps">As the club reckons it</text> }
                    @for (t of ch.ticks; track t.y) {
                      <line [attr.x1]="ch.l" [attr.x2]="ch.w - 16" [attr.y1]="t.y" [attr.y2]="t.y" [class.zero]="t.zero" class="gl" />
                      <text [attr.x]="ch.l - 10" [attr.y]="t.y + 4" class="tk end">{{ t.label }}</text>
                    }
                    @for (col of ch.cols; track col.label) {
                      @if (col.on) { <rect [attr.x]="col.cx - ch.cw / 2 + 3" [attr.y]="ch.t - 8" [attr.width]="ch.cw - 6" [attr.height]="ch.h - ch.t - ch.b + 16" rx="10" class="cur" /> }
                      @if (col.played) {
                        @for (s of col.ins; track $index) { <rect [attr.x]="col.x" [attr.y]="s.y" [attr.width]="ch.bw" [attr.height]="s.h" [attr.fill]="s.colour" class="seg" /> }
                        @for (s of col.outs; track $index) { <rect [attr.x]="col.x" [attr.y]="s.y" [attr.width]="ch.bw" [attr.height]="s.h" [attr.fill]="s.colour" class="seg" /> }
                      } @else {
                        <rect [attr.x]="col.x + 1" [attr.y]="col.inY" [attr.width]="ch.bw - 2" [attr.height]="col.inH" rx="6" class="fut in" />
                        <rect [attr.x]="col.x + 1" [attr.y]="ch.zero" [attr.width]="ch.bw - 2" [attr.height]="col.outH" rx="6" class="fut out" />
                      }
                      <text [attr.x]="col.cx" [attr.y]="ch.h - ch.b + 22" class="tk mid month" [class.gold]="col.on" [class.dim]="!col.played">{{ col.label }}</text>
                      <text [attr.x]="col.cx" [attr.y]="ch.h - ch.b + 40" class="tk mid net" [class.pos]="col.net >= 0" [class.neg]="col.net < 0" [class.dim]="!col.played">{{ signed(col.net) }}</text>
                    }
                    <polyline [attr.points]="ch.netPlayed" class="netline" />
                    <polyline [attr.points]="ch.netFuture" class="netline dash" />
                    @for (col of ch.cols; track col.label) { <circle [attr.cx]="col.cx" [attr.cy]="col.netY" [attr.r]="col.played ? 5 : 3.5" class="netdot" [class.dim]="!col.played" /> }
                  </svg>
                }
                <div class="lgd">
                  @for (p of IN; track p.key) { <span><i [style.background]="p.colour"></i>{{ p.name }}</span> }
                  @for (p of OUT; track p.key) { <span><i [style.background]="p.colour"></i>{{ p.name }}</span> }
                  <span><i class="line white"></i>The month's profit</span>
                </div>
                @if (thisMonth(); as m) {
                  <p class="month-line"><b>{{ monthName(m.month + '-01') }} so far</b> · in {{ money(m.in) }}@if (m.bySource) { ({{ monthWords(m) }})} · out {{ money(m.out) }} ·
                    <b [class.pos]="m.in - m.out >= 0" [class.neg]="m.in - m.out < 0">{{ signed(m.in - m.out) }}</b></p>
                }
              </section>

              <div class="col">
                @for (d of donuts(); track d.word) {
                  <section class="pn">
                    <span class="k">{{ d.title }} · {{ money(d.total) }} so far</span>
                    <div class="pair">
                      <svg viewBox="0 0 200 200" class="donut">
                        <circle cx="100" cy="100" r="78" class="track" />
                        @for (a of d.arcs; track $index) { <path [attr.d]="a.d" [attr.stroke]="a.colour" class="arc" /> }
                        <text x="100" y="106" class="donut-t">{{ money(d.total) }}</text>
                        <text x="100" y="126" class="donut-s">{{ d.word }}</text>
                      </svg>
                      <div class="rows">
                        @for (p of d.parts; track p.name) {
                          <div class="rw"><i [style.background]="p.colour"></i><span>{{ p.name }}</span>
                            <div class="sh"><u [style.width.%]="p.pct" [style.background]="p.colour"></u></div><em>{{ p.pct }}%</em><b>{{ money(p.value) }}</b></div>
                        }
                      </div>
                    </div>
                  </section>
                }
              </div>
            </div>
          }

          @case (2) {
            <div class="two seasons">
              <section class="pn">
                <div class="hdr"><span class="k">{{ seasonChart()?.cols?.length ?? 0 }} seasons</span><h4>Income against spending, and the balance each season ended on</h4>
                  <span class="spacer"></span><span class="lgd"><span><i style="background:#3dd9c1"></i>Income</span><span><i style="background:#ff8c97"></i>Spending</span></span></div>
                @if (seasonChart(); as ch) {
                  <svg [attr.viewBox]="'0 0 ' + ch.w + ' ' + ch.h" class="chart">
                    <defs>
                      <linearGradient id="fin-gin" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#3dd9c1" /><stop offset="1" stop-color="#3dd9c1" stop-opacity=".35" /></linearGradient>
                      <linearGradient id="fin-gout" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#ff8c97" /><stop offset="1" stop-color="#ff8c97" stop-opacity=".35" /></linearGradient>
                      <linearGradient id="fin-gbal" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#f5b83d" stop-opacity=".28" /><stop offset="1" stop-color="#f5b83d" stop-opacity="0" /></linearGradient>
                    </defs>
                    @for (t of ch.ticks; track t.y) {
                      <line [attr.x1]="ch.l" [attr.x2]="ch.w - 20" [attr.y1]="t.y" [attr.y2]="t.y" [class.zero]="t.zero" class="gl" />
                      <text [attr.x]="ch.l - 10" [attr.y]="t.y + 4" class="tk end">{{ t.label }}</text>
                    }
                    <text [attr.x]="ch.l" [attr.y]="ch.kt - 14" class="tk caps gold">Bank balance at the end</text>
                    @for (col of ch.cols; track col.label) {
                      @if (col.now) { <rect [attr.x]="col.cx - ch.gw / 2 + 6" [attr.y]="ch.t - 22" [attr.width]="ch.gw - 12" [attr.height]="ch.kb - ch.t + 30" rx="12" class="nowbox" /> }
                      <path [attr.d]="col.inPath" fill="url(#fin-gin)" />
                      <path [attr.d]="col.outPath" fill="url(#fin-gout)" />
                      <text [attr.x]="col.inX" [attr.y]="col.inY - 8" class="tk mid val">{{ money(col.income) }}</text>
                      <text [attr.x]="col.outX" [attr.y]="col.outY - 8" class="tk mid val">{{ money(col.costs) }}</text>
                      <text [attr.x]="col.cx" [attr.y]="ch.bb + 24" class="tk mid year" [class.gold]="col.now">{{ col.label }}{{ col.now ? ' · so far' : '' }}</text>
                      <rect [attr.x]="col.cx - 36" [attr.y]="ch.bb + 34" width="72" height="22" rx="11" [class]="col.profit >= 0 ? 'pill-up' : 'pill-dn'" />
                      <text [attr.x]="col.cx" [attr.y]="ch.bb + 49" class="tk mid pill-t" [class.pos]="col.profit >= 0" [class.neg]="col.profit < 0">{{ signed(col.profit) }}</text>
                    }
                    <path [attr.d]="ch.balArea" fill="url(#fin-gbal)" />
                    <polyline [attr.points]="ch.balLine" class="bal thin" />
                    @for (col of ch.cols; track col.label) {
                      <circle [attr.cx]="col.cx" [attr.cy]="col.balY" r="5.5" class="dot" />
                      <text [attr.x]="col.cx + 12" [attr.y]="col.balY - 8" class="tk gold strong">{{ money(col.balance) }}</text>
                    }
                  </svg>
                } @else { <p class="quiet">The first season is still being played: its books are on Overview.</p> }
              </section>

              <div class="col">
                <section class="pn">
                  <span class="k">Season by season</span>
                  <table class="ss" data-pad-list>
                    <thead><tr><th>Season</th><th>League</th><th>In</th><th>Out</th><th>Profit</th><th>Balance</th></tr></thead>
                    <tbody>
                      @for (b of booksNewest(); track b.year) {
                        <tr tabindex="0" data-pad-row [class.now]="b.current" [class.on]="b === picked()"
                            (focus)="pickedYear.set(b.year)" (click)="pickedYear.set(b.year)" (keydown)="listKey($event)">
                          <td>{{ b.figures.season }}</td>
                          <td>{{ b.league ? ordinalOf(b.league.position) : (b.current ? 'playing' : '—') }}</td>
                          <td>{{ money(b.figures.income) }}</td><td>{{ money(b.figures.costs) }}</td>
                          <td [class.pos]="b.figures.profit >= 0" [class.neg]="b.figures.profit < 0">{{ signed(b.figures.profit) }}</td>
                          <td [class.neg]="b.figures.balance < 0">{{ money(b.figures.balance) }}</td>
                        </tr>
                      }
                    </tbody>
                  </table>
                </section>
                @if (picked(); as b) {
                  <section class="pn">
                    <div class="hdr"><span class="k">{{ b.figures.season }} in competitions</span><span class="spacer"></span><b class="big">{{ money(earnedOf(b)) }}</b></div>
                    @for (e of b.earned; track e.name) {
                      <div class="er"><i [style.background]="kindColour(e.kind)"></i>
                        <div><b>{{ e.name }}</b><small>{{ e.result ?? (b.current ? 'still playing' : '—') }} · gate {{ money(e.gate) }} · prize {{ money(e.prize) }}</small></div>
                        <em>{{ money(e.total) }}</em></div>
                    } @empty { <p class="quiet">Nothing earned in a competition that season.</p> }
                  </section>
                }
              </div>
            </div>
          }

          @case (3) {
            @if (sponsors(); as sp) {
              <div class="f4 three">
                <div class="kp"><span class="k">From sponsors a season</span><b>{{ money(sp.total) }}</b>
                  <span class="sub">{{ sp.signed !== sp.total ? (sp.total < sp.signed ? 'cut from ' : 'up from ') + money(sp.signed) + ' by the terms' : 'up to ' + money(mostFromSponsors()) + ' with every bonus' }}</span></div>
                <div class="kp"><span class="k">Share of income</span><b>{{ sponsorShare() }}%</b><span class="sub">of the {{ money(f.income.total) }} a season is reckoned to bring</span></div>
                <div class="kp"><span class="k">Next to run out</span><b>{{ nextOut()?.slotName ?? '—' }}@if (nextOut(); as n) { <small>· {{ n.sponsor }}</small> }</b>
                  <span class="sub">{{ nextOut() ? 'to ' + nextOut()!.until : 'nobody has their name on the club' }}</span></div>
              </div>
              <section class="pn grow">
                @if (sp.offers.length) {
                  <span class="k hot">A deal has run out · pick one, or the board takes the one it likes best when the offers close</span>
                  <div class="list" data-pad-list>
                    @for (o of sp.offers; track o.id) {
                      <button type="button" class="deal offer" data-pad-row (keydown)="listKey($event)" (click)="take(o)">
                        <span class="slot">{{ o.slotName }}<small>offer</small></span>
                        <div><b>{{ o.sponsor }}</b><small>{{ o.trade }} · {{ o.kindName }} · {{ o.years }} {{ o.years === 1 ? 'season' : 'seasons' }} · closes {{ day(o.closes) }}</small>
                          <p class="pitch">{{ o.pitch }}</p>
                          <div class="cl"><span>{{ o.clause }}</span><span>{{ o.review }}</span><span>{{ o.exitPc ? 'Leaving early costs ' + o.exitPc + '% of what is left' : 'Free to leave' }}</span></div></div>
                        <div class="v"><b>{{ money(o.annual) }}</b><small>a season</small>@if (o.bonusPc) { <small>up to {{ money(o.mostPerYear) }}</small> }</div>
                        <span class="sign"><kbd>A</kbd>Sign</span>
                      </button>
                    }
                  </div>
                }
                <span class="k">Who pays to be here</span>
                <div class="list" [attr.data-pad-list]="sp.offers.length ? null : ''">
                  @for (d of sp.deals; track d.slot) {
                    <div class="deal" tabindex="0" [attr.data-pad-row]="sp.offers.length ? null : ''" (keydown)="listKey($event)"
                         (keydown.enter)="endDeal(d)" (click)="endDeal(d)">
                      <span class="slot">{{ d.slotName }}</span>
                      <div><b>{{ d.sponsor }}</b><small>{{ d.trade }} · {{ d.kindName }} · signed {{ day(d.signed) }}</small>
                        <div class="cl"><span>{{ d.clause }}</span><span>{{ d.review }}</span></div></div>
                      <div class="bonus-col">
                        @if (d.bonusPc) {
                          <small>Bonus on results</small>
                          <div class="bonus"><i [style.width.%]="bonusShare(d)"></i></div>
                          <small>+{{ d.bonusPc }}%, up to {{ money(d.mostPerYear) }} a season</small>
                        } @else { <small>No bonus: the same whatever happens</small> }
                      </div>
                      <div class="v"><b [class.neg]="d.payable < d.annual" [class.pos]="d.payable > d.annual">{{ money(d.payable) }}</b>
                        <small>a year · to {{ d.until }}</small>@if (d.payable !== d.annual) { <small>signed at {{ money(d.annual) }}</small> }
                        <small>{{ d.exitPc ? 'leaving costs ' + d.exitPc + '% of what is left' : 'free to leave' }}</small></div>
                    </div>
                  } @empty { <p class="quiet">Nobody has their name on the club yet.</p> }
                </div>
                <p class="note">What a deal pays depends on the division you are in, and its bonus on how the season goes. A clause can cut or lift it when
                  you go down or up. Commercial money comes in monthly. A on a deal to see what ending it would cost; a sponsor can walk away too,
                  paying the same fee, if the club falls far enough that the deal costs it more to keep than to leave.</p>
              </section>
            }
          }
        }
      }
    </div>
  `,
  styles: `
    .fin-screen { min-height: 0; height: 100%; display: flex; flex-direction: column; gap: 14px; }
    .spacer { flex: 1; }
    .k { font: 600 10.5px var(--body-font); letter-spacing: .14em; text-transform: uppercase; color: var(--faint); }
    .k.hot { color: var(--accent); }
    .quiet { color: var(--faint); font-size: 13px; font-style: italic; margin: 4px 0; }
    .note { margin: auto 0 0; font-size: 12px; color: var(--faint); line-height: 1.45; }
    .pos { color: var(--good) !important; } .neg { color: var(--danger) !important; } .gold { color: var(--accent); }
    kbd { min-width: 20px; height: 20px; border-radius: 50%; display: inline-grid; place-items: center; font: 800 10px var(--heading);
      background: #3ddc84; color: #06210f; }

    .tabsrow { display: flex; align-items: center; gap: 12px; }
    .tabsrow .season { margin-left: auto; font-size: 13px; color: var(--faint); }

    .f4 { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 12px; flex: none; }
    .f4.three { grid-template-columns: repeat(3, minmax(0, 1fr)); }
    .kp { padding: 12px 16px; border-radius: 14px; background: var(--panel); border: 1px solid var(--line); display: flex; flex-direction: column; gap: 4px; min-width: 0; }
    .kp b { font: 800 28px/1.1 var(--heading); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .kp b small { font: 600 13px var(--body-font); color: var(--faint); }
    .kp .sub { font-size: 12.5px; color: var(--faint); }
    .kp .sub.up { color: var(--good); } .kp .sub.dn { color: var(--danger); }
    .mt { height: 5px; border-radius: 3px; background: rgba(255, 255, 255, .08); overflow: hidden; }
    .mt i { display: block; height: 100%; border-radius: 3px; }

    .pn { background: var(--panel); border: 1px solid var(--line); border-radius: 18px; padding: 14px 18px; display: flex; flex-direction: column;
      gap: 10px; min-height: 0; min-width: 0; overflow: hidden; }
    .pn.grow { flex: 1; overflow: auto; }
    .pn h4 { margin: 0; font: 800 18px var(--heading); }
    .hdr { display: flex; align-items: baseline; gap: 10px; }
    .big { font: 800 18px var(--heading); }
    .g3 { display: grid; grid-template-columns: minmax(0, 1.1fr) minmax(0, 1.1fr) minmax(0, .9fr); gap: 14px; flex: 1; min-height: 0; }
    .two { display: grid; grid-template-columns: minmax(0, 1.6fr) minmax(0, 1fr); gap: 14px; flex: 1; min-height: 0; }
    .two.seasons { grid-template-columns: minmax(0, 1.5fr) minmax(0, 1fr); }
    .col { display: flex; flex-direction: column; gap: 14px; min-height: 0; }

    .io { display: flex; align-items: baseline; justify-content: space-between; }
    .io.gapped { margin-top: 6px; }
    .io small { color: var(--faint); font-size: 11.5px; letter-spacing: .1em; text-transform: uppercase; }
    .io b { font: 800 20px var(--heading); }
    .stack { display: flex; height: 20px; border-radius: 7px; overflow: hidden; gap: 2px; background: rgba(255, 255, 255, .04); }
    .stack i { display: block; flex-basis: 0; }
    .lg { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 4px 16px; font-size: 13px; }
    .lg span { display: flex; align-items: center; gap: 7px; color: var(--muted); }
    .lg span i { width: 9px; height: 9px; border-radius: 2px; flex: none; }
    .lg span b { margin-left: auto; font: 700 14px var(--heading); color: var(--text); }
    .sofar { align-self: stretch; display: flex; justify-content: space-between; align-items: baseline; padding-top: 10px; border-top: 1px solid var(--line); margin-top: auto; }
    .sofar b { font: 800 24px var(--heading); }

    .er { display: grid; grid-template-columns: 10px minmax(0, 1fr) auto; gap: 10px; align-items: center; padding: 8px 0; border-bottom: 1px solid var(--line); }
    .er i { width: 10px; height: 10px; border-radius: 3px; }
    .er b { display: block; font: 700 15px var(--heading); }
    .er small { color: var(--faint); font-size: 12px; }
    .er em { font: 800 16px var(--heading); font-style: normal; }
    .club-line { display: flex; gap: 22px; flex-wrap: wrap; font-size: 12.5px; color: var(--faint); flex: none; }
    .club-line b { color: var(--muted); font: 700 13px var(--heading); }
    .rules { display: flex; flex-direction: column; gap: 8px; flex: none; }
    .rule { display: flex; align-items: center; gap: 18px; flex: none; padding: 9px 16px; border-radius: 14px; background: var(--panel);
      border: 1px solid var(--line); color: var(--faint); font: 400 12.5px var(--body-font); cursor: pointer; text-align: left; }
    .rule .k { font: 600 10.5px var(--body-font); letter-spacing: .14em; text-transform: uppercase; color: var(--muted); }
    .rule b { color: var(--accent); font: 700 13px var(--heading); }
    .rule .spacer { flex: 1; }
    .rule kbd { font: 800 11px var(--body-font); width: 20px; height: 20px; border-radius: 50%; display: inline-grid; place-items: center;
      background: var(--fill); color: var(--muted); }

    .lgd { display: flex; gap: 14px; flex-wrap: wrap; font-size: 12px; color: var(--muted); }
    .lgd span { display: inline-flex; align-items: center; gap: 6px; }
    .lgd i { width: 10px; height: 10px; border-radius: 3px; display: inline-block; }
    .lgd i.line { width: 16px; height: 3px; background: #f5b83d; }
    .lgd i.line.dash { background: repeating-linear-gradient(90deg, rgba(245, 184, 61, .6) 0 4px, transparent 4px 7px); }
    .lgd i.line.white { background: #fff; }
    .month-line { margin: 0; font-size: 13px; color: var(--muted); }
    .month-line b { color: var(--text); }

    .chart { width: 100%; flex: 1; min-height: 0; display: block; overflow: visible; }
    .gl { stroke: rgba(255, 255, 255, .06); }
    .gl.zero { stroke: rgba(255, 255, 255, .3); stroke-width: 1.5; }
    .tk { font: 11.5px var(--body-font); fill: rgba(255, 255, 255, .45); }
    .tk.end { text-anchor: end; } .tk.mid { text-anchor: middle; }
    .tk.caps { font-size: 11px; letter-spacing: .12em; text-transform: uppercase; fill: rgba(255, 255, 255, .35); }
    .tk.gold { fill: #f5b83d; } .tk.strong { font: 800 14px var(--heading); }
    .tk.month { font: 700 15px var(--heading); fill: rgba(255, 255, 255, .75); }
    .tk.dim { opacity: .5; }
    .tk.net { font-weight: 600; } .tk.net.pos { fill: #3dd9c1; } .tk.net.neg { fill: #ff8c97; }
    .tk.val { font: 700 14px var(--heading); fill: rgba(255, 255, 255, .85); }
    .tk.year { font: 800 17px var(--heading); fill: #fff; } .tk.year.gold { fill: #f5b83d; }
    .tk.pill-t { font-weight: 700; font-size: 12px; } .tk.pill-t.pos { fill: #3dd9c1; } .tk.pill-t.neg { fill: #ff8c97; }
    .pill-up { fill: rgba(61, 217, 193, .15); } .pill-dn { fill: rgba(255, 92, 108, .15); }
    .bal { fill: none; stroke: #f5b83d; stroke-width: 3.5; stroke-linejoin: round; stroke-linecap: round; }
    .bal.thin { stroke-width: 3; }
    .proj { fill: none; stroke: #f5b83d; stroke-width: 2.5; stroke-dasharray: 6 6; opacity: .55; }
    .today { stroke: rgba(90, 169, 255, .6); stroke-dasharray: 3 4; }
    .dot { fill: #131a2a; stroke: #f5b83d; stroke-width: 3.5; } .dot.end { stroke-width: 2.5; opacity: .75; }
    .badge { fill: #f5b83d; } .badge-t { font: 800 15px var(--heading); fill: #1b1f2a; text-anchor: middle; }
    .cur { fill: rgba(245, 184, 61, .07); stroke: rgba(245, 184, 61, .5); }
    .seg { stroke: #131a2a; stroke-width: 1.5; }
    .fut.in { fill: rgba(61, 217, 193, .1); stroke: rgba(61, 217, 193, .55); stroke-dasharray: 4 4; }
    .fut.out { fill: rgba(255, 140, 151, .1); stroke: rgba(255, 140, 151, .55); stroke-dasharray: 4 4; }
    .netline { fill: none; stroke: #fff; stroke-width: 2.5; stroke-linejoin: round; }
    .netline.dash { stroke-width: 2; stroke-dasharray: 5 5; opacity: .5; }
    .netdot { fill: #131a2a; stroke: #fff; stroke-width: 2; } .netdot.dim { opacity: .5; }
    .nowbox { fill: rgba(245, 184, 61, .05); stroke: rgba(245, 184, 61, .4); stroke-dasharray: 6 5; }

    .pair { display: flex; align-items: center; gap: 20px; }
    .donut { width: 170px; height: 170px; flex: none; }
    .donut .track { fill: none; stroke: rgba(255, 255, 255, .05); stroke-width: 26; }
    .donut .arc { fill: none; stroke-width: 26; }
    .donut-t { font: 800 30px var(--heading); fill: #fff; text-anchor: middle; }
    .donut-s { font: 11px var(--body-font); letter-spacing: .14em; fill: rgba(255, 255, 255, .45); text-anchor: middle; text-transform: uppercase; }
    .rows { display: flex; flex-direction: column; gap: 7px; flex: 1; min-width: 0; }
    .rw { display: grid; grid-template-columns: 10px 110px minmax(0, 1fr) 38px 60px; gap: 10px; align-items: center; font-size: 13px; color: var(--muted); }
    .rw i { width: 10px; height: 10px; border-radius: 3px; }
    .rw .sh { height: 6px; border-radius: 3px; background: rgba(255, 255, 255, .06); overflow: hidden; }
    .rw .sh u { display: block; height: 100%; border-radius: 3px; }
    .rw em { font-style: normal; color: var(--faint); text-align: right; }
    .rw b { font: 700 14px var(--heading); color: var(--text); text-align: right; }

    .ss { width: 100%; border-collapse: collapse; font-size: 13px; }
    .ss th { font: 600 10px var(--body-font); letter-spacing: .1em; text-transform: uppercase; color: var(--faint); text-align: right; padding: 0 6px 4px; }
    .ss th:first-child, .ss td:first-child { text-align: left; }
    .ss td { text-align: right; padding: 6px; border-top: 1px solid var(--line); font: 700 14px var(--heading); }
    .ss tr { cursor: pointer; outline: none; }
    .ss tr.now td { color: var(--accent); }
    .ss tr.on td { background: rgba(245, 184, 61, .06); }
    .ss tr:focus td { background: rgba(245, 184, 61, .12); box-shadow: inset 0 1px 0 var(--accent), inset 0 -1px 0 var(--accent); }

    .list { display: flex; flex-direction: column; gap: 10px; }
    .deal { display: grid; grid-template-columns: 100px minmax(0, 1fr) 220px 170px; gap: 16px; align-items: center; padding: 14px 16px;
      border-radius: 14px; background: rgba(0, 0, 0, .22); border: 1px solid var(--line); color: inherit; font: inherit; text-align: left; outline: none; }
    .deal:focus { border-color: var(--accent); background: rgba(245, 184, 61, .08); box-shadow: 0 0 0 1px var(--accent) inset; }
    .deal.offer { grid-template-columns: 100px minmax(0, 1fr) 170px 90px; cursor: pointer; border-color: rgba(245, 184, 61, .35); }
    .deal .slot { font: 600 11px var(--body-font); letter-spacing: .1em; text-transform: uppercase; color: var(--faint); display: flex; flex-direction: column; gap: 4px; }
    .deal .slot small { color: var(--accent); letter-spacing: .1em; }
    .deal b { display: block; font: 800 20px var(--heading); }
    .deal small { display: block; color: var(--faint); font-size: 12.5px; }
    .deal .pitch { margin: 4px 0 0; font-size: 13px; color: var(--muted); }
    .deal .v { text-align: right; } .deal .v b { font-size: 22px; }
    .cl { display: flex; gap: 6px; flex-wrap: wrap; margin-top: 6px; }
    .cl span { font: 600 11.5px var(--body-font); padding: 3px 8px; border-radius: 999px; background: var(--fill); color: var(--muted); }
    .bonus { height: 8px; border-radius: 4px; background: rgba(255, 255, 255, .08); overflow: hidden; margin: 5px 0; }
    .bonus i { display: block; height: 100%; border-radius: 4px; background: rgba(61, 217, 193, .55); }
    .sign { display: inline-flex; align-items: center; gap: 8px; justify-self: end; font: 700 15px var(--heading); color: var(--accent); }

    @media (max-width: 1300px) { .g3 { grid-template-columns: minmax(0, 1fr) minmax(0, 1fr); } .two, .two.seasons { grid-template-columns: minmax(0, 1fr); } }
  `,
})
export class ClubFinancesPage extends CareerPage {
  protected override readonly tabs = ['Overview', 'In and out', 'Seasons', 'Sponsors'];
  protected override readonly hints = 'LT / RT Overview, In and out, Seasons, Sponsors';
  private readonly dialog = inject(MatDialog);
  private readonly router = inject(Router);
  protected readonly money = money;
  protected readonly day = day;
  protected readonly signed = signed;
  protected readonly listKey = listKey;
  protected readonly IN = IN;
  protected readonly OUT = OUT;

  protected readonly club = signal<ClubView | null>(null);
  protected readonly sponsors = signal<SponsorsView | null>(null);
  protected readonly books = signal<SeasonBooks[]>([]);
  protected readonly outlook = signal<FinanceOutlook | null>(null);
  protected readonly rule = signal<MoneyRuleView | null>(null);
  protected readonly owed = signal<OwedView | null>(null);
  protected readonly pickedYear = signal<number | null>(null);

  protected override selectTab(i: number) {
    this.tab.set(i);
    // a tab with something to move through takes the focus; the others leave it on the tabs
    requestAnimationFrame(() => padFocus(i === 0 ? '.rule' : i === 2 ? '.ss [data-pad-row]' : i === 3 ? '.fin-screen [data-pad-row]' : '.none', { take: true }));
  }

  protected readonly current = computed(() => this.books().find(b => b.current) ?? null);
  protected readonly seasonLabel = computed(() => this.current()?.figures.season ?? this.outlook()?.season ?? '');
  protected readonly booksNewest = computed(() => [...this.books()].sort((a, b) => b.year - a.year));
  protected readonly picked = computed(() => this.books().find(b => b.year === this.pickedYear()) ?? this.booksNewest()[0] ?? null);

  protected readonly soFar = computed(() => this.club()?.finances.season.profit ?? 0);
  protected readonly expectedProfit = computed(() => {
    const o = this.outlook();
    const f = this.club()?.finances;
    if (!f) return 0;
    return o ? f.season.profit + (o.projected - o.balance) : f.season.profit;
  });
  protected readonly wageShare = computed(() => {
    const f = this.club()?.finances;
    return f && f.wageBudget > 0 ? Math.round((f.wageBill / f.wageBudget) * 100) : 0;
  });

  protected readonly inParts = computed(() => {
    const s = this.club()?.finances.season;
    const parts: Part[] = s ? [
      { ...IN[0], value: s.gate }, { ...IN[1], value: s.tv }, { ...IN[2], value: s.commercial }, { ...IN[3], value: s.prize }, { ...IN[4], value: s.transfersIn },
    ] : [];
    return { parts, total: parts.reduce((a, p) => a + p.value, 0) };
  });
  protected readonly outParts = computed(() => {
    const s = this.club()?.finances.season;
    const parts: Part[] = s ? [{ ...OUT[0], value: s.wages }, { ...OUT[1], value: s.running }, { ...OUT[2], value: s.transfersOut }] : [];
    return { parts, total: parts.reduce((a, p) => a + p.value, 0) };
  });

  protected readonly earnedTotal = computed(() => this.earnedOf(this.current()));
  protected earnedOf(b: SeasonBooks | null) { return (b?.earned ?? []).reduce((a, e) => a + e.total, 0); }
  protected kindColour(kind: string) { return kind === 'league' ? '#f5b83d' : kind === 'cup' ? '#3dd9c1' : '#8b7bff'; }
  protected ordinalOf(n: number) { const s = ['th', 'st', 'nd', 'rd'], v = n % 100; return n + (s[(v - 20) % 10] || s[v] || s[0]); }
  protected monthName(iso: string) { return new Date(iso.slice(0, 10) + 'T12:00:00').toLocaleDateString('en-GB', { month: 'long' }); }

  /** The bank balance this season, week by week, then month by month to its last day. */
  protected readonly balanceChart = computed(() => {
    const o = this.outlook();
    const f = this.club()?.finances;
    if (!o || !f) return null;
    const weeks = o.weeks.filter(w => w.season === o.season);
    const today = this.state.info()?.date ?? weeks[weeks.length - 1]?.date;
    const start = weeks[0]?.date ?? today;
    if (!start || !today) return null;
    const t0 = Date.parse(start), t1 = Date.parse(o.seasonEnds);
    const past = [...weeks.map(w => ({ t: Date.parse(w.date), v: w.balance })), { t: Date.parse(today), v: f.balance }];
    const ahead = [{ t: Date.parse(today), v: f.balance }, ...o.projection.map(p => ({ t: Date.parse(p.date), v: p.balance }))];
    const all = [...past, ...ahead].map(p => p.v);
    const w = 600, h = 300, l = 52, r = 14, t = 46, b = 30;
    const { lo, hi, step } = niceRange(Math.min(...all, 0), Math.max(...all));
    const X = (x: number) => l + (w - l - r) * Math.max(0, Math.min(1, (x - t0) / Math.max(1, t1 - t0)));
    const Y = (v: number) => t + (h - t - b) * (1 - (v - lo) / (hi - lo || 1));
    const ticks = [];
    for (let v = lo; v <= hi + 1; v += step) ticks.push({ y: Y(v), label: money(v), zero: v === 0 && lo < 0 });
    const line = past.map(p => `${X(p.t).toFixed(1)},${Y(p.v).toFixed(1)}`).join(' ');
    const proj = ahead.map(p => `${X(p.t).toFixed(1)},${Y(p.v).toFixed(1)}`).join(' ');
    const area = `M${X(past[0].t).toFixed(1)} ${h - b} L` + line.replaceAll(' ', ' L') + ` L${X(past[past.length - 1].t).toFixed(1)} ${h - b} Z`;
    const months = [];
    const d = new Date(t0); d.setDate(1);
    const nowMonth = today.slice(0, 7);
    for (let i = 0; i < 13; i++) {
      const a = new Date(d.getFullYear(), d.getMonth() + i, 1), z = new Date(d.getFullYear(), d.getMonth() + i + 1, 1);
      if (a.getTime() > t1) break;
      const iso = `${a.getFullYear()}-${String(a.getMonth() + 1).padStart(2, '0')}`;
      months.push({ x: (X(Math.max(a.getTime(), t0)) + X(Math.min(z.getTime(), t1))) / 2, label: a.toLocaleDateString('en-GB', { month: 'short' }), now: iso === nowMonth });
    }
    const end = ahead[ahead.length - 1];
    return { w, h, l, t, b, ticks, line, proj, area, months, now: { x: X(Date.parse(today)), y: Y(f.balance) }, end: { x: X(end.t), y: Y(end.v), v: end.v } };
  });

  /** The season's months: played ones stacked by source, the rest as outlines of what the club reckons. */
  protected readonly monthChart = computed(() => {
    const ms = this.outlook()?.months ?? [];
    if (!ms.length) return null;
    const ins = (m: FinanceMonth) => m.bySource || !m.played ? [m.gate, m.tv, m.commercial, m.prize, m.sales] : [m.in, 0, 0, 0, 0];
    const outs = (m: FinanceMonth) => m.bySource || !m.played ? [m.wages, m.running, m.signings] : [m.out, 0, 0];
    const top = Math.max(1, ...ms.map(m => Math.max(m.in, m.out)));
    const { hi, step } = niceRange(0, top);
    const w = 920, h = 470, l = 64, r = 16, t = 24, b = 58;
    const cw = (w - l - r) / ms.length, bw = Math.min(56, cw * .56);
    const zero = t + (h - t - b) / 2, sc = (h - t - b) / 2 / hi;
    const ticks = [];
    for (let v = -hi; v <= hi + 1; v += step) ticks.push({ y: zero - v * sc, label: v === 0 ? '0' : (v > 0 ? '+' : '−') + money(Math.abs(v)), zero: v === 0 });
    const nowMonth = (this.state.info()?.date ?? '').slice(0, 7);
    const cols = ms.map((m, i) => {
      const cx = l + cw * i + cw / 2, x = cx - bw / 2;
      let acc = 0;
      const inSeg = ins(m).map((v, j) => ({ v, colour: m.bySource || !m.played ? IN[j].colour : '#3dd9c1' })).filter(s => s.v > 0)
        .map(s => { const y = zero - (acc + s.v) * sc; acc += s.v; return { y, h: s.v * sc, colour: s.colour }; });
      acc = 0;
      const outSeg = outs(m).map((v, j) => ({ v, colour: m.bySource || !m.played ? OUT[j].colour : '#ff8c97' })).filter(s => s.v > 0)
        .map(s => { const y = zero + acc * sc; acc += s.v; return { y, h: s.v * sc, colour: s.colour }; });
      const net = m.in - m.out;
      const label = new Date(m.month + '-01T12:00:00').toLocaleDateString('en-GB', { month: 'short' });
      return { cx, x, label, played: m.played, on: m.month === nowMonth, ins: inSeg, outs: outSeg, inY: zero - m.in * sc, inH: m.in * sc, outH: m.out * sc,
        net, netY: zero - net * sc };
    });
    const firstFuture = cols.findIndex(c => !c.played);
    const lastPlayed = firstFuture < 0 ? cols.length - 1 : firstFuture - 1;
    const pts = (cs: typeof cols) => cs.map(c => `${c.cx.toFixed(1)},${c.netY.toFixed(1)}`).join(' ');
    return {
      w, h, l, t, b, cw, bw, zero, ticks, cols,
      netPlayed: pts(cols.slice(0, lastPlayed + 1)), netFuture: pts(cols.slice(Math.max(0, lastPlayed))),
      future: firstFuture < 0 ? null : { x: l + cw * firstFuture, w: cw * (cols.length - firstFuture) },
    };
  });

  protected readonly thisMonth = computed(() => {
    const ms = this.outlook()?.months ?? [];
    const now = (this.state.info()?.date ?? '').slice(0, 7);
    return ms.find(m => m.month === now) ?? [...ms].reverse().find(m => m.played) ?? null;
  });
  protected monthWords(m: FinanceMonth) {
    const parts = [['gate', m.gate], ['TV', m.tv], ['sponsors', m.commercial], ['prize money', m.prize], ['sales', m.sales]] as const;
    return parts.filter(p => p[1] > 0).map(p => `${p[0]} ${money(p[1])}`).join(', ');
  }

  /** Where the season's money comes from and where it goes, as two rings. */
  protected readonly donuts = computed(() => {
    const ring = (title: string, word: string, parts: Part[]) => {
      const total = parts.reduce((a, p) => a + p.value, 0);
      const live = parts.filter(p => p.value > 0);
      let a = -90;
      const arcs = live.map(p => {
        const share = p.value / Math.max(1, total), gap = live.length > 1 ? 2.2 : 0, sweep = Math.min(359.9, share * 360) - gap;
        const r = 78, a0 = (a + gap / 2) * Math.PI / 180, a1 = (a + gap / 2 + sweep) * Math.PI / 180;
        a += share * 360;
        return { colour: p.colour, d: `M${(100 + r * Math.cos(a0)).toFixed(2)} ${(100 + r * Math.sin(a0)).toFixed(2)} A${r} ${r} 0 ${sweep > 180 ? 1 : 0} 1 ${(100 + r * Math.cos(a1)).toFixed(2)} ${(100 + r * Math.sin(a1)).toFixed(2)}` };
      });
      return { title, word, total, arcs, parts: parts.map(p => ({ ...p, pct: total > 0 ? Math.round((p.value / total) * 100) : 0 })) };
    };
    return [ring('Where it comes from', 'in so far', this.inParts().parts), ring('Where it goes', 'out so far', this.outParts().parts)];
  });

  /** The club's seasons side by side, the one under way as it stands. */
  protected readonly seasonChart = computed(() => {
    const bs = [...this.books()].sort((a, b) => a.year - b.year).slice(-6);
    if (!bs.length) return null;
    const w = 900, h = 500, l = 56, r = 20, t = 34, bb = 290, kt = 392, kb = 476;
    const gw = (w - l - r) / bs.length, bw = Math.min(64, gw * .26);
    const { hi, step } = niceRange(0, Math.max(1, ...bs.map(b => Math.max(b.figures.income, b.figures.costs))));
    const Y = (v: number) => t + (bb - t) * (1 - v / hi);
    const bals = bs.map(b => b.figures.balance);
    const blo = Math.min(...bals), bhi = Math.max(...bals);
    const YB = (v: number) => bhi === blo ? (kt + kb) / 2 : kb - (kb - kt) * ((v - blo) / (bhi - blo));
    const ticks = [];
    for (let v = 0; v <= hi + 1; v += step) ticks.push({ y: Y(v), label: money(v), zero: v === 0 });
    const bar = (x: number, v: number) => {
      const y = Y(v), rr = Math.min(7, (bb - y) / 2);
      return `M${x} ${bb} V${y + rr} Q${x} ${y} ${x + rr} ${y} H${x + bw - rr} Q${x + bw} ${y} ${x + bw} ${y + rr} V${bb} Z`;
    };
    const cols = bs.map((b, i) => {
      const cx = l + gw * i + gw / 2, ix = cx - bw - 3, ox = cx + 3;
      return { cx, label: b.figures.season, now: b.current, income: b.figures.income, costs: b.figures.costs, profit: b.figures.profit,
        balance: b.figures.balance, inPath: bar(ix, b.figures.income), outPath: bar(ox, b.figures.costs), inX: ix + bw / 2, outX: ox + bw / 2,
        inY: Y(b.figures.income), outY: Y(b.figures.costs), balY: YB(b.figures.balance) };
    });
    const balLine = cols.map(c => `${c.cx.toFixed(1)},${c.balY.toFixed(1)}`).join(' ');
    const balArea = `M${cols[0].cx} ${kb} ` + cols.map(c => `L${c.cx.toFixed(1)} ${c.balY.toFixed(1)}`).join(' ') + ` L${cols[cols.length - 1].cx} ${kb} Z`;
    return { w, h, l, t, bb, kt, kb, gw, ticks, cols, balLine, balArea };
  });

  protected readonly mostFromSponsors = computed(() => (this.sponsors()?.deals ?? []).reduce((a, d) => a + d.mostPerYear, 0));
  protected readonly sponsorShare = computed(() => {
    const t = this.club()?.finances.income.total ?? 0;
    return t > 0 ? Math.round(((this.sponsors()?.total ?? 0) / t) * 100) : 0;
  });
  protected readonly nextOut = computed(() => [...(this.sponsors()?.deals ?? [])].sort((a, b) => a.until.localeCompare(b.until))[0] ?? null);
  protected bonusShare(d: { payable: number; mostPerYear: number }) {
    return d.mostPerYear > 0 ? Math.round((d.payable / d.mostPerYear) * 100) : 0;
  }

  protected async load() {
    const [club, sponsors, books, outlook, rule, owed] = await Promise.all([
      this.api.club(), this.api.sponsors(), this.api.clubFinanceSeasons(), this.api.financeOutlook().catch(() => null),
      this.api.moneyRule().catch(() => null), this.api.owed().catch(() => null),
    ]);
    this.outlook.set(outlook);
    this.rule.set(rule);
    this.owed.set(owed);
    this.club.set(club);
    this.books.set(books);
    this.sponsors.set(sponsors);
  }

  /** A on what is owed: the list of it, and the page of the player picked there. */
  protected async openOwed(o: OwedView) {
    const id = await firstValue(openCareerDialog<OwedDialog, OwedView, number>(this.dialog, OwedDialog, o, { width: 'min(1200px, 92vw)', maxHeight: '92vh', autoFocus: false }).afterClosed());
    if (id) void this.router.navigate(['/transfers/player', id]);
  }

  /** A on the rule: the popup, and the rule kept as it closes. */
  protected async changeRule(r: MoneyRuleView) {
    const ref = openCareerDialog<MoneyRuleDialog, MoneyRuleView, MoneyRuleResult>(this.dialog, MoneyRuleDialog, r, { width: 'min(720px, 90vw)' });
    const chosen = await firstValue(ref.afterClosed());
    if (!chosen) return;
    await this.notify.guard(async () => {
      this.rule.set(await this.api.setMoneyRule(chosen.toTransfers, chosen.toWages, chosen.salePc));
    });
  }

  /** A on a deal: what ending it costs against what the slot fetches today, and the deal ended after a yes. */
  protected async endDeal(d: SponsorDeal) {
    await this.notify.guard(async () => {
      const x = await this.api.sponsorExit(d.slot);
      const yes = await confirm(this.dialog, {
        title: `End the ${x.slotName.toLowerCase()} deal with ${x.sponsor}?`,
        text: `It pays ${money(x.payable)} a season with ${x.yearsLeft} ${x.yearsLeft === 1 ? 'season' : 'seasons'} left. `
          + `Leaving costs ${money(x.fee)} (${x.exitPc}% of what is left). A slot like this is offered about ${money(x.today)} a season today. `
          + `Your assistant: ${x.read}`,
        confirm: `Pay ${money(x.fee)} and end it`,
      });
      if (!yes) return;
      const r = await this.api.buyOutSponsor(d.slot);
      this.notify.info(r.message);
      await this.load();
    });
  }

  /** A on an offer: signed after a yes, and the others go. */
  protected async take(o: SponsorOffer) {
    const yes = await confirm(this.dialog, {
      title: `Sign ${o.sponsor}?`,
      text: `${o.slotName}: ${money(o.annual)} a season for ${o.years} ${o.years === 1 ? 'season' : 'seasons'}. ${o.clause.replace(/\.?$/, '.')} The other offers go.`,
      confirm: 'Sign',
    });
    if (!yes) return;
    await this.notify.guard(async () => {
      const r = await this.api.acceptSponsor(o.id);
      this.notify.info(r.message);
      await this.load();
    });
  }
}

/** A scale that ends on round numbers: from the lowest to the highest value, in four or five steps. */
function niceRange(min: number, max: number) {
  const span = Math.max(1, max - Math.min(0, min));
  const raw = span / 4;
  const mag = Math.pow(10, Math.floor(Math.log10(raw)));
  const step = [1, 2, 2.5, 5, 10].map(s => s * mag).find(s => s >= raw) ?? raw;
  const lo = Math.floor(Math.min(0, min) / step) * step;
  const hi = Math.ceil(max / step) * step || step;
  return { lo, hi, step };
}
