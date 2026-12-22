import { Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { Crest } from '@ui/shared/crest';
import { CareerApi } from '../core/career-api';
import { ordinal } from '../core/format';
import { MatchView, SquadRow, StandingRow } from '../core/models';
import { TeamLink } from './team-link';

/** What playing at home is worth, in the same points the two XIs' strengths are counted in. */
const HomeAdvantage = 1.2;

/** A row of the head-to-head tape: the same number for both clubs, with a bar each way. */
interface Tape {
  key: string;
  left: string;
  right: string;
  leftWidth: string;
  rightWidth: string;
}

/**
 * The match before the team: the two sides with where they stand and their form, the kick-off,
 * the two XIs' strength and the chances read off them, the four numbers they compare on, their
 * scorers and who is out. It was the card across the top of Home; it is now match day's first
 * step, read before you pick the side (pages/match-day.ts).
 */
@Component({
  selector: 'fl-match-preview',
  imports: [Crest, TeamLink],
  template: `
    @let m = match();
    @let n = m.fixture;
    <div class="glow" aria-hidden="true"></div>
    <svg class="pitch" viewBox="0 0 1100 300" preserveAspectRatio="none" aria-hidden="true">
      <rect x="30" y="20" width="1040" height="260" /><path d="M550 20v260" />
      <circle cx="550" cy="150" r="70" /><rect x="30" y="80" width="120" height="140" /><rect x="950" y="80" width="120" height="140" />
    </svg>

    <div class="sides">
      <div class="side">
        <fl-crest kind="clubs" [id]="n.homeId" [flTeam]="n.homeId" [name]="n.home" style="--crest-size: 72px" />
        <div>
          <div class="club">{{ n.home }}</div>
          <div class="under">
            @if (rowOf(n.homeId); as r) {
              <span class="n">{{ ordinal(r.position) }}</span><span>{{ r.points }} pt{{ r.points === 1 ? '' : 's' }} · home</span>
            } @else { <span>home</span> }
          </div>
          <div class="form">@for (f of formOf(n.homeId); track $index) { <span class="res" [class]="f">{{ f }}</span> }</div>
        </div>
      </div>

      <div class="middle">
        <div class="label">{{ dayWord() }}</div>
        <div class="n kick">{{ kickDay() }}</div>
        @if (odds(); as o) {
          <div class="xi">
            <span>XI <b class="n">{{ o.homeXi }}</b></span>
            <span><b class="n">{{ o.awayXi }}</b> XI</span>
          </div>
          <div class="odds">
            <div class="meter">
              <span [style.width.%]="o.home"></span><span class="draw" [style.width.%]="o.draw"></span><span class="away" [style.width.%]="o.away"></span>
            </div>
            <div class="legend">
              <span><b class="n">{{ o.home }}%</b> win</span>
              <span><b class="n draw">{{ o.draw }}%</b> draw</span>
              <span><b class="n away">{{ o.away }}%</b> win</span>
            </div>
          </div>
        }
      </div>

      <div class="side away">
        <div>
          <div class="club">{{ n.away }}</div>
          <div class="under">
            @if (rowOf(n.awayId); as r) {
              <span>{{ r.points }} pt{{ r.points === 1 ? '' : 's' }} · away</span><span class="n">{{ ordinal(r.position) }}</span>
            } @else { <span>away</span> }
          </div>
          <div class="form">@for (f of formOf(n.awayId); track $index) { <span class="res" [class]="f">{{ f }}</span> }</div>
        </div>
        <fl-crest kind="clubs" [id]="n.awayId" [flTeam]="n.awayId" [name]="n.away" style="--crest-size: 72px" />
      </div>
    </div>

    <div class="pre-foot" [class.single]="tape().length === 0">
      <!-- the comparison needs both clubs in one table, which a cup tie or a national team's match may not have -->
      @if (tape().length) {
        <div class="tape">
          @for (r of tape(); track r.key) {
            <div class="tape-row">
              <span class="n left">{{ r.left }}</span>
              <span class="bar l"><i [style.width]="r.leftWidth"></i></span>
              <span class="key">{{ r.key }}</span>
              <span class="bar r"><i [style.width]="r.rightWidth"></i></span>
              <span class="n right">{{ r.right }}</span>
            </div>
          }
        </div>
      }

      <div class="battle">
        <span class="label">Top scorers</span>
        @for (p of scorers(); track p.id) {
          <div class="man">
            <span class="rating" [class]="(p.level ? ratingClass(p.level) : 'rating unseen') + (('' + (p.levelRead ?? '')).includes('–') ? ' range' : '')">{{ p.levelRead ?? p.level }}</span>
            <div>
              <b>{{ p.name }}</b>
              <small>{{ p.position }} · {{ p.side }} · {{ p.apps }} games</small>
            </div>
            <span class="n goals">{{ p.goals }}</span>
          </div>
        } @empty {
          <span class="none">No goals for either side yet this season.</span>
        }
        <div class="out">
          <span class="label">Out</span>
          <span class="who">
            @for (p of outs().ours; track p.id) { <span><b>{{ p.name }}</b> {{ p.unavailable }}</span> }
            @if (outs().ours.length === 0) { <span>nobody of ours</span> }
            <span class="sep">·</span>
            <span>theirs:</span>
            @for (p of outs().theirs; track p.id) { <span><b>{{ p.name }}</b> {{ p.unavailable }}</span> }
            @if (outs().theirs.length === 0) { <span>nobody</span> }
          </span>
        </div>
      </div>
    </div>
  `,
  styles: `
    :host { position: relative; display: flex; flex-direction: column; min-height: 0; }
    .res { width: 22px; height: 22px; border-radius: 6px; display: inline-grid; place-items: center;
      font: 800 12px var(--heading); color: #0b1220; background: var(--draw); }
    .res.W { background: var(--win); }
    .res.L { background: var(--loss); }

    .glow { position: absolute; inset: 0;
      background: radial-gradient(520px 300px at 18% 34%, rgba(150, 96, 64, .3), transparent 70%),
                  radial-gradient(520px 300px at 82% 34%, rgba(30, 138, 85, .26), transparent 70%); }
    .pitch { position: absolute; left: 0; top: 0; width: 100%; height: 300px; fill: none;
      stroke: rgba(255, 255, 255, .05); stroke-width: 1.5; }
    :host > :not(.glow):not(.pitch) { position: relative; }

    .sides { display: grid; grid-template-columns: minmax(0, 1fr) 250px minmax(0, 1fr); align-items: center; gap: 16px; padding: 20px 22px 0; flex: none; }
    .side { display: flex; align-items: center; gap: 16px; min-width: 0; }
    .side > div { min-width: 0; }
    .side fl-crest { flex: none; }
    .side.away { justify-content: flex-end; text-align: right; }
    /* one line: a long name is cut rather than wrapped onto a second */
    .side .club { font: 800 30px/1.1 var(--heading); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .side .under { display: flex; align-items: baseline; gap: 8px; margin-top: 6px; font-size: 13px; color: var(--muted); }
    .side.away .under { justify-content: flex-end; }
    .side .under .n { font-size: 16px; color: var(--text); }
    .side .form { display: flex; gap: 3px; margin-top: 6px; }
    .side.away .form { justify-content: flex-end; }

    .middle { text-align: center; }
    .middle .kick { font-size: 36px; line-height: 1; margin-top: 4px; letter-spacing: .02em; }
    .xi { display: flex; justify-content: space-between; margin-top: 8px; font-size: 11px; color: var(--faint); }
    .xi b { font-size: 15px; color: var(--text); }
    .odds { margin-top: 6px; }
    .odds .meter { display: flex; height: 8px; border-radius: 4px; overflow: hidden; gap: 2px; }
    .odds .meter span { background: var(--accent); }
    .odds .meter .draw { background: var(--draw); }
    .odds .meter .away { background: var(--win); }
    .odds .legend { display: flex; justify-content: space-between; margin-top: 6px; font-size: 11px; color: var(--faint); }
    .odds .legend b { font-size: 14px; color: var(--accent); }
    .odds .legend b.draw { color: var(--muted); }
    .odds .legend b.away { color: #7fdca9; }

    .pre-foot { flex: 1; min-height: 0; margin: 16px; display: grid; overflow: hidden;
      grid-template-columns: minmax(0, 1.25fr) minmax(0, 1fr); gap: 14px; }
    .pre-foot.single { grid-template-columns: minmax(0, 1fr); }
    .tape { background: var(--inset); border: 1px solid var(--line); border-radius: var(--radius);
      padding: 10px 14px; display: flex; flex-direction: column; justify-content: space-around; gap: 4px; min-height: 0; }
    .tape-row { display: grid; grid-template-columns: 34px minmax(0, 1fr) 110px minmax(0, 1fr) 34px; align-items: center; gap: 8px; }
    .tape-row .n { font-size: 15px; }
    .tape-row .right { text-align: right; }
    .tape-row .key { text-align: center; font-size: 12px; color: var(--faint); }
    .tape-row .bar { height: 6px; border-radius: 3px; background: rgba(255, 255, 255, .06); display: flex; overflow: hidden; }
    .tape-row .bar.l { justify-content: flex-end; }
    .tape-row .bar i { display: block; height: 100%; border-radius: 3px; }
    .tape-row .bar.l i { background: var(--accent); }
    .tape-row .bar.r i { background: var(--info); }

    .battle { display: flex; flex-direction: column; gap: 6px; min-width: 0; min-height: 0; background: var(--inset);
      border: 1px solid var(--line); border-radius: var(--radius); padding: 10px 14px; overflow: hidden; }
    .man { display: grid; grid-template-columns: auto minmax(0, 1fr) auto; gap: 10px; align-items: center; }
    /* a small ringed square; a scouted range ("78–81") widens it rather than spilling out */
    .man .rating { min-width: 34px; height: 34px; padding: 0 5px; box-sizing: border-box; border-radius: 9px; font: 800 15px var(--heading);
      display: grid; place-items: center; white-space: nowrap; }
    .man .rating.range { font-size: 12px; }
    .man b { display: block; font: 700 15px var(--heading); overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .man small { display: block; font-size: 12px; color: var(--faint); margin-top: 2px;
      overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .man .goals { font-size: 18px; }
    .none { font-size: 13px; color: var(--faint); }
    .out { display: flex; gap: 10px; align-items: baseline; margin-top: auto; padding-top: 8px; border-top: 1px solid var(--line);
      font-size: 12px; color: var(--faint); }
    .out .who { display: flex; flex-wrap: wrap; gap: 4px 6px; min-width: 0; }
    .out b { color: var(--text); font-weight: 600; }
  `,
})
export class MatchPreview {
  private readonly api = inject(CareerApi);
  protected readonly ordinal = ordinal;

  /** The match, with the two XIs' strengths. */
  readonly match = input.required<MatchView>();
  /** The table both clubs are read from; a club not in it has no place, points or form shown. */
  readonly table = input<StandingRow[]>([]);
  /** Which of the two is yours: your club, or the country you manage. */
  readonly ours = input<number | null>(null);
  /** Whether yours is the country, whose squad is its call-ups. */
  readonly nation = input(false);
  /** Today, to say "Today" over the kick-off rather than the weekday. */
  readonly today = input<string | null>(null);

  private readonly ourSquad = signal<SquadRow[]>([]);
  private readonly theirSquad = signal<SquadRow[]>([]);

  constructor() {
    // the two squads, for the scorers and who is out; again when the match or your side changes
    effect(() => {
      const m = this.match();
      const ours = this.ours();
      const nation = this.nation();
      untracked(() => void this.loadSquads(m, ours, nation));
    });
  }

  private async loadSquads(m: MatchView, ours: number | null, nation: boolean) {
    const theirId = m.fixture.homeId === ours ? m.fixture.awayId : m.fixture.homeId;
    const [mine, theirs] = await Promise.all([
      (nation ? this.api.squad(undefined, 'nation') : this.api.squad()).catch(() => [] as SquadRow[]),
      this.api.squad(theirId).catch(() => [] as SquadRow[]),
    ]);
    this.ourSquad.set(mine);
    this.theirSquad.set(theirs);
  }

  protected rowOf(clubId: number): StandingRow | undefined {
    return this.table().find(r => r.clubId === clubId);
  }

  /** The last five results of a club, as its form string reads them. */
  protected formOf(clubId: number): string[] {
    return (this.rowOf(clubId)?.form ?? '').slice(-5).split('').filter(f => f);
  }

  private readonly atHome = computed(() => this.match().fixture.homeId === this.ours());

  /** "Today" on the day itself, the weekday before it. */
  protected readonly dayWord = computed(() => {
    const d = this.match().fixture.date;
    return d === this.today() ? 'Today' : new Date(d + 'T12:00:00').toLocaleDateString('en-GB', { weekday: 'long' });
  });

  /** The career keeps a date, not a clock: the middle of the card carries the day itself. */
  protected readonly kickDay = computed(() =>
    new Date(this.match().fixture.date + 'T12:00:00').toLocaleDateString('en-GB', { day: 'numeric', month: 'short' }));

  /**
   * The chances read off the two XIs: the home side's on the left, the away side's on the right,
   * whichever of them is yours, and the draw between them.
   */
  protected readonly odds = computed(() => {
    const m = this.match();
    if (m.homeStrength == null || m.awayStrength == null) return null;
    const edge = m.homeStrength - m.awayStrength + HomeAdvantage;
    const draw = Math.max(14, 30 - Math.abs(edge) * 2.2);
    const home = Math.round(Math.max(3, Math.min(97 - draw, 50 + edge * 4.4 - draw / 2)));
    const d = Math.round(draw);
    return { home, draw: d, away: Math.max(0, 100 - home - d),
      homeXi: Math.round(m.homeStrength), awayXi: Math.round(m.awayStrength) };
  });

  /** The four numbers the two clubs are compared on, each scaled against the bigger of the two. */
  protected readonly tape = computed<Tape[]>(() => {
    const n = this.match().fixture;
    const a = this.rowOf(n.homeId);
    const b = this.rowOf(n.awayId);
    if (!a || !b) return [];
    const formPoints = (f: string) => f.slice(-5).split('').reduce((p, c) => p + (c === 'W' ? 3 : c === 'D' ? 1 : 0), 0);
    const rows: [string, number, number][] = [
      ['Points', a.points, b.points],
      ['Scored', a.goalsFor, b.goalsFor],
      ['Conceded', a.goalsAgainst, b.goalsAgainst],
      ['Last five (pts)', formPoints(a.form ?? ''), formPoints(b.form ?? '')],
    ];
    return rows.map(([key, l, r]) => {
      const span = Math.max(Math.abs(l), Math.abs(r), 1);
      return {
        key,
        left: String(Math.abs(l)),
        right: String(Math.abs(r)),
        leftWidth: `${Math.round((Math.abs(l) / span) * 100)}%`,
        rightWidth: `${Math.round((Math.abs(r) / span) * 100)}%`,
      };
    });
  });

  /** The top scorers of the two, most goals first: three of each side at most, five in all. */
  protected readonly scorers = computed(() => {
    const n = this.match().fixture;
    const ourName = this.atHome() ? n.home : n.away;
    const theirName = this.atHome() ? n.away : n.home;
    const top = (list: SquadRow[], side: string) => [...list].filter(p => p.goals > 0)
      .sort((x, y) => y.goals - x.goals || y.level - x.level).slice(0, 3).map(p => ({ ...p, side }));
    return [...top(this.ourSquad(), ourName), ...top(this.theirSquad(), theirName)]
      .sort((x, y) => y.goals - x.goals).slice(0, 5);
  });

  /** Who can't play on either side, as far as the squads say: three names a side at most. */
  protected readonly outs = computed(() => {
    const out = (list: SquadRow[]) => list.filter(p => p.unavailable).slice(0, 3);
    return { ours: out(this.ourSquad()), theirs: out(this.theirSquad()) };
  });

  protected ratingClass(level: number): string {
    return 'rating r' + Math.min(90, Math.max(40, Math.floor(level / 10) * 10));
  }
}
