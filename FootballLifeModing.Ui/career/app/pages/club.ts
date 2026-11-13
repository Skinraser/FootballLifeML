import { DecimalPipe } from '@angular/common';
import { Component, computed, signal } from '@angular/core';
import { Crest } from '@ui/shared/crest';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { day, money, ordinal } from '../core/format';
import { ClubView, FansView, Message, PressView, SeasonFinance, SponsorsView } from '../core/models';
import { BetweenJobs } from '../shared/between-jobs';
import { CareerPage } from '../shared/career-page';

/** The club: the board's confidence in you, what it expects, and the money behind it all. */
@Component({
  selector: 'fl-club',
  imports: [BetweenJobs, DecimalPipe, FormsModule, MatButtonModule, Crest],
  template: `
    <div class="screen no-tabs board-screen">
      @if (state.info()?.managing === false) {
        <fl-between-jobs what="A club's books" />
      } @else if (club(); as c) {
        <div class="scroll-all">
          <!-- the club itself, as the canvas puts it across the top -->
          <section class="panel hero">
            <fl-crest kind="clubs" [id]="c.id" [name]="c.name" style="--crest-size: 72px" />
            <div class="who">
              <h1>{{ c.name }}</h1>
              <p>{{ c.nation }} · {{ c.competition }} · {{ state.info()?.manager }} in charge</p>
            </div>
            <span class="spacer"></span>
            @for (f of heroFacts(c); track f.key) {
              <div class="fact"><span class="label">{{ f.key }}</span><b class="n" [style.color]="f.colour">{{ f.value }}</b></div>
            }
          </section>

          <div class="club-row">
            <!-- what the board asked for, with how far each one has got -->
            <section class="panel objectives-card">
              <div class="head">
                <span class="label">Board objectives</span>
                <span class="spacer"></span>
                <span class="muted" [style.color]="confidenceColour(c.board.confidence)">Confidence {{ c.board.confidence }}%</span>
              </div>
              <div class="asks-list">
                @for (o of objectiveCards(); track o.id) {
                  <div class="ask-card">
                    <div class="line"><b>{{ o.title }}</b><span class="pri" [style.background]="o.priorityBg" [style.color]="o.priorityFg">{{ o.priority }}</span></div>
                    <div class="line sub"><span class="muted">{{ o.detail }}</span><span [style.color]="o.colour">{{ o.status }}</span></div>
                    <div class="bar"><i [style.width.%]="o.progress" [style.background]="o.colour"></i></div>
                  </div>
                }
                @if (objectiveCards().length === 0) { <p class="empty-state">The board has asked for nothing yet.</p> }
              </div>
            </section>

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

            <!-- the ground, the staff behind it, and the people in it -->
            <div class="club-col">
              <section class="panel">
                <span class="label">The club behind the team</span>
                <div class="facilities">
                  @for (f of facilities(); track f.key) {
                    <div class="facility">
                      <span class="what">{{ f.key }}<small>{{ f.sub }}</small></span>
                      <span class="pips" [attr.aria-label]="f.key + ': ' + f.level + ' of 5'">
                        @for (p of [1, 2, 3, 4, 5]; track p) { <i [class.on]="p <= f.level" [style.background]="p <= f.level ? f.colour : null"></i> }
                      </span>
                    </div>
                  }
                </div>
              </section>

              <section class="panel supporters">
                <span class="label">Supporters</span>
                @if (fans(); as f) {
                  <div class="fan-row">
                    <div class="dial" role="img" [attr.aria-label]="'Fan confidence ' + f.confidence + ' of 100'"
                         [style.background]="'conic-gradient(#8B7CFF 0 ' + f.confidence + '%, rgba(255,255,255,.07) ' + f.confidence + '%)'">
                      <span class="n">{{ f.confidence }}</span>
                    </div>
                    <div class="fan-lines">
                      <div class="rev-row plain"><span class="muted">Mood</span><b>{{ f.mood }}</b></div>
                      <div class="rev-row plain"><span class="muted">Gate</span><b>{{ f.last ? (f.last | number) : '—' }} of {{ f.capacity | number }}</b></div>
                      <div class="rev-row plain"><span class="muted">Ticket</span><b>{{ money(f.ticket) }}</b></div>
                      @if (f.rival) { <div class="rev-row plain"><span class="muted">They want to beat</span><b>{{ f.rival }}</b></div> }
                    </div>
                  </div>
                  @if (f.wants.length) {
                    <div class="quote">“{{ f.wants[0].text }}” <span class="muted">· {{ f.wants[0].detail }}</span></div>
                  }
                } @else {
                  <p class="empty-state">Nobody is counting heads yet.</p>
                }
              </section>
            </div>
          </div>

          <!-- what the board asked for, as it asked for it: written down when the season began
               and not worked out again, so it cannot move while you are not looking -->
          <section class="panel rule-purple objectives">
            <div class="panel-head"><h2 class="title">What the board asked for<span class="sub">{{ season() }}</span></h2></div>
            @if (asked().length) {
              <ul class="asks">
                @for (o of asked(); track o.id) {
                  <li [class.met]="o.outcome === 'met'" [class.missed]="o.outcome === 'missed'">
                    <div class="where"><span class="kind" [class]="'k-' + o.kind">{{ kindName(o.kind) }}</span><b>{{ o.name }}</b></div>
                    <div class="ask">
                      <b class="words">{{ o.text }}</b>
                      <p class="detail">{{ o.detail }}</p>
                      @if (o.reason) { <p class="detail why">{{ o.reason }}</p> }
                    </div>
                    <div class="how">
                      @if (o.outcome === 'met') { <span class="chip good">Met</span> }
                      @else if (o.outcome === 'missed') { <span class="chip bad">Missed</span> }
                      @else { <span class="chip open">Open</span> }
                      @if (o.resultText) { <small>You {{ o.resultText }}</small> }
                    </div>
                  </li>
                }
              </ul>
            } @else {
              <p class="note">The board has not put anything to you yet. It will when the season is drawn, and once
                it has, the ask stays put: it is written down on the day it is made and judged as it was written.</p>
            }
            @if (superseded().length) {
              <p class="note">Earlier this season the board asked for something else, and said why it changed:
                @for (o of superseded(); track o.id) { <em>{{ o.text }}</em><span>. </span> }
              </p>
            }
          </section>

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

          <div class="two">
            <!-- what the board has actually said to you -->
            <article class="paper letters">
              <header>
                <b class="club">{{ c.name }}</b>
                <span class="office">Board of directors · office of the chairman</span>
              </header>
              <hr />
              <p class="to">To: {{ state.info()?.manager }}</p>
              <h3 class="heading">Messages from the board</h3>
              @for (m of letters(); track m.id) {
                <div class="letter">
                  <p>{{ m.subject }}</p>
                  <span class="when">{{ day(m.date) }}</span>
                </div>
              } @empty {
                <p class="quiet">The board has written nothing yet. It will, when a result or the wage bill gives it reason to.</p>
              }
              <p class="from">The Board</p>
            </article>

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
              <p class="note">Each objective was set from where your squad's strength ranked when the season began, and it is kept as it
                was set: signing or selling a player afterwards does not move it. Every result moves confidence by how it compares with
                what a squad like yours should take; the final league position counts most, and the cups a little.</p>
            </section>
          </div>

          <!-- the people who pay to be there (docs/fans.md): the one ground in the world that
               has anybody in it, because it is the one somebody looks at -->
          @if (fans(); as f) {
            <section class="panel">
              <div class="panel-head">
                <h2 class="title">The supporters <span class="sub">{{ f.mood }}</span></h2>
                <span class="spacer"></span>
                @if (f.city) { <span class="chip">{{ f.city }}</span> }
                @if (f.rival) { <span class="chip">Rivals: {{ f.rival }}</span> }
              </div>

              <div class="tiles">
                <div class="tile"><span>Confidence</span><b>{{ f.confidence.toFixed(0) }}</b><small>60 is settled</small></div>
                <div class="tile"><span>Last crowd</span><b>{{ crowd(f.last) }}</b><small>of {{ crowd(f.capacity) }}</small></div>
                <div class="tile"><span>Average</span><b>{{ crowd(f.average) }}</b><small>this season</small></div>
                <div class="tile"><span>Taken at the gate</span><b>{{ money(f.taken) }}</b><small>this season</small></div>
              </div>

              <div class="ticket">
                <label>Ticket
                  <input type="number" min="1" [(ngModel)]="price" [disabled]="busy()" />
                </label>
                <button matButton="filled" [disabled]="busy() || price === f.ticket" (click)="setPrice()">Set the price</button>
                <p class="note">
                  The going rate here is <b>{{ money(f.going) }}</b>. Charge over it and you take more a
                  head from fewer people — and they hold it against you far longer than a discount
                  buys you anything.
                </p>
              </div>

              @if (f.wants.length) {
                <!-- the board wants a league position and a set of books; they want the things
                     people actually shout about (docs/fans.md) -->
                <h3 class="section">What they are asking for</h3>
                <ul class="wants">
                  @for (w of f.wants; track w.text) {
                    <li [class.good]="w.done === true" [class.bad]="w.done === false">
                      <b>{{ w.text }}</b><span>{{ w.detail }}</span>
                    </li>
                  }
                </ul>
              }

              @if (f.gates.length) {
                <table class="plain">
                  <thead><tr><th>Date</th><th>Opponent</th><th class="num">Crowd</th><th class="num">Full</th><th class="num">Ticket</th><th class="num">Gate</th></tr></thead>
                  <tbody>
                    @for (g of f.gates; track g.fixtureId) {
                      <tr>
                        <td>{{ g.date }}</td>
                        <td>{{ g.opponent }}@if (g.derby) { <span class="chip warn">derby</span> }</td>
                        <td class="num">{{ crowd(g.crowd) }}</td>
                        <td class="num">{{ g.fill }}%</td>
                        <td class="num">{{ money(g.ticket) }}</td>
                        <td class="num">{{ money(g.gate) }}</td>
                      </tr>
                    }
                  </tbody>
                </table>
              } @else {
                <p class="note">Nobody has been through the turnstiles yet this season.</p>
              }
              <p class="note">
                Who comes depends on how it is going, who is visiting, what you are charging and
                whether it is the one match of the season they would not miss. Every other club in
                the world takes the same flat gate it always did — there is nobody there to count.
              </p>
            </section>
          }

          <!-- facing the media (docs/press.md) -->
          @if (press(); as q) {
            <section class="panel">
              <div class="panel-head">
                <h2 class="title">The press <span class="sub">{{ q.date }}</span></h2>
              </div>
              <p class="asked">&ldquo;{{ q.question }}&rdquo;</p>
              @if (q.line === 'ignored') {
                <p class="note">You never answered, and they stopped waiting. It ran without you.</p>
              } @else if (q.line) {
                <p class="note printed"><b>{{ q.printed }}</b></p>
                <p class="note">It is in the papers now. There is nothing more to say about it.</p>
              } @else {
                <p class="note">
                  There is no right answer. What calms the dressing room is what tells the board you
                  are rattled, and what the supporters cheer is what you then have to make true.
                </p>
                <ul class="lines">
                  @for (l of q.lines; track l.line) {
                    <li>
                      <button matButton="tonal" [disabled]="busy()" (click)="say(q.id, l.line)">{{ l.title }}</button>
                      <span class="effect">Fans {{ l.fans }} · Squad {{ l.squad }} · Board {{ l.board }}</span>
                    </li>
                  }
                </ul>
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
    /* ------------------------------------------------------------ the club itself */
    /* .panel is a column elsewhere in the app, so the hero says plainly that it is a row */
    .board-screen .hero { display: flex; flex-direction: row; align-items: center; gap: 24px;
      background: linear-gradient(90deg, rgba(91, 58, 41, .5), var(--panel-2) 45%), var(--card-face); }
    .hero .who h1 { font-size: 36px; }
    .hero .who p { margin: 6px 0 0; font-size: 13px; color: #d8c6b2; }
    .hero .spacer { flex: 1; }
    .hero .fact { padding: 0 20px; border-left: 1px solid var(--line); }
    .hero .fact b { display: block; margin-top: 4px; font-size: 26px; }

    .club-row { display: grid; grid-template-columns: minmax(0, 1fr) minmax(0, 1.25fr) minmax(0, .9fr); gap: 18px; }
    .club-row > .panel, .club-col > .panel { display: flex; flex-direction: column; gap: 12px; }
    .club-col { display: flex; flex-direction: column; gap: 18px; min-width: 0; }
    .club-row .head { display: flex; align-items: center; gap: 10px; }
    .club-row .spacer { flex: 1; }
    .club-row .muted, .club-col .muted { color: var(--faint); font-size: 12px; }
    .label.small { font-size: 10px; }

    .asks-list { display: flex; flex-direction: column; gap: 10px; }
    .ask-card { padding: 12px 14px; border-radius: 12px; background: rgba(255, 255, 255, .03); border: 1px solid var(--line); }
    .ask-card .line { display: flex; justify-content: space-between; align-items: baseline; gap: 10px; }
    .ask-card .line b { font-weight: 600; font-size: 14px; }
    .ask-card .line.sub { margin-top: 6px; font-size: 12px; }
    .ask-card .pri { font-size: 10px; font-weight: 700; letter-spacing: .1em; padding: 2px 7px; border-radius: 5px; }
    .ask-card .bar { height: 5px; border-radius: 3px; background: rgba(255, 255, 255, .06); margin-top: 8px; overflow: hidden; }
    .ask-card .bar i { display: block; height: 100%; border-radius: 3px; }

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

    .facilities { display: flex; flex-direction: column; gap: 10px; }
    .facility { display: flex; justify-content: space-between; align-items: center; gap: 12px; }
    .facility .what { font-size: 13px; }
    .facility .what small { display: block; font-size: 11px; color: var(--faint); margin-top: 2px; }
    .facility .pips { display: flex; gap: 3px; flex: none; }
    .facility .pips i { width: 14px; height: 8px; border-radius: 2px; background: rgba(255, 255, 255, .08); }

    .supporters { flex: 1; }
    .fan-row { display: flex; gap: 18px; align-items: center; }
    .fan-row .dial { width: 96px; height: 96px; border-radius: 50%; display: grid; place-items: center; flex: none; }
    .fan-row .dial .n { width: 74px; height: 74px; border-radius: 50%; background: #111827; display: grid; place-items: center; font-size: 26px; }
    .fan-lines { flex: 1; display: flex; flex-direction: column; gap: 8px; }
    .quote { padding: 12px 14px; border-radius: 12px; background: rgba(255, 255, 255, .03); border: 1px solid var(--line);
      font-size: 13px; color: var(--muted); line-height: 1.45; }

    @media (max-width: 1500px) { .club-row { grid-template-columns: minmax(0, 1fr) minmax(0, 1fr); } .club-col { grid-column: 1 / -1; flex-direction: row; } .club-col > .panel { flex: 1; } }
    .board-screen { min-height: 0; }
    .two { display: grid; grid-template-columns: minmax(300px, 1fr) minmax(0, 1.2fr) minmax(0, 1fr); gap: 14px; align-items: start; }

    .tiles.three { grid-template-columns: repeat(3, minmax(0, 1fr)); }
    .tiles.three .tile b.words { font-size: 21px; }
    .tiles.three .tile .of { display: inline; margin: 0; font-size: 14px; color: var(--muted); }
    .tiles .bar { margin-top: 8px; }
    .scale { display: flex; justify-content: space-between; margin-top: 4px; font-size: 9.5px; text-transform: uppercase;
      letter-spacing: .08em; color: var(--faint); }

    /* the chairman writes on paper */
    .letters header { display: flex; flex-direction: column; }
    .letters .club { font: 700 23px var(--heading); }
    .letters .office { font: 600 10px var(--body-font); text-transform: uppercase; letter-spacing: .14em; color: var(--paper-muted); }
    .letters .to { margin: 0 0 2px; font-style: italic; }
    .letters .heading { margin: 0 0 10px; color: var(--paper-red); font: 700 17px var(--heading); letter-spacing: .04em; }
    .letters .letter { display: flex; gap: 14px; align-items: baseline; border-bottom: 1px dashed var(--paper-line); padding: 7px 0; }
    .letters .letter p { margin: 0; flex: 1; }
    .letters .when { font-family: var(--serif); font-size: 12.5px; color: var(--paper-muted); white-space: nowrap; }
    .letters .quiet { color: var(--paper-muted); font-style: italic; }
    .letters .from { margin-top: 20px; }

    .budget { display: block; font: 700 34px/1 var(--heading); }
    .budget em { font-style: normal; font-size: 15px; color: var(--muted); letter-spacing: .02em; }
    .small { font-size: 12.5px; margin: 6px 0 12px; }
    .in { color: var(--good); }
    .out { color: var(--loss); }
    .money-table td, .money-table th { height: 32px; font-size: 13px; }
    .money-table tr.total td { border-top: 1px solid var(--line-strong); }

    /* what the board asked for: one row an objective, the ask large and its reasoning under it */
    .objectives .asks { list-style: none; margin: 0; padding: 0; }
    .objectives li { display: grid; grid-template-columns: 200px minmax(0, 1fr) 150px; gap: 16px; align-items: start;
      padding: 13px 0; border-bottom: 1px solid var(--row-line); }
    .objectives li:last-child { border-bottom: 0; }
    .objectives .where { display: flex; flex-direction: column; gap: 5px; }
    .objectives .where b { font: 700 15px var(--heading); text-transform: uppercase; letter-spacing: .02em; }
    .objectives .kind { align-self: start; font: 600 9.5px var(--body-font); text-transform: uppercase; letter-spacing: .1em;
      padding: 2px 7px; color: var(--accent-ink); background: var(--accent); }
    .objectives .kind.k-cup { background: var(--cyan); color: #04202a; }
    .objectives .kind.k-continental { background: var(--purple); color: #fff; }
    .objectives .kind.k-finance { background: var(--good); color: #052612; }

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

    @media (max-width: 1100px) {
      .sponsors .offer, .sponsors .deal { grid-template-columns: minmax(0, 1fr); }
      .sponsors .offer .worth { text-align: left; }
    }
    .objectives .ask b.words { display: block; font: 700 20px/1.2 var(--heading); color: var(--text); }
    .objectives .detail { margin: 5px 0 0; font-size: 13px; color: var(--muted); }
    .objectives .detail.why { color: var(--warning); font-style: italic; }
    .objectives .how { display: flex; flex-direction: column; gap: 6px; align-items: flex-end; text-align: right; }
    .objectives .how small { font-size: 12px; color: var(--faint); }
    .objectives .chip.open { background: var(--panel-3); color: var(--muted); }
    .objectives li.met .ask b.words { color: var(--good); }
    .objectives li.missed .ask b.words { color: var(--loss); }

    @media (max-width: 1400px) { .two { grid-template-columns: minmax(0, 1fr); } }
    @media (max-width: 900px) { .objectives li { grid-template-columns: minmax(0, 1fr); } .objectives .how { align-items: flex-start; text-align: left; } }
  
    .wants { list-style: none; margin: 8px 0 0; padding: 0; display: flex; flex-direction: column; gap: 6px; }
    .wants li { padding: 8px 10px; border: 1px solid var(--line); border-left-width: 3px; border-radius: 8px;
      background: var(--inset); display: flex; flex-direction: column; gap: 2px; }
    .wants li.good { border-left-color: var(--good); }
    .wants li.bad { border-left-color: var(--danger); }
    .wants li span { font-size: 12.5px; color: var(--muted); }

    .asked { margin: 0 0 8px; font: italic 500 15px/1.4 inherit; }
    .lines { list-style: none; margin: 10px 0 0; padding: 0; display: flex; flex-direction: column; gap: 8px; }
    .lines li { display: flex; align-items: center; gap: 12px; flex-wrap: wrap; }
    .lines .effect { font-size: 12.5px; color: var(--muted); font-variant-numeric: tabular-nums; }
    .printed b { color: var(--accent); }
`,
})
export class ClubPage extends CareerPage {
  protected override readonly hints = '';
  protected readonly club = signal<ClubView | null>(null);

