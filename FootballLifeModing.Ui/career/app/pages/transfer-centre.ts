import { Component, computed, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Crest } from '@ui/shared/crest';
import { debounce } from '@ui/shared/debounce';
import { money } from '../core/format';
import { TransferCentreQuery, TransferCentreView, TransferDeal } from '../core/models';
import { CareerPage } from '../shared/career-page';
import { PageHead } from '../shared/page-head';
import { PlayerCardView } from '../shared/player-card';

const TYPES = [{ key: '', name: 'All' }, { key: 'Transfer', name: 'Transfers' }, { key: 'Loan', name: 'Loans' }, { key: 'Free', name: 'Free' }];
const LINES = ['GK', 'DEF', 'MID', 'ATT'];

/**
 * The Transfer Centre (CareerGame.TransferCentre.cs): every move in the world in one window. The
 * biggest five stand at the top as cards; the rest are a table that a confederation, a country
 * and a league narrow, and the side panels say where the money went.
 */
@Component({
  selector: 'fl-transfer-centre',
  imports: [Crest, FormsModule, PageHead, PlayerCardView],
  template: `
    <div class="screen tc">
      <fl-page-head eyebrow="Transfers · {{ v()?.periodLabel ?? '' }}" heading="Transfer Centre"
                    text="Every deal done around the world this window. Narrow it to a confederation, a country or a league.">
        @if (v(); as v) {
          @if (v.window) {
            <span class="pill good"><i class="dot"></i>{{ v.window }} open · {{ v.daysLeft }} days left</span>
          } @else {
            <span class="pill">Window closed</span>
          }
          <select class="period" [ngModel]="v.period" (ngModelChange)="set({ period: $event })" aria-label="Window">
            @for (p of v.periods; track p.key) { <option [value]="p.key">{{ p.label }}</option> }
          </select>
        }
      </fl-page-head>

      @if (v(); as v) {
        <div class="kpis">
          <div class="kpi"><span class="eyebrow">Spent in {{ scopeName() }}</span><b class="gold">{{ big(v.summary.spent) }}</b><small>{{ v.summary.paid.toLocaleString('en-GB') }} paid transfers</small></div>
          <div class="kpi"><span class="eyebrow">Deals done</span><b>{{ v.summary.deals.toLocaleString('en-GB') }}</b><small>{{ v.summary.loans }} loans · {{ v.summary.free }} free</small></div>
          <div class="kpi"><span class="eyebrow">Average fee</span><b>{{ big(v.summary.average) }}</b><small>across paid transfers</small></div>
          <div class="kpi"><span class="eyebrow">Record this window</span><b>{{ v.summary.record ? big(v.summary.record.fee) : '—' }}</b>
            <small>{{ v.summary.record ? v.summary.record.player + ' → ' + v.summary.record.to.name : 'no fee paid yet' }}</small></div>
        </div>

        @if (v.headlines.length) {
          <div class="sec-head"><h2>Headline deals</h2><span>The biggest fees in {{ scopeName() }}</span></div>
          <div class="headlines" [class.few]="v.headlines.length < 3">
            @for (d of v.headlines; track d.id; let i = $index) {
              <button class="deal" [class.hero]="i === 0" [attr.data-fee]="big(d.fee)" [style.--tint]="tints[i]" (click)="selected.set(d.playerId)">
                <div class="top">
                  <span class="rank">#{{ i + 1 }}{{ i === 0 ? ' · Biggest deal' : '' }}</span>
                  <span class="tags">
                    @for (t of d.tags.slice(0, i === 0 ? 4 : 2); track t) {
                      <span class="tag" [class.gold]="t.endsWith('record') || t === 'Your club'" [class.purple]="t === 'Wonderkid'" [class.info]="t.includes('→')">{{ t }}</span>
                    }
                  </span>
                </div>
                <div class="who">
                  <div class="name">{{ d.player }}</div>
                  <div class="meta"><span class="pos {{ d.line }}">{{ d.position }}</span>{{ d.age }} yrs{{ d.nation ? ' · ' + d.nation : '' }} · level {{ d.level }}</div>
                </div>
                <div class="route">
                  @if (d.from; as f) {
                    <span class="club"><fl-crest kind="clubs" [id]="f.id" [name]="f.name" /><span>{{ f.name }}<small>{{ f.country }}</small></span></span>
                  } @else {
                    <span class="club"><span>Free agent</span></span>
                  }
                  <svg class="arrow" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.5" stroke-linecap="round"><path d="M4 12h15M13 6l6 6-6 6"/></svg>
                  <span class="club"><fl-crest kind="clubs" [id]="d.to.id" [name]="d.to.name" /><span>{{ d.to.name }}<small>{{ d.to.country }}</small></span></span>
                </div>
                <div class="fee"><span class="num">{{ big(d.fee) }}</span><span class="when">{{ short(d.date) }}</span></div>
              </button>
            }
          </div>
        }

        <div class="body">
          <section class="card list">
            <div class="filters">
              <div class="conf">
                <button [class.on]="!q().confederation" (click)="set({ confederation: undefined, country: undefined, league: undefined })">World</button>
                @for (c of v.confederations; track c.key) {
                  <button [class.on]="q().confederation === c.key" [disabled]="!c.deals"
                          (click)="set({ confederation: c.key, country: undefined, league: undefined })">{{ c.name }}<small>{{ c.deals }}</small></button>
                }
              </div>
              <div class="row">
                <select [ngModel]="q().country ?? ''" (ngModelChange)="set({ country: $event ? +$event : undefined, league: undefined })" aria-label="Country">
                  <option value="">{{ q().confederation ? 'All of ' + q().confederation : 'All countries' }}</option>
                  @for (c of v.countries; track c.key) { <option [value]="c.key">{{ c.name }} ({{ c.deals }})</option> }
                </select>
                <select [ngModel]="q().league ?? ''" (ngModelChange)="set({ league: $event ? +$event : undefined })" [disabled]="!q().country" aria-label="League">
                  <option value="">{{ q().country ? 'All leagues' : 'Pick a country first' }}</option>
                  @for (l of v.leagues; track l.key) { <option [value]="l.key">{{ l.name }} ({{ l.deals }})</option> }
                </select>
                <div class="seg">
                  @for (t of types; track t.key) { <button [class.on]="(q().type ?? '') === t.key" (click)="set({ type: t.key || undefined })">{{ t.name }}</button> }
                </div>
                <div class="seg">
                  @for (l of lines; track l) { <button [class.on]="q().line === l" (click)="set({ line: q().line === l ? undefined : l })">{{ l }}</button> }
                </div>
                <input type="search" placeholder="Player or club" [ngModel]="search()" (ngModelChange)="typed($event)" aria-label="Search" />
                <label class="toggle" [class.on]="q().mine"><input type="checkbox" [ngModel]="q().mine ?? false" (ngModelChange)="set({ mine: $event || undefined })" />My club</label>
              </div>
              @if (chips().length) {
                <div class="active">
                  @for (c of chips(); track c.label) { <span class="chipx">{{ c.label }}<button (click)="set(c.clear)" aria-label="Remove">×</button></span> }
                  <button class="clear" (click)="clearAll()">Clear all</button>
                </div>
              }
            </div>
            <div class="tablewrap">
              <table>
                <thead><tr>
                  @for (c of cols; track c.key) {
                    <th [class.r]="c.right" [class.sorted]="sort() === c.key" (click)="c.key && sortBy(c.key)">
                      {{ c.name }}@if (c.key) {<span class="s">{{ sort() === c.key ? (q().asc ? '↑' : '↓') : '↕' }}</span>}
                    </th>
                  }
                </tr></thead>
                <tbody>
                  @for (d of v.rows; track d.id) {
                    <tr [class.yours]="d.yours" [class.picked]="selected() === d.playerId" (click)="selected.set(d.playerId)">
                      <td class="date">{{ short(d.date) }}</td>
                      <td><div class="pl"><span class="pos {{ d.line }}">{{ d.position }}</span><div><b>{{ d.player }}</b><small>{{ d.age }}{{ d.nation ? ' · ' + d.nation : '' }}</small></div></div></td>
                      <td>@if (d.from; as f) { <div class="cl"><fl-crest kind="clubs" [id]="f.id" [name]="f.name" /><span>{{ f.name }}<small>{{ f.league ?? f.country }}</small></span></div> } @else { <span class="faint">Free agent</span> }</td>
                      <td class="arr">→</td>
                      <td><div class="cl"><fl-crest kind="clubs" [id]="d.to.id" [name]="d.to.name" /><span>{{ d.to.name }}<small>{{ d.to.league ?? d.to.country }}</small></span></div></td>
                      <td><span class="type {{ d.type }}">{{ d.type }}</span></td>
                      <td class="r lvl">{{ d.level }}</td>
                      <td class="r"><div class="feecell">
                        <span class="num" [class.big]="d.fee >= v.topFee * .4 && d.fee > 0">{{ d.type === 'Transfer' ? money(d.fee) : d.type === 'Loan' ? 'Loan' : 'Free' }}</span>
                        <span class="bar"><i [style.width.%]="v.topFee ? Math.max(2, d.fee / v.topFee * 100) : 2"></i></span>
                      </div></td>
                    </tr>
                  } @empty {
                    <tr><td colspan="8" class="empty">No transfers match these filters.</td></tr>
                  }
                </tbody>
              </table>
            </div>
            <div class="foot">
              <span>{{ v.total ? 'Showing ' + ((v.page - 1) * 25 + 1) + '–' + Math.min(v.page * 25, v.total) + ' of ' + v.total.toLocaleString('en-GB') + ' deals' : '0 deals' }}</span>
              <div class="pager">
                <button [disabled]="v.page <= 1" (click)="go(v.page - 1)">‹</button>
                @for (p of pageList(); track $index) {
                  @if (p === 0) { <button disabled>…</button> } @else { <button [class.on]="p === v.page" (click)="go(p)">{{ p }}</button> }
                }
                <button [disabled]="v.page >= v.pages" (click)="go(v.page + 1)">›</button>
              </div>
            </div>
          </section>

          <aside class="side">
            @if (selected(); as id) {
              <section class="card cardslot">
                <button class="close" (click)="selected.set(null)" aria-label="Close">×</button>
                <fl-player-card [playerId]="id" />
              </section>
            }
            <section class="card">
              <h3>Spending by league <small>{{ scopeName() }}</small></h3>
              <div class="bars">
                @for (b of v.byLeague; track b.id; let first = $first) {
                  <div class="b"><span>{{ b.name }}</span><b>{{ big(b.spent) }}</b>
                    <div class="track"><i [class.lead]="first" [style.width.%]="b.spent / v.byLeague[0].spent * 100"></i></div></div>
                } @empty { <span class="faint">Nothing spent yet</span> }
              </div>
            </section>
            <section class="card">
              <h3>Net spend <small>top clubs</small></h3>
              <div class="net">
                @for (n of v.net; track n.club.id) {
                  <div class="n"><fl-crest kind="clubs" [id]="n.club.id" [name]="n.club.name" /><span>{{ n.club.name }}</span>
                    <b [class.neg]="n.net < 0" [class.pos]="n.net > 0">{{ n.net < 0 ? '−' : '+' }}{{ big(Math.abs(n.net)) }}</b></div>
                } @empty { <span class="faint">No fees paid yet</span> }
              </div>
            </section>
            <section class="card">
              <h3>Deal mix</h3>
              @if (v.summary.deals) {
                <div class="mix">
                  <i class="t" [style.flex]="v.summary.paid"></i><i class="l" [style.flex]="v.summary.loans"></i><i class="f" [style.flex]="v.summary.free"></i>
                </div>
              }
              <div class="legend"><span class="t">Transfers {{ v.summary.paid }}</span><span class="l">Loans {{ v.summary.loans }}</span><span class="f">Free {{ v.summary.free }}</span></div>
            </section>
          </aside>
        </div>
      }
    </div>
  `,
  styles: `
    /* .screen is a fixed-height grid; this one is a long read, so it scrolls in itself */
    .tc { display: flex; flex-direction: column; gap: 22px; overflow-y: auto; padding-bottom: 24px; }
    .tc > * { flex: none; }
    .eyebrow { font: 600 11px var(--body-font); letter-spacing: .14em; text-transform: uppercase; color: var(--faint); }
    .faint { color: var(--faint); }
    .pill { display: inline-flex; align-items: center; gap: 6px; padding: 5px 11px; border-radius: 999px; font: 600 12px var(--body-font);
      background: var(--fill); border: 1px solid var(--line-strong); color: var(--muted); white-space: nowrap; }
    .pill.good { background: var(--good-soft); border-color: transparent; color: var(--good); }
    .dot { width: 7px; height: 7px; border-radius: 50%; background: currentColor; }
    select, input[type=search] { font: 500 13px var(--body-font); color: var(--text); background: var(--panel-2); border: 1px solid var(--line-strong);
      border-radius: var(--radius); padding: 0 12px; height: 38px; outline: none; }
    select:focus, input:focus { border-color: var(--accent-line); }
    select:disabled { opacity: .5; }
    .period { margin-left: 8px; }

    .kpis { display: grid; grid-template-columns: repeat(4, 1fr); gap: 1px; background: var(--line); border-radius: var(--card-radius); overflow: hidden; box-shadow: var(--card-shadow); }
    .kpi { background: var(--panel-2); padding: 14px 18px; display: grid; gap: 2px; min-width: 0; }
    .kpi b { font: 700 28px/1.1 var(--heading); }
    .kpi b.gold { color: var(--accent); }
    .kpi small { color: var(--faint); font-size: 12px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }

    .sec-head { display: flex; align-items: baseline; justify-content: space-between; margin-bottom: -10px; gap: 10px; flex-wrap: wrap; }
    .sec-head h2 { margin: 0; font: 700 22px var(--heading); }
    .sec-head span { color: var(--faint); font-size: 12px; }
    .headlines { display: grid; grid-template-columns: 1.35fr 1fr 1fr; gap: 14px; }
    .headlines.few { grid-template-columns: 1.35fr 1fr; }
    .deal { all: unset; box-sizing: border-box; position: relative; overflow: hidden; border-radius: var(--card-radius); background: var(--card-face);
      box-shadow: var(--card-shadow); border: 1px solid var(--line); padding: 18px; cursor: pointer; display: flex; flex-direction: column; gap: 12px;
      transition: transform .15s, border-color .15s; min-width: 0; }
    .deal:hover, .deal:focus-visible { transform: translateY(-2px); border-color: var(--line-strong); }
    .deal::before { content: ""; position: absolute; inset: 0; background: radial-gradient(120% 90% at 100% 0%, var(--tint) 0%, transparent 60%); pointer-events: none; }
    .deal > * { position: relative; }
    .deal.hero { grid-row: span 2; padding: 26px; justify-content: space-between; min-height: 330px; border-color: var(--accent-line);
      background: linear-gradient(160deg, #1c2440 0%, #10162a 55%, #0b1020 100%); }
    .deal.hero::after { content: attr(data-fee); position: absolute; right: -10px; bottom: -34px; font: 800 150px/1 var(--heading); color: rgba(245, 184, 61, .06); pointer-events: none; }
    .top { display: flex; justify-content: space-between; gap: 8px; align-items: center; }
    .rank { font: 800 13px var(--heading); color: var(--faint); letter-spacing: .1em; text-transform: uppercase; }
    .hero .rank { color: var(--accent); }
    .tags { display: flex; gap: 6px; flex-wrap: wrap; justify-content: flex-end; }
    .tag { padding: 3px 9px; border-radius: 999px; font: 700 10.5px var(--body-font); letter-spacing: .06em; text-transform: uppercase; background: var(--fill); color: var(--muted); white-space: nowrap; }
    .tag.gold { background: var(--accent); color: var(--accent-ink); }
    .tag.purple { background: var(--purple-soft); color: var(--purple); }
    .tag.info { background: var(--info-soft); color: var(--info); }
    .name { font: 700 22px/1.1 var(--heading); }
    .hero .name { font-size: 44px; font-weight: 800; }
    .meta { color: var(--muted); font-size: 12.5px; margin-top: 4px; display: flex; gap: 8px; align-items: center; flex-wrap: wrap; }
    .pos { display: inline-block; min-width: 34px; text-align: center; padding: 2px 6px; border-radius: 6px; font: 700 11px var(--heading); letter-spacing: .04em; }
    .pos.GK { background: var(--warning-soft); color: var(--accent-2); }
    .pos.DEF { background: var(--info-soft); color: var(--info); }
    .pos.MID { background: var(--good-soft); color: var(--good); }
    .pos.ATT { background: var(--danger-soft); color: var(--pink); }
    .route { display: flex; align-items: center; gap: 10px; min-width: 0; }
    .route .club { display: flex; align-items: center; gap: 8px; min-width: 0; --crest-size: 30px; }
    .route .club > span { white-space: nowrap; overflow: hidden; text-overflow: ellipsis; font-weight: 600; font-size: 13px; }
    .route small { display: block; color: var(--faint); font-size: 11px; font-weight: 500; }
    .arrow { width: 18px; height: 18px; color: var(--accent); flex: none; }
    .hero .route { gap: 16px; }
    .hero .route .club { --crest-size: 52px; }
    .hero .route .club > span { font-size: 16px; }
    .hero .arrow { width: 28px; height: 28px; }
    .fee { display: flex; align-items: baseline; justify-content: space-between; gap: 10px; }
    .fee .num { font: 800 30px/1 var(--heading); color: var(--accent); }
    .hero .fee .num { font-size: 64px; }
    .when { color: var(--faint); font-size: 12px; }

    .body { display: grid; grid-template-columns: minmax(0, 1fr) 320px; gap: 18px; align-items: start; }
    .card { background: var(--card-face); border: 1px solid var(--line); border-radius: var(--card-radius); box-shadow: var(--card-shadow); }
    .filters { padding: 14px 16px 12px; border-bottom: 1px solid var(--line); display: grid; gap: 12px; }
    .conf { display: flex; gap: 6px; flex-wrap: wrap; }
    .conf button { font: 700 13px var(--heading); letter-spacing: .05em; padding: 7px 13px; border-radius: 999px; border: 1px solid var(--line-strong);
      background: transparent; color: var(--muted); cursor: pointer; display: inline-flex; gap: 7px; align-items: center; text-transform: uppercase; }
    .conf button small { font: 600 11px var(--body-font); color: var(--faint); }
    .conf button:hover:not(:disabled) { background: var(--hover); color: var(--text); }
    .conf button:disabled { opacity: .4; cursor: default; }
    .conf button.on { background: var(--accent); color: var(--accent-ink); border-color: transparent; }
    .conf button.on small { color: rgba(26, 18, 5, .7); }
    .row { display: flex; gap: 10px; flex-wrap: wrap; align-items: center; }
    .row select { min-width: 160px; max-width: 240px; }
    .seg { display: inline-flex; background: var(--panel-2); border: 1px solid var(--line-strong); border-radius: var(--radius); padding: 3px; height: 38px; }
    .seg button { border: 0; background: transparent; color: var(--muted); font: 600 12.5px var(--body-font); padding: 0 11px; border-radius: 9px; cursor: pointer; }
    .seg button.on { background: var(--panel-3); color: var(--text); box-shadow: inset 0 0 0 1px var(--line-strong); }
    input[type=search] { width: 200px; }
    .toggle { display: inline-flex; align-items: center; gap: 8px; color: var(--muted); font-size: 13px; cursor: pointer; margin-left: auto; }
    .toggle input { accent-color: var(--accent); width: 16px; height: 16px; }
    .toggle.on { color: var(--accent-2); }
    .active { display: flex; gap: 6px; flex-wrap: wrap; align-items: center; }
    .chipx { display: inline-flex; gap: 6px; align-items: center; padding: 3px 6px 3px 10px; border-radius: 999px; background: var(--accent-soft); color: var(--accent-2); font: 600 12px var(--body-font); }
    .chipx button { border: 0; background: rgba(0, 0, 0, .25); color: inherit; width: 18px; height: 18px; border-radius: 50%; cursor: pointer; line-height: 1; }
    .clear { border: 0; background: none; color: var(--faint); font: 600 12px var(--body-font); cursor: pointer; text-decoration: underline; }

    .tablewrap { overflow-x: auto; }
    table { width: 100%; border-collapse: collapse; min-width: 760px; }
    th { text-align: left; font: 600 11px var(--body-font); letter-spacing: .1em; text-transform: uppercase; color: var(--faint); padding: 11px 12px;
      border-bottom: 1px solid var(--line); cursor: pointer; white-space: nowrap; user-select: none; }
    th.r, td.r { text-align: right; }
    th .s { opacity: .35; margin-left: 4px; }
    th.sorted { color: var(--accent); }
    th.sorted .s { opacity: 1; }
    td { padding: 9px 12px; border-bottom: 1px solid var(--row-line); vertical-align: middle; }
    tbody tr { cursor: pointer; }
    tbody tr:hover { background: var(--hover); }
    tbody tr.yours { background: var(--yours-row); box-shadow: inset 3px 0 0 var(--accent); }
    tbody tr.picked { background: var(--accent-soft); }
    td.date { color: var(--faint); white-space: nowrap; }
    .pl { display: flex; align-items: center; gap: 10px; }
    .pl b { font: 700 15px var(--heading); }
    .pl small, .cl small { display: block; color: var(--faint); font-size: 11.5px; }
    .cl { display: flex; align-items: center; gap: 8px; --crest-size: 24px; }
    .cl > span { font-weight: 600; font-size: 13px; }
    .arr { color: var(--faint); }
    .type { font: 700 10.5px var(--body-font); letter-spacing: .06em; text-transform: uppercase; padding: 3px 8px; border-radius: 999px; }
    .type.Transfer { background: var(--fill); color: var(--muted); }
    .type.Loan { background: var(--purple-soft); color: var(--purple); }
    .type.Free { background: var(--good-soft); color: var(--good); }
    .lvl { font: 700 16px var(--heading); }
    .feecell { display: flex; flex-direction: column; align-items: flex-end; gap: 4px; }
    .feecell .num { font: 700 17px var(--heading); }
    .feecell .num.big { color: var(--accent); }
    .feecell .bar { width: 90px; height: 3px; border-radius: 2px; background: var(--panel-3); overflow: hidden; }
    .feecell .bar i { display: block; height: 100%; background: linear-gradient(90deg, var(--accent-lip), var(--accent-2)); }
    .empty { padding: 50px 20px; text-align: center; color: var(--faint); }
    .foot { display: flex; justify-content: space-between; align-items: center; padding: 12px 14px; color: var(--faint); font-size: 12.5px; gap: 10px; flex-wrap: wrap; }
    .pager { display: flex; gap: 4px; }
    .pager button { min-width: 32px; height: 30px; border-radius: 8px; border: 1px solid var(--line-strong); background: transparent; color: var(--muted); font: 600 12px var(--body-font); cursor: pointer; }
    .pager button.on { background: var(--accent); color: var(--accent-ink); border-color: transparent; }
    .pager button:disabled { opacity: .35; cursor: default; }

    .side { display: grid; gap: 14px; min-width: 0; }
    .side .card { padding: 16px; }
    .cardslot { position: relative; padding: 8px !important; }
    .close { position: absolute; right: 10px; top: 10px; z-index: 2; border: 0; background: var(--panel-3); color: var(--muted); width: 26px; height: 26px; border-radius: 50%; cursor: pointer; }
    h3 { margin: 0 0 12px; font: 700 17px var(--heading); display: flex; justify-content: space-between; align-items: baseline; gap: 8px; }
    h3 small { font: 500 11.5px var(--body-font); color: var(--faint); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .bars { display: grid; gap: 9px; }
    .b { display: grid; grid-template-columns: 1fr auto; gap: 2px 10px; font-size: 12.5px; }
    .b span { color: var(--muted); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .b b { font: 700 14px var(--heading); }
    .track { grid-column: 1 / -1; height: 6px; border-radius: 3px; background: var(--panel-3); overflow: hidden; }
    .track i { display: block; height: 100%; border-radius: 3px; background: var(--info); }
    .track i.lead { background: var(--accent); }
    .net { display: grid; gap: 8px; }
    .n { display: flex; align-items: center; gap: 9px; font-size: 13px; --crest-size: 22px; }
    .n span { flex: 1; font-weight: 600; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .n b { font: 700 15px var(--heading); }
    .n b.neg { color: var(--pink); }
    .n b.pos { color: var(--good); }
    .mix { display: flex; height: 10px; border-radius: 5px; overflow: hidden; gap: 2px; margin-bottom: 10px; }
    .mix i { display: block; height: 100%; min-width: 2px; }
    .t { --c: var(--accent); } .l { --c: var(--purple); } .f { --c: var(--good); }
    .mix i { background: var(--c); }
    .legend { display: flex; gap: 14px; flex-wrap: wrap; font-size: 12px; color: var(--muted); }
    .legend span::before { content: ""; display: inline-block; width: 8px; height: 8px; border-radius: 2px; margin-right: 6px; background: var(--c); }

    @media (max-width: 1180px) {
      .body { grid-template-columns: 1fr; }
      .headlines { grid-template-columns: 1fr 1fr; }
      .deal.hero { grid-column: 1 / -1; grid-row: auto; min-height: 260px; }
    }
    @media (max-width: 720px) {
      .kpis { grid-template-columns: 1fr 1fr; }
      .headlines { grid-template-columns: 1fr; }
      .hero .name { font-size: 34px; }
      .hero .fee .num { font-size: 48px; }
      .toggle { margin-left: 0; }
    }
  `,
})
export class TransferCentrePage extends CareerPage {
  protected readonly types = TYPES;
  protected readonly lines = LINES;
  protected readonly money = money;
  protected readonly Math = Math;
  protected readonly tints = ['rgba(245,184,61,.22)', 'rgba(90,169,255,.2)', 'rgba(139,124,255,.2)', 'rgba(61,217,193,.18)', 'rgba(255,92,108,.18)'];
  protected readonly cols = [
    { key: 'date', name: 'Date', right: false }, { key: 'player', name: 'Player', right: false }, { key: 'from', name: 'From', right: false },
    { key: '', name: '', right: false }, { key: 'to', name: 'To', right: false }, { key: '', name: 'Type', right: false },
    { key: '', name: 'Lvl', right: true }, { key: 'fee', name: 'Fee', right: true },
  ];

