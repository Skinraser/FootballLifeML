import { Component, computed, effect, input, signal } from '@angular/core';
import { Crest } from '@ui/shared/crest';
import { Award, ManagerAward } from '../core/models';

/** The season's headline awards, in the order they are shown, each with its own look. */
const HEADLINE = [
  { award: 'Player of the season', icon: '🏆', tone: '#F5B83D', figure: 'avg rating' },
  { award: 'Young player of the season', icon: '⭐', tone: '#3DD9C1', figure: 'avg rating' },
  { award: 'Top scorer', icon: '👟', tone: '#FF8C97', figure: 'goals' },
  { award: 'Top assists', icon: '🎯', tone: '#5AA9FF', figure: 'assists' },
] as const;

const TEAM = 'Team of the season';
const MONTH = 'Player of the month: ';
const WEEK = 'Team of the week: ';

/** Where a position stands across the pitch: the left flank at the top, as you face the attack. */
const SIDE: Record<string, number> = {
  LB: 0, LMF: 0, LWF: 0,
  RB: 2, RMF: 2, RWF: 2,
};
/** How far up the pitch each line stands, the attack being to the right: one depth a line, so it reads as a line. */
const DEPTH: Record<string, number> = { GK: 8, DEF: 29, MID: 54, FWD: 80 };
const LINE: Record<string, string> = {
  GK: 'GK', CB: 'DEF', LB: 'DEF', RB: 'DEF', DMF: 'MID', CMF: 'MID', LMF: 'MID', RMF: 'MID', AMF: 'MID',
  SS: 'FWD', LWF: 'FWD', RWF: 'FWD', CF: 'FWD',
};

interface Placed { a: Award; x: number; y: number }

/**
 * A league's awards, a season at a time: the player and young player of the season, the top
 * scorer and the manager of the season as cards of their own; the team of the season stood on a
 * pitch the way the tactics screen stands a side, with the manager's shortlist beside it; the team
 * of the week a round at a time; and the players of the month in the order the months came.
 */
