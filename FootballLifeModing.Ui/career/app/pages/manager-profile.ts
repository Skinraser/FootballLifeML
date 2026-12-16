import { Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { toSignal } from '@angular/core/rxjs-interop';
import { map } from 'rxjs';
import { Crest } from '@ui/shared/crest';
import { INSTRUCTION_CHOICES, InstructionKey, ManagerProfile, ManagerSeason } from '../core/models';
import { ordinal } from '../core/format';
import { CareerPage } from '../shared/career-page';
import { TeamLink } from '../shared/team-link';
import { MANAGER_STYLES, initials, monthYear, wdl } from '../shared/manager-card';

/** His instructions as bars: how far along its list of choices each one is. */
const BARS: { key: InstructionKey; label: string }[] = [
  { key: 'mentality', label: 'Mentality' }, { key: 'pressing', label: 'Pressing' }, { key: 'line', label: 'Defensive line' },
  { key: 'tempo', label: 'Tempo' }, { key: 'width', label: 'Width' }, { key: 'passing', label: 'Passing' },
];
const SHADES = ['#F5B83D', '#5AA9FF', '#3DD9C1'];

/**
 * A manager's own page (/world/manager?id=…), laid out as a player's is: who he is across the
 * top, then how his sides play, his record season by season — or, for a former player, the
 * player he was — and what he is known for. LT / RT switch the middle between the two.
 */
@Component({
  selector: 'fl-manager-profile',
  imports: [Crest, TeamLink],
  template: `
    @if (m(); as m) {
      <div class="sp">
        <header class="head" [class.ex]="!!m.asPlayer">
          <span class="disc"><span>{{ initials(m.name) }}</span></span>
          <div class="who">
            <div class="line1">
              <span class="pos">MANAGER</span>
              <span class="muted crest-line">
                @if (m.nationId) { <fl-crest kind="nations" [id]="m.nationId" [name]="m.nation ?? ''" style="--crest-size: 14px" /> }
                {{ m.nation ?? 'No country' }} · {{ m.age }} yrs ·
                @if (m.clubId) { <a [flTeam]="m.clubId">{{ m.club }}</a> since {{ monthYear(m.since) }} }
                @else if (m.status === 'retired') { retired }
                @else { out of work{{ m.outForMonths !== null ? ' for ' + months(m.outForMonths) : '' }} }
              </span>
            </div>
            <div class="first">{{ firstName() }}</div>
            <h1>{{ lastName() }}</h1>
          </div>
          <div class="pills">
            <span class="pill"><b class="n">{{ m.seasons }}</b><small>Seasons</small></span>
            @if (m.asPlayer; as p) {
              <span class="pill pot"><b class="n">{{ p.bestLevel }}</b><small>Best as player</small></span>
            } @else {
              <span class="pill pot"><b class="n">{{ m.trophies }}</b><small>Trophies</small></span>
            }
            <span class="pill val"><b class="n">{{ m.asPlayer?.playedForYou ? 'Yours' : m.against ? 'W' + m.against.w + ' L' + m.against.l : '—' }}</b>
              <small>{{ m.asPlayer?.playedForYou ?? 'Against you' }}</small></span>
          </div>
          @if (m.asPlayer) {
            <div class="walk"><span class="kb">LT</span><span>{{ tabs[tab()] }}</span><span class="kb">RT</span></div>
          }
        </header>

        <div class="cols">
          <section class="card">
            <h3>How he plays</h3>
            <div class="style-tile"><span class="kk">His style</span><b>{{ m.style }} · {{ m.formation }}</b>
              <p>{{ m.styleNote ?? m.how }}</p></div>
            <div class="grp">
              <span class="kk">His instructions</span>
              @for (b of bars(); track b.label) {
                <div class="attr"><span>{{ b.label }}</span><span class="bar"><i [style.width.%]="b.width" [style.background]="b.colour"></i></span><span class="n">{{ b.value }}</span></div>
              }
              @if (m.plan.counter) { <div class="attr"><span>Counter</span><span></span><span class="n">On the break</span></div> }
            </div>
            <span class="kk">What he looks for in a player</span>
            <div class="tags">
              @for (l of m.looks; track l) { <span class="tag good">{{ l }}</span> }
              <span class="tag">{{ m.ageLean }}</span>
            </div>
          </section>

          @if (showPlayer() && m.asPlayer; as p) {
            <section class="card">
              <h3>As a player</h3>
              <div class="stats">
                <div><b>{{ p.position || '—' }}</b><small>Position</small></div>
                <div><b>{{ p.bestLevel || '—' }}</b><small>Best level</small></div>
                <div><b>{{ p.apps }}</b><small>Apps in the career</small></div>
                <div><b>{{ p.retiredAge ?? '—' }}</b><small>Retired at{{ p.retiredOn ? ', ' + p.retiredOn.slice(0, 4) : '' }}</small></div>
              </div>
              <table class="rec">
                <thead><tr><th>Years</th><th>Club</th><th class="r">Apps</th><th class="r">Goals</th></tr></thead>
                <tbody>
                  @for (c of p.clubs; track c.clubId + c.years) {
                    <tr><td class="n">{{ c.years }}</td>
                      <td><span class="crest-line"><fl-crest kind="clubs" [id]="c.clubId" [name]="c.club" style="--crest-size: 18px" />
                        <a [flTeam]="c.clubId">{{ c.club }}</a>@if (c.yours) { <span class="tag purple">yours</span> }</span></td>
                      <td class="r">{{ c.apps }}</td><td class="r">{{ c.goals }}</td></tr>
                  } @empty {
                    <tr><td colspan="4" class="muted">His playing days were before the career: only his best level is known.</td></tr>
                  }
                </tbody>
              </table>
            </section>
          } @else {
            <section class="card">
              <div class="rec-h"><h3>His career, job by job</h3>
                <span class="muted">{{ m.seasons }} {{ m.seasons === 1 ? 'season' : 'seasons' }} · {{ m.trophies }} {{ m.trophies === 1 ? 'trophy' : 'trophies' }}</span></div>
              @for (j of jobs(); track $index) {
                <article class="job" [class.now]="j.now" [class.old]="j.beforeOnly">
                  <header class="job-h">
                    <fl-crest kind="clubs" [id]="j.clubId" [name]="j.club" style="--crest-size: 30px" />
                    <div class="job-t">
                      <a [flTeam]="j.clubId">{{ j.club }}</a>
                      <small>{{ j.years }}{{ j.count ? ' · ' + j.count + (j.count === 1 ? ' season' : ' seasons') : '' }}{{ j.league ? ' · ' + j.league : '' }}</small>
                    </div>
                    @if (j.ending) { <span class="tag" [class]="'tag ' + j.endTone">{{ j.ending }}</span> }
                  </header>
                  @if (j.won.length) {
                    <div class="won">@for (w of j.won; track $index) { <span class="hchip cup">{{ w }}</span> }</div>
                  }
                  @for (r of j.seasons; track $index) {
                    <div class="srow" [class.gold]="r.gold">
                      <span class="sy n">{{ r.season }}</span>
                      <span class="sf">
                        @if (r.finished) { <b [class.champ]="r.finished === 1">{{ r.finished === 1 ? '1st · Champions' : ordinal(r.finished) }}</b> }
                        @else { <b class="dim">{{ r.verdict === 'In charge' ? 'under way' : '—' }}</b> }
                        <small>{{ r.left ? 'the club’s place; he had left' : r.league ?? '' }}</small>
                      </span>
                      <span class="runs">
                        @for (x of r.runs ?? []; track $index) {
                          <span class="hchip" [class]="'hchip ' + (x.won ? 'cup' : 'ran')">{{ x.won ? 'Won the ' + x.competition : x.competition + ' · ' + x.reached }}</span>
                        } @empty { @if (r.finished) { <span class="none">no cup run</span> } }
                      </span>
                    </div>
                  }
                  @if (j.before) { <p class="before">{{ j.before }}</p> }
                </article>
              } @empty {
                <p class="muted">He has not managed a club yet.</p>
              }
            </section>
          }

          <section class="card">
            <h3>Known for</h3>
            <div class="tags">@for (t of m.knownFor; track t.label) { <span class="tag" [class]="'tag ' + t.tone">{{ t.label }}</span> }</div>
            @if (m.known) { <p class="muted">{{ m.known }}</p> }
            <!-- his awards: Manager of the season and of the year (docs/awards.md) -->
            @if (m.awards?.length) {
              <h3 class="room-h">Awards</h3>
              <div class="lines">
                @for (h of m.awards!; track $index) {
                  <div [title]="h.why ?? ''"><span>{{ h.season }} · {{ h.league ?? 'the world' }}</span><b class="gold">{{ h.award }}</b></div>
                }
              </div>
            }
            @if (m.clubId) {
              <h3 class="room-h">At {{ m.club }}</h3>
              <div class="lines">
                <div><span>In charge since</span><b>{{ monthYear(m.since) }}</b></div>
                @if (m.contractEnds) { <div><span>Contract to</span><b>{{ monthYear(m.contractEnds) }}</b></div> }
                <div><span>Record here</span><b>{{ wdl(m.recordHere) }}</b></div>
                @if (m.board) { <div><span>The board</span><b [class]="m.boardTone ?? ''">{{ m.board }}</b></div> }
              </div>
            }
            <h3 class="room-h">Against you</h3>
            <div class="lines">
              <div><span>Record</span><b>{{ wdl(m.against) }}</b></div>
              <div><span>Last time</span><b>{{ m.lastTime ?? 'never met' }}</b></div>
            </div>
          </section>
        </div>
      </div>
    } @else if (missing()) {
      <p class="empty-state">There is no such manager.</p>
    }
  `,
  styles: `
    :host { display: block; height: 100%; min-height: 0; }
    .sp { height: 100%; min-height: 0; display: flex; flex-direction: column; gap: 16px; }
    .muted { color: var(--faint); font-size: 12.5px; }
    .n { font-variant-numeric: tabular-nums; }
    a { cursor: pointer; color: inherit; }
    .head { position: relative; flex: none; display: flex; align-items: center; gap: 22px; padding: 18px 22px; border-radius: 18px;
      border: 1px solid var(--line); --disc: #5AA9FF;
      background: radial-gradient(700px 240px at 12% 30%, color-mix(in srgb, var(--disc) 17%, transparent), transparent 70%) var(--panel); }
    .head.ex { --disc: #8B7CFF; }
    .disc { width: 96px; height: 96px; padding: 3px; border-radius: 50%; flex: none; display: grid;
      background: conic-gradient(from 220deg, var(--disc), rgba(255,255,255,.25), var(--disc)); }
    .disc > span { border-radius: 50%; display: grid; place-items: center; background: radial-gradient(circle at 35% 30%, #26304a, #121a2c);
      font: 700 32px var(--heading); color: var(--text); }
    .who { flex: 1; min-width: 0; }
    .line1 { display: flex; gap: 10px; align-items: center; }
    .pos { font-size: 11.5px; font-weight: 700; letter-spacing: .1em; padding: 3px 8px; border-radius: 6px;
      background: color-mix(in srgb, var(--disc) 14%, transparent); color: var(--disc); }
    .crest-line { display: inline-flex; align-items: center; gap: 6px; }
    .first { font-size: 15px; color: var(--muted); margin-top: 8px; }
    h1 { margin: 0; font: 800 44px/1 var(--heading); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .pills { display: flex; gap: 10px; }
    .pill { display: flex; flex-direction: column; align-items: center; justify-content: center; min-width: 84px; padding: 8px 12px; border-radius: 12px;
      background: var(--fill); }
    .pill b { font: 800 28px/1 var(--heading); }
    .pill small { font: 700 9.5px var(--body-font); letter-spacing: .12em; text-transform: uppercase; opacity: .8; margin-top: 4px; }
    .pill.pot { background: rgba(139, 124, 255, .14); color: #b3a8ff; }
    .pill.val b { font-size: 22px; }
    .walk { position: absolute; right: 22px; top: 10px; display: flex; gap: 6px; align-items: center; font-size: 12px; color: var(--faint); }
    .kb { font: 800 10px var(--body-font); padding: 2px 6px; border-radius: 5px; background: var(--fill); }

    .cols { flex: 1; min-height: 0; display: grid; grid-template-columns: 340px minmax(0, 1fr) 300px; gap: 16px; }
    .card { min-height: 0; overflow-y: auto; display: flex; flex-direction: column; gap: 12px; padding: 16px 18px; border-radius: 16px;
      border: 1px solid var(--line); background: linear-gradient(180deg, var(--panel), var(--panel-2)); }
    .card h3 { margin: 0; font: 700 17px var(--heading); }
    .room-h { margin-top: 6px !important; }
    .grp { display: flex; flex-direction: column; gap: 6px; }
    .attr { display: grid; grid-template-columns: 110px minmax(0, 1fr) 96px; gap: 10px; align-items: center; font-size: 12.5px; color: var(--muted); }
    .attr .bar { height: 5px; border-radius: 3px; background: rgba(255, 255, 255, .07); overflow: hidden; }
    .attr .bar i { display: block; height: 100%; border-radius: 3px; }
    .attr .n { text-align: right; font-weight: 600; color: var(--text); }
    table.rec { width: 100%; border-collapse: collapse; font-size: 13px; }
    table.rec th { text-align: left; font: 600 11px var(--body-font); color: var(--muted); padding: 6px 8px; }
    table.rec td { padding: 9px 8px; border-top: 1px solid var(--line); white-space: nowrap; }
    table.rec .r { text-align: right; }
    table.rec tr.before td { color: var(--faint); }
    .stats { display: grid; grid-template-columns: repeat(4, 1fr); gap: 8px; }
    .stats > div { padding: 10px 12px; border-radius: 10px; background: var(--fill); border: 1px solid var(--line); }
    .stats b { display: block; font: 700 22px var(--heading); }
    .stats small { font-size: 11px; color: var(--faint); }
    .lines { display: flex; flex-direction: column; }
    .lines > div { display: flex; justify-content: space-between; gap: 12px; padding: 7px 0; border-bottom: 1px solid var(--line); font-size: 13px; }
    .lines > div > span { color: var(--muted); }
    .lines b { text-align: right; }
    .lines b.good { color: var(--good); } .lines b.warn { color: var(--accent); } .lines b.bad { color: var(--danger); }
    .rec-h { display: flex; align-items: baseline; gap: 12px; }
    .rec-h .muted { margin-left: auto; }
    .job { display: flex; flex-direction: column; gap: 6px; padding: 12px 14px; border-radius: 14px; background: rgba(0, 0, 0, .2);
      border: 1px solid var(--line); flex: none; }
    .job.now { border-color: rgba(245, 184, 61, .45); }
    .job.old { opacity: .7; }
    .job-h { display: flex; align-items: center; gap: 12px; }
    .job-t { flex: 1; min-width: 0; display: flex; flex-direction: column; }
    .job-t a { font: 700 18px var(--heading); text-decoration: none; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .job-t small { color: var(--faint); font-size: 12.5px; }
    .won { display: flex; flex-wrap: wrap; gap: 5px; }
    .hchip { font: 600 11.5px var(--body-font); padding: 2px 8px; border-radius: 6px; white-space: nowrap; background: rgba(255, 255, 255, .06); color: var(--muted); }
    .hchip.cup { background: rgba(245, 184, 61, .16); color: var(--accent); }
    .hchip.ran { background: rgba(140, 196, 255, .1); color: #8cc4ff; }
    .srow { display: grid; grid-template-columns: 64px 190px minmax(0, 1fr); gap: 12px; align-items: center; padding: 6px 8px;
      border-top: 1px solid var(--line); font-size: 13px; }
    .srow.gold { background: rgba(245, 184, 61, .06); border-radius: 8px; }
    .lines b.gold { color: var(--accent); }
    .srow .sy { font: 700 14px var(--heading); color: var(--muted); }
    .srow .sf { display: flex; flex-direction: column; min-width: 0; }
    .srow .sf b { font: 800 15px var(--heading); }
    .srow .sf b.champ { color: var(--accent); }
    .srow .sf b.dim { color: var(--faint); font-weight: 600; }
    .srow .sf small { color: var(--faint); font-size: 11.5px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .srow .runs { display: flex; flex-wrap: wrap; gap: 5px; }
    .srow .none { color: var(--faint); font-size: 12px; }
    .before { margin: 0; font-size: 12.5px; color: var(--faint); font-style: italic; }
    ${MANAGER_STYLES}
    @media (max-width: 1300px) { .cols { grid-template-columns: 300px minmax(0, 1fr); } .cols > .card:last-child { grid-column: 1 / -1; } }
  `,
})
export class ManagerProfilePage extends CareerPage {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  protected override readonly hints = 'A Open the club · X His club';
  protected override readonly tabs = ['Record', 'As a player'];

  private readonly id = toSignal(this.route.queryParamMap.pipe(map(p => Number(p.get('id')) || 0)), { initialValue: 0 });
  protected readonly m = signal<ManagerProfile | null>(null);
  protected readonly missing = signal(false);
  protected readonly wdl = wdl;
  protected readonly initials = initials;
  protected readonly monthYear = monthYear;
  protected readonly ordinal = ordinal;

  protected readonly firstName = computed(() => { const n = this.m()?.name ?? ''; const i = n.lastIndexOf(' '); return i < 0 ? '' : n.slice(0, i); });
  protected readonly lastName = computed(() => { const n = this.m()?.name ?? ''; const i = n.lastIndexOf(' '); return i < 0 ? n : n.slice(i + 1); });
  /** The middle column: his record, or the player he was. */
  protected readonly showPlayer = computed(() => this.tabs[this.tab()] === 'As a player');
  protected readonly rows = computed(() => this.m()?.record ?? []);

  /**
   * His record a job at a time, newest first: the club, the years, how it ended, what was won
   * there, and each season under it with its league finish and every cup and continental run.
   * Rows come newest first, a spell's seasons together; a part from before the career closes it.
   */
  protected readonly jobs = computed(() => {
    const m = this.m();
    if (!m) return [];
    const groups: ManagerSeason[][] = [];
    for (const r of m.record) {
      const last = groups[groups.length - 1];
      // a new job starts where the club changes, or after the before-the-career line that opened the last one
      if (!last || last[last.length - 1].clubId !== r.clubId || last[last.length - 1].beforeCareer) groups.push([r]);
      else last.push(r);
    }
    const endings = new Set(['Sacked', 'Left for a bigger job', 'Not renewed', 'Retired']);
    return groups.map((g, i) => {
      const seasons = g.filter(r => !r.beforeCareer);
      const early = g.find(r => r.beforeCareer);
      const newest = g[0];
      const now = i === 0 && m.status === 'work' && m.clubId === newest.clubId;
      const firstYear = (early ?? seasons[seasons.length - 1]).season.slice(0, 4);
      const lastLabel = seasons[0]?.season ?? early?.season ?? '';
      const lastYear = /^\d{4}[/–]\d{2}$/.test(lastLabel) ? '20' + lastLabel.slice(5) : lastLabel.slice(-4);
      const years = now ? `${firstYear} – now` : firstYear === lastYear ? firstYear : `${firstYear} – ${lastYear}`;
      const ending = now ? 'In charge' : endings.has(newest.verdict) || (newest.verdict && newest.verdict !== 'Champions' && newest.verdict !== 'In charge' && !newest.beforeCareer)
        ? newest.verdict : '';
      const won = seasons.flatMap(r => [
        ...(r.finished === 1 && r.league ? [`${r.league} ${r.season}`] : []),
        ...(r.runs ?? []).filter(x => x.won).map(x => `${x.competition} ${r.season}`),
      ]);
      return {
        clubId: newest.clubId, club: newest.club, now, years, ending,
        endTone: now ? 'good' : newest.tone === 'bad' ? 'bad' : newest.tone === 'info' ? 'info' : '',
        league: seasons.find(r => r.league)?.league ?? null,
        count: seasons.length,
        // a season he left before its end: the finish and the runs are the club's, not his
        seasons: seasons.map(r => ({ ...r, gold: r.finished === 1 || (r.runs ?? []).some(x => x.won),
          left: !!r.verdict && r.verdict !== 'Champions' && r.verdict !== 'In charge' })),
        won,
        beforeOnly: seasons.length === 0,
        before: early ? (seasons.length ? `Before the career he had been there since ${early.season.slice(0, 4)}: only the years are known.`
          : `${early.season}, before the career: only the years are known.`) : null,
      };
    });
  });

  protected readonly bars = computed(() => {
    const p = this.m()?.plan;
    if (!p) return [];
    return BARS.map(b => {
      const choices = INSTRUCTION_CHOICES[b.key];
      const i = p[b.key];
      return { label: b.label, value: choices[i] ?? '', width: ((i + 1) / choices.length) * 100, colour: SHADES[Math.min(2, Math.round((i / (choices.length - 1)) * 2))] };
    });
  });

  /** Another manager opened from this page loads in place. */
  private lastId = 0;
  private readonly reopen = effect(() => {
    const id = this.id();
    if (!id || id === this.lastId) return;
    const first = this.lastId === 0;
    this.lastId = id;
    if (!first) untracked(() => void this.notify.guard(() => this.load()));
  });

  protected months(n: number) {
    return n < 1 ? 'a few weeks' : n < 12 ? `${n} month${n === 1 ? '' : 's'}` : `${Math.floor(n / 12)} year${n >= 24 ? 's' : ''}`;
  }

  protected async load() {
    const id = this.id();
    if (!id) return;
    const m = await this.api.managerProfile(id).catch(() => null);
    if (id !== this.id()) return;
    this.missing.set(!m);
    // a former player who has not managed yet opens on the player he was
    this.tab.set(m?.asPlayer && m.seasons === 0 ? 1 : 0);
    this.m.set(m);
  }

  /** LT / RT: his record and the player he was, for a former player; nothing to switch for anyone else. */
  protected override tabStep(step: number): boolean {
    if (!this.m()?.asPlayer) return false;
    return super.tabStep(step);
  }

  /** X: the club he has now. */
  protected override primary() {
    const club = this.m()?.clubId;
    if (club) void this.router.navigate(['/team'], { queryParams: { id: club } });
  }
}
