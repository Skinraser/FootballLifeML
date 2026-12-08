import { Location } from '@angular/common';
import { Component, HostListener, computed, inject, signal } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { ActivatedRoute, Router } from '@angular/router';
import { money, reason, status } from '../core/format';
import { DressingRoomPlayer, PlayerCard, PromiseView, SquadRow } from '../core/models';
import { CareerPage } from '../shared/career-page';
import { firstValue, openCareerDialog } from '../shared/dialogs';
import { NegotiationDialog, TalkData, TalkKind } from '../shared/negotiation-dialog';
import { ReleaseData, ReleaseDialog, SellData, SellDialog, SellResult } from '../shared/squad-dialogs';
import {
  POSITION_PLURAL, SquadFlow, barColour, endingSoon, firstName, fitColour, initials, lastName, lineColour, monthYear, tier,
} from './squad-common';

/** The abilities, in the groups a player's page reads them in. */
const ABILITY_GROUPS: [string, string[]][] = [
  ['Attacking', ['Offensive Awareness', 'Finishing', 'Heading', 'Kicking Power']],
  ['On the ball', ['Ball Control', 'Dribbling', 'Tight Possession', 'Low Pass', 'Lofted Pass', 'Place Kicking', 'Curl']],
  ['Physical', ['Speed', 'Acceleration', 'Jump', 'Physical Contact', 'Balance', 'Stamina']],
  ['Defending', ['Defensive Awareness', 'Ball Winning', 'Aggression']],
  ['Goalkeeping', ['GK Awareness', 'GK Catching', 'GK Clearing', 'GK Reflexes', 'GK Reach']],
];

/** One thing you can do with him; the page's one focus area is the column of these. */
interface Act { key: string; label: string; sub: string; danger?: boolean }

/**
 * One of your players, full page (docs/mockups/team-gamepad.html, screen 2): everything the squad
 * list's card told you and more, read-only, beside the one column you move in — the things you can
 * do with him. ◀ ▶ (or LT / RT) walk the list you came from; B goes back to it, on his row.
 * Selling and releasing are popups over this page, so the facts stay in view while you decide.
 */
