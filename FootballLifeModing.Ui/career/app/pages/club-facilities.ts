import { Component, computed, inject, signal } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { day, money } from '../core/format';
import { ClubView, FacilitiesView, FacilityStepView, FacilityView } from '../core/models';
import { BetweenJobs } from '../shared/between-jobs';
import { CareerPage } from '../shared/career-page';
import { firstValue, openCareerDialog } from '../shared/dialogs';
import { FacilityData, FacilityDialog } from '../shared/facility-dialog';
import { listKey, padFocus } from '../shared/pad-list';

/** One row of the list: the training ground, medical, or the ground. */
interface Row { key: string; name: string; sub: string; level: number; colour: string; facility: FacilityView | null }

const GOOD = '#3DD9C1';
const GROUND = '#FFA27A';

/**
 * Club → Facilities (docs/economy.md, "Facilities and the ground"): laid out as the Supporters page
 * is — the facilities at a glance on the left, the one list that takes the focus in the middle, and
 * the row you are on in full on the right. A opens the row's popup: what goes into a facility each
 * summer, or asking the board to build on the ground.
 */
@Component({
  selector: 'fl-club-facilities',
  imports: [BetweenJobs],
  template: `
    <div class="screen no-tabs board-screen">
      @if (state.info()?.managing === false) {
        <fl-between-jobs what="A club's facilities" />
      } @else if (club(); as c) {
        <div class="tabsrow">
          <span class="season">{{ c.name }} · {{ seats(v()?.seats ?? c.finances.stadium) }} seats</span>
        </div>

        @if (v(); as v) {
          <div class="bd">
            <section class="pn">
              <span class="k">The facilities</span>
              <div class="facts">
                @for (x of v.facilities; track x.kind) {
                  <div><small>{{ x.kind === 'training' ? 'Training ground' : 'Medical' }}</small><b [style.color]="vsColour(x)">{{ x.rating }}</b></div>
                }
                <div><small>A club your size</small><b>{{ v.facilities[0]?.standing ?? '—' }}</b></div>
              </div>
              <div class="facts">
                <div><small>Ground</small><b style="color: #B3A8FF">{{ seats(v.seats) }}</b></div>
                <div><small>Full at home</small><b style="color: var(--accent)">{{ v.soldOut }} of {{ v.of }}</b></div>
                <div><small>Put in a summer</small><b>{{ money(putIn()) }}</b></div>
              </div>
              <div class="box"><span class="rule good"></span><div><b>What they do now</b><small>{{ doNow() }}</small></div></div>
              <p class="note">A club your size keeps facilities like these without being asked; that is in the running costs. What you put in
                each summer goes on top of it and lifts them a few points a season, up to fifteen above. The world's clubs keep theirs where their size puts them.</p>
            </section>

            <section class="mid">
              <div class="hdr"><span class="k">What stands behind the team</span><span class="spacer"></span><span class="muted">two facilities and the ground</span></div>
              <div class="asks" data-pad-list>
                @for (r of rows(); track r.key) {
                  <button type="button" class="ob" data-pad-row [attr.data-fac]="r.key" [class.on]="r.key === shown()?.key"
                          (focus)="rowKey.set(r.key)" (keydown)="key($event)" (click)="rowKey.set(r.key); open(r)">
                    <span class="pri" [style.background]="r.colour"></span>
                    <div><b>{{ r.name }}</b><small>{{ r.sub }}</small></div>
                    <span class="pips" [attr.aria-label]="r.name + ': ' + r.level + ' of 5'">
                      @for (p of [1, 2, 3, 4, 5]; track p) { <i [style.background]="p <= r.level ? r.colour : null"></i> }
                    </span>
                  </button>
                }
              </div>
              @if (shown()?.key === 'ground' && v.crowds.length) {
                <div class="hdr crowds"><span class="k">The last home crowds</span><span class="spacer"></span>
                  <span class="muted">a full house is {{ seats(v.crowds[0].capacity) }}</span></div>
                <table class="plain">
                  <thead><tr><th>Date</th><th>Visitors</th><th class="num">Crowd</th><th class="num">Full</th></tr></thead>
                  <tbody>
                    @for (g of v.crowds; track g.date) {
                      <tr><td>{{ shortDate(g.date) }}</td><td>{{ g.visitors }}</td><td class="num">{{ seats(g.crowd) }}</td>
                        <td class="num">{{ g.capacity ? (g.crowd * 100 / g.capacity).toFixed(0) : '—' }}%</td></tr>
                    }
                  </tbody>
                </table>
              }
            </section>

            <section class="pn detail">
              @if (shown(); as r) {
                @if (r.facility; as x) {
                  <div class="tag"><span class="pill" [style.background]="GOOD" style="color: #0b1220">Facility</span>
                    <span class="k">{{ x.spend ? money(x.spend) + ' each summer' : 'Nothing put in' }}</span></div>
                  <h4>{{ x.name }}</h4>
                  <p class="said">{{ x.what }}.</p>
                  <div class="facts">
                    <div><small>Rating</small><b [style.color]="vsColour(x)">{{ x.rating }}</b></div>
                    <div><small>A club your size</small><b>{{ x.standing }}</b></div>
                    <div><small>{{ x.kind === 'training' ? 'Growth' : 'Training injuries' }}</small>
                      <b [style.color]="x.pc > 0 ? GOOD : x.pc < 0 ? 'var(--danger)' : null">{{ effect(x.kind, x.pc) }}</b></div>
                  </div>
                  <span class="k">Next summer, by what you put in</span>
                  <table class="plain">
                    <thead><tr><th>Each summer</th><th class="num">Rating</th><th class="num">{{ x.kind === 'training' ? 'Growth' : 'Injuries' }}</th></tr></thead>
                    <tbody>
                      @for (n of steps(x); track n.spend) {
                        <tr [class.yours]="n.spend === x.spend"><td>{{ n.spend ? money(n.spend) : 'Nothing extra' }}{{ n.spend === x.spend ? ' · yours' : '' }}</td>
                          <td class="num">{{ n.rating }}</td><td class="num">{{ effect(x.kind, n.pc) }}</td></tr>
                      }
                    </tbody>
                  </table>
                  <div class="box"><span class="rule good"></span><div><b>Your assistant</b><small>{{ read(x) }}</small></div></div>
                } @else {
                  <div class="tag"><span class="pill" [style.background]="GROUND" style="color: #0b1220">The ground</span>
                    <span class="k">{{ money(c.finances.ticket) }} a ticket</span></div>
                  <h4>The ground</h4>
                  <p class="said">Full {{ v.soldOut }} {{ v.soldOut === 1 ? 'time' : 'times' }} in the last {{ v.of }} at home. New seats earn money
                    only on days like those.</p>
                  <div class="facts">
                    <div><small>Seats</small><b style="color: #B3A8FF">{{ seats(v.seats) }}</b></div>
                    <div><small>Built by the club</small><b>{{ seats(v.built) }}</b></div>
                    <div><small>Full, last {{ v.of }}</small><b style="color: var(--accent)">{{ v.soldOut }}</b></div>
                  </div>
                  @if (v.works; as w) {
                    <span class="k">Being built</span>
                    <div class="box"><span class="rule good"></span><div><b>{{ seats(w.seats) }} new seats</b>
                      <small>Works from {{ day(w.starts) }}, open {{ day(w.opens) }}. {{ money(w.paid) }} of {{ money(w.cost) }} paid.</small></div></div>
                  } @else {
                    <span class="k">Building on it</span>
                    <table class="plain">
                      <thead><tr><th>What</th><th class="num">Seats</th><th class="num">Cost</th><th class="num">Opens</th></tr></thead>
                      <tbody>
                        @for (s of v.stands; track s.size) {
                          <tr><td>{{ s.name }}</td><td class="num">+{{ seats(s.seats) }}</td><td class="num">{{ money(s.cost) }}</td><td class="num">{{ day(s.opens) }}</td></tr>
                        }
                      </tbody>
                    </table>
                  }
                  <p class="note">Paid month by month while it is built, with a tenth of the ground shut. The board decides.</p>
                }
              }
            </section>
          </div>
        } @else {
          <p class="quiet">Nothing to show yet.</p>
        }
      }
    </div>
  `,
  styles: `
    .board-screen { min-height: 0; height: 100%; display: flex; flex-direction: column; gap: 14px; }
    .tabsrow { display: flex; align-items: center; gap: 12px; min-height: 22px; }
    .tabsrow .season { margin-left: auto; font-size: 13px; color: var(--faint); }
    .spacer { flex: 1; }
    .k { font: 600 10.5px var(--body-font); letter-spacing: .14em; text-transform: uppercase; color: var(--faint); }
    .quiet { color: var(--faint); font-size: 13px; font-style: italic; margin: 4px 0; }
    .note { margin: 0; font-size: 12.5px; color: var(--faint); line-height: 1.5; }

    .bd { display: grid; grid-template-columns: clamp(340px, 24vw, 420px) minmax(0, 1fr) minmax(0, 1fr); gap: 16px; flex: 1; min-height: 0; }
    .pn { background: var(--panel); border: 1px solid var(--line); border-radius: 18px; padding: 16px 18px;
      display: flex; flex-direction: column; gap: 12px; min-height: 0; overflow: auto; }

    .mid { display: flex; flex-direction: column; gap: 10px; min-height: 0; overflow: auto; }
    .hdr { display: flex; align-items: center; gap: 10px; }
    .hdr.crowds { margin-top: 8px; }
    .hdr .muted { font-size: 12.5px; color: var(--faint); }
    .asks { display: flex; flex-direction: column; gap: 10px; padding: 2px; }
    .ob { display: grid; grid-template-columns: auto minmax(0, 1fr) auto; gap: 12px; align-items: center; padding: 12px 14px;
      border-radius: 14px; background: rgba(0, 0, 0, .22); border: 1px solid var(--line); color: inherit; font: inherit; text-align: left; cursor: pointer; }
    .ob b { display: block; font: 700 17px var(--heading); }
    .ob small { display: block; color: var(--faint); font-size: 12.5px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .ob.on { border-color: rgba(245, 184, 61, .45); }
    .ob:focus { outline: none; border-color: var(--accent); background: rgba(245, 184, 61, .1); box-shadow: 0 0 0 1px var(--accent) inset; }
    .pri { width: 8px; height: 38px; border-radius: 4px; }
    .pips { display: flex; gap: 3px; flex: none; }
    .pips i { width: 14px; height: 8px; border-radius: 2px; background: rgba(255, 255, 255, .08); }

    .detail { gap: 14px; }
    .detail .tag { display: flex; align-items: center; gap: 10px; }
    .pill { font: 700 11px var(--body-font); letter-spacing: .06em; padding: 3px 10px; border-radius: 999px; text-transform: uppercase; }
    .detail h4 { margin: 0; font: 800 30px/1.1 var(--heading); }
    .said { margin: 0; font-size: 14px; line-height: 1.5; color: var(--muted); }
    .facts { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 10px; }
    .facts div { padding: 10px 12px; border-radius: 12px; background: rgba(0, 0, 0, .25); border: 1px solid var(--line); min-width: 0; }
    .facts small { display: block; color: var(--faint); font-size: 11px; letter-spacing: .08em; text-transform: uppercase; }
    .facts b { display: block; font: 800 22px/1.2 var(--heading); margin-top: 2px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .box { display: flex; gap: 12px; padding: 12px 14px; border-radius: 12px; background: rgba(0, 0, 0, .25); border: 1px solid var(--line); }
    .box .rule { width: 4px; border-radius: 2px; flex: none; background: var(--line-strong); }
    .box .rule.good { background: var(--good); }
    .box b { display: block; font: 600 11px var(--body-font); color: var(--faint); letter-spacing: .06em; text-transform: uppercase; }
    .box small { display: block; margin-top: 3px; font-size: 14px; color: var(--muted); line-height: 1.45; }
    .detail .note { margin-top: auto; }

    @media (max-width: 1200px) { .bd { grid-template-columns: minmax(0, 1fr); } }
  `,
})
export class ClubFacilitiesPage extends CareerPage {
  protected override readonly hints = '▲ ▼ The list · A Put money in, or ask the board to build';
  private readonly dialog = inject(MatDialog);
  protected readonly money = money;
  protected readonly day = day;
  protected readonly GOOD = GOOD;
  protected readonly GROUND = GROUND;