  protected readonly v = signal<TransferCentreView | null>(null);
  protected readonly q = signal<TransferCentreQuery>({});
  protected readonly search = signal('');
  protected readonly selected = signal<number | null>(null);
  protected readonly sort = computed(() => this.q().sort ?? 'fee');

  /** The part of the world the numbers are about, as the screen says it. */
  protected readonly scopeName = computed(() => {
    const v = this.v(), q = this.q();
    if (q.league) return v?.leagues.find(l => +l.key === q.league)?.name ?? 'this league';
    if (q.country) return v?.countries.find(c => +c.key === q.country)?.name ?? 'this country';
    return q.confederation ?? 'the world';
  });

  protected readonly chips = computed(() => {
    const q = this.q(), v = this.v();
    const out: { label: string; clear: Partial<TransferCentreQuery> }[] = [];
    if (q.confederation) out.push({ label: q.confederation, clear: { confederation: undefined, country: undefined, league: undefined } });
    if (q.country) out.push({ label: v?.countries.find(c => +c.key === q.country)?.name ?? 'Country', clear: { country: undefined, league: undefined } });
    if (q.league) out.push({ label: v?.leagues.find(l => +l.key === q.league)?.name ?? 'League', clear: { league: undefined } });
    if (q.type) out.push({ label: q.type === 'Free' ? 'Free transfers' : q.type + 's', clear: { type: undefined } });
    if (q.line) out.push({ label: q.line, clear: { line: undefined } });
    if (q.q) out.push({ label: `“${q.q}”`, clear: { q: undefined } });
    if (q.mine) out.push({ label: 'My club', clear: { mine: undefined } });
    return out;
  });

