import { Component, computed, inject, signal } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { day, money } from '../core/format';
import { ClubView, FacilitiesView, FacilityLevelView, FacilityRankView } from '../core/models';
import { BetweenJobs } from '../shared/between-jobs';
import { CareerPage } from '../shared/career-page';
import { firstValue, openCareerDialog } from '../shared/dialogs';
import { FACILITY_COLOURS, FacilityData, FacilityDialog } from '../shared/facility-dialog';
import { FacilityRing } from '../shared/facility-ring';
import { padFocus } from '../shared/pad-list';

/** A line of a ranking, or the dots between the parts of it shown. */
type RankLine = FacilityRankView | null;

/**
 * Club → Facilities (docs/facilities-plan.md, part 4): one page. Four rings across the top — the
 * training ground, the medical centre, the youth facilities, each a level cut into ten parts with
 * the league's average marked, and the ground, lit to how full it is. ◀ ▶ moves between them; under
 * them, for the one in focus, what it does now and at the next level, the next level with A to ask
 * the board, and the league ranked by it. The ground in focus shows the ways to build, the season's
 * home crowds, and the league by seats.
 */
@Component({
  selector: 'fl-club-facilities',
  imports: [BetweenJobs, FacilityRing],
  template: `
    <div class="screen no-tabs fac-screen">
      @if (state.info()?.managing === false) {
        <fl-between-jobs what="A club's facilities" />
      } @else if (club(); as c) {
        @if (v(); as v) {
          <div class="tabsrow">
            <span class="season">{{ c.name }} · {{ seats(v.seats) }} seats · upkeep {{ v.upkeep ? money(v.upkeep) + ' a season above the start' : 'as when you came' }}
              · {{ v.busy ? 'a project under way' : 'nothing being built' }}</span>
          </div>
          <div class="fp">
            <div class="cards4">
              @for (f of v.facilities; track f.kind; let i = $index) {
                <button type="button" class="fc" data-fac-card [attr.data-fac]="f.kind" [class.on]="f.kind === focus()"
                        (focus)="focus.set(f.kind)" (keydown)="key($event, i)" (click)="focus.set(f.kind); ask()">
                  <fl-facility-ring [level]="f.level" [colour]="colour(f.kind)" [average]="f.league" [size]="140">
                    <b [style.color]="colour(f.kind)">{{ f.level }}</b><small>of 10</small>
                  </fl-facility-ring>
                  <h4>{{ f.name }}</h4>
                  <div class="vs"><span>League <b>{{ f.league.toFixed(1) }}</b></span><span>World <b>{{ f.world.toFixed(1) }}</b></span></div>
                  <span class="st" [class.up]="f.where === 'above the league'" [class.dn]="f.where !== 'above the league' && f.where !== 'level with the league'">
                    {{ f.works ? 'building level ' + f.works.to : f.where }}</span>
                </button>
              }
              <button type="button" class="fc" data-fac-card data-fac="ground" [class.on]="focus() === 'ground'"
                      (focus)="focus.set('ground')" (keydown)="key($event, 3)" (click)="focus.set('ground'); ask()">
                <fl-facility-ring [fill]="fullShare()" [colour]="colour('ground')" [size]="140">
                  <b class="seats" [style.color]="colour('ground')">{{ seats(v.seats) }}</b><small>seats · {{ (fullShare() * 100).toFixed(0) }}% full</small>
                </fl-facility-ring>
                <h4>The ground</h4>
                <div class="vs"><span>League average <b>{{ seats(leagueSeats()) }}</b></span></div>
                <span class="st">{{ v.works ? 'building' : 'full ' + v.soldOut + ' of ' + v.of + ' at home' }}</span>
              </button>
            </div>

            @if (shown(); as f) {
              <div class="lower">
                <section class="pn">
                  <div class="hdr"><span class="k">What the {{ f.name.toLowerCase() }} {{ f.kind === 'youth' ? 'do' : 'does' }}</span></div>
                  <div>
                    <div class="nt hd"><span></span><span class="a">Now · level {{ f.level }}</span>
                      <span class="b">{{ f.level >= 10 ? '' : 'At level ' + (f.works?.to ?? f.level + 1) }}</span></div>
                    @for (b of f.benefits; track b.name) {
                      <div class="nt"><span>{{ b.name }}</span><span class="a">{{ b.now }}</span><span class="b">{{ b.next }}</span></div>
                    }
                  </div>
                  <p class="note">Measured against a {{ f.name.toLowerCase() }} of the world's average level, {{ f.world.toFixed(1) }}.
                    @if (f.kind === 'training') { It never sets how long a player takes to learn; it only makes it faster or slower. }</p>
                </section>

                <section class="pn nl">
                  @if (f.works; as w) {
                    <span class="k">Being built</span>
                    <div class="nlb">
                      <fl-facility-ring [level]="w.to" [colour]="colour(f.kind)" [size]="72"><span class="n" [style.color]="colour(f.kind)">{{ w.to }}</span></fl-facility-ring>
                      <h4>{{ f.name }} level {{ w.to }}</h4>
                    </div>
                    <div class="cmp">
                      <div><small>Opens</small><b>{{ day(w.opens) }}</b></div>
                      <div><small>Paid</small><b>{{ money(w.paid) }}</b></div>
                      <div><small>Of</small><b style="color: var(--accent)">{{ money(w.cost) }}</b></div>
                    </div>
                    <p class="note">Paid month by month while it is built. Nothing else is started until it opens.</p>
                  } @else if (f.next; as n) {
                    <span class="k">The next level</span>
                    <div class="nlb">
                      <fl-facility-ring [level]="n.level" [colour]="colour(f.kind)" [size]="72"><span class="n" [style.color]="colour(f.kind)">{{ n.level }}</span></fl-facility-ring>
                      <h4>{{ f.name }} level {{ n.level }}</h4>
                    </div>
                    <div class="cmp">
                      <div><small>Cost</small><b style="color: var(--accent)">{{ money(n.cost) }}</b></div>
                      <div><small>Takes</small><b>{{ n.months === 12 ? 'a year' : n.months + ' months' }}</b></div>
                      <div><small>Upkeep</small><b>+{{ money(n.upkeep) }}</b></div>
                    </div>
                    <div class="box"><span class="rule good"></span><div><b>Your assistant</b><small>{{ n.read }}</small></div></div>
                    <span class="spacer"></span>
                    <div class="ask" [class.off]="v.busy || !!f.refused">
                      <span class="pad-btn a">A</span>
                      <div><b>Ask the board for level {{ n.level }}</b>
                        <small>{{ v.busy ? 'Another project comes first' : f.refused ? 'The board said no on ' + day(f.refused) : 'It answers on the spot' }}</small></div>
                    </div>
                  } @else {
                    <span class="k">The next level</span>
                    <p class="note">Level 10: as good as a club's can be.</p>
                  }
                </section>

                <section class="pn">
                  <div class="hdr"><span class="k">{{ f.name }} in the league</span><span class="spacer"></span>
                    <span class="legend"><span class="sw"></span>average {{ f.league.toFixed(1) }}</span></div>
                  <div class="rank">
                    @for (r of short(f.ranking); track $index) {
                      @if (r; as r) {
                        <div class="lc" [class.yours]="r.yours"><span class="rk">{{ r.rank }}</span><span class="nm">{{ r.club }}</span>
                          <div class="meter"><i [style.width.%]="r.level * 10" [style.background]="colour(f.kind)"></i><span class="avg" [style.left.%]="f.league * 10"></span></div>
                          <span class="v">{{ r.level }}</span></div>
                      } @else { <div class="lc"><span class="dots">· · ·</span></div> }
                    }
                  </div>
                </section>
              </div>
            } @else {
              <div class="lower">
                <section class="pn">
                  <div class="hdr"><span class="k">Ways to build</span></div>
                  @if (v.works; as w) {
                    <div class="box"><span class="rule good"></span><div><b>{{ seats(w.seats) }} new seats</b>
                      <small>Works from {{ day(w.starts) }}, open {{ day(w.opens) }}. {{ money(w.paid) }} of {{ money(w.cost) }} paid.</small></div></div>
                  } @else if (v.busy) {
                    <p class="note">A facility is being built. The ground waits until it opens.</p>
                  } @else {
                    <div>
                      <div class="nt hd g"><span></span><span class="b">Seats</span><span class="a">Cost</span><span class="a">Opens</span><span class="a">A season</span></div>
                      @for (s of v.stands; track s.size) {
                        <div class="nt g"><span><b class="sn">{{ s.name }}</b></span><span class="b" [style.color]="colour('ground')">+{{ seats(s.seats) }}</span>
                          <span class="a">{{ money(s.cost) }}</span><span class="a">{{ monthYear(s.opens) }}</span>
                          <span class="a">{{ s.season ? money(s.season) : '—' }}</span></div>
                      }
                    </div>
                    <span class="spacer"></span>
                    <div class="ask"><span class="pad-btn a">A</span><div><b>Ask the board to build</b><small>New seats earn money only on the days the ground fills</small></div></div>
                  }
                </section>
                <section class="pn">
                  <div class="hdr"><span class="k">Home crowds this season</span><span class="spacer"></span>
                    <span class="legend"><span class="sw g"></span>sold out</span></div>
                  @if (crowds().length) {
                    <div class="bars">
                      @for (g of crowds(); track g.date) {
                        <div class="c" [attr.title]="g.visitors + ': ' + seats(g.crowd)">
                          <i [style.height.%]="g.capacity ? g.crowd * 100 / g.capacity : 0" [class.full]="g.capacity > 0 && g.crowd >= g.capacity * 0.98"></i>
                          <small>{{ initials(g.visitors) }}</small></div>
                      }
                    </div>
                  } @else { <p class="note">No home league match yet this season.</p> }
                </section>
                <section class="pn">
                  <div class="hdr"><span class="k">The league by seats</span></div>
                  <div class="rank">
                    @for (r of short(v.leagueSeats); track $index) {
                      @if (r; as r) {
                        <div class="lc" [class.yours]="r.yours"><span class="rk">{{ r.rank }}</span><span class="nm">{{ r.club }}</span>
                          <div class="meter"><i [style.width.%]="r.level * 100 / maxSeats()" [style.background]="colour('ground')"></i></div>
                          <span class="v w">{{ seats(r.level) }}</span></div>
                      } @else { <div class="lc"><span class="dots">· · ·</span></div> }
                    }
                  </div>
                </section>
              </div>
            }
          </div>
        } @else {
          <p class="quiet">Nothing to show yet.</p>
        }
      }
    </div>
  `,
  styles: `
    .fac-screen { min-height: 0; height: 100%; display: flex; flex-direction: column; gap: 14px; }
    .tabsrow { display: flex; align-items: center; gap: 12px; min-height: 22px; }
    .tabsrow .season { margin-left: auto; font-size: 13px; color: var(--faint); }
    .spacer { flex: 1; }
    .k { font: 600 10.5px var(--body-font); letter-spacing: .14em; text-transform: uppercase; color: var(--faint); }
    .quiet { color: var(--faint); font-size: 13px; font-style: italic; margin: 4px 0; }
    .note { margin: 0; font-size: 12.5px; color: var(--faint); line-height: 1.5; }

    .fp { display: flex; flex-direction: column; gap: 16px; flex: 1; min-height: 0; }
    .cards4 { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 16px; flex: none; }
    .fc { display: flex; flex-direction: column; align-items: center; gap: 6px; padding: 14px 16px; border-radius: 18px;
      background: var(--card-face); border: 1px solid var(--line); box-shadow: var(--card-shadow); color: var(--text); font: inherit;
      text-align: center; cursor: pointer; }
    .fc.on { border-color: rgba(245, 184, 61, .45); }
    .fc:focus { outline: none; border-color: var(--accent); box-shadow: 0 0 0 1px var(--accent) inset, var(--card-shadow); }
    .fc fl-facility-ring b { font: 700 52px/1 var(--heading); }
    .fc fl-facility-ring b.seats { font-size: 30px; }
    .fc fl-facility-ring small { font: 600 11px var(--body-font); color: var(--faint); margin-top: 2px; }
    .fc h4 { margin: 0; font: 700 20px var(--heading); }
    .fc .vs { display: flex; gap: 14px; font-size: 12px; color: var(--muted); }
    .fc .vs b { color: var(--text); font-weight: 700; }
    .st { font: 700 10px var(--body-font); letter-spacing: .08em; text-transform: uppercase; padding: 4px 9px; border-radius: 999px;
      background: rgba(255, 255, 255, .06); color: var(--muted); }
    .st.up { background: var(--good-soft); color: var(--good); }
    .st.dn { background: var(--danger-soft); color: var(--danger); }

    .lower { display: grid; grid-template-columns: minmax(0, 1.3fr) minmax(0, 1fr) minmax(300px, .9fr); gap: 16px; flex: 1; min-height: 0; }
    .pn { background: var(--panel); border: 1px solid var(--line); border-radius: 18px; padding: 16px 18px;
      display: flex; flex-direction: column; gap: 12px; min-height: 0; overflow: auto; }
    .hdr { display: flex; align-items: center; gap: 10px; }
    .legend { font-size: 12px; color: var(--faint); display: flex; align-items: center; gap: 6px; }
    .legend .sw { display: inline-block; width: 3px; height: 12px; border-radius: 1px; background: var(--accent); }
    .legend .sw.g { width: 10px; height: 10px; border-radius: 2px; background: #FFA27A; }
    .nt { display: grid; grid-template-columns: minmax(0, 1fr) 150px 110px; gap: 10px; align-items: center; padding: 10px 4px;
      border-top: 1px solid var(--row-line); font-size: 13.5px; }
    .nt.g { grid-template-columns: minmax(0, 1fr) 80px 70px 80px 80px; }
    .nt.hd { border-top: 0; font: 600 10px var(--body-font); letter-spacing: .1em; text-transform: uppercase; color: var(--faint); padding-bottom: 4px; }
    .nt .a, .nt .b { text-align: right; white-space: nowrap; }
    .nt .a { color: var(--muted); }
    .nt .b { color: var(--good); font-weight: 700; }
    .nt.hd .a, .nt.hd .b { color: var(--faint); font-weight: 600; }
    .nt .sn { font: 700 15px var(--heading); }

    .nl .nlb { display: flex; align-items: center; gap: 16px; }
    .nl .nlb .n { font: 700 24px var(--heading); }
    .nl h4 { margin: 0; font: 700 24px var(--heading); }
    .cmp { flex: none; display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 8px; }
    .cmp div { padding: 10px 12px; border-radius: 12px; background: var(--inset); border: 1px solid var(--line); min-width: 0; }
    .cmp small { display: block; font: 600 10px var(--body-font); letter-spacing: .08em; text-transform: uppercase; color: var(--faint); }
    .cmp b { font: 700 20px var(--heading); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; display: block; }
    .box { display: flex; gap: 12px; padding: 12px 14px; border-radius: 12px; background: rgba(0, 0, 0, .25); border: 1px solid var(--line); }
    .box .rule { width: 4px; border-radius: 2px; flex: none; background: var(--good); }
    .box b { display: block; font: 600 11px var(--body-font); color: var(--faint); letter-spacing: .06em; text-transform: uppercase; }
    .box small { display: block; margin-top: 3px; font-size: 14px; color: var(--muted); line-height: 1.45; }
    .ask { display: flex; align-items: center; gap: 10px; padding: 12px 14px; border-radius: 12px; background: var(--accent-soft); border: 1px solid var(--accent-line); }
    .ask.off { opacity: .55; }
    .ask b { display: block; font: 700 15px var(--heading); color: var(--text); }
    .ask small { display: block; color: var(--muted); font-size: 12px; }

    .rank { display: flex; flex-direction: column; gap: 2px; }
    .lc { display: grid; grid-template-columns: 22px minmax(0, 1fr) 70px 44px; align-items: center; gap: 8px; padding: 4px 8px; border-radius: 9px; font-size: 12.5px; }
    .lc .rk { color: var(--faint); text-align: right; font-variant-numeric: tabular-nums; }
    .lc .nm { white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .lc .v { font: 700 15px var(--heading); text-align: right; }
    .lc .v.w { font-size: 12.5px; }
    .lc.yours { background: var(--yours-row); box-shadow: inset 3px 0 0 var(--accent); }
    .lc.yours .nm { font-weight: 700; }
    .lc .dots { color: var(--faint); text-align: center; grid-column: 1 / -1; font-size: 11px; line-height: 8px; }
    .meter { height: 8px; border-radius: 4px; background: rgba(255, 255, 255, .07); position: relative; }
    .meter i { display: block; height: 100%; border-radius: 4px; }
    .meter .avg { position: absolute; top: -4px; bottom: -4px; width: 2px; border-radius: 1px; background: var(--accent); box-shadow: 0 0 0 2px #10172A; }

    .bars { display: flex; align-items: flex-end; gap: 6px; flex: 1; min-height: 140px; }
    .bars .c { flex: 1; display: flex; flex-direction: column; align-items: center; gap: 4px; height: 100%; justify-content: flex-end; }
    .bars i { display: block; width: 100%; border-radius: 4px 4px 0 0; background: rgba(255, 162, 122, .35); min-height: 2px; }
    .bars i.full { background: #FFA27A; }
    .bars small { font-size: 10px; color: var(--faint); }

    @media (max-width: 1200px) { .lower, .cards4 { grid-template-columns: minmax(0, 1fr); } }
  `,
})
export class ClubFacilitiesPage extends CareerPage {
  protected override readonly hints = '◀ ▶ Facility · A Ask for the next level';
  private readonly dialog = inject(MatDialog);
  protected readonly money = money;
  protected readonly day = day;

