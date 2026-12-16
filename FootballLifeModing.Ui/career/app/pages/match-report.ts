import { Component, HostListener, computed, inject, input, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { Router } from '@angular/router';
import { Crest } from '@ui/shared/crest';
import { day } from '../core/format';
import { ConversationView, MatchEvent, MatchView, PlayerLine } from '../core/models';
import { Conversation } from '../shared/conversation';
import { CareerPage } from '../shared/career-page';
import { listKey, padFocus } from '../shared/pad-list';
import { TeamLink } from '../shared/team-link';

/** What a mark on the event strip looks like, by what happened. */
const MARKS: Record<string, { i: string; bg: string; fg: string; round: boolean }> = {
  goal: { i: 'G', bg: '#F5B83D', fg: '#1A1205', round: true },
  yellow: { i: '', bg: '#FFD34D', fg: '#1A1205', round: false },
  red: { i: '', bg: '#FF6B7A', fg: '#fff', round: false },
  sub: { i: '⇄', bg: 'rgba(255, 255, 255, .18)', fg: '#E8ECF4', round: true },
  injury: { i: '✚', bg: 'rgba(255, 107, 122, .35)', fg: '#fff', round: true },
};

/**
 * A match that has been played, read back: the scoreboard, the events across the ninety minutes,
 * what the two sides did with the ball, and how everybody rated. Everything here is what the
 * engine really produced — the match was played by the same engine the rest of the world's are
 * (CareerGame.MatchDetail).
 */
function ordinal(n: number) {
  const s = ['th', 'st', 'nd', 'rd'], v = n % 100;
  return n + (s[(v - 20) % 10] ?? s[v] ?? s[0]);
}

@Component({
  selector: 'fl-match-report',
  imports: [MatButtonModule, Crest, TeamLink, Conversation],
  template: `
    @if (match(); as m) {
      <div class="report">
        <!-- the scoreboard -->
        <section class="panel board">
          <div class="side home">
            <div class="who">
              <div class="h">{{ m.fixture.home }}</div>
              <div class="muted">{{ scorers(m, true) }}</div>
            </div>
            <fl-crest kind="clubs" [id]="m.fixture.homeId" [flTeam]="m.fixture.homeId" [name]="m.fixture.home" style="--crest-size: 64px" />
          </div>
          <div class="middle">
            <div class="k">{{ where(m) }}</div>
            <div class="n score">
              <span [class.won]="won(m, true)">{{ m.fixture.homeGoals ?? 0 }}</span>
              <i>–</i>
              <span [class.won]="won(m, false)">{{ m.fixture.awayGoals ?? 0 }}</span>
            </div>
            <span class="result" [class]="'result ' + outcome(m)">{{ verdict(m) }}</span>
          </div>
          <div class="side away">
            <fl-crest kind="clubs" [id]="m.fixture.awayId" [flTeam]="m.fixture.awayId" [name]="m.fixture.away" style="--crest-size: 64px" />
            <div class="who">
              <div class="h">{{ m.fixture.away }}</div>
              <div class="muted">{{ scorers(m, false) }}</div>
            </div>
          </div>
          <button class="ghost back" (click)="back()">Back to the fixtures</button>
        </section>

        <!-- what it meant beyond the score: runs, firsts, records (docs/history.md) -->
        @if (m.notes?.length) {
          <section class="panel meant">
            <div class="head-row"><span class="k gold">What it meant</span><span class="muted">Since the career began · gold made the news</span></div>
            <div class="notes">
              @for (n of m.notes; track $index) {
                <span class="note" [class.bad]="!n.good" [class.news]="n.news"><i></i><b>{{ noteKind(n.kind) }}</b>{{ n.text }}</span>
              }
            </div>
          </section>
        }

        <!-- the press, if the match gave them something to ask (docs/news-and-stories.md) -->
        @if (press(); as p) {
          <section class="panel press">
            <div class="head-row"><span class="k">After the match · the press</span>
              <span class="muted">{{ p.choices.length ? 'No comment is always an answer' : '' }}</span></div>
            <fl-conversation [view]="p" (answered)="press.set($event)" />
          </section>
        }

        <!-- the ninety minutes, as they went -->
        <section class="panel strip">
          <div class="head-row"><span class="k">The ninety minutes</span>
            <span class="legend">
              <span><i class="home"></i>{{ m.fixture.home }}</span>
              <span><i class="away"></i>{{ m.fixture.away }}</span>
            </span>
          </div>
          <div class="track">
            <div class="half"></div>
            <div class="line"></div>
            @for (e of marks(); track e.key) {
              <span class="ev" [class.top]="e.top" [class.square]="!e.round" [style.left.%]="e.at"
                    [style.background]="e.bg" [style.color]="e.fg" [title]="e.title">{{ e.i }}</span>
            }
            @if (marks().length === 0) { <span class="quiet">Nothing of note was written down for this one.</span> }
          </div>
          <div class="ticks"><span>0'</span><span>15'</span><span>30'</span><span>HT</span><span>60'</span><span>75'</span><span>90'</span></div>
        </section>

        <div class="row">
          <!-- what the two sides did with the ball -->
          <section class="panel stats">
            <span class="k">Match stats</span>
            @for (s of stats(); track s.k) {
              <div class="stat">
                <div class="line"><b class="n" [class.lead]="s.homeLead">{{ s.home }}</b><span>{{ s.k }}</span>
                  <b class="n" [class.lead]="s.awayLead">{{ s.away }}</b></div>
                <div class="bars">
                  <span class="bar left"><i [style.width.%]="s.homeShare"></i></span>
                  <span class="bar right"><i [style.width.%]="s.awayShare"></i></span>
                </div>
              </div>
            }
            @if (stats().length === 0) { <p class="empty-state">No statistics were kept for this match.</p> }
          </section>

          <!-- how the goals came -->
          <section class="panel goals">
            <div class="head-row"><span class="k">How the goals came</span><span class="muted">{{ m.goals.length }} in all</span></div>
            <div class="goal-list">
              @for (g of m.goals; track g.minute + g.clubId + (g.scorer ?? '')) {
                <div class="goal" [class.away]="g.clubId === m.fixture.awayId">
                  <span class="n min">{{ g.minute }}'</span>
                  <fl-crest kind="clubs" [id]="g.clubId" [flTeam]="g.clubId" [name]="g.clubId === m.fixture.homeId ? m.fixture.home : m.fixture.away"
                            style="--crest-size: 20px" />
                  <span class="who"><b>{{ g.scorer ?? 'Unknown' }}</b>@if (g.assist) { <small>assist {{ g.assist }}</small> }</span>
                  <span class="n running">{{ runningScore(m, g) }}</span>
                </div>
              } @empty { <p class="empty-state">Nobody scored.</p> }
            </div>
            @if (m.stats; as s) {
              <div class="three">
                <div class="box"><span class="k tiny">Expected goals</span><b class="n gold">{{ s.homeXg.toFixed(2) }} · {{ s.awayXg.toFixed(2) }}</b></div>
                <div class="box"><span class="k tiny">Shots on target</span><b class="n teal">{{ s.homeOnTarget }} · {{ s.awayOnTarget }}</b></div>
                <div class="box"><span class="k tiny">Possession</span><b class="n blue">{{ s.homePossession }}%</b></div>
              </div>
            }
          </section>

          <!-- how everybody rated -->
          <section class="panel ratings">
            <div class="head-row"><span class="k">Player ratings</span>
              <div class="segs" role="group" aria-label="Team">
                <button class="seg" [class.on]="side() === 'home'" (click)="side.set('home')">{{ code(m.fixture.home) }}</button>
                <button class="seg" [class.on]="side() === 'away'" (click)="side.set('away')">{{ code(m.fixture.away) }}</button>
              </div>
            </div>
            <div class="rating-list" data-pad-list>
              @for (p of lineup(m); track p.playerId) {
                <button class="pr" [class.best]="(p.rating ?? 0) >= 8" data-pad-row (keydown)="listKey($event)" (click)="open(p)">
                  <span class="pos">{{ p.position }}</span>
                  <span class="nm">{{ p.name }}</span>
                  <span class="note">{{ note(p) }}</span>
                  <span class="n rate" [class]="'n rate ' + band(p.rating)">{{ p.rating?.toFixed(1) ?? '–' }}</span>
                </button>
              } @empty { <p class="empty-state">No team sheet was kept for this match.</p> }
            </div>
          </section>
        </div>
      </div>
    } @else {
      <div class="report empty"><section class="panel"><p class="muted">No match to read.</p></section></div>
    }
  `,
  styles: `
    .report { display: flex; flex-direction: column; gap: 18px; height: 100%; min-height: 0; }
    .report.empty { display: block; }
    .k { font: 600 11px var(--body-font); letter-spacing: .16em; text-transform: uppercase; color: var(--muted); }
    .k.tiny { font-size: 9px; }
    .h { font: 700 32px/1 var(--heading); margin: 0; }
    .gold { color: var(--accent); } .teal { color: #6FE6D3; } .blue { color: #8CC4FF; }
    .head-row { display: flex; align-items: center; gap: 10px; }
    .head-row .muted { font-size: 12px; margin-left: auto; }
    .box { padding: 10px 12px; border-radius: 12px; background: rgba(255, 255, 255, .03); border: 1px solid var(--line); }
    .box b { display: block; font: 700 18px var(--heading); margin-top: 4px; }
    .ghost { font: 600 12px var(--body-font); padding: 8px 12px; border-radius: 10px; border: 1px solid var(--line);
      background: rgba(255, 255, 255, .04); color: var(--text); cursor: pointer; }

    .board { flex: none; display: grid; grid-template-columns: 1fr auto 1fr; align-items: center; gap: 30px;
      padding: 20px 28px; position: relative; }
    .board .side { display: flex; align-items: center; gap: 18px; min-width: 0; }
    .board .side.home { justify-content: flex-end; }
    .board .side.home .who { text-align: right; }
    .board .who { min-width: 0; }
    .board .muted { font-size: 12px; margin-top: 6px; color: var(--muted); }
    .middle { text-align: center; }
    .score { font: 700 64px/1 var(--heading); letter-spacing: .04em; margin: 6px 0 8px; }
    .score i { font-style: normal; color: var(--faint); margin: 0 14px; }
    .score .won { color: var(--accent); }
    .result { font: 700 11px var(--body-font); padding: 4px 10px; border-radius: 6px;
      background: rgba(255, 255, 255, .07); color: var(--muted); }
    .result.W { background: rgba(61, 217, 193, .15); color: #6FE6D3; }
    .result.L { background: rgba(255, 107, 122, .15); color: #FF8C97; }
    .board .back { position: absolute; right: 18px; top: 16px; }

    .press { flex: none; display: flex; flex-direction: column; gap: 10px; padding: 12px 18px; }
    .meant { flex: none; display: flex; flex-direction: column; gap: 10px; padding: 12px 18px; border-color: var(--accent-line); }
    .notes { display: flex; flex-wrap: wrap; gap: 8px; }
    .note { display: flex; align-items: center; gap: 9px; padding: 6px 12px 6px 10px; border-radius: 999px; font-size: 13px;
      background: rgba(255, 255, 255, .04); border: 1px solid var(--line); color: var(--text-2); }
    .note i { width: 8px; height: 8px; border-radius: 50%; flex: none; background: var(--good); }
    .note.bad i { background: var(--loss); }
    .note b { font: 700 10px var(--body-font); letter-spacing: .12em; text-transform: uppercase; color: var(--faint); }
    .note.news { background: var(--accent-soft); border-color: var(--accent-line); }
    .note.news b { color: var(--accent); }

    .strip { flex: none; gap: 10px; }
    .legend { display: flex; gap: 16px; margin-left: auto; font-size: 11px; color: var(--muted); }
    .legend i { display: inline-block; width: 10px; height: 10px; border-radius: 3px; margin-right: 6px; }
    .legend i.home { background: #C48C62; } .legend i.away { background: #E5485F; }
    .track { position: relative; height: 72px; margin-top: 4px; border-radius: 12px;
      background: rgba(255, 255, 255, .03); border: 1px solid var(--line); overflow: hidden; }
    .track .line { position: absolute; left: 0; right: 0; top: 50%; height: 1px; background: rgba(255, 255, 255, .12); }
    .track .half { position: absolute; left: 50%; top: 0; bottom: 0; width: 1px;
      background: repeating-linear-gradient(180deg, rgba(255, 255, 255, .18) 0 3px, transparent 3px 7px); }
    .ev { position: absolute; transform: translateX(-50%); width: 20px; height: 20px; border-radius: 50%;
      display: grid; place-items: center; font: 700 9px var(--body-font); box-shadow: 0 0 0 2px var(--panel);
      top: 42px; }
    .ev.top { top: 10px; }
    .ev.square { border-radius: 3px; }
    .quiet { position: absolute; inset: 0; display: grid; place-items: center; font-size: 12px; color: var(--faint); }
    .ticks { display: flex; justify-content: space-between; font-size: 10px; color: var(--faint); }

    .row { flex: 1; min-height: 0; display: grid; grid-template-columns: 420px minmax(0, 1fr) 460px; gap: 18px; }
    .row > .panel { min-height: 0; }

    .stats { gap: 11px; overflow-y: auto; }
    .stat .line { display: flex; justify-content: space-between; align-items: baseline; font-size: 13px; }
    .stat .line b { font: 700 16px var(--heading); color: var(--muted); }
    .stat .line b.lead { color: var(--text); }
    .stat .line span { font-size: 12px; color: var(--muted); }
    .bars { display: flex; gap: 4px; margin-top: 5px; height: 6px; }
    .bar { flex: 1; background: rgba(255, 255, 255, .04); border-radius: 3px; display: flex; }
    .bar.left { justify-content: flex-end; }
    .bar i { display: block; height: 100%; border-radius: 3px; }
    .bar.left i { background: #E5485F; } .bar.right i { background: #C48C62; }

    .goals { gap: 10px; }
    .goal-list { flex: 1; min-height: 0; overflow-y: auto; display: flex; flex-direction: column; gap: 6px; }
    .goal { display: grid; grid-template-columns: 40px 20px minmax(0, 1fr) auto; gap: 10px; align-items: center;
      padding: 8px 10px; border-radius: 10px; background: rgba(255, 255, 255, .03); }
    .goal.away { background: rgba(229, 72, 95, .08); }
    .goal .min { color: var(--muted); }
    .goal .who b { font: 600 14px var(--body-font); }
    .goal .who small { display: block; font-size: 11px; color: var(--faint); margin-top: 2px; }
    .goal .running { font: 700 16px var(--heading); }
    .three { display: grid; grid-template-columns: repeat(3, 1fr); gap: 10px; margin-top: auto; padding-top: 10px; }

    .ratings { gap: 10px; }
    .segs { display: flex; gap: 4px; padding: 3px; border-radius: 10px; background: rgba(255, 255, 255, .04); margin-left: auto; }
    .seg { font: 600 11px var(--body-font); padding: 6px 12px; border: 0; border-radius: 8px; cursor: pointer;
      background: transparent; color: var(--muted); }
    .seg.on { background: rgba(255, 255, 255, .1); color: var(--text); }
    .rating-list { flex: 1; min-height: 0; overflow-y: auto; display: flex; flex-direction: column; gap: 3px; }
    .pr { width: 100%; font: inherit; color: inherit; text-align: left; border: 1px solid transparent; background: none; cursor: pointer; }
    .pr:focus { outline: none; border-color: var(--accent); }
    .pr { display: grid; grid-template-columns: 40px minmax(0, 1fr) auto 44px; align-items: center; gap: 10px;
      min-height: 30px; padding: 3px 10px; border-radius: 9px; }
    .pr.best { background: var(--accent-soft); }
    .pr .pos { font: 700 11px var(--body-font); color: var(--faint); }
    .pr .nm { font: 700 15px var(--heading); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    /* the canvas's few words, plain: not a chip */
    .pr .note { font-size: 12px; font-style: italic; color: var(--faint); white-space: nowrap; background: none; border: 0; padding: 0; margin: 0; }
    .pr .rate { text-align: right; font: 800 16px var(--heading); color: var(--text); background: none; }
    .pr .rate.great { color: var(--accent); }
    .pr .rate.good { color: var(--text); }
    .pr .rate.poor { color: var(--faint); }

    @media (max-width: 1500px) { .row { grid-template-columns: 340px minmax(0, 1fr) 380px; } }
  `,
})
export class MatchReportPage extends CareerPage {
  private readonly router = inject(Router);
  protected override readonly hints = 'A His page · X Continue · Y Fixtures · LT / RT Side · B Back';
  protected override readonly hasSecondary = true;
  protected readonly listKey = listKey;

  /** The match to read, from ?fixture=. */
  readonly fixture = input<string | undefined>();

  protected readonly match = signal<MatchView | null>(null);
  /** The question the press put to you after this match, if it gave them one. */
  protected readonly press = signal<ConversationView | null>(null);
  protected readonly side = signal<'home' | 'away'>('home');

  protected override async load() {
    const id = Number(this.fixture());
    if (!id) return;
    const view = await this.api.match(id);
    this.match.set(view);
    void this.api.matchPress(id).then(p => this.press.set(p)).catch(() => this.press.set(null));
    // the screen opens on your own side, which is the one you came to read about
    const mine = this.state.info()?.clubId ?? null;
    this.side.set(mine !== null && view.fixture.awayId === mine ? 'away' : 'home');
    padFocus('.rating-list [data-pad-row]');
  }

  /** LT / RT: the other side's ratings. */
  protected override tabStep(): boolean {
    this.side.set(this.side() === 'home' ? 'away' : 'home');
    padFocus('.rating-list [data-pad-row]', { take: true });
    return true;
  }

  /** A on a rating: the man's own page, a player of yours in the squad, anybody else on the transfer screens. */
  protected open(p: PlayerLine) {
    const mine = p.clubId === this.state.info()?.clubId;
    void this.router.navigate(mine ? ['/squad/player', p.playerId] : ['/transfers/player', p.playerId]);
  }

  /** X: on with the career. */
  protected override primary() {
    void this.state.continue();
  }

  @HostListener('document:keydown.escape')
  protected onEscape() {
    this.back();
  }

  /** What a note is, as its tag says it. */
  protected noteKind(kind: string): string {
    return ({ run: 'Run', ended: 'Ended', scoring: 'Scoring', debut: 'Debut', start: 'First start', goal: 'First goal', record: 'Record', sendoff: 'Send-off', jeered: 'Jeered' } as Record<string, string>)[kind] ?? kind;
  }

  /** The line under the clubs' names: who scored, and when. */
  protected scorers(m: MatchView, home: boolean): string {
    const club = home ? m.fixture.homeId : m.fixture.awayId;
    return m.goals.filter(g => g.clubId === club).map(g => `${g.scorer ?? 'Unknown'} ${g.minute}'`).join(' · ');
  }

  protected where(m: MatchView): string {
    const parts = [m.fixture.competition ?? this.state.info()?.competition ?? ''];
    if (m.fixture.stage) parts.push(m.fixture.stage);
    else if (m.fixture.round) parts.push(`MD${m.fixture.round}`);
    parts.push(day(m.fixture.date));
    return parts.filter(x => x).join(' · ');
  }

  protected won(m: MatchView, home: boolean) {
    const h = m.fixture.homeGoals ?? 0, a = m.fixture.awayGoals ?? 0;
    return home ? h > a : a > h;
  }

  /** W, D or L from your side; nothing to judge when neither club is yours. */
  protected outcome(m: MatchView): string {
    const mine = this.state.info()?.clubId ?? null;
    if (mine === null || (m.fixture.homeId !== mine && m.fixture.awayId !== mine)) return '';
    const home = m.fixture.homeId === mine;
    const us = (home ? m.fixture.homeGoals : m.fixture.awayGoals) ?? 0;
    const them = (home ? m.fixture.awayGoals : m.fixture.homeGoals) ?? 0;
    return us > them ? 'W' : us === them ? 'D' : 'L';
  }

  protected verdict(m: MatchView): string {
    const r = this.outcome(m);
    const how = m.fixture.playedBy === 'sim' ? 'simulated' : m.fixture.playedBy === 'fl26' ? 'played in FL26' : 'full time';
    // where it leaves you: said only of a league match just played, as the table is today's
    const info = this.state.info();
    const days = info?.date ? (Date.parse(info.date.slice(0, 10)) - Date.parse(m.fixture.date)) / 86_400_000 : 99;
    const place = r && info?.position && m.fixture.kind === 'league' && days <= 3 ? ` · now ${ordinal(info.position)}` : '';
    return (r === 'W' ? `Win · ${how}` : r === 'L' ? `Defeat · ${how}` : r === 'D' ? `Draw · ${how}` : `Full time · ${how}`) + place;
  }

  /** Every event on the strip, placed by its minute; the home side above the line, the away below. */
  protected readonly marks = computed(() => {
    const m = this.match();
    if (!m) return [];
    // the goals are kept apart from the other events, so they are put back on the strip here
    const all: MatchEvent[] = [
      ...m.goals.map(g => ({ minute: g.minute, kind: 'goal', clubId: g.clubId, player: g.scorer ?? 'Unknown', other: g.assist })),
      ...m.events.filter(e => e.kind !== 'goal'),
    ].sort((a, b) => a.minute - b.minute);
    return all
      .filter(e => MARKS[e.kind])
      .map((e, i) => {
        const look = MARKS[e.kind];
        return {
          key: `${e.minute}-${e.kind}-${e.player}-${i}`,
          at: Math.max(1, Math.min(99, (e.minute / 95) * 100)),
          top: e.clubId === m.fixture.homeId,
          i: look.i, bg: look.bg, fg: look.fg, round: look.round,
          title: `${e.minute}' ${this.kindName(e.kind)} · ${e.player}${e.other ? ` (${e.other})` : ''}`,
        };
      });
  });

  private kindName(kind: string) {
    return kind === 'goal' ? 'Goal' : kind === 'yellow' ? 'Yellow card' : kind === 'red' ? 'Red card'
      : kind === 'sub' ? 'Substitution' : kind === 'injury' ? 'Injury' : kind;
  }

  /** The score after a goal, which is how a goal list is read down the page. */
  protected runningScore(m: MatchView, goal: { minute: number; clubId: number }) {
    let home = 0, away = 0;
    for (const g of m.goals) {
      if (g.clubId === m.fixture.homeId) home++; else away++;
      if (g.minute === goal.minute && g.clubId === goal.clubId) break;
    }
    return `${home}–${away}`;
  }

  /** The two sides' numbers, each bar drawn against the bigger of the two. */
  protected readonly stats = computed(() => {
    const m = this.match();
    const s = m?.stats;
    if (!m || !s) return [];
    const rows: { k: string; home: string; away: string; h: number; a: number }[] = [
      { k: 'Possession', home: `${s.homePossession}%`, away: `${100 - s.homePossession}%`, h: s.homePossession, a: 100 - s.homePossession },
      { k: 'Expected goals', home: s.homeXg.toFixed(2), away: s.awayXg.toFixed(2), h: s.homeXg, a: s.awayXg },
      { k: 'Shots', home: String(s.homeShots), away: String(s.awayShots), h: s.homeShots, a: s.awayShots },
      { k: 'On target', home: String(s.homeOnTarget), away: String(s.awayOnTarget), h: s.homeOnTarget, a: s.awayOnTarget },
      { k: 'Corners', home: String(s.homeCorners), away: String(s.awayCorners), h: s.homeCorners, a: s.awayCorners },
      { k: 'Fouls', home: String(s.homeFouls), away: String(s.awayFouls), h: s.homeFouls, a: s.awayFouls },
    ];
    return rows.map(r => {
      const most = Math.max(r.h, r.a, 0.01);
      return {
        ...r, homeShare: Math.round((r.h / most) * 100), awayShare: Math.round((r.a / most) * 100),
        homeLead: r.h > r.a, awayLead: r.a > r.h,
      };
    });
  });

  /** The side being read, starters first and then whoever came on. */
  protected lineup(m: MatchView): PlayerLine[] {
    const club = this.side() === 'home' ? m.fixture.homeId : m.fixture.awayId;
    return m.players.filter(p => p.clubId === club)
      .sort((a, b) => Number(b.started) - Number(a.started) || a.minuteOn - b.minuteOn);
  }

  /** What a man did, in the few words a ratings list has room for. */
  protected note(p: PlayerLine): string {
    const said: string[] = [];
    if (p.goals) said.push(p.goals > 1 ? `${p.goals} goals` : '1 goal');
    if (p.assists) said.push(p.assists > 1 ? `${p.assists} assists` : '1 assist');
    if (p.red) said.push('sent off');
    else if (p.yellow) said.push('booked');
    if (p.injured) said.push('hurt');
    if (!p.started) said.push(`on ${p.minuteOn}'`);
    else if (p.minuteOff > 0 && p.minuteOff < 90) said.push(`off ${p.minuteOff}'`);
    return said.join(' · ');
  }

  protected band(rating: number | null): string {
    if (rating === null) return '';
    return rating >= 8 ? 'great' : rating >= 7 ? 'good' : rating >= 6.5 ? '' : 'poor';
  }

  /** The three letters a scoreboard uses for a club. */
  protected code(name: string): string {
    const words = name.replace(/[^\p{L}\p{N} ]/gu, ' ').split(' ').filter(w => w.length > 1);
    return (words.length >= 3 ? words.slice(0, 3).map(w => w[0]).join('')
      : words.length === 2 ? words[0].slice(0, 2) + words[1][0]
        : name.slice(0, 3)).toUpperCase();
  }

  protected override secondary() {
    this.back();
  }

  protected back() {
    const id = Number(this.fixture());
    void this.router.navigate(['/fixtures'], { queryParams: id ? { fixture: id } : {} });
  }
}
