import { Component, computed, input, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { RouterLink } from '@angular/router';
import { Crest } from '@ui/shared/crest';
import { Column, DataList } from '@ui/shared/data-list';
import { day, outcome, score } from '../core/format';
import { ExportReport, Fixture, GameLinkStatus, MatchStats, MatchView, PlayerLine } from '../core/models';
import { CareerPage } from '../shared/career-page';
import { TeamTalk } from '../shared/team-talk';
import { PageHead } from '../shared/page-head';

const EVENT_ICONS: Record<string, string> = { goal: '⚽', yellow: '🟨', red: '🟥', injury: '✚', sub: '⇄' };

/**
 * Your season's matches. On match day you export the two squads to FL26, play the match there,
 * and the result comes back by itself (or you enter the score); or the sim plays it. Played
 * matches show both line-ups with ratings, and what happened minute by minute.
 */
@Component({
  selector: 'fl-fixtures',
  imports: [FormsModule, MatButtonModule, MatFormFieldModule, MatInputModule, RouterLink, Crest, DataList, PageHead, TeamTalk],
  template: `
    <div class="screen fixtures">
      <fl-page-head eyebrow="Season" heading="Fixtures"
                    text="Your season's matches. On match day: export to FL26, play it, then enter the result.">
        <span class="chip" [class.good]="link()?.installed" [class.warn]="!link()?.installed">
          {{ link()?.installed ? 'FL26 linked' : 'FL26 not linked' }}</span>
      </fl-page-head>

      <div class="tile-strip">
        <div style="--rule: var(--good)"><span>Won</span><b class="win">{{ tally().w }}</b></div>
        <div><span>Drawn</span><b>{{ tally().d }}</b></div>
        <div style="--rule: var(--loss)"><span>Lost</span><b class="loss">{{ tally().l }}</b></div>
        <div style="--rule: var(--info)"><span>Goals for / against</span><b>{{ tally().gf }} : {{ tally().ga }}</b></div>
        <div style="--rule: var(--accent)"><span>Left to play</span><b>{{ tally().left }}</b></div>
        @if (link()?.lastExport; as e) {
          <div style="--rule: var(--purple)"><span>Last export</span><b class="small-b">{{ e.at }}</b></div>
        }
      </div>

      <!-- match day: the three steps, in order, with the one button each needs -->
      @if (matchDay(); as f) {
        <section class="match-day">
          <header>
            <span class="tag">Match day</span>
            <b>{{ f.home }}</b><em>v</em><b>{{ f.away }}</b>
            <span class="spacer"></span>
            <span class="where">{{ f.competition ?? state.info()?.competition }}@if (f.round) { <span> · MD{{ f.round }}</span> } · {{ day(f.date) }}</span>
          </header>
          <div class="steps-row">
            <div class="step" [class.on]="link()?.installed">
              <span class="n" [class.done]="link()?.installed">1</span>
              <h3>Export to FL26</h3>
              <p>Write both squads, kits and your tactics into the game slots.</p>
              @if (link()?.installed) {
                <button matButton="filled" (click)="export(f)">Export match</button>
              } @else {
                <p class="warn-text">The game link isn't set up. <a routerLink="/link">Set it up on FL26</a>, or play it yourself and enter the score.</p>
              }
            </div>
            <div class="step">
              <span class="n">2</span>
              <h3>Play in FL26</h3>
              <p>Launch FL26, pick the two slot clubs in exhibition and play the match. Come back when it ends.</p>
              <button matButton="outlined" (click)="checkResult()">Check for the result</button>
            </div>
            <div class="step">
              <span class="n">3</span>
              <h3>Enter the result</h3>
              <p>Type the final score, or let the match engine play it out here.</p>
              <div class="enter">
                <input class="search score" type="number" min="0" max="30" [(ngModel)]="home" [attr.aria-label]="f.home + ' goals'" />
                <span class="colon">:</span>
                <input class="search score" type="number" min="0" max="30" [(ngModel)]="away" [attr.aria-label]="f.away + ' goals'" />
                <button matButton="filled" (click)="enter(f)">Save</button>
                <button matButton="outlined" [routerLink]="['/match']" [queryParams]="{ fixture: f.id }">Watch it</button>
              </div>
            </div>
          </div>
        </section>
      }

      <div class="split">
      <section class="panel">
        <div class="panel-head"><h2 class="title">All matches<span class="sub">{{ record() }}</span></h2></div>
        <app-data-list [items]="fixtures()" [columns]="columns" [idOf]="idOf" [selectedId]="selected()"
                       (select)="choose($event)" (open)="choose($event)"
                       [emptyText]="state.info()?.managing === false
                         ? 'You are between jobs — your old club plays on without you.'
                         : 'No matches yet.'" />
      </section>
      <section class="panel scroll">
        @if (match(); as m) {
          <span class="chip">Round {{ m.fixture.round }} · {{ day(m.fixture.date) }}</span>
          <div class="big-score">
            <span class="team">
              <fl-crest kind="clubs" [id]="m.fixture.homeId" [name]="m.fixture.home" style="--crest-size: 34px" />{{ m.fixture.home }}</span>
            <span class="score">{{ score(m.fixture) }}</span>
            <span class="team">{{ m.fixture.away }}
              <fl-crest kind="clubs" [id]="m.fixture.awayId" [name]="m.fixture.away" style="--crest-size: 34px" /></span>
          </div>
          <!-- who was in the other dugout: every club of the world has a manager with a style of
               his own, and it is his shape and his instructions the engine plays
               (CareerGame.Managers). It is worth knowing before the match and worth knowing after
               it, so it is said either way -->
          @for (d of dugouts(m); track d.club) {
            <div class="dugout">
              <span class="label">{{ d.club }}</span>
              <b>{{ d.manager.style }} <i>{{ d.manager.formation }}</i></b>
              <span class="muted">{{ d.manager.how }}</span>
              <span class="plan">{{ d.manager.plan }}</span>
            </div>
          }
          @if (m.fixture.homeGoals === null) {
            @if (m.homeStrength !== null) {
              <p class="center muted">XI strength {{ m.homeStrength }} v {{ m.awayStrength }}</p>
            }
            @if (m.fixture.yours) {
              <!-- what you say to them before they go out, which is said once (docs/dressing-room.md) -->
              @if (m.fixture.homeGoals === null) {
                <fl-team-talk [fixtureId]="m.fixture.id" />
              }
              <h3 class="section">Play it in FL26</h3>
              @if (link(); as l) {
                @if (l.installed) {
                  <ol class="steps">
                    <li>Export the two squads (Y): they go into <b>Career Home</b> and <b>Career Away</b>.</li>
                    <li>Start FL26 and play Career Home v Career Away in Kick Off.</li>
                    <li>The result comes back by itself when the Sider module writes it; or enter the score below.</li>
                  </ol>
                  <div class="actions">
                    <button matButton="filled" (click)="export()">Export to FL26 (Y)</button>
                    <button matButton="tonal" (click)="checkResult()">Check for the result</button>
                  </div>
                  @if (exported(); as e) {
                    <p class="note">Exported {{ e.home.club }} ({{ e.home.players }} players) and {{ e.away.club }} ({{ e.away.players }}).
                      @for (w of e.warnings; track $index) { <br />{{ w }} }</p>
                  } @else if (l.lastExport?.fixtureId === m.fixture.id) {
                    <p class="note">Exported at {{ l.lastExport?.at }}.</p>
                  }
                } @else {
                  <p class="note">The game link isn't set up: <a routerLink="/link">set it up on FL26</a>, or play Career Home v Career Away yourself and
                    enter the score.</p>
                }
              }
              @if (today()) {
                <h3 class="section">Watch it here</h3>
                <p class="note">The match engine plays it minute by minute: you make substitutions, change the instructions, and see
                  the chances as they come.</p>
                <div class="actions">
                  <button matButton="filled" [routerLink]="['/match']" [queryParams]="{ fixture: m.fixture.id }">Watch the match</button>
                </div>
                <h3 class="section">Or play it in FL26</h3>
                <div class="score-entry">
                  <mat-form-field subscriptSizing="dynamic"><mat-label>{{ m.fixture.home }}</mat-label>
                    <input matInput type="number" min="0" max="30" [(ngModel)]="home" /></mat-form-field>
                  <span class="dash">–</span>
                  <mat-form-field subscriptSizing="dynamic"><mat-label>{{ m.fixture.away }}</mat-label>
                    <input matInput type="number" min="0" max="30" [(ngModel)]="away" /></mat-form-field>
                </div>
                <div class="actions">
                  <button matButton="filled" (click)="enter()">Save the score (X)</button>
                  <button matButton="tonal" (click)="simulate()">Simulate instead</button>
                </div>
                <p class="muted small">With the score only, the sim fills in who played, scored and was booked, to fit it.</p>
              } @else {
                <p class="note">The score can be entered on match day: Continue (Start) until then.</p>
              }
            }
          } @else {
            <p class="center muted">{{ playedBy(m.fixture.playedBy) }}</p>
            @if (m.stats; as s) {
              <h3 class="section">Statistics</h3>
              <div class="match-stats">
                @for (row of statRows(s); track row.label) {
                  <div class="stat">
                    <b>{{ row.home }}</b>
                    <div class="meter"><i [style.width.%]="row.share"></i></div>
                    <span class="label">{{ row.label }}</span>
                    <b class="right">{{ row.away }}</b>
                  </div>
                }
              </div>
            }
            <h3 class="section">Timeline</h3>
            <div class="timeline">
              @for (e of timeline(); track $index) {
                <div class="event" [class.away]="e.away"><span class="min">{{ e.minute }}'</span><span class="icon">{{ e.icon }}</span>{{ e.text }}</div>
              } @empty { <p class="muted">Nothing of note.</p> }
            </div>
            <div class="lineups">
              @for (side of sides(); track side.name) {
                <div>
                  <h3 class="section">{{ side.name }}</h3>
                  <table class="plain">
                    @for (p of side.players; track p.playerId) {
                      <tr [class.sub]="!p.started">
                        <td class="pos">{{ p.position }}</td>
                        <td>{{ p.name }}
                          @if (p.goals) { <span class="tag">⚽{{ p.goals > 1 ? '×' + p.goals : '' }}</span> }
                          @if (p.assists) { <span class="tag muted">A{{ p.assists > 1 ? '×' + p.assists : '' }}</span> }
                          @if (p.yellow) { <span class="tag">🟨</span> } @if (p.red) { <span class="tag">🟥</span> } @if (p.injured) { <span class="tag inj">✚</span> }
                        </td>
                        <td class="num muted">{{ p.started ? '' : p.minuteOn + "'" }}</td>
                        <td class="num"><span class="mark" [class]="ratingClass(p.rating)">{{ p.rating?.toFixed(1) ?? '–' }}</span></td>
                      </tr>
                    }
                  </table>
                </div>
              }
            </div>
          }
        } @else if (tie(); as t) {
          <span class="chip">
            <fl-crest [kind]="t.badgeKind ?? 'cups'" [id]="t.badgeId" [name]="t.competition ?? ''"
                      style="--crest-size: 16px; margin-right: 6px; vertical-align: -3px" />
            {{ t.competition }}@if (t.stage) { · {{ t.stage }} } · {{ day(t.date) }}
          </span>
          <div class="big-score">
            <span class="team">
              <fl-crest kind="clubs" [id]="t.homeId" [name]="t.home" style="--crest-size: 34px" />{{ t.home }}</span>
            <span class="score">{{ score(t) }}</span>
            <span class="team">{{ t.away }}
              <fl-crest kind="clubs" [id]="t.awayId" [name]="t.away" style="--crest-size: 34px" /></span>
          </div>
          <p class="muted">The rest of the world plays its cups and its European nights on its own, so this one has a
            result but no report. Your league matches are the ones you manage.</p>
        }
      </section>
      </div>
    </div>
  `,
  styles: `
    .fixtures { display: flex; flex-direction: column; gap: 14px; height: 100%; min-height: 0; }
    .fixtures > *:not(.split) { flex: none; }
    .fixtures .split { flex: 1; min-height: 0; }
    .spacer { flex: 1; }

    .dugout { display: flex; flex-direction: column; gap: 2px; margin: 10px 0; padding: 10px 12px;
      border: 1px solid var(--line); border-left: 3px solid var(--accent); background: var(--inset); border-radius: 6px; }
    .dugout .label { font-size: 11px; text-transform: uppercase; letter-spacing: .05em; color: var(--faint); }
    .dugout b { font: italic 800 15px var(--heading); text-transform: uppercase; }
    .dugout b i { font-style: normal; color: var(--accent); margin-left: 6px; }
    .dugout .muted { font-size: 12.5px; color: var(--muted); }
    .dugout .plan { font-size: 11.5px; color: var(--faint); }

    .match-day { border: 1px solid #5a2a36; background: #1a1438; }
    .match-day header { display: flex; align-items: center; gap: 14px; padding: 12px 18px;
      background: #3a1a22; border-bottom: 1px solid #5a2a36; }
    .match-day .tag { padding: 4px 10px; background: var(--loss); color: #fff;
      font: italic 900 12px 'Barlow', sans-serif; letter-spacing: .1em; text-transform: uppercase; }
    .match-day header b { font: italic 900 24px var(--heading); text-transform: uppercase; }
    .match-day header em { font-style: normal; color: var(--faint); font-size: 14px; }
    .match-day .where { font: 700 11px 'Barlow', sans-serif; text-transform: uppercase; letter-spacing: .14em; color: var(--text-2); }
    .steps-row { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); }
    .step { padding: 16px 18px; border-right: 1px solid var(--line-strong); min-height: 196px; box-sizing: border-box;
      display: flex; flex-direction: column; gap: 10px; }
    .step:last-child { border-right: 0; }
    .step.on { background: #22195a; }
    .step .n { display: grid; place-items: center; width: 34px; height: 34px; background: var(--line);
      color: var(--faint); font: 900 18px 'Barlow', sans-serif; font-style: normal; }
    .step .n.done { background: var(--accent); color: var(--accent-ink); }
    .step h3 { display: inline; margin-left: 12px; font: italic 900 20px var(--heading); text-transform: uppercase; }
    .step p { margin: 0; font-size: 13px; color: var(--muted); line-height: 1.45; }
    .step .warn-text { color: var(--warning); }
    .step .enter { display: flex; align-items: flex-end; gap: 10px; margin-top: auto; }
    /* the artboard's score boxes: big, square and ringed in the accent */
    .step .score { width: 68px; min-width: 68px; height: 64px; padding: 0; text-align: center;
      border: 2px solid var(--accent); background: var(--inset);
      font: italic 900 36px 'Barlow', sans-serif; color: #fff; }
    .step .colon { font: italic 900 30px var(--heading); padding-bottom: 14px; }
    .tile-strip > div:has(b.win) { background: #0f3320; }
    .tile-strip > div:has(b.loss) { background: #3a1220; }
    .tile-strip b.win { color: var(--good); }
    .tile-strip b.loss { color: #ff8c9c; }
    .tile-strip b.small-b { font-size: 14px; }

    .center { text-align: center; }
    .small { font-size: 12px; }
    .section { font: 700 15px var(--heading); text-transform: uppercase; letter-spacing: .05em; color: var(--accent); margin: 16px 0 6px; }
    .steps { padding-left: 20px; line-height: 1.7; margin: 0; }
    .match-stats { display: flex; flex-direction: column; gap: 6px; }
    .match-stats .stat { display: grid; grid-template-columns: 44px 1fr 44px; grid-template-areas: "h meter a" "h label a";
      align-items: center; gap: 2px 10px; }
    .match-stats b { grid-area: h; font-variant-numeric: tabular-nums; }
    .match-stats b.right { grid-area: a; text-align: right; }
    .match-stats .meter { grid-area: meter; height: 5px; border-radius: 3px; background: var(--danger); overflow: hidden; }
    .match-stats .meter i { display: block; height: 100%; background: var(--accent); }
    .match-stats .label { grid-area: label; font-size: 11px; color: var(--muted); text-align: center; text-transform: uppercase; letter-spacing: .04em; }
    .score-entry { display: flex; align-items: center; gap: 12px; margin-top: 14px; }
    .score-entry mat-form-field { flex: 1; }
    .dash { font: 700 28px var(--heading); }
    .timeline { display: flex; flex-direction: column; gap: 3px; }
    .event { display: flex; gap: 8px; align-items: center; font-size: 13px; }
    .event.away { flex-direction: row-reverse; text-align: right; }
    .event .min { width: 34px; color: var(--muted); text-align: right; }
    .event.away .min { text-align: left; }
    .lineups { display: grid; grid-template-columns: 1fr 1fr; gap: 14px; }
    .lineups td { padding: 4px 6px; font-size: 13px; }
    .lineups tr.sub td { color: var(--muted); }
    .pos { width: 40px; color: var(--muted); }
    .tag { margin-left: 4px; font-size: 11px; }
    .tag.inj { color: var(--danger); font-weight: 700; }
    .mark { display: inline-block; min-width: 30px; padding: 1px 5px; border-radius: 5px; text-align: center; font-weight: 700; background: var(--panel-2); }
    .mark.great { background: var(--win); color: #0b0e13; }
    .mark.good { background: rgba(52, 211, 153, .25); }
    .mark.poor { background: rgba(248, 113, 113, .3); }
  `,
})
export class FixturesPage extends CareerPage {
  /** ?fixture=12 opens that match (from the calendar). */
  readonly fixture = input<string | undefined>();

  protected override readonly hints = 'A Open · X Save the score · Y Export to FL26';
  protected readonly fixtures = signal<Fixture[]>([]);
  protected readonly selected = signal<number | null>(null);
  protected readonly match = signal<MatchView | null>(null);

  /** The managers in a match, yours left out: your dugout is you, and the server sends null for it. */
  protected dugouts(m: MatchView) {
    return [
      ...(m.homeManager ? [{ club: m.fixture.home, manager: m.homeManager }] : []),
      ...(m.awayManager ? [{ club: m.fixture.away, manager: m.awayManager }] : []),
    ];
  }
  protected readonly link = signal<GameLinkStatus | null>(null);
  protected readonly exported = signal<ExportReport | null>(null);
  protected home = 0;
  protected away = 0;
  protected readonly day = day;
  protected readonly score = score;
  protected readonly idOf = (f: Fixture) => f.id;
  protected readonly today = computed(() => {
    const m = this.match();
    return !!m && m.fixture.date <= (this.state.info()?.date ?? '');
  });
  /** Your season in six numbers, for the strip under the page head. */
  protected readonly tally = computed(() => {
    const club = this.state.info()?.clubId ?? null;
    const played = this.fixtures().filter(f => f.homeGoals !== null);
    const gf = played.reduce((n, f) => n + (f.homeId === club ? f.homeGoals! : f.awayGoals!), 0);
    const ga = played.reduce((n, f) => n + (f.homeId === club ? f.awayGoals! : f.homeGoals!), 0);
    const r = played.map(f => outcome(f, club));
    return {
      w: r.filter(x => x === 'W').length, d: r.filter(x => x === 'D').length, l: r.filter(x => x === 'L').length,
      gf, ga, left: this.fixtures().length - played.length,
    };
  });

  /** Your own match that is due today or overdue: the one the three steps are about. */
  protected readonly matchDay = computed(() => {
    const today = this.state.info()?.date ?? '';
    return this.fixtures().find(f => f.yours && f.homeGoals === null && f.date <= today) ?? null;
  });

  protected readonly record = computed(() => {
    const club = this.state.info()?.clubId ?? null;
    const r = this.fixtures().map(f => outcome(f, club)).filter(x => x);
    return `W${r.filter(x => x === 'W').length} D${r.filter(x => x === 'D').length} L${r.filter(x => x === 'L').length}`;
  });

  /** The two line-ups: starters in position order, then the subs in the order they came on. */
  protected readonly sides = computed(() => {
    const m = this.match();
    if (!m) return [];
    const side = (club: number, name: string) => ({
      name,
      players: m.players.filter(p => p.clubId === club).sort((a, b) => Number(b.started) - Number(a.started) || a.minuteOn - b.minuteOn),
    });
    return [side(m.fixture.homeId, m.fixture.home), side(m.fixture.awayId, m.fixture.away)];
  });

  /** Goals, cards, injuries and substitutions in minute order, home on the left. */
  protected readonly timeline = computed(() => {
    const m = this.match();
    if (!m) return [];
    const goals = m.goals.map(g => ({ minute: g.minute, away: g.clubId === m.fixture.awayId, icon: EVENT_ICONS['goal'],
      text: (g.scorer ?? 'Own goal') + (g.assist ? ` (${g.assist})` : '') }));
    const rest = m.events.map(e => ({ minute: e.minute, away: e.clubId === m.fixture.awayId, icon: EVENT_ICONS[e.kind] ?? '·',
      text: e.kind === 'sub' ? `${e.player} for ${e.other}` : e.kind === 'injury' ? `${e.player} injured` : e.player }));
    return [...goals, ...rest].sort((a, b) => a.minute - b.minute);
  });

  /** The cup tie or European night chosen in the list, which has no match report of its own. */
  protected readonly tie = computed(() => {
    const id = this.selected();
    return id !== null && id < 0 ? this.fixtures().find(f => f.id === id) ?? null : null;
  });

  protected readonly columns: Column<Fixture>[] = [
    { label: 'Rd', value: f => (f.kind === 'league' ? f.round : ''), width: '36px', kind: 'muted' },
    { label: 'Date', value: f => f.date, width: '110px', kind: 'muted' },
    {
      // the league, the cup or the European night this match belongs to
      label: 'Competition', value: f => (f.kind === 'league' ? f.competition ?? '' : [f.competition, f.stage].filter(x => x).join(' · ')),
      width: '1.6fr', kind: 'muted',
      crest: f => ({ kind: f.badgeKind ?? 'competitions', id: f.badgeId, name: f.competition ?? '' }),
    },
    { label: '', value: f => (f.homeId === this.state.info()?.clubId ? 'H' : 'A'), width: '24px', align: 'center' },
    {
      label: 'Opponent', value: f => this.opponent(f).name, kind: 'strong',
      crest: f => ({ kind: 'clubs' as const, ...this.opponent(f) }),
    },
    { label: 'Score', value: f => score(f), width: '120px', align: 'center' },
    { label: '', value: f => outcome(f, this.state.info()?.clubId ?? null), width: '28px', align: 'center' },
  ];

  protected async load() {
    const [list, link] = await Promise.all([this.api.fixtures(), this.api.gameLink()]);
    this.fixtures.set(list);
    this.link.set(link);
    const asked = Number(this.fixture());
    // a cup tie has no match report behind it, so the screen opens on a league match
    const league = list.filter(f => f.id > 0);
    const current = league.find(f => f.id === (this.selected() ?? asked)) ?? league.find(f => f.homeGoals === null) ?? league[league.length - 1];
    if (current) await this.choose(current);
  }

  protected async choose(f: Fixture) {
    if (f.id !== this.selected()) this.exported.set(null);
    this.selected.set(f.id);
    this.home = 0;
    this.away = 0;
    // the world plays its cups and its European nights on its own: there is a result, not a report
    this.match.set(f.id > 0 ? await this.api.match(f.id) : null);
  }

  /** The other club in one of your matches. */
  private opponent(f: Fixture) {
    const yours = this.state.info()?.clubId;
    return f.homeId === yours ? { id: f.awayId, name: f.away } : { id: f.homeId, name: f.home };
  }

  protected playedBy(by: string | null) {
    return by === 'live' ? 'Played here, minute by minute'
      : by === 'fl26-detail' ? 'Played in FL26'
      : by === 'fl26' ? 'Played in FL26 (score only; the detail is the sim\'s)' : 'Simulated';
  }

  /** The two sides' numbers, each with how much of the pair is the home side's. */
  protected statRows(s: MatchStats) {
    const rows = [
      { label: 'Possession', home: s.homePossession + '%', away: (100 - s.homePossession).toFixed(1) + '%' },
      { label: 'Shots', home: s.homeShots, away: s.awayShots },
      { label: 'On target', home: s.homeOnTarget, away: s.awayOnTarget },
      { label: 'Expected goals', home: s.homeXg.toFixed(2), away: s.awayXg.toFixed(2) },
      { label: 'Corners', home: s.homeCorners, away: s.awayCorners },
      { label: 'Fouls', home: s.homeFouls, away: s.awayFouls },
    ];
    return rows.map(r => {
      const h = parseFloat(String(r.home));
      const a = parseFloat(String(r.away));
      return { ...r, share: h + a > 0 ? (h / (h + a)) * 100 : 50 };
    });
  }

  protected ratingClass(r: number | null) {
    return 'mark ' + (r === null ? '' : r >= 8 ? 'great' : r >= 7 ? 'good' : r < 6 ? 'poor' : '');
  }

  /** Exports the match open in the side panel, or the match-day card's own match. */
  protected async export(f?: Fixture) {
    const fixture = f ?? this.match()?.fixture;
    if (!fixture || fixture.homeGoals !== null || !fixture.yours) return;
    await this.notify.guard(async () => {
      if (f && f.id !== this.selected()) await this.choose(f);
      this.exported.set(await this.api.exportMatch(fixture.id));
      this.notify.info('Exported: play Career Home v Career Away in FL26');
      this.link.set(await this.api.gameLink());
    });
  }

  protected async checkResult() {
    await this.notify.guard(async () => {
      const outcomes = await this.api.importResults();
      if (outcomes.length === 0) this.notify.info('No result from FL26 yet');
      for (const o of outcomes) (o.imported ? this.notify.info(o.message) : this.notify.error(new Error(`${o.file}: ${o.message}`)));
      if (outcomes.some(o => o.imported)) await this.state.changed();
    });
  }

  /**
   * Saves the score typed in, for the match open in the side panel or for the match-day card's own
   * match. The card passes its fixture rather than choosing it first: choosing resets the score
   * boxes to 0–0 and loads the match afterwards, so the save that followed it used to send 0–0, or
   * nothing at all while a different match was open.
   */
  protected async enter(f?: Fixture) {
    const fixture = f ?? this.match()?.fixture;
    const today = this.state.info()?.date ?? '';
    if (!fixture || fixture.homeGoals !== null || !today || fixture.date > today) return;
    const [home, away] = [Number(this.home), Number(this.away)];
    if (await this.notify.guard(async () => {
      this.selected.set(fixture.id);
      this.match.set(await this.api.enterResult(fixture.id, home, away));
    })) {
      this.notify.info('Result saved');
      await this.state.changed();
    }
  }

  protected async simulate() {
    const m = this.match();
    if (!m) return;
    if (await this.notify.guard(async () => this.match.set(await this.api.simulate(m.fixture.id)))) await this.state.changed();
  }

  protected override primary() {
    void this.enter();
  }

  protected override readonly hasSecondary = true;

  protected override secondary() {
    void this.export();
  }
}