  protected readonly club = signal<ClubView | null>(null);
  protected readonly v = signal<FacilitiesView | null>(null);
  protected readonly rowKey = signal<string | null>(null);

  protected readonly seats = (n: number) => n.toLocaleString('en-GB');

  protected readonly rows = computed<Row[]>(() => {
    const v = this.v();
    if (!v) return [];
    const pips = (q: number) => Math.max(1, Math.min(5, Math.round(q / 20)));
    const rows: Row[] = v.facilities.map(x => {
      const vs = x.rating - x.standing;
      return { key: x.kind, name: x.name, level: pips(x.rating), colour: GOOD, facility: x,
        sub: `rating ${x.rating} · ${vs === 0 ? 'as a club your size' : Math.abs(vs) + (vs > 0 ? ' above' : ' below') + ' a club your size'}` };
    });
    const t = this.club()?.finances.ticket;
    rows.push({ key: 'ground', name: 'The ground', level: pips(Math.min(100, (v.seats / 60000) * 100)), colour: GROUND, facility: null,
      sub: `${this.seats(v.seats)} seats${t ? ' · ' + money(t) + ' a ticket' : ''} · full ${v.soldOut} of the last ${v.of}` });
    return rows;
  });
  protected readonly shown = computed(() => this.rows().find(r => r.key === this.rowKey()) ?? this.rows()[0] ?? null);