  /** Which stretch the balance chart covers: this season's months, or every season played. */
  protected readonly period = signal<'season' | 'years'>('season');
  protected readonly staff = signal<{ role: string; title: string; quality: number; have: number; room: number }[]>([]);

  /** The five figures across the hero, as the canvas lines them up. */
  protected heroFacts(c: ClubView) {
    return [
      { key: 'Board', value: c.board.confidence + '%', colour: this.confidenceColour(c.board.confidence) },
      { key: 'League', value: c.board.position ? ordinal(c.board.position) : '—', colour: 'var(--accent)' },
      { key: 'Squad', value: money(c.finances.squadValue), colour: '#8CC4FF' },
      { key: 'Ground', value: c.finances.stadium.toLocaleString('en-GB'), colour: '#B3A8FF' },
      { key: 'Players', value: String(c.squad), colour: '#6FE6D3' },
    ];
  }

  protected confidenceColour(value: number): string {
    return value >= 60 ? '#6FE6D3' : value >= 25 ? '#F5B83D' : '#FF8C97';
  }

  /** The board's asks as cards: how far each has got, and how hard it is pressing. */
  protected readonly objectiveCards = computed(() =>
    this.asked().map(o => {
      const met = o.outcome === 'met';
      const missed = o.outcome === 'missed';
      // a place objective is measured against the place; a money one against the money
      const progress = met ? 100
        : missed ? 100
        : o.result != null && o.target > 0 ? Math.max(4, Math.min(100, Math.round((o.result / o.target) * 100)))
        : 8;
      const colour = met ? '#3DD9C1' : missed ? '#FF8C97' : progress >= 70 ? '#3DD9C1' : progress >= 40 ? '#F5B83D' : '#FFA27A';
      const priority = o.kind === 'league' ? 'HIGH' : o.kind === 'finance' ? 'HIGH' : 'MEDIUM';
      const tint: Record<string, [string, string]> = {
        HIGH: ['rgba(255,107,122,.15)', '#FF8C97'], MEDIUM: ['rgba(245,184,61,.15)', '#F5B83D'],
      };
      return {
        id: o.id, title: o.text, detail: o.detail || o.name,
        status: met ? 'Done' : missed ? 'Missed' : o.resultText ?? 'Open',
        progress, colour, priority, priorityBg: tint[priority][0], priorityFg: tint[priority][1],
      };
    }));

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

