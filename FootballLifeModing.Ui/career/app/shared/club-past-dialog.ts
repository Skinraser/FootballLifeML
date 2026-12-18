import { Component, ElementRef, computed, inject, signal } from '@angular/core';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { day, money } from '../core/format';
import { ClubMove, ClubPastView, ClubTransfersView } from '../core/models';
import { FACILITY_COLOURS } from './facility-dialog';
import { FacilityRing } from './facility-ring';
import { PadDialog } from './pad-dialog';
import { POPUP_STYLES } from './squad-dialogs';

export interface ClubPastData { past: ClubPastView; transfers: ClubTransfersView; tab: number }

const TABS = ['Honours', 'Seasons', 'Records', 'Transfers'];

/**
 * Any club's past (docs/club-and-money-plan.md, item 6): what it has won, a line a season, its
 * records, and its transfers window by window. One popup, LT / RT between its four parts, dense
 * tables rather than cards; it reads only what the career keeps.
 */
@Component({
  selector: 'fl-club-past-dialog',
  imports: [MatDialogModule, FacilityRing],
  template: `
    <div class="pop">
      <div>
        <span class="k">{{ p.club }}</span>
        <h2>{{ tabs[tab()] }}</h2>
        @if (p.owner) { <p class="sub">{{ p.owner }}.</p> }
      </div>
      <div class="segs" role="tablist">
        <span class="hint">LT</span>
        @for (t of tabs; track t; let i = $index) {
          <button type="button" class="seg" role="tab" [class.on]="tab() === i" [attr.aria-selected]="tab() === i" (click)="tab.set(i)">{{ t }}</button>
        }
        <span class="hint">RT</span>
      </div>

      <div class="body" tabindex="0" data-scroll>
        @switch (tab()) {
          @case (0) {
            @if (!p.honours.length) { <p class="quiet">Nothing won that the career knows of.</p> }
            <table class="data">
              @for (h of p.honours; track h.competition) {
                <tr><td class="n gold">{{ h.count }}×</td><td><b>{{ h.competition }}</b></td>
                  <td class="seasons">@for (s of h.seasons; track s.season; let last = $last) {<span [class.before]="s.before">{{ s.season }}</span>@if (!last) {, }}</td></tr>
              }
            </table>
            @if (anyBefore()) { <p class="quiet">Faint: before the career began.</p> }
          }
          @case (1) {
            @if (!p.seasons.length) { <p class="quiet">No season finished yet.</p> }
            <table class="data">
              <thead><tr><th>Season</th><th>League</th><th class="num">Place</th><th></th><th>Manager</th></tr></thead>
              @for (s of p.seasons; track s.season + s.league) {
                <tr [class.before]="s.before"><td>{{ s.season }}</td><td>{{ s.league }}</td>
                  <td class="num" [class.gold]="s.position === 1">{{ s.position }}<small> / {{ s.of }}</small></td>
                  <td>@if (s.move) { <span [class.up]="s.move === 'Promoted'" [class.down]="s.move === 'Relegated'">{{ s.move }}</span> }
                    @for (t of s.trophies; track t) { <span class="gold"> · {{ t }}</span> }</td>
                  <td class="muted">{{ s.manager ?? '' }}</td></tr>
              }
            </table>
          }
          @case (2) {
            @if (p.facilities?.length) {
              <div class="fac">
                @for (f of p.facilities; track f.kind) {
                  <div class="fr"><fl-facility-ring [level]="f.level" [colour]="facilityColour(f.kind)" [average]="f.world" [size]="64">
                    <b [style.color]="facilityColour(f.kind)">{{ f.level }}</b></fl-facility-ring>
                    <div><b>{{ f.name }}</b><small>world {{ f.world.toFixed(1) }}</small></div></div>
                }
              </div>
            }
            @if (!p.records.length) { <p class="quiet">No records yet: the career has not played enough.</p> }
            <table class="data">
              @for (r of p.records; track r.key) {
                <tr><td class="muted">{{ r.title }}</td><td><b>{{ r.value }}</b>@if (r.holder && r.key !== 'win' && r.key !== 'defeat') { · {{ r.holder }} }</td>
                  <td class="num muted">{{ r.date ? (r.date.includes('/') ? r.date : day(r.date)) : '' }}</td></tr>
              }
            </table>
            <p class="quiet">Counted from {{ day(p.since) }}, when the career's world began.</p>
          }
          @case (3) {
            <div class="facts">
              <div><small>Spent</small><b>{{ money(x.spent) }}</b></div>
              <div><small>Received</small><b>{{ money(x.received) }}</b></div>
              <div><small>Net</small><b [class.good]="x.received >= x.spent" [class.bad]="x.received < x.spent">{{ x.received < x.spent ? '−' + money(x.spent - x.received) : '+' + money(x.received - x.spent) }}</b></div>
            </div>
            @if (x.recordSigning || x.recordSale) {
              <p class="sub">
                @if (x.recordSigning; as r) { Record signing: <b>{{ r.player }}</b>, {{ money(r.fee) }} from {{ r.other ?? 'nowhere' }}. }
                @if (x.recordSale; as r) { Record sale: <b>{{ r.player }}</b>, {{ money(r.fee) }} to {{ r.other ?? 'nowhere' }}. }
              </p>
            }
            @if (!x.windows.length) { <p class="quiet">No moves since the career began.</p> }
            @for (w of x.windows; track w.window) {
              <div class="window"><b>{{ w.window }}</b><span class="muted">in {{ money(w.spent) }} · out {{ money(w.received) }}</span></div>
              <table class="data">
                @for (m of moves(w.ins, w.outs); track m.date + m.playerId + m.in) {
                  <tr><td class="dir" [class.up]="m.in" [class.down]="!m.in">{{ m.in ? 'IN' : 'OUT' }}</td><td><b>{{ m.player }}</b>@if (m.level) { <small class="muted"> {{ m.level }}</small> }</td>
                    <td class="muted">{{ m.in ? 'from' : 'to' }} {{ m.other ?? 'no club' }}</td><td class="num">{{ m.fee ? money(m.fee) : 'free' }}</td></tr>
                }
              </table>
            }
          }
        }
      </div>

      <div class="buttons">
        <button class="btn" type="button" (click)="ref.close()"><kbd>B</kbd>Close</button>
      </div>
    </div>
  `,
  styles: POPUP_STYLES + `
    .fac { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 10px; margin-bottom: 10px; }
    .fr { display: flex; align-items: center; gap: 10px; padding: 8px 10px; border-radius: 12px; background: var(--inset); border: 1px solid var(--line); }
    .fr fl-facility-ring b { font: 700 20px var(--heading); }
    .fr div b { display: block; font: 700 14px var(--heading); }
    .fr div small { display: block; font-size: 11.5px; color: var(--faint); }
    .segs { display: flex; gap: 6px; align-items: center; }
    .hint { font: 800 10px var(--body-font); color: var(--faint); padding: 0 4px; }
    .seg { font: 600 12px var(--body-font); padding: 7px 12px; border-radius: 9px; border: 1px solid var(--line);
      cursor: pointer; background: rgba(255, 255, 255, .03); color: var(--muted); }
    .seg.on { background: var(--accent); border-color: transparent; color: var(--accent-ink); }
    .body { max-height: 52vh; overflow: auto; display: flex; flex-direction: column; gap: 10px; outline: none; }
    table.data { width: 100%; border-collapse: collapse; font-size: 13px; }
    table.data th { text-align: left; font: 600 11px var(--body-font); color: var(--muted); padding: 6px 8px; }
    table.data td { padding: 6px 8px; border-top: 1px solid var(--line); vertical-align: top; }
    .num { text-align: right; font-variant-numeric: tabular-nums; white-space: nowrap; }
    .n { width: 36px; font: 700 15px var(--heading); }
    .seasons { color: var(--muted); }
    .before, tr.before td { opacity: .55; }
    .gold { color: var(--accent); } .up { color: var(--win); } .down { color: var(--pink); }
    .muted { color: var(--muted); }
    .dir { width: 40px; font: 800 10.5px var(--body-font); letter-spacing: .08em; }
    .window { display: flex; justify-content: space-between; align-items: baseline; margin-top: 6px; font: 700 15px var(--heading); }
    .window .muted { font: 500 12px var(--body-font); }
    .quiet { margin: 0; color: var(--faint); font-size: 13px; }
  `,
})
export class ClubPastDialog extends PadDialog {
  protected readonly facilityColour = (kind: string) => FACILITY_COLOURS[kind] ?? '#3DD9C1';
  private readonly d = inject<ClubPastData>(MAT_DIALOG_DATA);
  protected readonly ref = inject(MatDialogRef<ClubPastDialog>);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly p = this.d.past;
  protected readonly x = this.d.transfers;
  protected readonly tabs = TABS;
  protected readonly tab = signal(this.d.tab);
  protected readonly money = money;
  protected readonly day = day;
  protected readonly anyBefore = computed(() => this.p.honours.some(h => h.seasons.some(s => s.before)));

  constructor() {
    super();
    queueMicrotask(() => this.host.nativeElement.querySelector<HTMLElement>('[data-scroll]')?.focus());
  }

  protected override padTab = (step: number) => {
    this.tab.set((this.tab() + step + TABS.length) % TABS.length);
    return true;
  };

  protected moves(ins: ClubMove[], outs: ClubMove[]) {
    return [...ins, ...outs].sort((a, b) => b.fee - a.fee);
  }

  protected padHints() { return 'LT / RT Honours, Seasons, Records, Transfers · B Close'; }
  protected main() { this.ref.close(); }
}
