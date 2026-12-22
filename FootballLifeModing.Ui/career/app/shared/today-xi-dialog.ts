import { Component, ElementRef, computed, inject, signal } from '@angular/core';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { CareerApi } from '../core/career-api';
import { reason } from '../core/format';
import { SquadRow, TodayXi } from '../core/models';
import { Notify } from '@ui/core/notify';
import { PadDialog } from './pad-dialog';

// Today's XI (docs/today-xi.md; design canvas 86–88): the side and the bench for the next match
// only, picked the way Tactics picks them, in a popup over match day. The tactics sheet is not
// touched: every pick is kept for this match alone, and Y puts the sheet back.

/** The bench places start here, as on Tactics and in the engine. */
const SUB = 100;
const BENCH = 12;
const BENCH_ROW = 6;

type Man = SquadRow & { at: number | null; sub: number | null };

/** One change from the sheet: who comes in, for whom, and where. */
export interface XiChange { place: string; in: string; out: string | null; bench: boolean }

/**
 * What today's side changes from the sheet: each man in today's XI who is not in the sheet's, with
 * the man he replaces (the one from the same place first), then each man on today's bench who was
 * neither on the sheet's bench nor taken out of its XI.
 */
export function xiChanges(x: TodayXi): XiChange[] {
  const side = x.side;
  const byId = new Map<number, SquadRow>();
  for (const p of [...side.bench, ...(side.subs ?? []), ...side.slots.map(s => s.player).filter((p): p is SquadRow => !!p)]) byId.set(p.id, p);
  const name = (id: number | null) => (id === null ? null : byId.get(id)?.name ?? null);
  const today = side.slots.map(s => s.player?.id ?? null);
  const todaySet = new Set(today.filter((id): id is number => id !== null));
  const sheetSet = new Set(x.sheetXi.filter((id): id is number => id !== null));
  const outs = x.sheetXi.filter((id): id is number => id !== null && !todaySet.has(id));
  const out: XiChange[] = [];
  today.forEach((id, i) => {
    if (id === null || sheetSet.has(id)) return;
    const same = x.sheetXi[i];
    const gone = same !== null && same !== undefined && outs.includes(same) ? same : outs[0] ?? null;
    if (gone !== null) outs.splice(outs.indexOf(gone), 1);
    out.push({ place: side.slots[i].position, in: name(id) ?? '?', out: name(gone), bench: false });
  });
  const sheetBench = new Set(x.sheetBench);
  const dropped = new Set(x.sheetXi.filter((id): id is number => id !== null && !todaySet.has(id)));
  for (const p of side.subs ?? []) {
    if (sheetBench.has(p.id) || dropped.has(p.id)) continue;
    out.push({ place: 'bench', in: p.name, out: null, bench: true });
  }
  return out;
}

export interface TodayXiData { fixtureId: number; opponent: string; when: string }