@Component({
  selector: 'fl-award-board',
  imports: [Crest],
  template: `
    @if (!years().length) {
      <p class="empty">Player of the month comes on the 1st; the season's awards, manager of the season among them, at its end.</p>
    } @else {
      @if (years().length > 1) {
        <div class="seasons" role="tablist" aria-label="Season">
          @for (y of years(); track y.year) {
            <button class="chip" role="tab" [class.on]="y.year === year()" [attr.aria-selected]="y.year === year()"
                    (click)="picked.set(y.year); weekAt.set(0)">{{ y.label }}</button>
          }
        </div>
      }

      @if (headline().length) {
        <div class="heroes">
          @for (h of headline(); track h.kind.award) {
            <article class="hero" [style.--tone]="h.kind.tone">
              <div class="ribbon"><span class="ico">{{ h.kind.icon }}</span>{{ h.kind.award }}</div>
              <div class="body">
              <div class="who">
                <div class="name">
                  <fl-crest kind="nations" [id]="h.a.nationId" name="" style="--crest-size: 20px" />
                  <b>{{ h.a.player }}</b>
                </div>
                <div class="meta">{{ h.a.position }}@if (h.a.age != null) { · {{ h.a.age }} yrs }</div>
                <div class="club">
                  <fl-crest kind="clubs" [id]="h.a.clubId" [name]="h.a.club ?? ''" style="--crest-size: 22px" />
                  <span>{{ h.a.club }}</span>
                </div>
              </div>
              <div class="figure"><b>{{ h.a.value }}</b><small>{{ h.kind.figure }}</small></div>
              </div>
              <div class="line">
                <span><b>{{ h.a.apps ?? '–' }}</b>apps</span>
                <span><b>{{ h.a.goals ?? '–' }}</b>goals</span>
                <span><b>{{ h.a.assists ?? '–' }}</b>assists</span>
                <span><b>{{ h.a.rating != null ? h.a.rating.toFixed(2) : '–' }}</b>avg</span>
              </div>
            </article>
          }
          @if (manager(); as m) {
            <article class="hero" style="--tone: #8B7CFF" [class.yours]="m.yours">
              <div class="ribbon"><span class="ico">📋</span>Manager of the season</div>
              <div class="body">
              <div class="who">
                <div class="name"><b>{{ m.yours ? 'You' : m.name }}</b></div>
                <div class="meta">{{ m.why }}</div>
                <div class="club">
                  <fl-crest kind="clubs" [id]="m.clubId" [name]="m.club" style="--crest-size: 22px" />
                  <span>{{ m.club }}</span>
                </div>
              </div>
              <div class="figure"><b>{{ ordinal(m.finished) }}</b><small>expected {{ ordinal(m.expected) }}</small></div>
              </div>
            </article>
          }
        </div>
      } @else if (manager(); as m) {
        <div class="heroes">
          <article class="hero" style="--tone: #8B7CFF">
            <div class="ribbon"><span class="ico">📋</span>Manager of the season</div>
            <div class="body">
              <div class="who">
                <div class="name"><b>{{ m.yours ? 'You' : m.name }}</b></div>
                <div class="meta">{{ m.why }}</div>
                <div class="club"><fl-crest kind="clubs" [id]="m.clubId" [name]="m.club" style="--crest-size: 22px" /><span>{{ m.club }}</span></div>
              </div>
              <div class="figure"><b>{{ ordinal(m.finished) }}</b><small>expected {{ ordinal(m.expected) }}</small></div>
            </div>
          </article>
        </div>
      }

      @if (shortlist().length > 1) {
        <section class="shortlist">
          <div class="head"><h3>Manager of the season · the shortlist</h3>
            <span class="muted">judged on the lines of the table crossed from where each was expected, then what was won</span></div>
          @for (m of shortlist(); track m.clubId) {
            <div class="cand" [class.on]="m.place === 1" [class.yours]="m.yours">
              <span class="pl-no">{{ m.place }}</span>
              <fl-crest kind="clubs" [id]="m.clubId" [name]="m.club" style="--crest-size: 22px" />
              <div class="cn"><b>{{ m.yours ? 'You' : m.name }}</b><small>{{ m.club }}</small></div>
              <p>{{ m.why }}</p>
            </div>
          }
        </section>
      }

      @if (weeks().length) {
        <section class="team">
          <div class="head">
            <h3>Team of the week</h3>
            <button class="step" (click)="stepWeek(1)" [disabled]="weekAt() >= weeks().length - 1" aria-label="Round before">◀</button>
            <span class="round">Round {{ week()?.round }}</span>
            <button class="step" (click)="stepWeek(-1)" [disabled]="weekAt() <= 0" aria-label="Round after">▶</button>
            <span class="muted">best of each line by match rating, an hour played</span>
          </div>
          <div class="pitch week" aria-label="Team of the week">
            <div class="mark box-out" aria-hidden="true"></div>
            <div class="mark halfway" aria-hidden="true"></div>
            <div class="mark circle" aria-hidden="true"></div>
            <div class="mark pen left" aria-hidden="true"></div>
            <div class="mark pen right" aria-hidden="true"></div>
            @for (p of weekTeam(); track p.a.playerId) {
              <div class="spot" [class.yours]="p.a.clubId === yourClub()" [style.left.%]="p.x" [style.top.%]="p.y">
                <div class="disc" [style.background]="ring(p.a.rating)">
                  <span class="inner">{{ p.a.rating != null ? p.a.rating.toFixed(1) : '–' }}</span>
                  <fl-crest class="badge" kind="clubs" [id]="p.a.clubId" [name]="p.a.club ?? ''" style="--crest-size: 20px" />
                </div>
                <span class="nm">{{ surname(p.a.player) }}</span>
                <span class="role">{{ p.a.position }}</span>
              </div>
            }
          </div>
          @if (mostWeeks().length) {
            <div class="most"><small>Most weeks in it</small>
              @for (w of mostWeeks(); track w.name) { <span [class.yours]="w.yours"><b>{{ w.name }}</b> {{ w.times }}</span> }
            </div>
          }
        </section>
      }

      @if (team().length) {
        <section class="team">
          <div class="head"><h3>Team of the season</h3><span class="muted">{{ shape() }} · season average rating</span></div>
          <div class="pitch" aria-label="Team of the season">
            <div class="mark box-out" aria-hidden="true"></div>
            <div class="mark halfway" aria-hidden="true"></div>
            <div class="mark circle" aria-hidden="true"></div>
            <div class="mark pen left" aria-hidden="true"></div>
            <div class="mark pen right" aria-hidden="true"></div>
            @for (p of team(); track p.a.playerId) {
              <div class="spot" [style.left.%]="p.x" [style.top.%]="p.y">
                <div class="disc" [style.background]="ring(p.a.rating)">
                  <span class="inner">{{ p.a.rating != null ? p.a.rating.toFixed(1) : '–' }}</span>
                  <fl-crest class="badge" kind="clubs" [id]="p.a.clubId" [name]="p.a.club ?? ''" style="--crest-size: 20px" />
                </div>
                <span class="nm">{{ surname(p.a.player) }}</span>
                <span class="role">{{ p.a.position }}</span>
              </div>
            }
          </div>
        </section>
      }

      @if (months().length) {
        <section class="months">
          <div class="head"><h3>Player of the month</h3><span class="muted">the 1st of each month, for the one before</span></div>
          <table class="mt">
            <tr><th style="width: 12%">Month</th><th>Player</th><th class="num" style="width: 10%">Avg</th>
              <th class="num" style="width: 9%">Apps</th><th class="num" style="width: 9%">Goals</th><th class="num" style="width: 9%">Assists</th></tr>
            @for (m of months(); track m.month) {
              <tr [class.yours]="m.a.clubId === yourClub()">
                <td><span class="mon">{{ m.month }}</span></td>
                <td><div class="pl">
                  <fl-crest kind="clubs" [id]="m.a.clubId" [name]="m.a.club ?? ''" style="--crest-size: 24px" />
                  <div><b>{{ m.a.player }}</b><small>{{ m.a.position }} · {{ m.a.club }}</small></div>
                </div></td>
                <td class="num val">{{ m.a.value }}</td>
                <td class="num">{{ m.a.apps ?? '–' }}</td><td class="num">{{ m.a.goals ?? '–' }}</td><td class="num">{{ m.a.assists ?? '–' }}</td>
              </tr>
            }
          </table>
        </section>
      }
    }
  `,
  styles: `
    :host { display: flex; flex-direction: column; gap: 18px; min-height: 0; }
    .empty { color: var(--faint); padding: 18px 4px; }
    .muted { color: var(--faint); font-size: 12px; }
    .seasons { display: flex; gap: 6px; flex-wrap: wrap; }
    .chip { height: 30px; padding: 0 12px; border-radius: 999px; border: 1px solid var(--line); background: var(--fill);
      color: var(--muted); font: 600 12px var(--body-font); cursor: pointer; }
    .chip.on { background: rgba(245, 184, 61, .14); border-color: var(--accent-line); color: var(--accent); }

    /* the three headline awards */
    .heroes { display: grid; grid-template-columns: repeat(auto-fit, minmax(230px, 1fr)); gap: 12px; }
    .hero { position: relative; display: flex; flex-direction: column; gap: 12px; padding: 16px; border-radius: 16px; overflow: hidden;
      background: radial-gradient(120% 90% at 100% 0%, color-mix(in srgb, var(--tone) 22%, transparent), transparent 60%),
                  linear-gradient(160deg, rgba(255, 255, 255, .05), rgba(255, 255, 255, .015));
      border: 1px solid color-mix(in srgb, var(--tone) 38%, transparent);
      box-shadow: 0 14px 30px rgba(0, 0, 0, .35); }
    .ribbon { display: flex; align-items: center; gap: 8px; font: 700 11px var(--body-font); letter-spacing: .1em;
      text-transform: uppercase; color: var(--tone); }
    .ribbon .ico { font-size: 22px; filter: drop-shadow(0 2px 6px color-mix(in srgb, var(--tone) 50%, transparent)); }
    .body { display: grid; grid-template-columns: minmax(0, 1fr) auto; gap: 12px; align-items: start; }
    .who { display: flex; flex-direction: column; gap: 5px; min-width: 0; }
    .who .name { display: flex; align-items: center; gap: 8px; }
    .who .name b { font: 700 20px var(--heading); color: var(--text); line-height: 1.15; overflow-wrap: anywhere; }
    .who .meta { font-size: 12px; color: var(--muted); letter-spacing: .04em; }
    .who .club { display: flex; align-items: center; gap: 8px; font-size: 13px; color: var(--text); }
    .figure { display: flex; flex-direction: column; align-items: flex-end; }
    .figure b { font: 800 34px var(--heading); color: var(--tone); line-height: 1; }
    .figure small { font-size: 10px; color: var(--faint); text-transform: uppercase; letter-spacing: .1em; margin-top: 3px; }
    .line { display: grid; grid-template-columns: repeat(4, 1fr); gap: 6px; padding-top: 10px;
      border-top: 1px solid rgba(255, 255, 255, .07); }
    .line span { display: flex; flex-direction: column; align-items: center; font-size: 10px; color: var(--faint);
      text-transform: uppercase; letter-spacing: .08em; }
    .line b { font: 700 16px var(--heading); color: var(--text); letter-spacing: 0; }

    .head { display: flex; align-items: baseline; gap: 10px; padding: 0 2px 10px; }
    h3 { margin: 0; font: 700 15px var(--heading); color: var(--text); }

    /* the team of the season, stood as the tactics screen stands a side */
    .pitch { position: relative; height: 500px; border-radius: 14px; overflow: hidden;
      background: repeating-linear-gradient(90deg, #0e2a21 0 72px, #10301f 72px 144px);
      box-shadow: inset 0 0 0 1px rgba(255, 255, 255, .06), inset 0 0 120px rgba(0, 0, 0, .55); }
    .pitch .mark { position: absolute; border: 1.5px solid rgba(255, 255, 255, .2); }
    .pitch .box-out { inset: 16px; border-radius: 4px; }
    .pitch .halfway { left: 50%; top: 16px; bottom: 16px; border: 0; border-left: 1.5px solid rgba(255, 255, 255, .2); }
    .pitch .circle { left: 50%; top: 50%; width: 110px; height: 110px; margin: -55px 0 0 -55px; border-radius: 50%; }
    .pitch .pen { top: 26%; bottom: 26%; width: 13%; }
    .pitch .pen.left { left: 16px; border-left: 0; }
    .pitch .pen.right { right: 16px; border-right: 0; }
    .spot { position: absolute; transform: translate(-50%, -50%); width: 120px; display: flex; flex-direction: column; align-items: center; }
    .disc { position: relative; width: 48px; height: 48px; border-radius: 50%; padding: 3px; box-sizing: border-box;
      box-shadow: 0 8px 18px rgba(0, 0, 0, .45); }
    .disc .inner { width: 100%; height: 100%; border-radius: 50%; display: grid; place-items: center;
      background: radial-gradient(circle at 35% 30%, #2a3550, #141c2e); color: var(--text); font: 700 15px var(--heading); }
    .disc .badge { position: absolute; right: -6px; bottom: -4px; background: #0c1220; border-radius: 50%; padding: 2px; }
    .spot .nm { margin-top: 5px; font-size: 12px; font-weight: 600; padding: 3px 9px; border-radius: 7px;
      background: rgba(7, 10, 18, .78); white-space: nowrap; color: var(--text); }
    .spot .role { margin-top: 3px; font-size: 10px; font-weight: 700; letter-spacing: .08em; color: #F5B83D; }

    /* the players of the month */
    .mt { width: 100%; border-collapse: collapse; }
    .mt th { text-align: left; font: 600 10px var(--body-font); letter-spacing: .08em; text-transform: uppercase; color: var(--faint);
      padding: 0 8px 6px; }
    .mt td { padding: 7px 8px; border-top: 1px solid rgba(255, 255, 255, .05); font-size: 13px; color: var(--muted); }
    .mt .num { text-align: right; }
    .mt tr.yours td { background: rgba(245, 184, 61, .07); }
    .mt tr.yours b { color: var(--accent); }
    .mon { font: 700 10px var(--body-font); letter-spacing: .1em; text-transform: uppercase; color: var(--accent); }

    /* the manager of the season's shortlist */
    .hero.yours { outline: 1px solid var(--accent-line); }
    .shortlist { display: flex; flex-direction: column; gap: 6px; }
    .cand { display: grid; grid-template-columns: 22px 26px 220px minmax(0, 1fr); align-items: center; gap: 10px; padding: 8px 12px;
      border-radius: 12px; border: 1px solid var(--line); background: rgba(255, 255, 255, .03); }
    .cand.on { border-color: rgba(139, 124, 255, .45); background: rgba(139, 124, 255, .08); }
    .cand .pl-no { font: 800 15px var(--heading); color: #8B7CFF; text-align: center; }
    .cand .cn { display: flex; flex-direction: column; min-width: 0; }
    .cand .cn b { font: 700 14px var(--heading); color: var(--text); }
    .cand.yours .cn b { color: var(--accent); }
    .cand .cn small { font-size: 11px; color: var(--faint); }
    .cand p { margin: 0; font-size: 12.5px; color: var(--muted); line-height: 1.4; }

    /* the team of the week */
    .step { width: 30px; height: 26px; border-radius: 8px; border: 1px solid var(--line); background: var(--fill); color: var(--text);
      cursor: pointer; font-size: 11px; }
    .step:disabled { opacity: .35; cursor: default; }
    .round { font: 700 13px var(--heading); color: var(--text); min-width: 74px; text-align: center; }
    .pitch.week { height: 340px; }
    .spot.yours .nm { color: var(--accent); }
    .most { display: flex; flex-wrap: wrap; align-items: baseline; gap: 6px 16px; padding: 10px 4px 0; font-size: 12px; color: var(--muted); }
    .most small { font: 700 10px var(--body-font); letter-spacing: .1em; text-transform: uppercase; color: var(--faint); }
    .most b { color: var(--text); }
    .most .yours b { color: var(--accent); }
    .pl { display: flex; align-items: center; gap: 10px; min-width: 0; }
    .pl div { display: flex; flex-direction: column; min-width: 0; }
    .pl b { font-size: 13px; color: var(--text); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .pl small { font-size: 11px; color: var(--faint); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .val { align-self: center; font: 700 16px var(--heading); color: var(--text); }
  `,
})
export class AwardBoard {
  readonly awards = input.required<Award[]>();
  /** The league's managers of the season, with each season's shortlist. */
  readonly managers = input<ManagerAward[]>([]);
  /** Your club, whose men and months are picked out. */
  readonly yourClub = input<number | null>(null);