@Component({
  selector: 'fl-squad-player',
  template: `
    @if (card(); as p) {
      <div class="sp">
        <header class="head" [style.background]="'radial-gradient(700px 240px at 12% 30%, ' + lineColour(p.position) + '2a, transparent 70%)'">
          <span class="disc" [style.background]="'conic-gradient(from 220deg, ' + lineColour(p.position) + ', rgba(255,255,255,.25), ' + lineColour(p.position) + ')'">
            <span>{{ initials(p.name) }}</span>
          </span>
          <div class="who">
            <div class="line1">
              <span class="pos" [style.background]="lineColour(p.position) + '22'" [style.color]="lineColour(p.position)">{{ p.position }}</span>
              <span class="muted">{{ p.nation ?? 'No nationality' }} · {{ p.age }} yrs · {{ p.foot }} foot · {{ p.height }} cm
                @if (nation()) { · {{ p.club ?? 'Free agent' }} }</span>
            </div>
            <div class="first">{{ firstName(p.name) }}</div>
            <h1>{{ lastName(p.name) }}</h1>
            @if (p.unavailable) { <span class="out">{{ reason(p.unavailable) }}</span> }
          </div>
          <div class="pills">
            <span class="pill" [class]="tier(p.level)"><b class="n">{{ p.level }}</b><small>Level</small></span>
            @if (p.potential) { <span class="pill pot"><b class="n">{{ p.potential }}</b><small>Potential</small></span> }
            @if (p.levelChange) {
              <span class="pill chg" [class.down]="p.levelChange < 0"><b class="n">{{ p.levelChange > 0 ? '+' : '' }}{{ p.levelChange }}</b><small>This season</small></span>
            }
            <span class="pill val"><b class="n">{{ money(p.value) }}</b><small>Value</small></span>
          </div>
          @if (flow.list().length > 1) {
            <div class="walk">
              <span class="kb">◀</span><span class="kb">LT</span>
              <span>{{ at() + 1 }} of {{ flow.list().length }}</span>
              <span class="kb">RT</span><span class="kb">▶</span>
            </div>
          }
        </header>

        <div class="cols" [class.nation]="nation()">
          <!-- --------------------------------------------------------- abilities -->
          <section class="card">
            <h3>Abilities</h3>
            @for (g of abilityGroups(); track g.name) {
              <div class="grp">
                <div class="grp-head"><span class="k">{{ g.name }}</span><span class="n avg">{{ g.avg }}</span></div>
                @for (a of g.items; track a.label) {
                  <div class="attr">
                    <span>{{ a.label }}</span>
                    <span class="bar"><i [style.width.%]="a.value" [style.background]="barColour(a.value)"></i></span>
                    <span class="n">{{ a.value || '?' }}</span>
                  </div>
                }
              </div>
            }
            @if (p.skills.length) {
              <div class="k">Skills</div>
              <div class="chips">@for (s of p.skills; track s) { <span class="chip">{{ s }}</span> }</div>
            }
          </section>

          <!-- ---------------------------------------------------------- the season -->
          <section class="card">
            <h3>{{ nation() ? 'For the country' : 'This season' }}</h3>
            <div class="stats">
              <div><b class="n">{{ row()?.apps ?? p.apps }}</b><small>{{ nation() ? 'Caps' : 'Apps' }}</small></div>
              <div><b class="n">{{ minutes() }}</b><small>Minutes</small></div>
              <div><b class="n">{{ row()?.goals ?? p.goals }}</b><small>Goals</small></div>
              <div><b class="n">{{ row()?.assists ?? p.assists }}</b><small>Assists</small></div>
              <div><b class="n">{{ (row()?.rating ?? p.rating)?.toFixed(2) ?? '—' }}</b><small>Rating</small></div>
              <div><b class="n">{{ row()?.yellow ?? 0 }}<span class="red"> / {{ row()?.red ?? 0 }}</span></b><small>Yellow / red</small></div>
            </div>
            <div class="box">
              <div class="row-line"><span class="muted">Form · last five</span><b class="n">{{ (row()?.form ?? p.form).toFixed(1) }}</b></div>
              <div class="meter"><i [style.width.%]="(row()?.form ?? p.form) * 10"></i></div>
              <div class="row-line"><span class="muted">Fitness</span><b class="n" [style.color]="fitColour(p.fitness)">{{ p.fitness }}%</b></div>
              <div class="meter"><i [style.width.%]="p.fitness" [style.background]="fitColour(p.fitness)"></i></div>
            </div>
            <div class="k">Where he plays</div>
            <div class="chips">
              @for (x of places(); track x.label) {
                <span class="chip" [class.good]="x.value === 2 || x.label === p.position" [class.warn]="x.value === 1 && x.label !== p.position">{{ x.label }}</span>
              }
            </div>
            @if (row()?.slot; as slot) { <p class="muted">In your starting XI at {{ slot }}.</p> }
            @if (row()?.loan; as loan) { <p class="muted">{{ loan }}</p> }
          </section>

          <!-- ------------------------------------------------- contract and the room -->
          @if (!nation()) {
            <section class="card">
              <h3>Contract and value</h3>
              @if (p.contract; as k) {
                <div class="lines">
                  <div><span>Wage</span><b>{{ money(k.wage) }}<i>/wk</i></b></div>
                  <div><span>Signed</span><b>{{ monthYear(k.starts) }}</b></div>
                  <div><span>Ends</span><b [class.gold]="ending()">{{ monthYear(k.ends) }}</b></div>
                  <div><span>Role</span><b>{{ status(k.status) }}</b></div>
                  @if (k.releaseClause) { <div><span>Release clause</span><b>{{ money(k.releaseClause) }}</b></div> }
                  <div><span>Market value</span><b>{{ money(p.value) }}</b></div>
                </div>
                <div class="years">
                  <div class="track"></div>
                  <div class="now" [style.left.%]="contractNow(k.starts, k.ends)"></div>
                </div>
                @if (ending()) { <p class="warn">His contract ends this season: he leaves on a free unless he signs again.</p> }
              } @else {
                <p class="muted">No contract of yours.</p>
              }
              @if (listedAt() !== null) { <p class="sale">Up for sale at <b>{{ money(listedAt()!) }}</b></p> }

              <h3 class="room-h">In the dressing room</h3>
              @if (mood(); as m) {
                <div class="lines">
                  <div><span>Mood</span><b [style.color]="moodColour(m.mood)">{{ m.mood }}</b></div>
                  <div><span>Morale</span><b>{{ m.morale }}</b></div>
                  <div><span>The staff say</span><b>{{ m.person }}</b></div>
                  <div><span>Minutes</span><b>{{ pct(m.share) }} <i>of {{ pct(m.expected) }} he expects</i></b></div>
                </div>
                @if (m.asked) { <p class="warn">He has asked for a move and is waiting on your answer.</p> }
                @else if (m.unhappy) { <p class="warn">Unhappy enough to say so.</p> }
              } @else {
                <p class="muted">Nothing from the dressing room.</p>
              }
              @for (pr of promises(); track pr.id) {
                <p class="promise" [class.broken]="pr.status === 'broken'">You promised: {{ pr.detail }} · by {{ monthYear(pr.due) }} · {{ pr.status }}</p>
              }
            </section>

            <!-- ------------------------------------------------- what you can do -->
            <section class="card acts" aria-label="What you can do with him">
              <h3>What you can do</h3>
              @for (a of acts(); track a.key; let i = $index) {
                <button class="act" [class.danger]="a.danger" [attr.data-act]="a.key" (click)="act(a.key)" (keydown)="actKey($event, i)">
                  <b>{{ a.label }}</b><small>{{ a.sub }}</small>
                </button>
              }
            </section>
          }
        </div>
      </div>
    } @else {
      <p class="empty">Loading…</p>
    }
  `,
  styles: `
    :host { display: block; height: 100%; min-height: 0; }
    .sp { height: 100%; min-height: 0; display: flex; flex-direction: column; gap: 16px; }
    .muted { color: var(--faint); font-size: 12.5px; }
    .k { font: 600 10.5px var(--body-font); letter-spacing: .14em; text-transform: uppercase; color: var(--faint); }
    .n { font-variant-numeric: tabular-nums; }
    .empty { margin: auto; color: var(--muted); }

    .head { position: relative; flex: none; display: flex; align-items: center; gap: 22px; padding: 18px 22px; border-radius: 18px;
      border: 1px solid var(--line); background-color: var(--panel); }
    .disc { width: 96px; height: 96px; padding: 3px; border-radius: 50%; flex: none; display: grid; }
    .disc > span { border-radius: 50%; display: grid; place-items: center; background: radial-gradient(circle at 35% 30%, #26304a, #121a2c);
      font: 700 32px var(--heading); color: var(--text); }
    .who { flex: 1; min-width: 0; }
    .line1 { display: flex; gap: 10px; align-items: center; }
    .pos { font-size: 11.5px; font-weight: 700; letter-spacing: .1em; padding: 3px 8px; border-radius: 6px; }
    .first { font-size: 15px; color: var(--muted); margin-top: 8px; }
    h1 { margin: 0; font: 800 44px/1 var(--heading); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .out { display: inline-block; margin-top: 8px; padding: 3px 10px; border-radius: 999px; background: var(--danger-soft); color: var(--danger);
      font: 600 12px var(--body-font); }
    .pills { display: flex; gap: 10px; }
    .pill { display: flex; flex-direction: column; align-items: center; justify-content: center; min-width: 84px; padding: 8px 12px; border-radius: 12px;
      background: var(--fill); }
    .pill b { font: 800 28px/1 var(--heading); }
    .pill small { font: 700 9.5px var(--body-font); letter-spacing: .12em; text-transform: uppercase; opacity: .8; margin-top: 4px; }
    .pill.pot { background: rgba(139, 124, 255, .14); color: #b3a8ff; }
    .pill.chg { background: var(--good-soft); color: var(--good); }
    .pill.chg.down { background: var(--danger-soft); color: var(--danger); }
    .pill.val b { font-size: 22px; }
    .pill.t90 { background: rgba(43, 182, 115, .18); color: #7fdca9; }
    .pill.t80 { background: rgba(61, 217, 193, .16); color: #6fe6d3; }
    .pill.t70 { background: rgba(245, 184, 61, .16); color: var(--accent); }
    .pill.t60 { background: rgba(255, 162, 122, .14); color: #ffa27a; }
    .pill.t50 { background: rgba(255, 92, 108, .14); color: var(--pink); }
    .walk { position: absolute; right: 22px; top: 10px; display: flex; gap: 6px; align-items: center; font-size: 12px; color: var(--faint); }
    .kb { font: 800 10px var(--body-font); padding: 2px 6px; border-radius: 5px; background: var(--fill); }

    .cols { flex: 1; min-height: 0; display: grid; grid-template-columns: 1.15fr 1fr 1.05fr 300px; gap: 16px; }
    .cols.nation { grid-template-columns: 1.2fr 1fr; }
    .card { min-height: 0; overflow-y: auto; display: flex; flex-direction: column; gap: 10px; padding: 16px 18px; border-radius: 16px;
      border: 1px solid var(--line); background: linear-gradient(180deg, var(--panel), var(--panel-2)); }
    .card h3 { margin: 0; font: 700 19px var(--heading); }
    .grp { display: flex; flex-direction: column; gap: 4px; }
    .grp-head { display: flex; justify-content: space-between; align-items: baseline; margin-top: 2px; }
    .grp-head .avg { font: 700 14px var(--heading); color: var(--muted); }
    .attr { display: grid; grid-template-columns: 1fr 90px 28px; gap: 10px; align-items: center; font-size: 13px; color: var(--muted); }
    .attr .bar { height: 5px; border-radius: 3px; background: rgba(255, 255, 255, .07); overflow: hidden; }
    .attr .bar i { display: block; height: 100%; border-radius: 3px; }
    .attr .n { text-align: right; color: var(--text); font-size: 14px; }
    .chips { display: flex; flex-wrap: wrap; gap: 6px; }
    .chip { padding: 3px 9px; border-radius: 999px; background: var(--fill); color: var(--muted); font-size: 12px; }
    .chip.good { background: var(--good-soft); color: var(--good); }
    .chip.warn { background: var(--accent-soft); color: var(--accent); }

    .stats { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 8px; }
    .stats div { padding: 10px 12px; border-radius: 12px; background: rgba(255, 255, 255, .03); border: 1px solid var(--line); display: flex; flex-direction: column; }
    .stats b { font: 700 24px/1 var(--heading); }
    .stats .red { font-size: 15px; color: var(--pink); }
    .stats small { color: var(--faint); font-size: 11.5px; margin-top: 4px; }
    .box { padding: 12px 14px; border-radius: 12px; background: rgba(255, 255, 255, .03); border: 1px solid var(--line); display: flex; flex-direction: column; gap: 7px; }
    .row-line { display: flex; justify-content: space-between; font-size: 13px; }
    .meter { height: 5px; border-radius: 3px; background: rgba(255, 255, 255, .07); overflow: hidden; }
    .meter i { display: block; height: 100%; border-radius: 3px; background: var(--good); }

    .lines { display: flex; flex-direction: column; gap: 7px; }
    .lines > div { display: flex; justify-content: space-between; align-items: baseline; gap: 12px; padding-bottom: 6px; border-bottom: 1px solid var(--line); font-size: 13.5px; }
    .lines > div > span { color: var(--muted); }
    .lines b { font: 700 16px var(--heading); text-align: right; text-transform: none; }
    .lines b i { font: 500 11.5px var(--body-font); color: var(--faint); font-style: normal; }
    .gold { color: var(--accent); }
    .years { position: relative; height: 18px; }
    .years .track { position: absolute; left: 0; right: 0; top: 7px; height: 4px; border-radius: 2px; background: linear-gradient(90deg, var(--info), var(--good)); }
    .years .now { position: absolute; top: 2px; width: 14px; height: 14px; margin-left: -7px; border-radius: 50%; background: #f5f7fa; }
    .warn { margin: 0; padding: 9px 12px; border-radius: 10px; background: var(--accent-soft); color: var(--accent); font-size: 13px; }
    .sale { margin: 0; padding: 9px 12px; border-radius: 10px; background: var(--info-soft); color: var(--info); font-size: 13px; }
    .room-h { margin-top: 8px !important; }
    .promise { margin: 0; font-size: 12.5px; color: var(--muted); }
    .promise.broken { color: var(--danger); }

    .acts { gap: 8px; }
    .act { display: flex; flex-direction: column; align-items: flex-start; gap: 3px; padding: 14px 16px; border-radius: 13px; text-align: left;
      border: 1px solid var(--line-strong); background: var(--fill); color: var(--text); cursor: pointer; font: inherit; }
    .act b { font: 700 17px var(--heading); }
    .act small { color: var(--faint); font-size: 12px; line-height: 1.35; }
    .act:focus { background: var(--accent-soft); border-color: var(--accent-line); }
    .act.danger b { color: var(--danger); }
  `,
})
export class SquadPlayerPage extends CareerPage {
  protected override readonly hints = 'A Choose · B Squad · ◀ ▶ Previous / next';
  protected readonly flow = inject(SquadFlow);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly location = inject(Location);
  private readonly dialog = inject(MatDialog);