  protected readonly club = signal<ClubView | null>(null);
  protected readonly v = signal<FacilitiesView | null>(null);
  protected readonly focus = signal<string>('training');

  protected readonly seats = (n: number) => Math.round(n).toLocaleString('en-GB');
  protected readonly colour = (kind: string) => FACILITY_COLOURS[kind] ?? '#3DD9C1';

  protected readonly shown = computed<FacilityLevelView | null>(() => this.v()?.facilities.find(f => f.kind === this.focus()) ?? null);
  protected readonly crowds = computed(() => [...(this.v()?.crowds ?? [])].reverse());
  protected readonly fullShare = computed(() => {
    const withCap = (this.v()?.crowds ?? []).filter(g => g.capacity > 0);
    return withCap.length ? Math.min(1, withCap.reduce((a, g) => a + g.crowd / g.capacity, 0) / withCap.length) : 0;
  });
  protected readonly leagueSeats = computed(() => {
    const l = this.v()?.leagueSeats ?? [];
    return l.length ? l.reduce((a, r) => a + r.level, 0) / l.length : 0;
  });
  protected readonly maxSeats = computed(() => Math.max(1, ...(this.v()?.leagueSeats ?? []).map(r => r.level)));

  /** The top four, yours and its neighbours, and the last, with dots where lines are left out. */
  protected short(rows: FacilityRankView[]): RankLine[] {
    const you = rows.find(r => r.yours)?.rank ?? 0;
    const keep = rows.filter(r => r.rank <= 4 || Math.abs(r.rank - you) <= 1 || r.rank === rows.length);
    const out: RankLine[] = [];
    let prev = 0;
    for (const r of keep) {
      if (r.rank - prev > 1) out.push(null);
      out.push(r);
      prev = r.rank;
    }
    return out;
  }