  /**
   * What stands behind the team. The career has no stadium or training-ground levels, so what is
   * shown is what it does have: the staff you employ, at the quality they are, plus the ground
   * itself and the scouting network.
   */
  protected readonly facilities = computed(() => {
    const pips = (q: number) => Math.max(1, Math.min(5, Math.round(q / 20)));
    const colour = (level: number) => level >= 4 ? '#3DD9C1' : level === 3 ? '#F5B83D' : '#FFA27A';
    const rows = this.staff().map(r => {
      const level = pips(r.quality);
      return { key: r.title, sub: `${r.have} of ${r.have + r.room} · quality ${Math.round(r.quality)}`, level, colour: colour(level) };
    });
    const f = this.club()?.finances;
    if (f) {
      const level = pips(Math.min(100, (f.stadium / 60000) * 100));
      rows.push({ key: 'The ground', sub: `${f.stadium.toLocaleString('en-GB')} seats · ${money(f.ticket)} a ticket`, level, colour: colour(level) });
    }
    return rows.slice(0, 6);
  });
  protected readonly history = signal<SeasonFinance[]>([]);
  protected readonly inbox = signal<Message[]>([]);
  protected readonly money = money;
  protected readonly ordinal = ordinal;
  protected readonly day = day;
  protected readonly season = computed(() => this.state.info()?.season ?? '');