  /** What goes into both facilities each summer. */
  protected readonly putIn = computed(() => (this.v()?.facilities ?? []).reduce((a, x) => a + x.spend, 0));

  protected readonly doNow = computed(() => {
    const f = this.v()?.facilities ?? [];
    return f.map(x => x.what).join('. ') + '.';
  });

  /** "+2%", "−1%" or "as usual". */
  protected effect(kind: string, pc: number) {
    if (pc === 0) return 'as usual';
    return kind === 'training' ? `${pc > 0 ? '+' : '−'}${Math.abs(pc)}%` : `${pc > 0 ? '−' : '+'}${Math.abs(pc)}%`;
  }

  protected vsColour(x: FacilityView) {
    return x.rating > x.standing ? GOOD : x.rating < x.standing ? 'var(--danger)' : null;
  }

  /** The table's rows: nothing, half, one and two ordinary years, and what is put in now. */
  protected steps(x: FacilityView): FacilityStepView[] {
    const paid = x.next.filter(n => n.spend > 0);
    const half = paid[0]?.spend ?? 0;
    return x.next.filter(n => n.spend === 0 || n.spend === x.spend || (half > 0 && [1, 2, 4].includes(Math.round(n.spend / half)) && n.spend % half === 0));
  }

  /** The assistant's read of where the money takes it, and whether the next step is worth it. */
  protected read(x: FacilityView) {
    const now = x.next.find(n => n.spend === x.spend);
    const more = x.next.filter(n => n.spend > x.spend);
    const next = more[0];
    const top = more[more.length - 1];
    const keep = now ? `Another summer at ${x.spend ? money(x.spend) : 'nothing extra'} leaves it at ${now.rating}.` : '';
    if (!next) return `${keep} That is as far as money takes it.`;
    if (top && top.rating - (now?.rating ?? x.rating) <= 1) return `${keep} More would barely move it now.`;
    return `${keep} ${money(next.spend)} would make it ${next.rating}; each step after that buys less.`;
  }

  protected key(e: KeyboardEvent) {
    if (e.key === 'Enter') {
      const r = this.shown();
      if (r) { e.preventDefault(); void this.open(r); return; }
    }
    listKey(e);
  }

  /** A on a row: the facility's spend, or the ground's stands; the page read again if anything changed. */
  protected async open(r: Row) {
    const view = this.v();
    if (!view) return;
    const ref = openCareerDialog(this.dialog, FacilityDialog, { view, kind: r.key } satisfies FacilityData);
    if (await firstValue(ref.afterClosed())) await this.notify.guard(() => this.load());
    requestAnimationFrame(() => padFocus(`.board-screen [data-fac="${r.key}"]`, { take: true }));
  }

  protected async load() {
    const [club, v] = await Promise.all([this.api.club(), this.api.facilities().catch(() => null)]);
    this.club.set(club);
    this.v.set(v);
    padFocus('.board-screen [data-fac]');
  }

  protected shortDate(iso: string) {
    return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { day: 'numeric', month: 'short' });
  }
}