@Component({
  selector: 'fl-today-xi',
  imports: [MatDialogModule],
  template: `
    <div class="pop">
      <div class="title">
        <h2>Today's XI</h2>
        <span class="sub">v {{ d.opponent }} · {{ d.when }} · only this match</span>
        <span class="spacer"></span>
        <span class="tagc" [class.plain]="!changes().length">{{ changes().length ? changes().length + (changes().length === 1 ? ' change' : ' changes') + ' from your sheet' : 'as your sheet' }}</span>
      </div>

      @if (x(); as x) {
        <div class="content">
          <section class="panel pitch-card">
            <div class="pitch-head">
              <span class="label">{{ x.side.formation }} · as on your sheet</span>
              <span class="spacer"></span>
              <span class="muted">Strength <b class="n">{{ x.side.strength }}</b> today</span>
            </div>
            <div class="pitch" aria-label="Pitch">
              <div class="mark box-out" aria-hidden="true"></div>
              <div class="mark halfway" aria-hidden="true"></div>
              <div class="mark circle" aria-hidden="true"></div>
              <div class="mark pen left" aria-hidden="true"></div>
              <div class="mark pen right" aria-hidden="true"></div>
              <div class="attack-tint" aria-hidden="true"></div>
              <span class="label attack">Attack →</span>
              @for (s of placed(); track s.index) {
                <div class="spot" [style.left.%]="s.x" [style.top.%]="s.y">
                  <button class="disc" type="button" [class.on]="slot() === s.index" [attr.data-slot]="s.index"
                          [attr.tabindex]="slot() === null ? 0 : -1" (keydown)="discKey($event, s.index)" (focus)="here.set(s.index)"
                          [style.background]="ringFor(s.player)" (click)="openSlot(s.index)"
                          [attr.aria-label]="s.player ? s.player.name + ', ' + s.position : 'Empty place, ' + s.position">
                    <span class="inner">
                      @if (s.player) { <span class="n">{{ s.levelThere ?? s.player.level }}</span> } @else { <span class="plus">+</span> }
                    </span>
                    @if (s.player && s.player.id === captainId()) { <span class="armband" aria-label="Captain">C</span> }
                  </button>
                  <span class="name" [class.today]="s.player && changedIn().has(s.player.id)">{{ s.player ? surname(s.player.name) : 'Empty' }}</span>
                  <span class="role" [style.color]="lineColour(s.player?.line ?? '')">{{ s.position }}@if (s.levelThere != null && s.player) { <span> · {{ s.levelThere }}</span> }</span>
                </div>
              }
            </div>
            <div class="subs" aria-label="Substitutes">
              <span class="label">Subs</span>
              @for (p of subs(); track $index; let i = $index) {
                <button class="subd" type="button" [class.on]="slot() === SUB + i" [attr.data-slot]="SUB + i" tabindex="-1"
                        (keydown)="subKey($event, i)" (focus)="here.set(SUB + i)" (click)="openSlot(SUB + i)"
                        [attr.aria-label]="p ? 'Sub ' + (i + 1) + ', ' + p.name : 'Empty bench place'">
                  <span class="pos" [style.color]="lineColour(p?.line ?? '')">{{ p?.position ?? '—' }}</span>
                  <span class="nm" [class.today]="p && changedIn().has(p.id)">{{ p ? surname(p.name) : 'Empty' }}</span>
                  @if (p) { <span class="ovr n" [class]="band(p.level)">{{ p.level }}</span> }
                </button>
              }
            </div>
            <div class="legend">
              <span>Ring = fitness</span>
              <span><i style="background: var(--good)"></i> 85+</span>
              <span><i style="background: var(--accent)"></i> 70–84</span>
              <span><i style="background: var(--pink)"></i> under 70</span>
              <span class="gold">Gold name = changed for this match</span>
              <span class="spacer"></span>
              <span>{{ slot() === null ? 'A on a place to choose who plays there' : 'Now choose who goes there · B to go back' }}</span>
            </div>
          </section>

          <aside class="side">
            @if (picking(); as pk) {
              <section class="panel squad">
                <div class="head">
                  <span class="label hot">{{ pk.index >= SUB ? 'Who sits on the bench · ' + pk.position : 'Who plays ' + pk.position + ' today' }}</span>
                  <span class="muted">{{ pk.index >= SUB ? 'best first' : 'best there first' }}</span>
                </div>
                <div class="squad-list">
                  @for (c of candidates(); track c.id; let ci = $index) {
                    <button class="man cand" type="button" [class.out]="c.unavailable" [class.playing]="c.at !== null" [attr.data-cand]="ci"
                            (keydown)="candKey($event, ci)" (focus)="candOn.set(ci)" (click)="choose(c)">
                      <span class="pos" [style.color]="lineColour(c.line)">{{ c.position }}</span>
                      <span class="nm">{{ c.name }}@if (!x.nation && c.club) { <small class="b" [title]="'From ' + c.club + ': plays for you without moving'">B</small> }@if (c.at !== null) { <small class="xi"> · XI {{ slotName(c.at) }}</small> }@if (c.sub !== null) { <small class="xi"> · Sub {{ c.sub + 1 }}</small> }@if (c.unavailable) { <small> · {{ reason(c.unavailable) }}</small> }</span>
                      <span class="fit"><i [style.width.%]="c.fitness" [style.background]="fitColour(c.fitness)"></i></span>
                      <span class="ovr n" [class]="band(c.there)">{{ c.there }}</span>
                    </button>
                  }
                </div>
                @if (compare(); as cmp) {
                  <div class="compare">
                    <span class="k">{{ cmp.now ? 'Against ' + surname(cmp.now.name) : 'The place is empty' }}</span>
                    @for (l of cmp.lines; track l.key) {
                      <div class="cmp-line">
                        <span class="muted">{{ l.key }}</span>
                        <b [class.better]="l.better === 1" [class.worse]="l.better === -1">{{ l.them }}</b>
                        <span class="muted vs">{{ l.now }}</span>
                      </div>
                    }
                  </div>
                }
              </section>
            } @else {
              <section class="panel squad">
                <div class="head"><span class="label">Captain and set pieces today</span><span class="muted">from your sheet</span></div>
                @for (r of x.side.setPieces?.lines ?? []; track r.job) {
                  <div class="role-line">
                    <span class="muted">{{ r.title }}</span>
                    <span class="who"><b>{{ r.name ?? '—' }}</b><small>{{ r.note ?? r.why }}</small></span>
                    <span class="tag" [class.gold]="r.chosen">{{ r.chosen ? 'chosen' : 'auto' }}</span>
                  </div>
                }
                <p class="note">A man you chose keeps his job while he plays. Left out today, the best on the pitch takes it for this match; your choice stands for the next.</p>
                <p class="note">Formation and instructions are the sheet's: change them on Tactics.</p>
              </section>
            }
          </aside>
        </div>

        <div class="actions">
          <div class="changes">
            @for (c of changes(); track $index) {
              @if (c.bench) { <span><b>{{ surname(c.in) }}</b> <span class="arrow">on the bench</span></span> }
              @else { <span><b>{{ surname(c.in) }}</b> <span class="arrow">for</span> {{ c.out ? surname(c.out) : 'nobody' }} ({{ c.place }})</span> }
            } @empty { <span>Your sheet's XI and bench. Changes here are for this match only.</span> }
          </div>
          <span class="spacer"></span>
          <button class="btn-g" type="button" (click)="reset()" [disabled]="!x.picked || busy()"><span class="kb">Y</span>Back to your sheet</button>
          <button class="btn-p" type="button" (click)="main()"><span class="kb x">X</span>Done</button>
        </div>
      }
    </div>
  `,
  styles: `
    :host { display: block; }
    .pop { display: flex; flex-direction: column; }
    .title { display: flex; align-items: baseline; gap: 14px; padding: 22px 26px 16px; }
    .title h2 { margin: 0; font: 700 28px/1 var(--heading); color: var(--text); letter-spacing: .005em; }
    .title .sub { font-size: 14.5px; color: var(--muted); }
    .spacer { flex: 1; }
    .tagc { font: 700 11px var(--body-font); padding: 4px 10px; border-radius: 999px; background: var(--accent-soft); color: var(--accent); white-space: nowrap; }
    .tagc.plain { background: rgba(255, 255, 255, .07); color: var(--muted); }
    .content { height: min(580px, calc(90vh - 170px)); padding: 0 26px; display: grid; grid-template-columns: minmax(0, 1fr) 380px; gap: 18px; }
    .actions { display: flex; align-items: center; gap: 12px; padding: 14px 26px 16px; margin-top: 14px; border-top: 1px solid var(--line); }
    .muted { color: var(--faint); font-size: 12px; }
    .label { font: 600 11px var(--body-font); text-transform: uppercase; letter-spacing: .16em; color: var(--faint); }
    .label.hot { color: var(--accent); }
    .head { display: flex; justify-content: space-between; align-items: center; gap: 10px; }
    .note { margin: 0; font-size: 12px; color: var(--muted); line-height: 1.5; }

    .pitch-card { display: flex; flex-direction: column; padding: 16px; min-height: 0; }
    .pitch-head { display: flex; align-items: center; gap: 10px; padding: 0 4px 12px; }
    .pitch-head .n { font-size: 16px; color: var(--text); }
    .pitch { position: relative; flex: 1; min-height: 0; border-radius: 14px; overflow: hidden;
      background: repeating-linear-gradient(90deg, #0e2a21 0 72px, #10301f 72px 144px);
      box-shadow: inset 0 0 0 1px rgba(255, 255, 255, .06), inset 0 0 120px rgba(0, 0, 0, .55); }
    .pitch .mark { position: absolute; border: 1.5px solid rgba(255, 255, 255, .2); }
    .pitch .box-out { inset: 20px; border-radius: 4px; }
    .pitch .halfway { left: 50%; top: 20px; bottom: 20px; border: 0; border-left: 1.5px solid rgba(255, 255, 255, .2); }
    .pitch .circle { left: 50%; top: 50%; width: 130px; height: 130px; margin: -65px 0 0 -65px; border-radius: 50%; }
    .pitch .pen { top: 26%; bottom: 26%; width: 13%; }
    .pitch .pen.left { left: 20px; border-left: 0; }
    .pitch .pen.right { right: 20px; border-right: 0; }
    .pitch .attack-tint { position: absolute; right: 0; top: 0; bottom: 0; width: 34%; background: linear-gradient(90deg, transparent, rgba(245, 184, 61, .06)); }
    .pitch .attack { position: absolute; right: 32px; top: 30px; color: rgba(255, 255, 255, .45); }
    .spot { position: absolute; transform: translate(-50%, -50%); width: 130px; display: flex; flex-direction: column; align-items: center; }
    .spot .disc { position: relative; width: 54px; height: 54px; border-radius: 50%; padding: 3px; box-sizing: border-box; border: 0;
      cursor: pointer; box-shadow: 0 8px 18px rgba(0, 0, 0, .45); }
    .spot .disc .inner { width: 100%; height: 100%; border-radius: 50%; display: grid; place-items: center;
      background: radial-gradient(circle at 35% 30%, #2a3550, #141c2e); color: var(--text); }
    .spot .disc .n { font-size: 18px; }
    .spot .disc .plus { font-size: 20px; color: var(--faint); }
    .spot .disc:focus { outline: 3px solid var(--accent) !important; outline-offset: 3px; box-shadow: 0 0 0 9px rgba(245, 184, 61, .25) !important; }
    .spot .disc.on { outline: 3px dashed var(--accent); outline-offset: 4px; }
    .spot .name { margin-top: 6px; font-size: 12px; font-weight: 600; padding: 3px 9px; border-radius: 7px; background: rgba(7, 10, 18, .78); white-space: nowrap; }
    .spot .name.today { box-shadow: inset 0 0 0 1px var(--accent-line); color: var(--accent); }
    .spot .role { margin-top: 3px; font-size: 10px; font-weight: 600; letter-spacing: .08em; }
    .armband { position: absolute; right: -6px; top: -4px; width: 20px; height: 20px; border-radius: 50%; display: grid; place-items: center;
      font: 800 11px var(--body-font); background: var(--accent); color: var(--accent-ink); box-shadow: 0 0 0 2px #0e2a21; }

    .subs { display: grid; grid-template-columns: auto repeat(6, minmax(0, 1fr)); gap: 6px; align-items: stretch; margin-top: 10px; }
    .subs > .label { align-self: center; padding-right: 4px; grid-row: 1 / span 2; }
    .subd { display: grid; grid-template-columns: 1fr auto; grid-template-rows: auto auto; gap: 2px 6px; align-items: center;
      padding: 6px 8px; border: 1px solid var(--line); border-radius: 10px; background: rgba(255, 255, 255, .03);
      color: var(--text); text-align: left; font: inherit; cursor: pointer; min-width: 0; }
    .subd:hover { background: rgba(255, 255, 255, .06); }
    .subd .pos { font-size: 10px; font-weight: 700; letter-spacing: .08em; }
    .subd .nm { grid-column: 1; font-size: 12px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .subd .nm.today { color: var(--accent); }
    .subd .ovr { grid-column: 2; grid-row: 1 / span 2; text-align: center; border-radius: 7px; font-size: 13px; padding: 2px 5px; }
    .subd.on { outline: 2px dashed var(--accent); outline-offset: 2px; }
    .subd:focus { outline: 3px solid var(--accent) !important; outline-offset: 2px; background: rgba(245, 184, 61, .1); }
    .legend { display: flex; gap: 18px; align-items: center; padding: 10px 6px 0; font-size: 12px; color: var(--faint); }
    .legend i { display: inline-block; width: 8px; height: 8px; border-radius: 50%; margin-right: 4px; }
    .legend .gold { color: var(--accent); }

    .side { display: flex; flex-direction: column; min-height: 0; }
    .squad { display: flex; flex-direction: column; gap: 10px; flex: 1; min-height: 0; }
    .squad-list { flex: 1; min-height: 0; overflow-y: auto; display: flex; flex-direction: column; gap: 3px; }
    .man { display: grid; grid-template-columns: 34px minmax(0, 1fr) 42px 34px; gap: 10px; align-items: center;
      padding: 7px 8px; border: 0; border-left: 2px solid transparent; border-radius: 10px;
      background: rgba(255, 255, 255, .025); color: var(--text); text-align: left; font: inherit; cursor: pointer; }
    .man:hover { background: rgba(255, 255, 255, .06); }
    .man.playing { background: rgba(61, 217, 193, .07); border-left-color: rgba(61, 217, 193, .55); }
    .man.out .nm { color: var(--faint); }
    .man.cand:focus { outline: 2px solid var(--accent) !important; outline-offset: -2px; background: rgba(245, 184, 61, .1); box-shadow: none !important; }
    .man .pos { font-size: 10px; font-weight: 700; letter-spacing: .08em; }
    .man .nm { font-size: 13px; font-weight: 500; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .man .nm small { color: var(--pink); }
    .man .xi { color: #6fe6d3 !important; }
    .man .nm small.b { margin-left: 6px; padding: 0 5px; border-radius: 4px; background: var(--accent-soft); color: var(--accent); font-weight: 700; font-size: 10px; }
    .man .fit { height: 5px; border-radius: 3px; background: rgba(255, 255, 255, .08); overflow: hidden; }
    .man .fit i { display: block; height: 100%; border-radius: 3px; }
    .man .ovr { text-align: center; border-radius: 7px; font-size: 15px; }
    .ovr.b80 { background: rgba(61, 217, 193, .16); color: #6fe6d3; }
    .ovr.b70 { background: rgba(245, 184, 61, .14); color: var(--accent); }
    .ovr.b60 { background: rgba(255, 140, 90, .14); color: #ffa27a; }
    .ovr.b50 { background: rgba(255, 92, 108, .14); color: var(--pink); }
    .compare { flex: none; padding: 12px 14px; border-radius: 12px; background: rgba(255, 255, 255, .03); border: 1px solid var(--line);
      display: flex; flex-direction: column; gap: 6px; }
    .compare .k { font: 600 10.5px var(--body-font); letter-spacing: .14em; text-transform: uppercase; color: var(--faint); }
    .cmp-line { display: grid; grid-template-columns: 1fr 60px 60px; gap: 8px; align-items: baseline; font-size: 13px; }
    .cmp-line b { text-align: right; font: 700 16px var(--heading); }
    .cmp-line b.better { color: var(--good); } .cmp-line b.worse { color: var(--pink); }
    .cmp-line .vs { text-align: right; }

    .role-line { display: grid; grid-template-columns: 74px minmax(0, 1fr) auto; gap: 10px; align-items: center; padding: 6px 8px;
      border: 1px solid transparent; border-radius: 10px; }
    .role-line .who { min-width: 0; display: flex; flex-direction: column; }
    .role-line .who b { font-weight: 600; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .role-line .who small { font-size: 11px; color: var(--faint); }
    .role-line .tag { padding: 1px 9px; border-radius: 999px; border: 1px solid var(--line); background: var(--fill); color: var(--muted); font: 600 11px var(--body-font); }
    .role-line .tag.gold { background: linear-gradient(180deg, var(--accent-2), var(--accent-lip)); color: var(--accent-ink); border-color: transparent; }

    .changes { display: flex; flex-wrap: wrap; gap: 8px 18px; font-size: 12.5px; color: var(--muted); min-width: 0; }
    .changes b { color: var(--accent); font-weight: 600; }
    .changes .arrow { color: var(--faint); margin: 0 4px; }
    .btn-g, .btn-p { height: 44px; padding: 0 18px; border-radius: 12px; cursor: pointer; font: 600 14px var(--body-font);
      display: inline-flex; align-items: center; gap: 8px; white-space: nowrap; }
    .btn-g { background: var(--fill); border: 1px solid var(--line-strong); color: var(--text); }
    .btn-g:disabled { opacity: .45; cursor: default; }
    .btn-p { border: 0; font-weight: 700; color: var(--accent-ink); background: linear-gradient(180deg, var(--accent-2), var(--accent-lip));
      box-shadow: 0 8px 20px rgba(245, 184, 61, .25), inset 0 1px 0 rgba(255, 255, 255, .45); }
    .kb { font: 800 10px var(--body-font); padding: 2px 6px; border-radius: 50%; background: #f5b83d; color: #1a1300; }
    .kb.x { background: rgba(0, 0, 0, .25); color: inherit; }
  `,
})
export class TodayXiDialog extends PadDialog {
  protected readonly d = inject<TodayXiData>(MAT_DIALOG_DATA);
  protected readonly ref = inject(MatDialogRef<TodayXiDialog, void>);
  private readonly api = inject(CareerApi);
  private readonly notify = inject(Notify);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly reason = reason;
  protected readonly SUB = SUB;