  protected readonly money = money;
  protected readonly reason = reason;
  protected readonly status = status;
  protected readonly lineColour = lineColour;
  protected readonly tier = tier;
  protected readonly barColour = barColour;
  protected readonly fitColour = fitColour;
  protected readonly initials = initials;
  protected readonly firstName = firstName;
  protected readonly lastName = lastName;
  protected readonly monthYear = monthYear;

  protected readonly id = signal(Number(this.route.snapshot.paramMap.get('id')));
  protected readonly card = signal<PlayerCard | null>(null);
  protected readonly rows = signal<SquadRow[]>([]);
  protected readonly listedAt = signal<number | null>(null);
  private readonly room = signal<DressingRoomPlayer[]>([]);
  private readonly allPromises = signal<PromiseView[]>([]);

  protected readonly nation = computed(() => this.state.side() === 'nation');
  protected readonly row = computed(() => this.rows().find(r => r.id === this.id()) ?? null);
  protected readonly mood = computed(() => this.room().find(p => p.id === this.id()) ?? null);
  protected readonly promises = computed(() => this.allPromises().filter(p => p.playerId === this.id()));
  protected readonly at = computed(() => Math.max(0, this.flow.list().indexOf(this.id())));
  protected readonly minutes = computed(() => (this.row()?.minutes ?? this.card()?.minutes ?? 0).toLocaleString('en-GB'));
  protected readonly ending = computed(() => endingSoon(this.card()?.contract?.ends ?? null, this.state.info()?.season ?? ''));