  /** The season chosen; the newest until one is picked. */
  protected readonly picked = signal<number | null>(null);

  protected readonly years = computed(() => {
    const seen = new Map<number, string>();
    for (const a of this.awards()) if (!seen.has(a.year)) seen.set(a.year, a.season);
    for (const m of this.managers()) if (!seen.has(m.year)) seen.set(m.year, m.season);
    return [...seen].sort((a, b) => b[0] - a[0]).map(([year, label]) => ({ year, label }));
  });

  protected readonly year = computed(() => {
    const years = this.years();
    const want = this.picked();
    return years.some(y => y.year === want) ? want! : years[0]?.year ?? null;
  });

  private readonly ofYear = computed(() => this.awards().filter(a => a.year === this.year()));

  protected readonly headline = computed(() =>
    HEADLINE.map(kind => ({ kind, a: this.ofYear().find(a => a.award === kind.award) }))
      .filter((h): h is { kind: typeof HEADLINE[number]; a: Award } => !!h.a));

  protected readonly shortlist = computed(() =>
    this.managers().filter(m => m.year === this.year()).sort((a, b) => a.place - b.place));
  protected readonly manager = computed(() => this.shortlist().find(m => m.place === 1) ?? null);

  /** The rounds that have a team of the week, the newest first. */
  protected readonly weeks = computed(() => {
    const rounds = new Map<number, Award[]>();
    for (const a of this.ofYear()) {
      if (!a.award.startsWith(WEEK)) continue;
      const round = Number(a.award.slice(WEEK.length));
      rounds.set(round, [...(rounds.get(round) ?? []), a]);
    }
    return [...rounds].sort((a, b) => b[0] - a[0]).map(([round, men]) => ({ round, men }));
  });
  protected readonly weekAt = signal(0);
  protected readonly week = computed(() => this.weeks()[Math.min(this.weekAt(), this.weeks().length - 1)] ?? null);
  protected readonly weekTeam = computed(() => this.place(this.week()?.men ?? []));
  protected stepWeek(by: number) {
    this.weekAt.set(Math.max(0, Math.min(this.weeks().length - 1, this.weekAt() + by)));
  }
  /** Who has been in it most this season: the three most often, if anyone twice. */
  protected readonly mostWeeks = computed(() => {
    const count = new Map<number, { name: string; times: number; yours: boolean }>();
    for (const w of this.weeks()) for (const a of w.men) {
      const had = count.get(a.playerId);
      count.set(a.playerId, { name: a.player, times: (had?.times ?? 0) + 1, yours: a.clubId === this.yourClub() });
    }
    return [...count.values()].filter(x => x.times > 1).sort((a, b) => b.times - a.times).slice(0, 5);
  });