  protected readonly x = signal<TodayXi | null>(null);
  protected readonly slot = signal<number | null>(null);
  protected readonly here = signal(0);
  protected readonly candOn = signal(0);
  protected readonly busy = signal(false);

  constructor() {
    super();
    // B steps back from a list to the pitch before it closes the popup
    this.ref.disableClose = true;
    this.ref.keydownEvents().subscribe(e => {
      if (e.key !== 'Escape') return;
      e.preventDefault();
      const i = this.slot();
      if (i === null) { this.ref.close(); return; }
      this.slot.set(null);
      this.claim();
      this.focusSlot(i);
    });
    void this.notify.guard(async () => {
      this.x.set(await this.api.todayXi(this.d.fixtureId));
      this.focusSlot(0);
    });
  }

  protected padHints() {
    return this.slot() === null
      ? '✛ Place · A Who plays here · X Done · Y Back to your sheet · B Close'
      : '▲ ▼ Player · A Put him in · B Back to the pitch';
  }
  protected main() { this.ref.close(); }
  protected override second? = () => void this.reset();

  protected readonly changes = computed(() => (this.x() ? xiChanges(this.x()!) : []));
  protected readonly changedIn = computed(() => {
    const x = this.x();
    if (!x) return new Set<number>();
    const sheet = new Set([...x.sheetXi.filter((id): id is number => id !== null), ...x.sheetBench]);
    const xi = new Set(x.sheetXi);
    const ids = new Set<number>();
    for (const s of x.side.slots) if (s.player && !xi.has(s.player.id)) ids.add(s.player.id);
    for (const p of x.side.subs ?? []) if (!sheet.has(p.id)) ids.add(p.id);
    return ids;
  });