  /** His abilities in their groups, keeper's only for a keeper, each group with its average. */
  protected readonly abilityGroups = computed(() => {
    const p = this.card();
    if (!p) return [];
    const by = new Map(p.abilities.map(a => [a.label, a.value]));
    const keeper = p.position === 'GK';
    return ABILITY_GROUPS
      .filter(([name]) => keeper || name !== 'Goalkeeping')
      .map(([name, keys]) => {
        const items = keys.filter(k => by.has(k)).map(k => ({ label: k, value: by.get(k)! }));
        const seen = items.filter(i => i.value > 0);
        return { name, items, avg: seen.length ? Math.round(seen.reduce((a, b) => a + b.value, 0) / seen.length) : '—' };
      })
      .filter(g => g.items.length);
  });

  protected readonly places = computed(() => (this.card()?.positions ?? []).filter(x => x.value > 0 || x.label === this.card()?.position));

  /** The column you move in. A loaned-in man is not yours to sell, renew or release. */
  protected readonly acts = computed<Act[]>(() => {
    const p = this.card();
    if (!p || this.nation()) return [];
    const k = p.contract;
    const borrowed = !!this.row()?.loan?.startsWith('On loan from');
    if (borrowed) return [{ key: 'back', label: 'Back to the squad', sub: `${this.row()!.loan}: he isn't yours to sell or release.` }];
    const asking = this.listedAt();
    return [
      { key: 'renew', label: 'Offer a new contract', sub: k ? `Now ${money(k.wage)}/wk until ${monthYear(k.ends)}` : 'Talk terms with him' },
      asking !== null
        ? { key: 'sell', label: 'Change his price', sub: `Up for sale at ${money(asking)}; or take him off the list` }
        : { key: 'sell', label: 'Put up for sale', sub: 'Name a price; clubs that want a player of his kind come to you' },
      { key: 'loan', label: 'Loan him out', sub: 'Find him games somewhere else' },
      { key: 'release', label: 'Release', sub: 'He leaves today on a free; no fee', danger: true },
    ];
  });

