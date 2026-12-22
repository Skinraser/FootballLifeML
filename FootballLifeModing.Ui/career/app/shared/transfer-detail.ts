import { Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { NgTemplateOutlet } from '@angular/common';
import { MAT_DIALOG_DATA, MatDialog, MatDialogModule } from '@angular/material/dialog';
import { Notify } from '@ui/core/notify';
import { Crest } from '@ui/shared/crest';
import { CareerApi } from '../core/career-api';
import { bigMoney, money, shortDay } from '../core/format';
import { ClubMarketHistory, TransferClubDetail, TransferDeal, TransferLeagueDetail } from '../core/models';
import { Stepper } from './stepper';
import { openCareerDialog } from './dialogs';
import { PlayerCardView } from './player-card';
import { TeamLink } from './team-link';
import { feeWord, reasonWord, stageWord } from './transfer-words';

/** What the Transfer Centre's popup shows: a deal, a league's window or a club's. */
export type TransferView =
  | { kind: 'deal'; deal: TransferDeal }
  | { kind: 'league'; id: number; name: string }
  | { kind: 'club'; id: number; name: string };

/** The windows a club popup can step through, newest first, as the Transfer Centre lists them. */
export interface TransferPeriodOption { key: string; label: string }

export interface TransferDetailData { view: TransferView; period: string; periods?: TransferPeriodOption[] }

/** The key the club popup uses for every window since the career began. */
const ALL = 'all';

/** Opens the popup on a deal, a league or a club of the window. */
export function openTransferDetail(dialog: MatDialog, view: TransferView, period: string, periods?: TransferPeriodOption[]) {
  return openCareerDialog<TransferDetailDialog, TransferDetailData, void>(dialog, TransferDetailDialog, { view, period, periods },
    { width: 'min(920px, 94vw)', maxHeight: '86vh', autoFocus: 'dialog' });
}

/**
 * The Transfer Centre's popup (docs/transfer-centre.md). One dialog, not three: a deal leads to
 * either club, a club to its league and to every deal it did, a league to its clubs. Each step
 * goes on a stack, so Back walks the same way home.
 */
@Component({
  selector: 'fl-transfer-detail',
  imports: [Crest, MatDialogModule, NgTemplateOutlet, PlayerCardView, Stepper, TeamLink],
  template: `
    <div class="bar">
      @if (stack().length > 1) { <button class="nav" (click)="back()">‹ Back</button> }
      <span class="crumb">{{ crumb() }}</span>
      <button class="nav close" mat-dialog-close aria-label="Close">×</button>
    </div>
    <mat-dialog-content>
      @switch (view().kind) {
        @case ('deal') {
          @if (deal(); as d) {
            <div class="deal-head">
              <div class="who">
                <div class="tags">
                  <span class="type {{ fellThrough(d) ? 'Fell' : d.type }}">{{ d.type }}</span>
                  @for (t of d.tags; track t) {
                    <span class="tag" [class.gold]="t.endsWith('record') || t === 'Your club'" [class.purple]="t === 'Wonderkid'" [class.info]="t.includes('→')">{{ t }}</span>
                  }
                </div>
                <h2>{{ d.player }}</h2>
                <div class="meta"><span class="pos {{ d.line }}">{{ d.position }}</span>{{ d.age }} yrs{{ d.nation ? ' · ' + d.nation : '' }} · {{ d.level === '?' ? 'not scouted' : 'level ' + d.level }}</div>
              </div>
              <div class="fee">
                @if (fellThrough(d)) {
                  <b class="struck">{{ d.fee ? big(d.fee) : 'Free' }}</b>
                  <small>{{ feeWord(d.stage, d.reason) }} · {{ day(d.date) }}</small>
                } @else {
                  <b>{{ d.type === 'Transfer' ? big(d.fee) : d.type === 'Loan' ? 'Loan' : 'Free' }}</b>
                  <small>{{ day(d.date) }}</small>
                }
              </div>
            </div>
            <div class="route">
              @if (d.from; as f) {
                <button class="side" (click)="go({ kind: 'club', id: f.id, name: f.name })">
                  <fl-crest kind="clubs" [id]="f.id" [flTeam]="f.id" [name]="f.name" />
                  <span><b>{{ f.name }}</b><small>{{ f.league ?? f.country }} · {{ f.country }}</small></span>
                </button>
              } @else {
                <div class="side none"><span><b>Free agent</b><small>no club</small></span></div>
              }
              @if (fellThrough(d)) {
                <svg class="arrow broken" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.5" stroke-linecap="round" aria-hidden="true"><path d="M4 12h5M14 12h5M13 6l6 6-6 6M10 8l3 8"/></svg>
              } @else {
                <svg class="arrow" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.5" stroke-linecap="round"><path d="M4 12h15M13 6l6 6-6 6"/></svg>
              }
              <button class="side" (click)="go({ kind: 'club', id: d.to.id, name: d.to.name })">
                <fl-crest kind="clubs" [id]="d.to.id" [flTeam]="d.to.id" [name]="d.to.name" />
                <span><b>{{ d.to.name }}</b><small>{{ d.to.league ?? d.to.country }} · {{ d.to.country }}</small></span>
              </button>
            </div>
            @if (fellThrough(d)) {
              <div class="whybox">
                <div><span class="stg">Stage</span><b>{{ stageWord(d.stage) }}</b></div>
                <div><span class="stg">Why</span><p>{{ whySentence(d) }}</p></div>
              </div>
              <div class="totals four">
                <div><span>Fee {{ feeWord(d.stage, d.reason) }}</span><b>{{ d.fee ? big(d.fee) : 'None' }}</b></div>
                <div><span>Wage offered</span><b>{{ d.wage ? money(d.wage) : '—' }}<small>/wk</small></b></div>
                <div><span>His club</span>@if (d.stage === 'seller') { <b class="neg">Said no</b> } @else { <b class="up">Agreed</b> }</div>
                <div><span>He</span>@if (d.stage === 'player') { <b class="neg">Said no</b> } @else if (d.stage === 'seller') { <b>Not asked</b> } @else { <b class="up">Agreed</b> }</div>
              </div>
            }
            <div class="card-slot"><fl-player-card [playerId]="d.playerId" /></div>
          }
        }
        @case ('league') {
          @if (league(); as l) {
            <div class="ent-head">
              <fl-crest kind="competitions" [id]="l.totals.id" [name]="l.totals.name" />
              <div><h2>{{ l.totals.name }}</h2><span class="sub">{{ l.totals.country }} · {{ l.totals.confederation }} · {{ l.periodLabel }}</span></div>
            </div>
            <ng-container [ngTemplateOutlet]="totalsTpl" [ngTemplateOutletContext]="{ $implicit: l.totals }" />
            <div class="two">
              <section><h3>Biggest buys</h3>
                @for (d of l.buys; track d.id) { <ng-container [ngTemplateOutlet]="dealTpl" [ngTemplateOutletContext]="{ $implicit: d, other: d.from, dir: 'from' }" /> }
                @empty { <p class="empty">No fees paid.</p> }
              </section>
              <section><h3>Biggest sales</h3>
                @for (d of l.sales; track d.id) { <ng-container [ngTemplateOutlet]="dealTpl" [ngTemplateOutletContext]="{ $implicit: d, other: d.to, dir: 'to' }" /> }
                @empty { <p class="empty">No fees taken in.</p> }
              </section>
            </div>
            <h3>Clubs</h3>
            <table>
              <thead><tr><th>Club</th><th class="r">Spent</th><th class="r">Received</th><th class="r">Net</th><th class="r">In</th><th class="r">Out</th></tr></thead>
              <tbody>
                @for (c of l.clubs; track c.club.id) {
                  <tr (click)="go({ kind: 'club', id: c.club.id, name: c.club.name })">
                    <td><span class="cl"><fl-crest kind="clubs" [id]="c.club.id" [flTeam]="c.club.id" [name]="c.club.name" />{{ c.club.name }}</span></td>
                    <td class="r">{{ big(c.spent) }}</td><td class="r">{{ big(c.received) }}</td>
                    <td class="r net" [class.neg]="c.net < 0" [class.up]="c.net > 0">{{ signed(c.net) }}</td>
                    <td class="r">{{ c.in }}</td><td class="r">{{ c.out }}</td>
                  </tr>
                }
              </tbody>
            </table>
          } @else { <p class="empty">Loading…</p> }
        }
        @case ('club') {
          @if (club(); as c) {
            <div class="ent-head">
              <fl-crest kind="clubs" [id]="c.totals.club.id" [flTeam]="c.totals.club.id" [name]="c.totals.club.name" />
              <div><h2>{{ c.totals.club.name }}</h2>
                <span class="sub">
                  @if (c.totals.club.leagueId; as lid) {
                    <button class="link" (click)="go({ kind: 'league', id: lid, name: c.totals.club.league ?? '' })">{{ c.totals.club.league }}</button> ·
                  }
                  {{ c.totals.club.country }} · {{ allTime() ? 'since the career began' : c.periodLabel }}</span></div>
              <span class="sp"></span>
              @if (overspending()) { <span class="flag">{{ allTime() ? 'Overspending this window' : 'Overspending' }}</span> }
            </div>
            @if (windows().length > 1) {
              <fl-stepper class="chooser" [nullable]="false" label="Window" [values]="windowSteps()" [format]="windowLabel" [value]="windowAt()" (valueChange)="pickWindow($event)" />
            }
            @if (allTime()) {
              @if (history(); as h) {
                <div class="totals">
                  <div><span>Spent</span><b class="gold">{{ big(h.spent) }}</b></div>
                  <div><span>Received</span><b>{{ big(h.received) }}</b></div>
                  <div><span>Net</span><b [class.neg]="h.received - h.spent < 0" [class.up]="h.received - h.spent > 0">{{ signed(h.received - h.spent) }}</b></div>
                  <div><span>In</span><b>{{ h.in }}</b></div>
                  <div><span>Out</span><b>{{ h.out }}</b></div>
                </div>
                <div class="recs">
                  <div class="rec"><div><span class="k2">Record buy</span>
                    @if (h.recordBuy; as b) { <b>{{ h.recordBuyName }}</b><small>from {{ b.from ?? 'free agency' }} · {{ day(b.date) }}</small> } @else { <b>None yet</b> }</div>
                    @if (h.recordBuy; as b) { <span class="big2">{{ big(b.fee) }}</span> }</div>
                  <div class="rec"><div><span class="k2">Record sale</span>
                    @if (h.recordSale; as b) { <b>{{ h.recordSaleName }}</b><small>to {{ b.to ?? 'free agency' }} · {{ day(b.date) }}</small> } @else { <b>None yet</b> }</div>
                    @if (h.recordSale; as b) { <span class="big2">{{ big(b.fee) }}</span> }</div>
                </div>
                <h3>By season <small>a season runs from the summer window to the end of the winter one</small></h3>
                <table class="seasons">
                  <thead><tr><th>Season</th><th class="r">Spent</th><th class="r">Received</th><th class="r">Net</th><th class="r">In</th><th class="r">Out</th></tr></thead>
                  <tbody>
                    @for (s of seasonsNewest(); track s.season) {
                      <tr class="flat">
                        <td>{{ s.season }}/{{ (s.season + 1) % 100 < 10 ? '0' : '' }}{{ (s.season + 1) % 100 }}</td>
                        <td class="r gold">{{ big(s.spent) }}</td><td class="r">{{ big(s.received) }}</td>
                        <td class="r net" [class.neg]="s.received - s.spent < 0" [class.up]="s.received - s.spent > 0">{{ signed(s.received - s.spent) }}
                          <span class="nbar"><i [style.left.%]="s.received >= s.spent ? 50 : null" [style.right.%]="s.received < s.spent ? 50 : null"
                            [style.width.%]="netWidth(s.received - s.spent)" [class.minus]="s.received < s.spent"></i></span></td>
                        <td class="r">{{ s.in }}</td><td class="r">{{ s.out }}</td>
                      </tr>
                    } @empty { <tr class="flat"><td colspan="6" class="empty">No business since the career began.</td></tr> }
                  </tbody>
                </table>
              } @else { <p class="empty">Loading…</p> }
            } @else {
            @if (c.overspend; as o) {
              @if (o.over) {
                <div class="overflag"><span>@if (o.spent > o.budget && o.budget > 0) { Spent <b>{{ big(o.spent) }}</b> of the <b>{{ big(o.budget) }}</b> it had when the window opened, fees taken in counted. }
                  @if (o.wageBill > o.wageBudget) { Wage bill <b>{{ money(o.wageBill) }}</b> a week, over its <b>{{ money(o.wageBudget) }}</b> budget. }
                  @if (o.balance < 0) { Balance <b>{{ signed(o.balance) }}</b>. }</span>
                  @if (o.spent > o.budget && o.budget > 0) { <span class="bar2"><i [style.width.%]="100"></i><u [style.left.%]="Math.min(100, o.budget / o.spent * 100)"></u></span> }</div>
              }
            }
            <ng-container [ngTemplateOutlet]="totalsTpl" [ngTemplateOutletContext]="{ $implicit: c.totals }" />
            <div class="two">
              <section><h3>In <small>{{ c.ins.length }}</small></h3>
                @for (d of c.ins; track d.id) { <ng-container [ngTemplateOutlet]="dealTpl" [ngTemplateOutletContext]="{ $implicit: d, other: d.from, dir: 'from' }" /> }
                @empty { <p class="empty">Nobody signed.</p> }
              </section>
              <section><h3>Out <small>{{ c.outs.length }}</small></h3>
                @for (d of c.outs; track d.id) { <ng-container [ngTemplateOutlet]="dealTpl" [ngTemplateOutletContext]="{ $implicit: d, other: d.to, dir: 'to' }" /> }
                @empty { <p class="empty">Nobody left.</p> }
              </section>
            </div>
            }
          } @else { <p class="empty">Loading…</p> }
        }
      }
    </mat-dialog-content>

    <ng-template #totalsTpl let-t>
      <div class="totals">
        <div><span>Spent</span><b class="gold">{{ big(t.spent) }}</b></div>
        <div><span>Received</span><b>{{ big(t.received) }}</b></div>
        <div><span>Net</span><b [class.neg]="t.net < 0" [class.up]="t.net > 0">{{ signed(t.net) }}</b></div>
        <div><span>In</span><b>{{ t.in }}</b></div>
        <div><span>Out</span><b>{{ t.out }}</b></div>
      </div>
    </ng-template>

    <ng-template #dealTpl let-d let-other="other" let-dir="dir">
      <button class="mini" (click)="go({ kind: 'deal', deal: d })">
        <span class="pos {{ d.line }}">{{ d.position }}</span>
        <span class="who"><b>{{ d.player }}</b><small>{{ dir }} {{ other?.name ?? 'free agency' }} · {{ day(d.date) }}</small></span>
        <span class="amt" [class.loan]="d.type === 'Loan'" [class.free]="d.type === 'Free'">{{ d.type === 'Transfer' ? big(d.fee) : d.type }}</span>
      </button>
    </ng-template>
  `,
  styles: `
    :host { display: block; }
    .bar { display: flex; align-items: center; gap: 10px; padding: 14px 18px 10px 26px; }
    .crumb { flex: 1; font: 600 11px var(--body-font); letter-spacing: .14em; text-transform: uppercase; color: var(--faint); }
    .nav { border: 1px solid var(--line-strong); background: transparent; color: var(--muted); border-radius: 999px; padding: 5px 12px; font: 600 12px var(--body-font); cursor: pointer; }
    .nav:hover { background: var(--hover); color: var(--text); }
    .close { width: 32px; height: 32px; padding: 0; font-size: 18px; line-height: 1; }
    mat-dialog-content { padding-bottom: 22px !important; max-height: calc(86vh - 70px) !important; }
    h2 { margin: 0; font: 800 34px/1.05 var(--heading); color: var(--text); }
    h3 { margin: 18px 0 8px; font: 700 16px var(--heading); color: var(--text); display: flex; gap: 8px; align-items: baseline; }
    h3 small { font: 600 12px var(--body-font); color: var(--faint); }
    .empty { color: var(--faint); margin: 6px 0; }

    .deal-head { display: flex; justify-content: space-between; gap: 18px; align-items: flex-end; flex-wrap: wrap; }
    .tags { display: flex; gap: 6px; flex-wrap: wrap; margin-bottom: 10px; }
    .tag, .type { padding: 3px 9px; border-radius: 999px; font: 700 10.5px var(--body-font); letter-spacing: .06em; text-transform: uppercase; background: var(--fill); color: var(--muted); }
    .tag.gold { background: var(--accent); color: var(--accent-ink); }
    .tag.purple, .type.Loan { background: var(--purple-soft); color: var(--purple); }
    .tag.info { background: var(--info-soft); color: var(--info); }
    .type.Free { background: var(--good-soft); color: var(--good); }
    .type.Fell { background: var(--danger-soft); color: var(--pink); }
    .fee b.struck { color: var(--faint); text-decoration: line-through; text-decoration-color: rgba(255, 92, 108, .7); }
    .arrow.broken { color: var(--loss); }
    .whybox { display: grid; grid-template-columns: 180px 1fr; gap: 16px; padding: 14px 16px; border-radius: var(--radius); background: var(--danger-soft);
      border: 1px solid rgba(255, 92, 108, .35); margin-bottom: 14px; }
    .whybox .stg { display: block; font: 600 10.5px var(--body-font); letter-spacing: .12em; text-transform: uppercase; color: var(--pink); margin-bottom: 4px; }
    .whybox b { font: 700 18px var(--heading); color: var(--text); }
    .whybox p { margin: 0; color: var(--text); font-size: 14px; line-height: 1.45; }
    .totals.four { grid-template-columns: repeat(4, 1fr); margin: 0 0 14px; }
    .totals b small { font: 500 12px var(--body-font); color: var(--faint); }
    .sp { flex: 1; }
    .flag { display: inline-flex; align-items: center; gap: 6px; padding: 3px 9px; border-radius: 999px; font: 700 10.5px var(--body-font);
      letter-spacing: .06em; text-transform: uppercase; background: var(--danger-soft); color: var(--pink); white-space: nowrap; }
    .chooser { display: block; margin-top: 14px; }
    .overflag { display: grid; gap: 8px; margin-top: 14px; padding: 11px 14px; border-radius: var(--radius); background: var(--danger-soft);
      border: 1px solid rgba(255, 92, 108, .35); font-size: 13.5px; color: var(--text); line-height: 1.45; }
    .bar2 { position: relative; height: 6px; border-radius: 3px; background: var(--panel-3); }
    .bar2 i { position: absolute; inset: 0 auto 0 0; border-radius: 3px; background: linear-gradient(90deg, #c9485a, var(--loss)); }
    .bar2 u { position: absolute; top: -4px; width: 3px; height: 14px; border-radius: 2px; background: #fff; }
    .recs { display: grid; grid-template-columns: 1fr 1fr; gap: 12px; margin-top: 14px; }
    .rec { display: flex; justify-content: space-between; align-items: center; gap: 12px; padding: 12px 14px; border-radius: var(--radius);
      background: var(--inset); border: 1px solid var(--line); }
    .rec .k2 { display: block; font: 600 10.5px var(--body-font); letter-spacing: .12em; text-transform: uppercase; color: var(--faint); }
    .rec b { display: block; font: 700 16px var(--heading); }
    .rec small { color: var(--faint); font-size: 12px; }
    .big2 { font: 800 26px var(--heading); color: var(--accent); white-space: nowrap; }
    td.gold { color: var(--accent); }
    tr.flat { cursor: default; }
    td.net { position: relative; }
    .nbar { display: block; position: relative; height: 3px; margin-top: 4px; background: var(--panel-3); border-radius: 2px; }
    .nbar i { position: absolute; top: 0; bottom: 0; border-radius: 2px; background: var(--good); }
    .nbar i.minus { background: var(--loss); }
    .meta { color: var(--muted); font-size: 13px; margin-top: 6px; display: flex; gap: 8px; align-items: center; }
    .fee { text-align: right; }
    .fee b { display: block; font: 800 52px/1 var(--heading); color: var(--accent); }
    .fee small { color: var(--faint); }
    .pos { display: inline-block; min-width: 34px; text-align: center; padding: 2px 6px; border-radius: 6px; font: 700 11px var(--heading); letter-spacing: .04em; }
    .pos.GK { background: var(--warning-soft); color: var(--accent-2); }
    .pos.DEF { background: var(--info-soft); color: var(--info); }
    .pos.MID { background: var(--good-soft); color: var(--good); }
    .pos.ATT { background: var(--danger-soft); color: var(--pink); }
    .route { display: flex; align-items: center; gap: 14px; margin: 20px 0 16px; }
    .side { flex: 1; min-width: 0; display: flex; align-items: center; gap: 12px; padding: 12px 14px; border-radius: var(--radius);
      border: 1px solid var(--line); background: var(--inset); color: var(--text); cursor: pointer; text-align: left; --crest-size: 40px; font: inherit; }
    .side:hover { border-color: var(--accent-line); }
    .side.none { cursor: default; }
    .side span { min-width: 0; }
    .side b { display: block; font: 700 17px var(--heading); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .side small { color: var(--faint); font-size: 12px; }
    .arrow { width: 26px; height: 26px; color: var(--accent); flex: none; }
    .card-slot { border-top: 1px solid var(--line); padding-top: 8px; }

    .ent-head { display: flex; align-items: center; gap: 14px; --crest-size: 56px; }
    .sub { color: var(--muted); font-size: 13px; }
    .link { border: 0; background: none; padding: 0; color: var(--link); font: inherit; cursor: pointer; }
    .link:hover { color: var(--link-hover); text-decoration: underline; }
    .totals { display: grid; grid-template-columns: repeat(5, 1fr); gap: 1px; background: var(--line); border-radius: var(--radius); overflow: hidden; margin-top: 16px; }
    .totals div { background: var(--panel-2); padding: 10px 14px; display: grid; gap: 2px; }
    .totals span { font: 600 10.5px var(--body-font); letter-spacing: .12em; text-transform: uppercase; color: var(--faint); }
    .totals b { font: 700 22px var(--heading); color: var(--text); }
    .totals b.gold { color: var(--accent); }
    .neg { color: var(--pink) !important; }
    .up { color: var(--good) !important; }
    .two { display: grid; grid-template-columns: 1fr 1fr; gap: 18px; }
    .two section { min-width: 0; }
    .mini { width: 100%; display: flex; align-items: center; gap: 10px; padding: 7px 8px; border: 0; border-bottom: 1px solid var(--row-line);
      background: transparent; color: var(--text); cursor: pointer; text-align: left; font: inherit; border-radius: 6px; }
    .mini:hover { background: var(--hover); }
    .mini .who { flex: 1; min-width: 0; }
    .mini .who b { display: block; font: 700 14px var(--heading); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .mini .who small { color: var(--faint); font-size: 11.5px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; display: block; }
    .amt { font: 700 15px var(--heading); color: var(--accent); white-space: nowrap; }
    .amt.loan { color: var(--purple); font-size: 12px; }
    .amt.free { color: var(--good); font-size: 12px; }
    table { width: 100%; border-collapse: collapse; }
    th { text-align: left; font: 600 10.5px var(--body-font); letter-spacing: .1em; text-transform: uppercase; color: var(--faint); padding: 8px 10px; border-bottom: 1px solid var(--line); }
    td { padding: 7px 10px; border-bottom: 1px solid var(--row-line); color: var(--text); font-size: 13px; }
    th.r, td.r { text-align: right; }
    td.net { font: 700 14px var(--heading); }
    tbody tr { cursor: pointer; }
    tbody tr:hover { background: var(--hover); }
    .cl { display: inline-flex; align-items: center; gap: 8px; --crest-size: 22px; font-weight: 600; }
    @media (max-width: 700px) {
      .two { grid-template-columns: 1fr; }
      .totals { grid-template-columns: repeat(3, 1fr); }
      .route { flex-direction: column; align-items: stretch; }
      .arrow { transform: rotate(90deg); align-self: center; }
    }
  `,
})
export class TransferDetailDialog {
  private readonly data = inject<TransferDetailData>(MAT_DIALOG_DATA);
  private readonly api = inject(CareerApi);
  private readonly notify = inject(Notify);

  protected readonly stack = signal<TransferView[]>([this.data.view]);
  protected readonly view = computed(() => this.stack()[this.stack().length - 1]);
  protected readonly deal = computed(() => { const v = this.view(); return v.kind === 'deal' ? v.deal : null; });
  protected readonly league = signal<TransferLeagueDetail | null>(null);
  protected readonly club = signal<TransferClubDetail | null>(null);

  protected readonly crumb = computed(() => {
    const v = this.view();
    if (v.kind === 'deal') return `${v.deal.type === 'Fell through' ? 'Fell through' : 'Deal'} · ${shortDay(v.deal.date)}`;
    return v.kind === 'league' ? `League · ${v.name}` : `Club · ${v.name}${this.allTime() ? ' · all time' : ''}`;
  });

  protected readonly big = bigMoney;
  protected readonly money = money;
  protected readonly day = shortDay;
  protected readonly Math = Math;
  protected readonly stageWord = stageWord;
  protected readonly feeWord = feeWord;

  /** The window the club popup shows, or ALL for every one since the career began. */
  protected readonly window = signal(this.data.period);
  protected readonly allTime = computed(() => this.window() === ALL);
  protected readonly history = signal<ClubMarketHistory | null>(null);
  /** Oldest first, then All time: ◀ goes back in time, ▶ forward and on to the whole career. */
  protected readonly windows = computed<TransferPeriodOption[]>(() =>
    [...(this.data.periods ?? []).slice().reverse(), { key: ALL, label: 'All time' }]);
  protected readonly windowSteps = computed(() => this.windows().map((_, i) => i));
  protected readonly windowAt = computed(() => Math.max(0, this.windows().findIndex(w => w.key === this.window())));
  protected readonly windowLabel = (i: number) => this.windows()[i]?.label ?? '';
  /** Whether the club is past its means in the window being played, which only that window's read can say. */
  private readonly flagged = signal(false);
  protected readonly overspending = computed(() => this.flagged());
  protected readonly seasonsNewest = computed(() => [...(this.history()?.seasons ?? [])].reverse());

  constructor() {
    effect(() => {
      const v = this.view();
      untracked(() => {
        if (v.kind === 'league') {
          this.league.set(null);
          void this.notify.guard(async () => this.league.set(await this.api.transferLeague(v.id, this.data.period)));
        } else if (v.kind === 'club') {
          this.club.set(null);
          this.history.set(null);
          this.flagged.set(false);
          const asked = this.window();
          void this.notify.guard(async () => {
            // the flag is read from the window being played, whichever one is shown
            const c = await this.api.transferClub(v.id, asked === ALL ? undefined : asked);
            this.club.set(c);
            if (c.overspend) this.flagged.set(c.overspend.over);
            else if (this.data.periods?.length) {
              const now = await this.api.transferClub(v.id, this.data.periods[0].key);
              this.flagged.set(!!now.overspend?.over);
            }
            if (asked === ALL) this.history.set(await this.api.clubMarket(v.id));
          });
        }
      });
    });
  }

  protected fellThrough(d: TransferDeal) { return d.type === 'Fell through'; }

  /** The reason in a sentence: what was on the table, and who said no to it. */
  protected whySentence(d: TransferDeal) {
    const seller = d.from?.name ?? 'His club';
    const fee = d.fee ? bigMoney(d.fee) : 'nothing';
    switch (d.stage) {
      case 'seller': return feeWord(d.stage, d.reason) === 'asked'
        ? `${seller} wanted ${fee} for him, more than ${d.to.name} had. He stayed at ${seller}.`
        : `${d.to.name} made an offer, and ${seller} ${d.reason}. He stayed at ${seller}.`;
      case 'player': return `${seller} took the ${fee}${d.wage ? ` and ${d.to.name} offered him ${money(d.wage)} a week` : ''}, but he ${d.reason}. He stayed at ${seller}.`;
      case 'money': return `${seller} would have sold him, but ${d.to.name} could not pay: ${reasonWord(d.stage, d.reason)}.`;
      default: return d.reason ?? '';
    }
  }

  protected netWidth(net: number) {
    const most = Math.max(1, ...(this.history()?.seasons ?? []).map(s => Math.abs(s.received - s.spent)));
    return Math.abs(net) / most * 50;
  }

  /** ◀ ▶ on the window: the club again, read for the window picked. */
  protected pickWindow(i: number | null) {
    const w = this.windows()[i ?? 0];
    if (!w || w.key === this.window()) return;
    this.window.set(w.key);
    this.stack.update(s => [...s.slice(0, -1), { ...s[s.length - 1] }]);
  }

  protected go(v: TransferView) {
    this.stack.update(s => [...s, v]);
  }

  protected back() {
    this.stack.update(s => s.length > 1 ? s.slice(0, -1) : s);
  }

  protected signed(v: number) {
    return v === 0 ? '€0' : (v < 0 ? '−' : '+') + bigMoney(Math.abs(v));
  }
}