  /** The eleven, stood in their lines and spread across them, the left flank at the top. */
  protected readonly team = computed<Placed[]>(() => this.place(this.ofYear().filter(a => a.award === TEAM)));

  private place(eleven: Award[]): Placed[] {
    const lines = new Map<string, Award[]>();
    for (const a of eleven) {
      const line = LINE[a.position] ?? 'MID';
      lines.set(line, [...(lines.get(line) ?? []), a]);
    }
    const out: Placed[] = [];
    for (const [line, men] of lines) {
      const across = [...men].sort((a, b) => (SIDE[a.position] ?? 1) - (SIDE[b.position] ?? 1));
      across.forEach((a, i) => out.push({ a, x: DEPTH[line] ?? 54, y: 10 + 80 * (i + 0.5) / across.length }));
    }
    return out;
  }

  /** "4-3-3", from how many stand in each line. */
  protected readonly shape = computed(() => {
    const count = (line: string) => this.team().filter(p => (LINE[p.a.position] ?? 'MID') === line).length;
    return [count('DEF'), count('MID'), count('FWD')].filter(n => n > 0).join('-');
  });

  /** The months of the season in the order they came: August first, the last one played last. */
  protected readonly months = computed(() => this.ofYear()
    .filter(a => a.award.startsWith(MONTH))
    .map(a => ({ a, month: a.award.slice(MONTH.length) }))
    .sort((x, y) => order(x.month, x.a.season) - order(y.month, y.a.season)));