  protected readonly band = (v: number) => (v >= 76 ? 'b80' : v >= 70 ? 'b70' : v >= 60 ? 'b60' : 'b50');
  protected fitColour(f: number) { return f >= 85 ? '#3DD9C1' : f >= 70 ? '#F5B83D' : '#FF8C97'; }
  protected ringFor(p: SquadRow | null) {
    if (!p) return 'rgba(255,255,255,.12)';
    return `conic-gradient(${this.fitColour(p.fitness)} 0 ${p.fitness}%, rgba(255,255,255,.12) ${p.fitness}% 100%)`;
  }
  protected lineColour(line: string) {
    return { Goalkeepers: '#F5B83D', Defenders: '#8CC4FF', Midfielders: '#6FE6D3', Forwards: '#FF8C97' }[line] ?? '#8A94A8';
  }
  protected surname(name: string) { return name.split(' ').pop() ?? name; }
  protected slotName(i: number) { return this.x()?.side.slots[i]?.position ?? ''; }

  protected readonly captainId = computed(() => this.x()?.side.setPieces?.lines.find(l => l.job === 'captain')?.playerId ?? null);

  protected readonly subs = computed<(SquadRow | null)[]>(() => {
    const s = this.x()?.side.subs ?? [];
    return Array.from({ length: BENCH }, (_, i) => s[i] ?? null);
  });