  /** Everything still being asked of you, league first, then the cups and Europe. */
  protected readonly asked = computed(() =>
    (this.club()?.board.objectives ?? []).filter(o => o.outcome !== 'superseded'));

  /** What was asked before the league changed shape under it, kept so the season reads straight. */
  protected readonly superseded = computed(() =>
    (this.club()?.board.objectives ?? []).filter(o => o.outcome === 'superseded'));

  protected kindName(kind: string): string {
    return kind === 'league' ? 'League' : kind === 'cup' ? 'Cup' : kind === 'finance' ? 'Money' : 'Europe';
  }

  /** What the board itself has said, which is the letter on the desk rather than the whole inbox. */
  protected readonly letters = computed(() =>
    this.inbox().filter(m => m.kind === 'board' || m.kind === 'finance').slice(0, 8));

  protected moodClass(confidence: number): string {
    return confidence >= 60 ? 'good' : confidence >= 25 ? 'warn' : 'bad';
  }

  protected readonly sponsors = signal<SponsorsView | null>(null);
  protected readonly fans = signal<FansView | null>(null);
  protected readonly press = signal<PressView | null>(null);
  protected readonly busy = signal(false);
  /** A crowd reads with thousands separated, as money does. */
  protected readonly crowd = (n: number) => n.toLocaleString('en-GB');
  /** What you are about to charge, which starts at what you already charge. */
  protected price = 0;