  constructor() {
    // a new list (another league, a season just ended) opens on its newest season again
    effect(() => { this.awards(); this.managers(); this.picked.set(null); this.weekAt.set(0); });
  }

  protected ring(rating: number | null): string {
    if (rating == null) return 'rgba(255,255,255,.12)';
    const colour = rating >= 7.5 ? '#3DD9C1' : rating >= 7 ? '#F5B83D' : '#8CC4FF';
    const share = Math.max(8, Math.min(100, (rating - 5) / 4 * 100));
    return `conic-gradient(${colour} 0 ${share}%, rgba(255,255,255,.12) ${share}% 100%)`;
  }

  protected ordinal(n: number) {
    const s = ['th', 'st', 'nd', 'rd'], v = n % 100;
    return n + (s[(v - 20) % 10] || s[v] || s[0]);
  }

  protected surname(name: string) {
    const parts = name.trim().split(/\s+/);
    return parts.length > 1 ? parts.slice(1).join(' ') : name;
  }
}

const MONTHS = ['January', 'February', 'March', 'April', 'May', 'June',
  'July', 'August', 'September', 'October', 'November', 'December'];
/** A season's months in the order they came: from July for "2026/27", from January for a calendar-year "2026". */
function order(month: string, season: string) {
  const at = MONTHS.indexOf(month);
  if (at < 0) return 99;
  return /^\d{4}$/.test(season) ? at : (at + 6) % 12;
}