  protected pct(v: number): string {
    return `${Math.round(v * (v <= 1 ? 100 : 1))}%`;
  }

  protected moodColour(m: string): string {
    return m === 'furious' || m === 'unhappy' ? '#FF8C97' : m === 'restless' ? '#F5B83D' : '#6FE6D3';
  }

  protected contractNow(starts: string, ends: string): number {
    const a = Date.parse(starts + 'T12:00:00'), b = Date.parse(ends + 'T12:00:00');
    const now = Date.parse((this.state.info()?.date ?? starts) + 'T12:00:00');
    return b > a ? Math.max(0, Math.min(100, ((now - a) / (b - a)) * 100)) : 0;
  }

  // ------------------------------------------------------------------ the pad

  /** LT / RT: the previous or next man of the list you came from. */
  protected override tabStep(step: number): boolean {
    this.walk(step);
    return true;
  }

  protected actKey(e: KeyboardEvent, i: number) {
    if (e.key === 'ArrowLeft' || e.key === 'ArrowRight') {
      e.preventDefault();
      this.walk(e.key === 'ArrowLeft' ? -1 : 1);
      return;
    }
    const to = e.key === 'ArrowDown' ? i + 1 : e.key === 'ArrowUp' ? i - 1 : null;
    if (to === null) return;
    e.preventDefault();
    const n = this.acts().length;
    this.focusAct(this.acts()[(to + n) % n]?.key);
  }