  protected async load() {
    const [club, history, inbox, sponsors, fans, press, staff] = await Promise.all([
      this.api.club(), this.api.clubFinances(), this.api.inbox(), this.api.sponsors(), this.api.fans(),
      this.api.press(), this.api.staff().catch(() => null),
    ]);
    // what stands behind the team: the staff you employ, for the facilities card
    this.staff.set((staff?.roles ?? []).map(r => ({ role: r.role, title: r.title, quality: r.quality, have: r.have, room: r.room })));
    this.press.set(press);
    this.club.set(club);
    this.history.set(history);
    this.inbox.set(inbox);
    this.sponsors.set(sponsors);
    this.fans.set(fans);
    if (fans) this.price = fans.ticket;
  }

  /** Answers them. Three rooms were listening and they hear different things. */
  protected async say(id: number, line: string) {
    this.busy.set(true);
    try {
      await this.notify.guard(async () => {
        const r = await this.api.say(id, line);
        this.notify.info(r.printed ?? 'It is in the papers.');
        await this.load();
      });
    } finally {
      this.busy.set(false);
    }
  }

  /** Sets what a ticket costs. They notice being gouged far more than being given a discount. */
  protected async setPrice() {
    this.busy.set(true);
    try {
      await this.notify.guard(async () => {
        const r = await this.api.setTicketPrice(Math.round(this.price));
        this.notify.info(r.message);
        await this.load();
      });
    } finally {
      this.busy.set(false);
    }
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