  /** As Tactics draws the kick-off shape: across the pitch, attacking right. */
  protected readonly placed = computed(() =>
    (this.x()?.side.slots ?? []).map(s => ({
      index: s.index, position: s.position, player: s.player, levelThere: s.levelThere,
      x: Math.max(4, Math.min(96, s.y)), y: Math.max(6, Math.min(94, 100 - s.x)),
    })));

  private readonly men = computed<Man[]>(() => {
    const x = this.x();
    if (!x) return [];
    const playing: Man[] = x.side.slots.filter(s => s.player).map(s => ({ ...s.player!, position: s.position, at: s.index, sub: null }));
    const sitting: Man[] = this.subs().flatMap((p, i) => (p ? [{ ...p, at: null, sub: i }] : []));
    const taken = new Set([...playing, ...sitting].map(p => p.id));
    return [...playing, ...sitting, ...x.side.bench.filter(p => !taken.has(p.id)).map(p => ({ ...p, at: null, sub: null }))];
  });

  protected readonly picking = computed(() => {
    const i = this.slot();
    if (i === null) return null;
    if (i < SUB) return this.x()?.side.slots[i] ?? null;
    return { index: i, position: `Sub ${i - SUB + 1}`, player: this.subs()[i - SUB], levelThere: null, levels: {} as Record<number, number> };
  });