  @HostListener('document:keydown.escape', ['$event'])
  protected escape(e: Event) {
    if (document.querySelector('.cdk-overlay-pane')) return;
    e.preventDefault();
    this.back();
  }

  @HostListener('document:keydown', ['$event'])
  protected arrows(e: KeyboardEvent) {
    // ◀ ▶ from nowhere in particular (a nation's page has no column to stand in) still walk the list
    if (document.querySelector('.cdk-overlay-pane') || e.defaultPrevented) return;
    if (e.key !== 'ArrowLeft' && e.key !== 'ArrowRight') return;
    if ((document.activeElement as HTMLElement | null)?.closest('fl-squad-player .act')) return;
    e.preventDefault();
    this.walk(e.key === 'ArrowLeft' ? -1 : 1);
  }

  private back() {
    this.flow.focused.set(this.id());
    if (this.router.lastSuccessfulNavigation()?.previousNavigation) this.location.back();
    else void this.router.navigateByUrl('/squad');
  }

  private walk(step: number) {
    const list = this.flow.list();
    if (list.length < 2) return;
    const i = list.indexOf(this.id());
    const next = list[(i + step + list.length) % list.length];
    this.flow.focused.set(next);
    void this.router.navigate(['/squad/player', next], { replaceUrl: true });
    this.id.set(next);
    void this.notify.guard(() => this.loadOne());
  }