  /** 1 … 4 5 6 … 20, with 0 standing for the gaps. */
  protected readonly pageList = computed(() => {
    const v = this.v();
    if (!v) return [];
    const out: number[] = [];
    let prev = 0;
    for (let p = 1; p <= v.pages; p++) {
      if (p !== 1 && p !== v.pages && Math.abs(p - v.page) > 1) continue;
      if (p - prev > 1) out.push(0);
      out.push(p);
      prev = p;
    }
    return out;
  });

  private readonly searchLater = debounce(() => this.set({ q: this.search().trim() || undefined }), 250);

  protected async load() {
    const v = await this.api.transferCentre(this.q());
    this.v.set(v);
    // the window it opened on is the one the next question is about
    if (!this.q().period) this.q.update(q => ({ ...q, period: v.period }));
  }

  protected set(patch: Partial<TransferCentreQuery>) {
    this.q.update(q => ({ ...q, ...patch, page: 'page' in patch ? patch.page : 1 }));
    if ('q' in patch && !patch.q) this.search.set('');
    void this.notify.guard(() => this.load());
  }

  protected typed(text: string) {
    this.search.set(text);
    this.searchLater();
  }

  protected clearAll() {
    this.search.set('');
    this.q.set({ period: this.q().period });
    void this.notify.guard(() => this.load());
  }

  protected sortBy(key: string) {
    const q = this.q();
    const asc = (q.sort ?? 'fee') === key ? !q.asc : ['player', 'from', 'to'].includes(key);
    this.set({ sort: key, asc });
  }

  protected go(page: number) {
    this.set({ page });
  }

  /** €138m, €42.5m, €850k — the fee as a headline says it. */
  protected big(v: number) {
    if (v >= 1_000_000_000) return `€${(v / 1_000_000_000).toFixed(2)}bn`;
    if (v >= 100_000_000) return `€${Math.round(v / 1_000_000)}m`;
    return money(v) || '€0';
  }

  protected short(iso: string) {
    return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { day: 'numeric', month: 'short' });
  }
}