  protected readonly candidates = computed(() => {
    const s = this.picking();
    if (!s) return [];
    const levels = s.levels ?? {};
    return this.men()
      .filter(m => m.at !== s.index && (m.sub === null || SUB + m.sub !== s.index))
      .map(m => ({ ...m, there: levels[m.id] ?? m.level }))
      .sort((a, b) => Number(!!a.unavailable) - Number(!!b.unavailable)
        || (s.index >= SUB ? Number(a.at !== null) - Number(b.at !== null) : 0)
        || b.there - a.there || b.fitness - a.fitness);
  });

  protected readonly compare = computed(() => {
    const s = this.picking();
    const c = this.candidates()[this.candOn()];
    if (!s || !c) return null;
    const now = s.player;
    const nowThere = s.levelThere ?? now?.level ?? 0;
    const line = (key: string, them: number, mine: number | null, fmt: (v: number) => string) =>
      ({ key, them: fmt(them), now: mine === null ? '—' : fmt(mine), better: mine === null ? 1 : Math.sign(them - mine) });
    return {
      now,
      lines: [
        line('Level there', c.there, now ? nowThere : null, v => String(v)),
        line('Fitness', c.fitness, now?.fitness ?? null, v => `${v}%`),
        line('Form', c.form, now?.form ?? null, v => v.toFixed(1)),
      ],
    };
  });