  private focusAct(key?: string) {
    const go = () => {
      const el = document.querySelector<HTMLElement>(key ? `fl-squad-player .act[data-act="${key}"]` : 'fl-squad-player .act');
      el?.focus();
      return !!el;
    };
    if (!go()) setTimeout(go, 30);
  }

  // ------------------------------------------------------------------ doing

  protected async act(key: string) {
    switch (key) {
      case 'renew': return this.talk('renew');
      case 'loan': return this.talk('loan-out');
      case 'sell': return this.sell();
      case 'release': return this.release();
      case 'back': return this.back();
    }
  }

  private async talk(kind: TalkKind) {
    const p = this.card();
    if (!p) return;
    const ref = openCareerDialog<NegotiationDialog, TalkData, boolean>(
      this.dialog, NegotiationDialog, { kind, card: p, yourClub: this.state.info()?.club ?? null });
    if (await firstValue(ref.afterClosed())) await this.reload();
    this.focusAct(kind === 'renew' ? 'renew' : 'loan');
  }

  private async sell() {
    const p = this.card();
    if (!p) return;
    await this.notify.guard(async () => {
      const [quote, home] = await Promise.all([this.api.saleQuote(p.id), this.api.home().catch(() => null)]);
      const ref = openCareerDialog<SellDialog, SellData, SellResult>(this.dialog, SellDialog,
        { card: p, quote, budget: home?.finances?.transferBudget ?? null }, { width: 'min(720px, 92vw)', autoFocus: false });
      const r = await firstValue(ref.afterClosed());
      if (!r) return;
      const done = 'unlist' in r ? await this.api.unlist(p.id) : await this.api.listForTransfer(p.id, r.list);
      this.notify.info(done.message);
      await this.reload();
    });
    this.focusAct('sell');
  }

  private async release() {
    const p = this.card();
    if (!p) return;
    const left = this.rows().filter(r => r.position === p.position && r.id !== p.id).length;
    const ref = openCareerDialog<ReleaseDialog, ReleaseData, boolean>(this.dialog, ReleaseDialog,
      { card: p, line: POSITION_PLURAL[p.position] ?? 'Players of his position', left }, { width: 'min(640px, 92vw)', autoFocus: false });
    if (!(await firstValue(ref.afterClosed()))) { this.focusAct('release'); return; }
    await this.notify.guard(async () => {
      await this.api.release(p.id);
      this.notify.info(`${p.name} has left the club`);
      this.flow.list.update(l => l.filter(id => id !== p.id));
      this.flow.focused.set(null);
      await this.state.refresh();
      void this.router.navigateByUrl('/squad');
    });
  }

  private async reload() {
    await this.loadOne();
    await this.state.refresh();
  }

  protected async load() {
    const nation = this.nation();
    const [rows, room, promises] = await Promise.all([
      nation ? this.api.squad(undefined, 'nation') : this.api.squad(),
      nation ? Promise.resolve(null) : this.api.dressingRoom().catch(() => null),
      nation ? Promise.resolve([]) : this.api.promises().catch(() => []),
    ]);
    this.rows.set(rows);
    this.room.set(room?.players ?? []);
    this.allPromises.set(promises);
    if (!this.flow.list().includes(this.id())) this.flow.list.set(rows.map(r => r.id));
    await this.loadOne();
  }

  private async loadOne() {
    const id = this.id();
    const [card, selling] = await Promise.all([
      this.api.player(id), this.nation() ? Promise.resolve(null) : this.api.selling().catch(() => null),
    ]);
    if (id !== this.id()) return;
    this.card.set(card);
    this.listedAt.set(selling?.listed.find(l => l.playerId === id)?.asking ?? null);
    if (!(document.activeElement as HTMLElement | null)?.closest('fl-squad-player .act')) this.focusAct();
  }
}
