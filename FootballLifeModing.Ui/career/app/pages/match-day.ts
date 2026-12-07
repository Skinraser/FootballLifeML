import { Component, OnDestroy, computed, inject, input, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { Crest } from '@ui/shared/crest';
import { day, reason } from '../core/format';
import { ExportReport, GameLinkStatus, MatchView, OppositionReport, Tactics } from '../core/models';
import { CareerPage } from '../shared/career-page';
import { TeamTalk } from '../shared/team-talk';

/** The four things a match day is, in the order they happen. */
const STEPS = [
  { k: 'Prepare', sub: 'squad, shape and a word with them' },
  { k: 'Export', sub: 'write the two sides into FL26' },
  { k: 'Play', sub: 'play it in the game, or here' },
  { k: 'Result', sub: 'the score comes back' },
];

/** The match runner's steps, in words. */
const STAGES: Record<string, string> = {
  launching: 'Starting the game', opening_menu: 'Getting to Kick Off', starting: 'Starting', to_team_selection: 'Opening Kick Off', writing_squads: 'Writing the squads', selecting_teams: 'Selecting the teams',
  kickoff: 'Kicking off', waiting_match: 'Play your match', collecting: 'Reading the stats', done: 'Handing the result over',
  failed: 'The run failed',
};

/**
 * Match day: the one screen for a match of yours that has not been played — the side you are
 * putting out and the side they will, and then the four steps of playing it, whether that is in
 * FL26 through the link (docs/game-link.md) or here in the match engine.
 */
@Component({
  selector: 'fl-match-day',
  imports: [Crest, RouterLink, TeamTalk],
  template: `
    @if (match(); as m) {
      <div class="md-screen">
        <!-- which match, and where you are in getting it played -->
        <section class="panel top">
          <div class="teams">
            <fl-crest kind="clubs" [id]="m.fixture.homeId" [name]="m.fixture.home" style="--crest-size: 44px" />
            <div class="who">
              <div class="h">{{ m.fixture.home }} <span class="v">v</span> {{ m.fixture.away }}</div>
              <div class="muted">{{ where(m) }}</div>
            </div>
            <fl-crest kind="clubs" [id]="m.fixture.awayId" [name]="m.fixture.away" style="--crest-size: 44px" />
          </div>
          <ol class="steps">
            @for (s of steps; track s.k; let i = $index) {
              <li class="step" [class.on]="step() === i" [class.done]="step() > i">
                <button class="mark" (click)="step.set(i)" [attr.aria-current]="step() === i">{{ step() > i ? '✓' : i + 1 }}</button>
                <div class="t"><b>{{ s.k }}</b><small>{{ s.sub }}</small></div>
                @if (i < 3) { <span class="join"></span> }
              </li>
            }
          </ol>
        </section>

        <div class="row">
          <!-- the two sides -->
          <section class="panel sides">
            <div class="head-row">
              <span class="k"><i class="dot ours"></i>{{ m.fixture.home }} · {{ yourSide(m, true) ? tactics()?.formation : theirShape() }}</span>
              <span class="muted">{{ yourSide(m, true) ? 'your side' : 'what they are likely to put out' }}</span>
              <span class="spacer"></span>
              <span class="muted">{{ yourSide(m, false) ? 'your side' : 'what they are likely to put out' }}</span>
              <span class="k">{{ m.fixture.away }} · {{ yourSide(m, false) ? tactics()?.formation : theirShape() }}<i class="dot theirs"></i></span>
            </div>
            <div class="pitch">
              <!-- played across rather than up: the two sides face each other, as a team sheet has them -->
              <svg width="100%" height="100%" viewBox="0 0 140 100" preserveAspectRatio="none" aria-hidden="true">
                <g fill="none" stroke="rgba(255,255,255,.2)" stroke-width=".4">
                  <rect x="3" y="3" width="134" height="94" /><line x1="70" y1="3" x2="70" y2="97" />
                  <circle cx="70" cy="50" r="11" /><rect x="3" y="27" width="20" height="46" /><rect x="117" y="27" width="20" height="46" />
                </g>
              </svg>
              @for (t of tokens(m); track t.key) {
                <div class="tok" [class.theirs]="!t.ours" [style.left.%]="t.x" [style.top.%]="t.y">
                  <span class="n num">{{ t.level }}</span>
                  <span class="nm">{{ t.name }}</span>
                </div>
              }
              @if (tokens(m).length === 0) { <p class="empty-state over">No line-up to draw yet.</p> }
            </div>
            <div class="benches">
              <div class="box"><span class="k tiny">Your bench</span>
                <span class="men">{{ bench().join(' · ') || 'nobody named' }}</span></div>
              <div class="box"><span class="k tiny">Danger men</span>
                <span class="men">{{ danger().join(' · ') || 'your scouts have nothing yet' }}</span></div>
            </div>
          </section>

          <!-- the step you are on -->
          <section class="panel work">
            <div class="k gold">Step {{ step() + 1 }} of 4 · {{ steps[step()].k.toLowerCase() }}</div>

            @switch (step()) {
              @case (0) {
                <h2 class="h big">Before you send them out</h2>
                <div class="checks">
                  @for (c of checks(m); track c.t) {
                    <div class="check" [class.done]="c.done">
                      <span class="tick">{{ c.done ? '✓' : '!' }}</span>
                      <div class="t"><b>{{ c.t }}</b><small>{{ c.s }}</small></div>
                      @if (c.link) { <a class="go" [routerLink]="c.link">{{ c.linkText }} ›</a> }
                    </div>
                  }
                </div>
                <!-- a talk is to your club's dressing room; a country's squad meets only for its window -->
                @if (m.fixture.yours && !nationPlays(m)) { <fl-team-talk [fixtureId]="m.fixture.id" /> }
                <div class="acts">
                  <button class="primary" (click)="step.set(1)">Continue to the export</button>
                  <span class="muted small">The XI can still be changed until you export.</span>
                </div>
              }

              @case (1) {
                <h2 class="h big">Write the match into FL26</h2>
                @if (link()?.installed) {
                  <div class="two">
                    <div class="box"><span class="k tiny">Slot A · home</span><b>{{ m.fixture.home }}</b>
                      <small class="mono">team {{ link()?.config?.homeTeam }}</small></div>
                    <div class="box"><span class="k tiny">Slot B · away</span><b>{{ m.fixture.away }}</b>
                      <small class="mono">team {{ link()?.config?.awayTeam }}</small></div>
                  </div>
                  @if (runner()) {
                    <p class="muted">Both squads go to the match runner, which writes them into the game's two test clubs when the
                      match starts. <b>Play match</b> on the next step exports them too.</p>
                  } @else {
                    <p class="muted">Both squads are written into the two slot clubs the app keeps in the game. The game's own files
                      are not touched — it is all in the app's livecpk root.</p>
                  }
                  <div class="acts">
                    <button class="primary" (click)="exportMatch(m)" [disabled]="busy()">Export to FL26</button>
                    <button class="ghost" (click)="step.set(2)">Already exported</button>
                  </div>
                  @if (exported(); as e) {
                    <div class="box done-box">
                      <b>{{ e.home.club }} ({{ e.home.players }} players) and {{ e.away.club }} ({{ e.away.players }})</b>
                      <small class="mono">{{ e.nextMatchFile }}</small>
                      @for (w of e.warnings; track $index) { <small class="warn">{{ w }}</small> }
                    </div>
                  } @else if (link()?.lastExport?.fixtureId === m.fixture.id) {
                    <div class="box done-box"><b>Exported already</b><small>{{ link()?.lastExport?.at }}</small></div>
                  }
                } @else {
                  <p class="muted">The game link isn't set up yet, so nothing can be written into FL26. You can still play the match
                    here, or enter the score yourself.</p>
                  <div class="acts">
                    <button class="primary" routerLink="/link">Set up the link</button>
                    <button class="ghost" (click)="step.set(2)">Skip it</button>
                  </div>
                }
              }

              @case (2) {
                <h2 class="h big">Play it</h2>
                <div class="ways">
                  @if (runner()) {
                    <div class="box way">
                      <span class="k tiny">In FL26</span>
                      <b>Play match</b>
                      <small>Starts the game if it is closed and sets the match up. Say Yes to the administrator prompt, then leave
                        the keyboard and pad alone until kick-off, and again after full time.</small>
                      <button class="primary" (click)="play(m)" [disabled]="busy() || !today() || link()?.play?.running">
                        {{ link()?.play?.running ? 'Match in progress' : today() ? 'Play match' : 'Only on match day' }}</button>
                    </div>
                  } @else {
                    <div class="box way">
                      <span class="k tiny">In FL26</span>
                      <b>Career Home v Career Away</b>
                      <small>Start the game and play the two slot clubs in Kick Off. The result comes back by itself when the
                        Sider module writes it.</small>
                      <button class="ghost" (click)="checkResult()" [disabled]="busy() || !link()?.installed">Check for the result</button>
                    </div>
                  }
                  <div class="box way">
                    <span class="k tiny">Here</span>
                    <b>The match engine</b>
                    <small>Played minute by minute: substitutions, instructions, and the chances as they come.</small>
                    <button class="primary" [routerLink]="['/match']" [queryParams]="{ fixture: m.fixture.id }"
                            [disabled]="!today()">{{ today() ? 'Watch it here' : 'Only on match day' }}</button>
                  </div>
                </div>
                @if (playing(m); as p) {
                  <div class="box" [class.done-box]="p.exitCode === 0">
                    <b>{{ p.running ? stageName(p.stage) : p.exitCode === 0 ? 'The result was delivered' : 'The match run did not finish' }}</b>
                    @if (p.message) { <small>{{ p.message }}</small> }
                    @for (line of p.output; track $index) { <small class="mono">{{ line }}</small> }
                    @if (!p.running) { <button class="ghost" (click)="checkResult()" [disabled]="busy()">Check for the result</button> }
                  </div>
                }
                <div class="acts"><button class="ghost" (click)="step.set(3)">Enter the score instead</button></div>
                @if (waiting().length) {
                  <div class="box done-box"><b>Waiting in the results folder</b><small>{{ waiting().join(', ') }}</small></div>
                }
              }

              @case (3) {
                <h2 class="h big">The result</h2>
                @if (m.fixture.homeGoals !== null) {
                  <div class="box score-box">
                    <b class="n big-score">{{ m.fixture.homeGoals }} – {{ m.fixture.awayGoals }}</b>
                    <small>{{ playedHow(m) }}</small>
                  </div>
                  <div class="acts">
                    <button class="primary" [routerLink]="['/match/report']" [queryParams]="{ fixture: m.fixture.id }">Read the report</button>
                    <button class="ghost" routerLink="/fixtures">Back to the fixtures</button>
                  </div>
                } @else {
                  <p class="muted">Enter what the game finished, or let the engine play it out.</p>
                  <!-- a score is counted up, not typed: two goals either way is most of them -->
                  <div class="score-entry">
                    <div class="side left">
                      <span class="h club">{{ m.fixture.home }}</span>
                      <span class="pm">
                        <button class="sub" [attr.aria-label]="'Add a ' + m.fixture.home + ' goal'" (click)="goal(true, 1)">+</button>
                        <button class="sub" [attr.aria-label]="'Remove a ' + m.fixture.home + ' goal'" (click)="goal(true, -1)">−</button>
                      </span>
                    </div>
                    <span class="n big-score">{{ home() }}<span class="colon">:</span>{{ away() }}</span>
                    <div class="side">
                      <span class="pm">
                        <button class="sub" [attr.aria-label]="'Add a ' + m.fixture.away + ' goal'" (click)="goal(false, 1)">+</button>
                        <button class="sub" [attr.aria-label]="'Remove a ' + m.fixture.away + ' goal'" (click)="goal(false, -1)">−</button>
                      </span>
                      <span class="h club">{{ m.fixture.away }}</span>
                    </div>
                  </div>
                  <div class="acts">
                    <button class="primary" (click)="enter(m)" [disabled]="busy() || !today()">Save the score</button>
                    <button class="ghost" (click)="simulate(m)" [disabled]="busy() || !today()">Simulate it instead</button>
                  </div>
                  @if (!today()) { <p class="muted small">The score can be entered on match day: Continue until then.</p> }
                  <p class="muted small">With the score alone, the engine fills in who played, scored and was booked to fit it.</p>
                }
              }
            }
          </section>
        </div>
      </div>
    } @else {
      <div class="md-screen empty"><section class="panel"><p class="muted">No match to get ready for.</p></section></div>
    }
  `,
  styles: `
    .md-screen { display: flex; flex-direction: column; gap: 18px; height: 100%; min-height: 0; }
    .md-screen.empty { display: block; }
    .k { font: 600 11px var(--body-font); letter-spacing: .16em; text-transform: uppercase; color: var(--muted); }
    .k.tiny { font-size: 9px; } .k.gold { color: var(--accent); }
    .h { font: 700 22px/1 var(--heading); margin: 0; }
    .h.big { font-size: 28px; }
    .muted { color: var(--muted); font-size: 12px; }
    .small { font-size: 11.5px; }
    .mono { font-family: ui-monospace, SFMono-Regular, Menlo, monospace; font-size: 11px; }
    .spacer { flex: 1; }
    .head-row { display: flex; align-items: center; gap: 10px; }
    .box { padding: 12px 14px; border-radius: 12px; background: rgba(255, 255, 255, .03); border: 1px solid var(--line); }
    .box b { display: block; font: 600 15px var(--body-font); }
    .box small { display: block; font-size: 11.5px; color: var(--faint); margin-top: 4px; }
    .ghost { font: 600 13px var(--body-font); padding: 11px 16px; border-radius: 12px; border: 1px solid var(--line);
      background: rgba(255, 255, 255, .04); color: var(--text); cursor: pointer; }
    .ghost:disabled { opacity: .4; cursor: default; }
    .primary { font: 700 13px var(--body-font); padding: 12px 18px; border: 0; border-radius: 12px; cursor: pointer;
      background: linear-gradient(180deg, #FFCD63, #EFA42A); color: #1A1205; }
    .primary:disabled { opacity: .45; cursor: default; }
    .acts { display: flex; align-items: center; gap: 12px; flex-wrap: wrap; margin-top: auto; padding-top: 12px; }

    .top { flex: none; display: flex; align-items: center; gap: 28px; flex-direction: row; }
    .teams { display: flex; align-items: center; gap: 16px; flex: none; min-width: 440px; }
    .teams .who { text-align: left; }
    .top .steps { flex: 1; min-width: 0; }
    .teams .v { color: var(--faint); margin: 0 6px; }
    .teams .muted { margin-top: 5px; }
    .steps { display: flex; list-style: none; margin: 0; padding: 0; gap: 0; }
    .step { flex: 1; display: flex; align-items: center; gap: 12px; position: relative; padding: 4px 0; }
    .step .mark { width: 32px; height: 32px; border-radius: 10px; border: 1px solid var(--line); cursor: pointer;
      background: rgba(255, 255, 255, .04); color: var(--muted); font: 700 14px var(--heading); flex: none; }
    .step.on .mark { background: var(--accent); color: #1A1205; border-color: transparent; }
    .step.done .mark { background: rgba(61, 217, 193, .18); color: #6FE6D3; border-color: transparent; }
    .step .t b { font: 600 13px var(--body-font); color: var(--muted); }
    .step.on .t b, .step.done .t b { color: var(--text); }
    .step .t small { display: block; font-size: 11px; color: var(--faint); }
    .step .join { flex: 1; height: 1px; background: var(--line); margin: 0 8px; }

    .row { flex: 1; min-height: 0; display: grid; grid-template-columns: minmax(0, 1fr) 520px; gap: 18px; }
    .row > .panel { min-height: 0; }
    .sides .dot { display: inline-block; width: 9px; height: 9px; border-radius: 3px; margin: 0 6px; }
    .dot.ours { background: #F5B83D; } .dot.theirs { background: #8CC4FF; }
    .pitch { position: relative; flex: 1; min-height: 0; margin: 12px 0; border-radius: 14px; overflow: hidden;
      background: repeating-linear-gradient(180deg, #11301F 0 64px, #133621 64px 128px); }
    .pitch svg { position: absolute; inset: 0; }
    .tok { position: absolute; transform: translate(-50%, -50%); display: flex; flex-direction: column; align-items: center; gap: 3px; }
    .tok .num { width: 34px; height: 34px; border-radius: 50%; display: grid; place-items: center; font-size: 13px;
      background: linear-gradient(180deg, #EFA42A, #B97A12); color: #1A1205; box-shadow: 0 6px 12px rgba(0, 0, 0, .4); }
    .tok.theirs .num { background: linear-gradient(180deg, #5AA9FF, #1E5FA8); color: #04121F; }
    .tok .nm { font: 600 11px var(--body-font); padding: 1px 6px; border-radius: 5px; background: rgba(7, 10, 18, .75);
      white-space: nowrap; max-width: 110px; overflow: hidden; text-overflow: ellipsis; }
    .empty-state.over { position: absolute; inset: 0; display: grid; place-items: center; }
    .benches { display: grid; grid-template-columns: 1fr 1fr; gap: 10px; }
    .benches .men { display: block; font-size: 12px; color: var(--muted); margin-top: 5px; line-height: 1.5; }

    .work { gap: 12px; overflow-y: auto; }
    .checks { display: flex; flex-direction: column; gap: 8px; }
    .check { display: flex; align-items: center; gap: 12px; padding: 12px 14px; border-radius: 12px;
      background: rgba(255, 255, 255, .03); border: 1px solid var(--line); }
    .check .tick { width: 24px; height: 24px; border-radius: 8px; display: grid; place-items: center; flex: none;
      font: 700 12px var(--body-font); background: var(--danger-soft); color: var(--danger); }
    .check.done .tick { background: rgba(61, 217, 193, .18); color: #6FE6D3; }
    .check .t { flex: 1; min-width: 0; }
    .check .t b { display: block; font: 600 14px var(--body-font); }
    .check .t small { display: block; font-size: 11.5px; color: var(--faint); margin-top: 2px; }
    .check .go { font: 600 12px var(--body-font); color: var(--accent); text-decoration: none; white-space: nowrap; }
    .two { display: grid; grid-template-columns: 1fr 1fr; gap: 10px; }
    .ways { display: grid; grid-template-columns: 1fr 1fr; gap: 12px; }
    .way { display: flex; flex-direction: column; gap: 8px; }
    .way button { margin-top: auto; }
    .done-box { border-color: rgba(61, 217, 193, .3); }
    .done-box .warn { color: var(--warning); }
    .score-entry { display: grid; grid-template-columns: 1fr auto 1fr; align-items: center; gap: 16px; padding: 18px;
      border-radius: 14px; border: 1px solid var(--line); background: rgba(7, 10, 18, .6); }
    .score-entry .side { display: flex; align-items: center; justify-content: flex-start; gap: 12px; }
    .score-entry .side.left { justify-content: flex-end; }
    .score-entry .club { font: 700 20px var(--heading); }
    .score-entry .pm { display: flex; flex-direction: column; gap: 4px; }
    .score-entry .sub { width: 32px; height: 28px; border-radius: 8px; cursor: pointer; font: 600 15px var(--body-font);
      border: 1px solid var(--line); background: rgba(255, 255, 255, .05); color: var(--text); }
    .score-entry .colon { color: var(--faint); padding: 0 10px; }
    .score-box { text-align: center; }
    .big-score { font: 700 48px var(--heading); letter-spacing: .04em; }
    .score-entry .big-score { font-size: 60px; line-height: 1; }

    @media (max-width: 1500px) { .row { grid-template-columns: minmax(0, 1fr) 420px; } }
  `,
})
export class MatchDayPage extends CareerPage implements OnDestroy {
  private readonly router = inject(Router);
  private watching: ReturnType<typeof setTimeout> | null = null;
  private closed = false;
  protected override readonly hints = 'X Export · B Fixtures';
  protected readonly steps = STEPS;

  /** The match being got ready, from ?fixture=. */
  readonly fixture = input<string | undefined>();

  protected readonly match = signal<MatchView | null>(null);
  protected readonly tactics = signal<Tactics | null>(null);
  protected readonly link = signal<GameLinkStatus | null>(null);
  protected readonly report = signal<OppositionReport | null>(null);
  protected readonly exported = signal<ExportReport | null>(null);
  protected readonly step = signal(0);
  protected readonly busy = signal(false);
  protected readonly home = signal(0);
  protected readonly away = signal(0);

  protected override async load() {
    const id = Number(this.fixture());
    if (!id) return;
    const [match, link] = await Promise.all([this.api.match(id), this.api.gameLink()]);
    // a match of the country you manage is played with the country's side, not your club's
    const tactics = await this.api.tactics(this.nationPlays(match) ? 'nation' : 'club');
    this.match.set(match);
    this.tactics.set(tactics);
    this.link.set(link);
    void this.api.opposition(id).then(r => this.report.set(r)).catch(() => undefined);
    // the step opens where the match actually is
    if (match.fixture.homeGoals !== null) this.step.set(3);
    else if (link.lastExport?.fixtureId === id) this.step.set(2);
    if (link.play.running) this.watch();
  }

  override ngOnDestroy() {
    if (this.watching !== null) clearTimeout(this.watching);
    this.watching = null;
    this.closed = true;
    super.ngOnDestroy();
  }

  /** Reads how the match is going while the runner plays it, and takes the result in when it ends. */
  private watch() {
    if (this.watching !== null) clearTimeout(this.watching);
    this.watching = setTimeout(() => void this.notify.guard(async () => {
      const link = await this.api.gameLink();
      if (this.closed) return;
      this.link.set(link);
      if (link.play.running) return this.watch();
      if (link.play.exitCode !== 0) return;
      // the app may have read the file in by itself already: either way the match is looked at again
      await this.api.importResults();
      await this.state.changed();
      await this.load();
    }), 2000);
  }

  protected async play(m: MatchView) {
    this.busy.set(true);
    await this.notify.guard(async () => {
      this.exported.set(await this.api.playMatch(m.fixture.id));
      this.link.set(await this.api.gameLink());
      this.watch();
    });
    this.busy.set(false);
  }

  protected where(m: MatchView): string {
    const parts = [m.fixture.competition ?? this.state.info()?.competition ?? ''];
    if (m.fixture.stage) parts.push(m.fixture.stage);
    else if (m.fixture.round) parts.push(`matchday ${m.fixture.round}`);
    parts.push(day(m.fixture.date));
    if (m.homeStrength !== null) parts.push(`XI ${m.homeStrength} v ${m.awayStrength}`);
    return parts.filter(x => x).join(' · ');
  }

  /** Whether the match is the country's you manage rather than your club's. */
  protected nationPlays(m: MatchView) {
    const info = this.state.info();
    const nation = info?.nationTeamId ?? null;
    return nation !== null && (m.fixture.homeId === nation || m.fixture.awayId === nation)
      && m.fixture.homeId !== info?.clubId && m.fixture.awayId !== info?.clubId;
  }

  /** Whether the team on that side of the scoreboard is yours: your club, or the country you manage. */
  protected yourSide(m: MatchView, home: boolean) {
    const info = this.state.info();
    const mine = this.nationPlays(m) ? info?.nationTeamId ?? null : info?.clubId ?? null;
    return mine !== null && (home ? m.fixture.homeId : m.fixture.awayId) === mine;
  }

  protected theirShape() {
    return this.report()?.shape ?? 'shape unknown';
  }

  protected readonly today = computed(() => {
    const m = this.match();
    return !!m && m.fixture.date === (this.state.info()?.date ?? '');
  });

  protected readonly waiting = computed(() => this.link()?.waiting ?? []);

  /** Whether your matches are played through the match runner. */
  protected readonly runner = computed(() => !!this.link()?.config?.runnerDir);

  /** The runner's progress on this match, if it has been asked to play it. */
  protected playing(m: MatchView) {
    const p = this.link()?.play;
    return p && p.fixtureId === m.fixture.id ? p : null;
  }

  protected stageName(stage: string | null) {
    return STAGES[stage ?? ''] ?? 'Starting the match runner';
  }

  /** Your bench, as the tactics screen has it named. */
  protected readonly bench = computed(() =>
    (this.tactics()?.bench ?? []).slice(0, 9).map(p => `${p.position} ${p.name}`));

  /** The men your scouts say to watch, from the opposition report. */
  protected readonly danger = computed(() =>
    (this.report()?.danger ?? []).slice(0, 6).map(p => `${p.name} (${p.position})`));

  /**
   * Both sides on the one pitch: yours from the tactics screen's slots, theirs from the side your
   * scouts think they will put out. Theirs is drawn in the other half, mirrored, as a team sheet
   * would show it.
   */
  protected tokens(m: MatchView) {
    const ours = this.yourSide(m, true);
    const mine = (this.tactics()?.slots ?? []).filter(s => s.player).map((s, i) => ({
      key: `me-${i}`, ours: true,
      name: this.surname(s.player!.name), level: String(s.player!.level),
      ...this.place(s.x, s.y, ours),
    }));
    const theirs = (this.report()?.likelyXi ?? []).slice(0, 11).map((p, i) => {
      const spot = THEIRS[i] ?? { x: 50, y: 50 };
      // a man your scouts have not watched reads as a range: the token shows its middle, and
      // the range itself is on the token's title
      return {
        key: `them-${i}`, ours: false, name: this.surname(p.name), level: this.middle(p.level),
        ...this.place(spot.x, spot.y, !ours),
      };
    });
    return [...mine, ...theirs];
  }

  /**
   * A man's place on the pitch, from the way a formation is written — x across his own goal line,
   * y the distance up the pitch from it — to the way this one is drawn, with the two sides facing
   * each other across the halfway line. Each side keeps to its own half, so y never passes 50.
   */
  private place(x: number, y: number, leftHalf: boolean) {
    return leftHalf
      ? { x: 3 + y * 0.45, y: x }
      : { x: 97 - y * 0.45, y: 100 - x };
  }

  /** "61–75" → 68: a level a 34px token can hold. */
  private middle(level: string) {
    const parts = (level.match(/\d+/g) ?? []).map(Number);
    if (parts.length === 0) return '–';
    return String(Math.round(parts.reduce((a, b) => a + b, 0) / parts.length));
  }

  private surname(name: string) {
    const words = name.split(' ');
    return words[words.length - 1];
  }

  /** What is worth checking before they go out, and whether it is done. */
  protected checks(m: MatchView) {
    const t = this.tactics();
    const named = (t?.slots ?? []).filter(s => s.player).length;
    const hurt = [...(t?.bench ?? []), ...(t?.slots ?? []).map(sl => sl.player).filter(p => p !== null)]
      .filter(p => p!.unavailable);
    return [
      {
        t: `${named} of 11 named`, done: named === 11,
        s: named === 11 ? `${t?.formation} · XI strength ${t?.strength}` : 'the team sheet is short',
        link: '/tactics', linkText: 'Team sheet',
      },
      {
        t: 'Instructions set', done: true,
        s: `${t?.shape?.map(x => x.label + ' ' + x.value).join(' · ') ?? 'as they stand'}`,
        link: '/tactics', linkText: 'Tactics',
      },
      {
        t: hurt.length === 0 ? 'Nobody hurt or banned' : `${hurt.length} cannot play`, done: hurt.length === 0,
        s: hurt.length === 0 ? 'everyone you named can play'
          : hurt.slice(0, 3).map(p => `${p!.name} — ${reason(p!.unavailable)}`).join(' · '),
        link: '/squad', linkText: 'Squad',
      },
      {
        t: this.report() ? 'Scout report in' : 'No scout report', done: !!this.report(),
        s: this.report()?.says ?? 'nobody has watched them',
        link: '/scouting', linkText: 'Scouting',
      },
    ];
  }

  protected async exportMatch(m: MatchView) {
    this.busy.set(true);
    await this.notify.guard(async () => {
      this.exported.set(await this.api.exportMatch(m.fixture.id));
      this.notify.info('Written into FL26');
      this.link.set(await this.api.gameLink());
      this.step.set(2);
    });
    this.busy.set(false);
  }

  protected async checkResult() {
    this.busy.set(true);
    await this.notify.guard(async () => {
      const outcomes = await this.api.importResults();
      const landed = outcomes.filter(o => o.imported);
      this.notify.info(landed.length ? `${landed.length} result(s) read in` : 'Nothing has come back yet');
      if (landed.length) {
        await this.state.changed();
        await this.load();
        this.step.set(3);
      }
    });
    this.busy.set(false);
  }

  /**
   * How the match came to be played. A score typed in is an FL26 score with nothing behind it,
   * which is not the same as one the link read back with its scorers, and saying "came back from
   * FL26" of a score you typed yourself would be telling you something that did not happen.
   */
  protected playedHow(m: MatchView) {
    return m.fixture.playedBy === 'fl26-detail' ? 'came back from FL26'
      : m.fixture.playedBy === 'fl26' ? 'as played in FL26, filled in to fit'
      : 'played here';
  }

  /** A goal on or off the scoreboard, which is how a score is entered here. */
  protected goal(home: boolean, by: number) {
    const which = home ? this.home : this.away;
    which.set(Math.max(0, Math.min(30, which() + by)));
  }

  protected async enter(m: MatchView) {
    this.busy.set(true);
    await this.notify.guard(async () => {
      this.match.set(await this.api.enterResult(m.fixture.id, this.home(), this.away()));
      await this.state.changed();
      this.step.set(3);
    });
    this.busy.set(false);
  }

  protected async simulate(m: MatchView) {
    this.busy.set(true);
    await this.notify.guard(async () => {
      this.match.set(await this.api.simulate(m.fixture.id));
      await this.state.changed();
      this.step.set(3);
    });
    this.busy.set(false);
  }

  protected override primary() {
    const m = this.match();
    if (m && this.step() === 1) void this.exportMatch(m);
  }

  protected override secondary() {
    void this.router.navigateByUrl('/fixtures');
  }
}

/**
 * Where the other side's eleven stand, when all your scouts give you is a list of names: a 4-3-3
 * written the way a formation is, x across their own goal line and y up the pitch from it.
 */
const THEIRS: { x: number; y: number }[] = [
  { x: 50, y: 4 },
  { x: 16, y: 28 }, { x: 38, y: 22 }, { x: 62, y: 22 }, { x: 84, y: 28 },
  { x: 28, y: 56 }, { x: 50, y: 50 }, { x: 72, y: 56 },
  { x: 20, y: 84 }, { x: 50, y: 92 }, { x: 80, y: 84 },
];