  // ---- picking

  protected openSlot(i: number) {
    if (this.x()?.started) { this.notify.info('The match has kicked off: make changes from the touchline'); return; }
    this.slot.set(i);
    this.candOn.set(0);
    this.claim();
    setTimeout(() => this.host.nativeElement.querySelector<HTMLElement>('.cand[data-cand="0"]')?.focus(), 30);
  }

  private ids() { return this.x()?.side.slots.map(s => s.player?.id ?? null) ?? []; }
  private benchIds() { return this.subs().map(p => p?.id ?? null); }

  private async save(players: (number | null)[], bench: (number | null)[]) {
    this.busy.set(true);
    await this.notify.guard(async () => this.x.set(await this.api.setTodayXi(this.d.fixtureId, players, bench)));
    this.busy.set(false);
  }

  /** A man from the list into the place being filled; one already playing or sitting swaps with the man there. */
  protected async choose(p: Man) {
    const chosen = this.slot();
    if (chosen === null) return;
    const ids = this.ids(), bench = this.benchIds();
    const get = (k: number) => (k >= SUB ? bench[k - SUB] : ids[k]);
    const put = (k: number, id: number | null) => { if (k >= SUB) bench[k - SUB] = id; else ids[k] = id; };
    const his = p.at ?? (p.sub !== null ? SUB + p.sub : null);
    const there = get(chosen);
    put(chosen, p.id);
    if (his !== null) put(his, there);
    // a man taken out of the XI for someone from outside the eighteen sits on the bench, in that man's place
    else if (chosen < SUB && there !== null) {
      const free = bench.findIndex(b => b === null);
      if (free >= 0) bench[free] = there;
    }
    await this.save(ids, bench);
    this.slot.set(null);
    this.claim();
    this.focusSlot(chosen);
  }

