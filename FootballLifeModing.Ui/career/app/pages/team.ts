import { Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { ActivatedRoute, Router } from '@angular/router';
import { toSignal } from '@angular/core/rxjs-interop';
import { map } from 'rxjs';
import { Crest } from '@ui/shared/crest';
import { ratingClass } from '@ui/shared/data-list';
import { day, money, ordinal, outcome, score } from '../core/format';
import { Dugout, Fixture, PitchView, SquadRow, TeamView } from '../core/models';
import { MatDialog } from '@angular/material/dialog';
import { confirm, openCareerDialog } from '../shared/dialogs';
import { ClubPastData, ClubPastDialog } from '../shared/club-past-dialog';
import { CareerPage } from '../shared/career-page';
import { PlayerCardView } from '../shared/player-card';
import { TeamLink } from '../shared/team-link';
import { ManagerCard, openManager } from '../shared/manager-card';

/** Keeper first, forwards last, as a squad list reads (CareerGame.Order). */
const POSITIONS = ['GK', 'LB', 'CB', 'RB', 'DMF', 'CMF', 'LMF', 'RMF', 'AMF', 'LWF', 'RWF', 'SS', 'CF'];
const LINE_COLOUR: Record<string, string> = { GK: '#F5B83D', LB: '#5AA9FF', CB: '#5AA9FF', RB: '#5AA9FF',
  DMF: '#3DD9C1', CMF: '#3DD9C1', LMF: '#3DD9C1', RMF: '#3DD9C1', AMF: '#3DD9C1' };

/** The columns of the list, and how a row is read for sorting by each. */
const COLUMNS: { key: string; label: string; title: string; num?: boolean; value: (r: SquadRow) => number | string | null }[] = [
  { key: 'pos', label: 'Pos', title: 'Position', value: r => { const i = POSITIONS.indexOf(r.position); return i < 0 ? 99 : i; } },
  { key: 'name', label: 'Player', title: 'Name', value: r => r.name },
  { key: 'age', label: 'Age', title: 'Age', num: true, value: r => r.age },
  { key: 'ovr', label: 'Ovr', title: 'Level', num: true, value: r => r.level },
  { key: 'apps', label: 'Apps', title: 'Appearances this season', num: true, value: r => r.apps },
  { key: 'goals', label: 'G', title: 'Goals this season', num: true, value: r => r.goals },
  { key: 'ast', label: 'A', title: 'Assists this season', num: true, value: r => r.assists },
  { key: 'rating', label: 'Rtg', title: 'Average match rating', num: true, value: r => r.rating },
  { key: 'value', label: 'Value', title: 'Market value', num: true, value: r => r.value },
  { key: 'wage', label: 'Wage', title: 'Wage a week', num: true, value: r => r.wage },
  { key: 'ends', label: 'Contract', title: 'When his contract ends', num: true, value: r => r.contractEnds },
];
const ASCENDING = new Set(['pos', 'name', 'age', 'ends']);

/**
 * Any club of the world (/team?id=…): who it is and where it stands across the top, its squad in
 * one list, the player you pick opened out beside it, and its last and next matches. Reached from
 * a club's name or crest wherever the career shows one (shared/team-link.ts).
 */
@Component({
  selector: 'fl-team',
  imports: [Crest, MatButtonModule, PlayerCardView, TeamLink, ManagerCard],
  template: `
    <div class="team">
      @if (t(); as t) {
        <section class="panel hero">
          <fl-crest kind="clubs" [id]="t.id" [name]="t.name" style="--crest-size: 72px" />
          <div class="who">
            <h1>{{ t.name }}</h1>
            <p>{{ t.nation ?? 'No country' }}@if (t.competition) { · <a class="lg" (click)="openLeague(t)">{{ t.competition }}</a> }</p>
            <div class="past"><button matButton="tonal" (click)="past(0)">Honours and records</button><button matButton="tonal" (click)="past(3)">Transfers</button></div>
            @if (t.yours) { <button matButton="tonal" (click)="go('/squad')">Your squad screen</button> }
            @else if (pitch(); as p) {
              @if (p.can) { <button matButton="tonal" (click)="offer()"><kbd>X</kbd> Offer yourself as their manager</button> }
              @else if (p.status === 'waiting') { <span class="pitch">Your agent has offered you · they answer by {{ day(p.answersOn!) }}</span> }
              @else if (p.outcome) { <span class="pitch" [attr.data-o]="p.outcome">{{ p.outcome === 'no' ? 'They said no' : p.outcome === 'move' ? 'They made room for you' : 'They will keep you in mind' }} · {{ day(p.date!) }}</span> }
            }
          </div>
          <span class="spacer"></span>
          @for (f of facts(); track f.key) {
            <div class="fact"><span class="label">{{ f.key }}</span><b class="n">{{ f.value }}</b></div>
          }
        </section>

        <div class="body">
          <section class="panel scroll list">
            <div class="panel-head"><h2 class="title">Squad</h2><span class="muted">{{ rows().length }} players · click one to open him</span>
              @if (!t.statsComplete) { <span class="partial" title="This club's matches before the totals were kept only recorded goals, assists and cards">Apps and ratings from next season</span> }</div>
            <table class="data">
              <thead><tr>
                @for (c of columns(); track c.key) {
                  <th [class.num]="c.num" [title]="c.title" (click)="sortBy(c.key)" [class.sorted]="sort() === c.key">
                    {{ c.label }}@if (sort() === c.key) { <span class="dir">{{ asc() ? '▲' : '▼' }}</span> }
                  </th>
                }
              </tr></thead>
              <tbody>
                @for (r of sorted(); track r.id) {
                  <tr (click)="selected.set(r.id)" [class.on]="selected() === r.id">
                    <td><span class="pos" [style.--line]="lineColour(r.position)">{{ r.position }}</span></td>
                    <td class="name">{{ r.name }}@if (r.loan) { <small class="muted"> · {{ r.loan }}</small> }@if (r.unavailable) { <small class="out"> · out</small> }</td>
                    <td class="num">{{ r.age }}</td>
                    <!-- another club's men as your scouts read them: '?' for one nobody has watched -->
                    <td class="num"><span [class]="r.level ? rating(r.level) : 'rating unseen'" [title]="r.levelRead ?? ''">{{ r.levelRead ?? r.level }}</span></td>
                    @if (full()) { <td class="num">{{ r.apps }}</td> }
                    <td class="num">{{ r.goals }}</td>
                    <td class="num">{{ r.assists }}</td>
                    @if (full()) { <td class="num">{{ r.rating === null ? '—' : r.rating.toFixed(1) }}</td> }
                    <td class="num">{{ money(r.value) }}</td>
                    <td class="num">{{ money(r.wage) }}</td>
                    <td class="num">{{ r.contractEnds?.slice(0, 4) ?? '—' }}</td>
                  </tr>
                } @empty {
                  <tr><td [attr.colspan]="columns().length" class="muted">No players.</td></tr>
                }
              </tbody>
            </table>
          </section>

          <div class="side">
            <section class="panel scroll card"><fl-player-card [playerId]="selected()" /></section>
            @if (dugout(); as d) { <section class="panel dugout"><fl-manager-card [dugout]="d" /></section> }
            <section class="panel scroll matches">
              <div class="panel-head"><h2 class="title">Matches</h2></div>
              @for (f of shown(); track f.id) {
                <div class="m" [class]="'m ' + (outcome(f, t.id) || 'next')">
                  <span class="d">{{ day(f.date) }}</span>
                  <fl-crest class="b" kind="clubs" [id]="opponentId(f)" [name]="opponent(f)" [flTeam]="opponentId(f)" />
                  <span class="o"><span [flTeam]="opponentId(f)">{{ opponent(f) }}</span> <small class="muted">({{ f.homeId === t.id ? 'H' : 'A' }}) · {{ f.competition ?? 'League' }}</small></span>
                  <b class="s">{{ f.homeGoals === null ? '' : score(f) }}</b>
                </div>
              } @empty { <p class="muted">No matches this season.</p> }
            </section>
          </div>
        </div>
      } @else if (missing()) {
        <p class="empty-state">There is no such club.</p>
      }
    </div>
  `,
  styles: `
    :host { display: block; height: 100%; }
    .team { display: flex; flex-direction: column; gap: 18px; height: 100%; min-height: 0; }
    .hero { display: flex; flex-direction: row; align-items: center; gap: 24px; flex: none;
      background: linear-gradient(90deg, rgba(41, 72, 91, .5), var(--panel-2) 45%), var(--card-face); }
    .hero .who h1 { font-size: 34px; margin: 0; }
    .hero .who p { margin: 6px 0 8px; font-size: 13px; color: var(--muted); }
    .hero .who .lg { cursor: pointer; }
    .hero .spacer { flex: 1; }
    .hero .past { display: flex; gap: 8px; margin-bottom: 8px; }
    .hero .fact { padding: 0 18px; border-left: 1px solid var(--line); }
    .hero .fact b { display: block; margin-top: 4px; font-size: 24px; }
    @media (max-width: 1300px) { .hero .fact:nth-last-child(-n + 2) { display: none; } }
    .partial { margin-left: auto; font-size: 11px; color: var(--faint); padding: 2px 8px; border-radius: 6px; background: rgba(255, 255, 255, .05); }
    .body { display: grid; grid-template-columns: minmax(0, 1fr) 440px; gap: 18px; flex: 1 1 auto; min-height: 0; }
    /* the player, the dugout and the matches: on a short window the column scrolls rather than squeeze any of them away */
    .side { display: flex; flex-direction: column; gap: 18px; min-height: 0; overflow-y: auto; }
    .side .card { flex: 3 0 0; min-height: 380px; }
    .side .matches { flex: 2 0 0; gap: 6px; min-height: 240px; }
    .side .dugout { flex: none; }
    table.data { width: 100%; border-collapse: collapse; font-size: 13px; }
    table.data th { text-align: left; font: 600 11px var(--body-font); color: var(--muted); padding: 6px 8px; cursor: pointer;
      position: sticky; top: 0; background: var(--panel); white-space: nowrap; }
    table.data th.sorted { color: var(--accent); }
    table.data th .dir { font-size: 9px; margin-left: 3px; }
    table.data td { padding: 6px 8px; border-top: 1px solid var(--line); white-space: nowrap; }
    table.data .num { text-align: right; font-variant-numeric: tabular-nums; }
    table.data tbody tr { cursor: pointer; }
    table.data tbody tr:hover { background: rgba(255, 255, 255, .04); }
    table.data tbody tr.on { background: var(--accent-soft); }
    .who kbd { font: 800 10px var(--body-font); width: 20px; height: 20px; border-radius: 50%; display: inline-grid; place-items: center;
      background: rgba(0, 0, 0, .25); margin-right: 4px; }
    .pitch { display: inline-block; padding: 5px 12px; border-radius: 999px; background: rgba(140, 196, 255, .12); color: #8cc4ff;
      font: 600 12px var(--body-font); }
    .pitch[data-o='no'] { background: rgba(255, 107, 122, .12); color: var(--danger); }
    .pitch[data-o='move'] { background: var(--good-soft); color: var(--good); }
    table.data .name { font-weight: 600; }
    .out { color: var(--danger); }
    .pos { display: inline-block; min-width: 34px; text-align: center; padding: 2px 6px; border-radius: 6px; font: 700 11px var(--body-font);
      color: var(--line-c, #fff); background: color-mix(in srgb, var(--line, #FF8C97) 18%, transparent); border: 1px solid color-mix(in srgb, var(--line, #FF8C97) 40%, transparent); }
    .m { display: grid; grid-template-columns: 52px 22px minmax(0, 1fr) auto; gap: 10px; align-items: center;
      padding: 7px 10px; border-radius: 10px; background: rgba(255, 255, 255, .025); font-size: 13px; }
    .m .d { font-size: 11px; color: var(--muted); }
    .m .b { --crest-size: 20px; }
    .m .o { min-width: 0; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .m .s { font-variant-numeric: tabular-nums; }
    .m.W { background: rgba(61, 217, 193, .10); } .m.L { background: rgba(255, 107, 122, .10); }
  `,
})
export class TeamPage extends CareerPage {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  protected override readonly hints = 'A Open the player · Y The manager · X Offer yourself';
  protected override readonly hasSecondary = true;
  /** The man in its dugout; null for your own club. */
  protected readonly dugout = signal<Dugout | null>(null);
  private readonly dialog = inject(MatDialog);
  /** Whether you can offer yourself to this club, or what it said when you did. */
  protected readonly pitch = signal<PitchView | null>(null);
  /** Whether appearances and ratings count every match this season (TeamView.StatsComplete). */
  protected readonly full = computed(() => this.t()?.statsComplete ?? true);
  /** The list's columns, without the ones this club's season has only part of. */
  protected readonly columns = computed(() => this.full() ? COLUMNS : COLUMNS.filter(c => c.key !== 'apps' && c.key !== 'rating'));
  protected readonly money = money;
  protected readonly day = day;
  protected readonly score = score;
  protected readonly outcome = outcome;
  protected readonly rating = (v: number) => 'rating ' + ratingClass(v);

  private readonly id = toSignal(this.route.queryParamMap.pipe(map(p => Number(p.get('id')) || 0)), { initialValue: 0 });
  protected readonly t = signal<TeamView | null>(null);
  protected readonly missing = signal(false);
  protected readonly rows = signal<SquadRow[]>([]);
  protected readonly fixtures = signal<Fixture[]>([]);
  protected readonly selected = signal<number | null>(null);
  protected readonly sort = signal('pos');
  protected readonly asc = signal(true);

  /**
   * Another club opened from this one (a fixture's opponent) loads in place. The first club is
   * loaded by the page itself (CareerPage), so only a change of club is this one's to load.
   */
  private lastId = 0;
  private readonly reopen = effect(() => {
    const id = this.id();
    if (!id || id === this.lastId) return;
    const first = this.lastId === 0;
    this.lastId = id;
    if (first) return;
    untracked(() => {
      this.selected.set(null);
      void this.notify.guard(() => this.load());
    });
  });

  /** The club's past, at one of its parts: honours (0) or transfers (3). */
  protected async past(tab: number) {
    const id = this.id();
    if (!id) return;
    await this.notify.guard(async () => {
      const [past, transfers] = await Promise.all([this.api.clubPast(id), this.api.clubTransfers(id)]);
      openCareerDialog(this.dialog, ClubPastDialog, { past, transfers, tab } satisfies ClubPastData, { width: 'min(860px, 92vw)' });
    });
  }

  protected async load() {
    const id = this.id();
    if (!id) return;
    const [team, rows, fixtures, dugout] = await Promise.all([
      this.api.team(id), this.api.squad(id), this.api.fixtures({ clubId: id }).catch(() => [] as Fixture[]),
      this.api.clubManager(id).catch(() => null),
    ]);
    if (id !== this.id()) return;
    this.dugout.set(dugout);
    this.t.set(team);
    this.pitch.set(team && !team.yours ? await this.api.pitch(id).catch(() => null) : null);
    this.missing.set(!team);
    this.rows.set(rows);
    this.fixtures.set(fixtures);
    if (this.selected() === null || !rows.some(r => r.id === this.selected())) this.selected.set(rows[0]?.id ?? null);
  }

  protected readonly facts = computed(() => {
    const t = this.t();
    if (!t) return [];
    const s = t.standing;
    return [
      { key: 'League', value: s ? `${ordinal(s.position)} · ${s.points} pts` : '—' },
      { key: 'Squad value', value: money(t.squadValue) },
      { key: 'Avg age', value: t.averageAge.toFixed(1) },
      { key: 'Wages a week', value: money(t.wageBill) },
      { key: 'Ground', value: t.stadium ? t.stadium.toLocaleString('en-GB') : '—' },
    ];
  });

  protected readonly sorted = computed(() => {
    const col = COLUMNS.find(c => c.key === this.sort()) ?? COLUMNS[0];
    const dir = this.asc() ? 1 : -1;
    return [...this.rows()].sort((a, b) => {
      const x = col.value(a), y = col.value(b);
      if (x === y) return b.level - a.level;
      if (x === null) return 1;
      if (y === null) return -1;
      return (x < y ? -1 : 1) * dir;
    });
  });

  /** The last five results and the next five matches, in date order. */
  protected readonly shown = computed(() => {
    const all = [...this.fixtures()].sort((a, b) => a.date.localeCompare(b.date));
    const played = all.filter(f => f.homeGoals !== null);
    const next = all.filter(f => f.homeGoals === null);
    return [...played.slice(-5), ...next.slice(0, 5)];
  });

  protected sortBy(key: string) {
    if (this.sort() === key) this.asc.update(a => !a);
    else {
      this.sort.set(key);
      this.asc.set(ASCENDING.has(key));
    }
  }

  protected lineColour(position: string) {
    return LINE_COLOUR[position] ?? '#FF8C97';
  }

  protected opponentId(f: Fixture) {
    return f.homeId === this.t()?.id ? f.awayId : f.homeId;
  }

  protected opponent(f: Fixture) {
    return f.homeId === this.t()?.id ? f.away : f.home;
  }

  /** Its league on the World screen, found by our own competition id among the structure files'. */
  protected async openLeague(t: TeamView) {
    await this.notify.guard(async () => {
      const world = await this.api.world();
      const league = world.competitions.find(c => c.competitionId !== null && c.competitionId === t.competitionId);
      if (league) void this.router.navigate(['/world/country'], { queryParams: { scope: league.scopeId, competition: league.id } });
    });
  }

  /** X: your agent tells the club you would take its job, once you have seen what you are walking into. */
  protected async offer() {
    const p = this.pitch();
    if (!p) return;
    if (!p.can) { if (p.why) this.notify.info(p.why); return; }
    const yes = await confirm(this.dialog, {
      title: `Offer yourself to ${p.club}?`,
      text: [p.manager, p.fit, p.risk, 'Their board answers within days. Whatever they say, you cannot ask them again for six months.']
        .filter(Boolean).join('\n\n'),
      confirm: 'Send your agent',
    });
    if (!yes) return;
    await this.notify.guard(async () => {
      this.notify.info((await this.api.offerYourself(p.clubId)).message);
      this.pitch.set(await this.api.pitch(p.clubId));
    });
  }

  protected override primary() {
    void this.offer();
  }

  /** Y: the manager's own page. */
  protected override secondary() {
    openManager(this.router, this.dugout()?.managerId);
  }

  protected go(path: string) {
    void this.router.navigateByUrl(path);
  }
}