  /** A short name for a bar of the crowds chart. */
  protected initials(name: string) {
    const words = name.split(/\s+/).filter(w => /^[A-Za-zÀ-ÿ]/.test(w) && !/^(FC|SC|SV|VfB|VfL|TSG|AC|AS|CF|CD|SD|UD|RC|FK|SK)$/.test(w));
    return (words[0] ?? name).slice(0, 3).toUpperCase();
  }

  protected monthYear(iso: string) {
    return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { month: 'short', year: 'numeric' });
  }

  /** ◀ ▶ between the four rings. */
  protected key(e: KeyboardEvent, i: number) {
    if (e.key !== 'ArrowRight' && e.key !== 'ArrowLeft') return;
    e.preventDefault();
    const cards = Array.from(document.querySelectorAll<HTMLElement>('.fac-screen [data-fac-card]'));
    cards[Math.max(0, Math.min(cards.length - 1, i + (e.key === 'ArrowRight' ? 1 : -1)))]?.focus();
  }

  /** A on a ring: the popup asking for the next level, or the ground's stands; the page read again if anything changed. */
  protected async ask() {
    const view = this.v();
    if (!view) return;
    const kind = this.focus();
    const f = view.facilities.find(x => x.kind === kind);
    if (f && (!f.next || f.works)) return;
    const ref = openCareerDialog(this.dialog, FacilityDialog, { view, kind } satisfies FacilityData);
    if (await firstValue(ref.afterClosed())) await this.notify.guard(() => this.load());
    requestAnimationFrame(() => padFocus(`.fac-screen [data-fac="${kind}"]`, { take: true }));
  }

  protected async load() {
    const [club, v] = await Promise.all([this.api.club(), this.api.facilities().catch(() => null)]);
    this.club.set(club);
    this.v.set(v);
    requestAnimationFrame(() => padFocus(`.fac-screen [data-fac="${this.focus()}"]`));
  }
}