  /** Y: the sheet's XI and bench for this match too. */
  protected async reset() {
    if (!this.x()?.picked) return;
    this.busy.set(true);
    await this.notify.guard(async () => this.x.set(await this.api.resetTodayXi(this.d.fixtureId)));
    this.busy.set(false);
    this.slot.set(null);
    this.claim();
    this.focusSlot(this.here());
  }

  // ---- the pad

  protected focusSlot(i: number) {
    this.here.set(i);
    const go = () => {
      const el = this.host.nativeElement.querySelector<HTMLElement>(`[data-slot="${i}"]`);
      el?.focus();
      return !!el && document.activeElement === el;
    };
    if (!go()) setTimeout(go, 30);
  }

  protected discKey(e: KeyboardEvent, i: number) {
    const dir = ({ ArrowLeft: [-1, 0], ArrowRight: [1, 0], ArrowUp: [0, -1], ArrowDown: [0, 1] } as Record<string, number[]>)[e.key];
    if (e.key === 'Enter') { e.preventDefault(); this.openSlot(i); return; }
    if (!dir) return;
    e.preventDefault();
    const spots = this.placed();
    const from = spots.find(p => p.index === i);
    if (!from) return;
    let best: number | null = null, bestScore = Infinity;
    for (const p of spots) {
      if (p.index === i) continue;
      const dx = p.x - from.x, dy = (p.y - from.y) * 0.6;
      const along = dx * dir[0] + dy * dir[1];
      if (along <= 1) continue;
      const score = along + (Math.abs(dx * dir[1]) + Math.abs(dy * dir[0])) * 2;
      if (score < bestScore) { bestScore = score; best = p.index; }
    }
    if (best !== null) this.focusSlot(best);
    else if (e.key === 'ArrowDown') this.focusSlot(SUB + Math.max(0, Math.min(BENCH_ROW - 1, Math.round((from.x - 4) / 92 * (BENCH_ROW - 1)))));
  }

  protected subKey(e: KeyboardEvent, i: number) {
    if (e.key === 'Enter') { e.preventDefault(); this.openSlot(SUB + i); return; }
    if (e.key === 'ArrowLeft' || e.key === 'ArrowRight') {
      e.preventDefault();
      this.focusSlot(SUB + Math.max(0, Math.min(BENCH - 1, i + (e.key === 'ArrowLeft' ? -1 : 1))));
    } else if (e.key === 'ArrowUp' && i >= BENCH_ROW) {
      e.preventDefault();
      this.focusSlot(SUB + i - BENCH_ROW);
    } else if (e.key === 'ArrowUp') {
      e.preventDefault();
      const x = 4 + (i / (BENCH_ROW - 1)) * 92;
      const near = [...this.placed()].sort((a, b) => (Math.abs(a.x - x) + (100 - a.y) * 0.5) - (Math.abs(b.x - x) + (100 - b.y) * 0.5))[0];
      if (near) this.focusSlot(near.index);
    } else if (e.key === 'ArrowDown') {
      e.preventDefault();
      if (i + BENCH_ROW < BENCH) this.focusSlot(SUB + i + BENCH_ROW);
    }
  }

  protected candKey(e: KeyboardEvent, i: number) {
    const n = this.candidates().length;
    const to = e.key === 'ArrowDown' ? i + 1 : e.key === 'ArrowUp' ? i - 1 : e.key === 'PageDown' ? i + 8 : e.key === 'PageUp' ? i - 8 : null;
    if (e.key === 'ArrowLeft' || e.key === 'ArrowRight') { e.preventDefault(); return; }
    if (to === null) return;
    e.preventDefault();
    const el = this.host.nativeElement.querySelector<HTMLElement>(`.cand[data-cand="${Math.max(0, Math.min(n - 1, to))}"]`);
    el?.focus();
    el?.scrollIntoView({ block: 'nearest' });
  }
}
