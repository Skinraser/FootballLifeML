import { Component, computed, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { day, money, ordinal } from '../core/format';
import { ClubView, Message, SeasonFinance, SponsorsView } from '../core/models';
import { BetweenJobs } from '../shared/between-jobs';
import { CareerPage } from '../shared/career-page';
import { PageHead } from '../shared/page-head';

/** The club: the board's confidence in you, what it expects, and the money behind it all. */
@Component({
  selector: 'fl-club',
  imports: [BetweenJobs, MatButtonModule, PageHead],
  template: `
    <div class="screen no-tabs board-screen">
      @if (state.info()?.managing === false) {
        <fl-between-jobs what="A club's books" />
      } @else if (club(); as c) {
        <div class="scroll-all">
          <fl-page-head eyebrow="Board & club" [heading]="'The ' + c.name + ' board'" tone="purple"
                        [text]="(state.info()?.manager ?? 'You') + ' · ' + c.competition + ' · ' + c.nation">
            <span class="chip" [class]="moodClass(c.board.confidence)">{{ c.board.mood }}</span>
          </fl-page-head>

          <div class="tiles three">
            <div class="tile rule-purple"><span>League objective</span><b class="words">{{ c.board.expectation }}</b>
              <small>@if (c.board.position) { Now {{ ordinal(c.board.position) }} of {{ c.board.clubs }} } @else { Not a match played yet }
                · squad ranks {{ ordinal(c.board.strengthRank) }} of {{ c.board.clubs }}</small></div>
            <div class="tile rule-good"><span>Board confidence</span><b [class.bad]="c.board.confidence < 25">{{ c.board.confidence }}<small class="of">/100</small></b>
              <div class="bar" [class.low]="c.board.confidence < 25" [class.good]="c.board.confidence >= 60"><i [style.width.%]="c.board.confidence"></i></div>
              <div class="scale"><span>Lost faith</span><span>Concerned</span><span>Delighted</span></div>
            </div>
            <div class="tile rule-accent"><span>Transfer budget</span><b class="accent">{{ money(c.finances.transferBudget) }}</b>
              <small>Wage bill {{ money(c.finances.wageBill) }} of {{ money(c.finances.wageBudget) }} a week</small></div>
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
                    {{ sp.total < sp.signed ? 'cut from' : 'up from' }} {{ money(sp.signed) }} by the division clauses</span>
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
    .two { display: grid; grid-template-columns: minmax(300px, 1fr) minmax(0, 1.2fr) minmax(0, 1fr); gap: 14px; align-items: start; }

    .tiles.three { grid-template-columns: repeat(3, minmax(0, 1fr)); }
    .tiles.three .tile b.words { font-size: 21px; }
    .tiles.three .tile .of { display: inline; margin: 0; font-size: 14px; color: var(--muted); }
    .tiles .bar { margin-top: 8px; }
    .scale { display: flex; justify-content: space-between; margin-top: 4px; font-size: 9.5px; text-transform: uppercase;
      letter-spacing: .08em; color: var(--faint); }

    /* the chairman writes on paper */
    .letters header { display: flex; flex-direction: column; }
    .letters .club { font: italic 700 23px var(--heading); text-transform: uppercase; }
    .letters .office { font: 600 10px 'Barlow', sans-serif; text-transform: uppercase; letter-spacing: .14em; color: var(--paper-muted); }
    .letters .to { margin: 0 0 2px; font-style: italic; }
    .letters .heading { margin: 0 0 10px; color: var(--paper-red); font: italic 700 17px var(--heading); text-transform: uppercase; letter-spacing: .04em; }
    .letters .letter { display: flex; gap: 14px; align-items: baseline; border-bottom: 1px dashed var(--paper-line); padding: 7px 0; }
    .letters .letter p { margin: 0; flex: 1; }
    .letters .when { font-family: var(--serif); font-size: 12.5px; color: var(--paper-muted); white-space: nowrap; }
    .letters .quiet { color: var(--paper-muted); font-style: italic; }
    .letters .from { margin-top: 20px; }

    .budget { display: block; font: italic 700 34px/1 var(--heading); }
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
    .objectives .where b { font: italic 700 15px var(--heading); text-transform: uppercase; letter-spacing: .02em; }
    .objectives .kind { align-self: start; font: 700 9.5px 'Barlow', sans-serif; text-transform: uppercase; letter-spacing: .1em;
      padding: 2px 7px; color: var(--accent-ink); background: var(--accent); }
    .objectives .kind.k-cup { background: var(--cyan); color: #04202a; }
    .objectives .kind.k-continental { background: var(--purple); color: #fff; }
    .objectives .kind.k-finance { background: var(--good); color: #052612; }

    .sponsors .offer-note { margin: 0 0 10px; }
    .sponsors .kind { display: inline-block; padding: 2px 7px; border-radius: 3px; background: var(--cyan); color: #04202a;
      font: 700 9px 'Barlow', sans-serif; text-transform: uppercase; letter-spacing: .08em; }
    .sponsors .offer { display: grid; grid-template-columns: 180px minmax(0, 1fr) 130px auto; gap: 14px; align-items: center;
      padding: 11px 0; border-top: 1px solid var(--line); }
    .sponsors .offer .who b { display: block; margin-top: 4px; font-size: 14px; }
    .sponsors .offer .who em { display: block; margin-top: 1px; font-size: 11px; color: var(--muted); font-style: normal; }
    .sponsors .offer .shape { font: italic 700 14px var(--heading); text-transform: uppercase; color: var(--accent); }
    .sponsors .offer .terms p { margin: 3px 0 0; font-size: 11.5px; color: var(--muted); line-height: 1.45; }
    .sponsors .offer .worth { text-align: right; }
    .sponsors .offer .worth b { font: italic 700 19px var(--heading); }
    .sponsors .offer .worth small { display: block; font-size: 10px; color: var(--muted); text-transform: uppercase; letter-spacing: .08em; }
    .sponsors .offer .worth .upto { display: block; margin-top: 2px; font-size: 11px; color: var(--good); }
    .sponsors .deal { display: grid; grid-template-columns: 180px minmax(0, 1fr) auto; gap: 14px; align-items: center;
      padding: 9px 0; border-top: 1px solid var(--line); }
    .sponsors .deal b { font-size: 13.5px; }
    .sponsors .deal em { display: block; margin-top: 1px; font-size: 11px; color: var(--muted); font-style: normal; }
    .sponsors .deal .paid { font: 600 13px 'Barlow', sans-serif; text-align: right; }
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
    .objectives .ask b.words { display: block; font: italic 800 20px/1.2 var(--heading); color: var(--text); }
    .objectives .detail { margin: 5px 0 0; font-size: 13px; color: var(--muted); }
    .objectives .detail.why { color: var(--warning); font-style: italic; }
    .objectives .how { display: flex; flex-direction: column; gap: 6px; align-items: flex-end; text-align: right; }
    .objectives .how small { font-size: 12px; color: var(--faint); }
    .objectives .chip.open { background: var(--panel-3); color: var(--muted); }
    .objectives li.met .ask b.words { color: var(--good); }
    .objectives li.missed .ask b.words { color: var(--loss); }

    @media (max-width: 1400px) { .two { grid-template-columns: minmax(0, 1fr); } }
    @media (max-width: 900px) { .objectives li { grid-template-columns: minmax(0, 1fr); } .objectives .how { align-items: flex-start; text-align: left; } }
  `,
})
export class ClubPage extends CareerPage {
  protected override readonly hints = '';
  protected readonly club = signal<ClubView | null>(null);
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

  protected async load() {
    const [club, history, inbox, sponsors] = await Promise.all([
      this.api.club(), this.api.clubFinances(), this.api.inbox(), this.api.sponsors(),
    ]);
    this.club.set(club);
    this.history.set(history);
    this.inbox.set(inbox);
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
