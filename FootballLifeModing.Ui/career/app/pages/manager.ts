import { Component, computed, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { Router } from '@angular/router';
import { day, ordinal, outcome, score } from '../core/format';
import { Fixture, ManagerView } from '../core/models';
import { CareerPage } from '../shared/career-page';

/** The five steps a reputation climbs, and where each begins. */
const STANDING = [
  { name: 'Local', at: 0 }, { name: 'Regional', at: 20 }, { name: 'National', at: 40 },
  { name: 'Continental', at: 65 }, { name: 'World class', at: 85 },
];

/** You: your record, the seasons behind you, the matches just gone, and ending the career. */
@Component({
  selector: 'fl-manager',
  imports: [MatButtonModule],
  template: `
    @if (m(); as m) {
      <div class="screen no-tabs manager">
        <div class="scroll-all">
          <!-- who you are -->
          <section class="hero">
            <span class="plate">{{ initials(m.name) }}</span>
            <div class="who">
              <span class="eyebrow">Manager{{ nation() ? ' · ' + nation() : '' }} · career started {{ day(m.startedAt) }}</span>
              <h1>{{ m.name }}</h1>
              <p>{{ m.managing ? m.club + ' since ' + day(m.since) : 'Between jobs · last at ' + m.club }}</p>
            </div>
            <div class="standing">
              <div class="steps">
                @for (s of standing; track s.name) {
                  <i [class.on]="m.reputation >= s.at" [style.--step]="stepColour(s.at)"></i>
                }
              </div>
              <div class="names">
                @for (s of standing; track s.name) { <span [class.on]="rank() === s.name">{{ s.name }}</span> }
              </div>
              <b>{{ rank() }}</b>
              <small>Reputation {{ m.reputation }} of 100 · clubs up to {{ m.ceiling }} will look at you{{ m.managing ? ', yours is ' + m.standing : '' }}</small>
            </div>
          </section>

          <div class="tile-strip">
            <div style="--rule: var(--info)"><span>Matches</span><b>{{ m.played }}</b></div>
            <div style="--rule: var(--good)"><span>Won</span><b class="win">{{ m.won }}</b></div>
            <div><span>Drawn</span><b>{{ m.drawn }}</b></div>
            <div style="--rule: var(--loss)"><span>Lost</span><b class="loss">{{ m.lost }}</b></div>
            <div style="--rule: var(--purple)"><span>Win rate</span><b>{{ m.played ? ((m.won * 100) / m.played).toFixed(0) + '%' : '–' }}</b></div>
            <div style="--rule: var(--accent)"><span>Seasons</span><b class="accent">{{ m.seasons.length }}</b></div>
          </div>

          <div class="two">
            <!-- the diary -->
            <article class="paper diary">
              <header>
                <b class="title">Manager's diary</b>
                <span class="sig">{{ surname(m.name) }}</span>
              </header>
              <div class="strip">
                <div><span>Season</span><b>{{ season() }}</b></div>
                <div><span>Played</span><b>{{ m.played }}</b></div>
                <div><span>W–D–L</span><b>{{ m.won }}–{{ m.drawn }}–{{ m.lost }}</b></div>
                <div><span>League pos.</span><b>{{ ordinal(state.info()?.position) }}</b></div>
              </div>
              <h3 class="month">{{ month() }}</h3>
              @for (f of recent(); track f.id) {
                <div class="entry">
                  <span class="date">{{ dayMonth(f.date) }}</span>
                  <i class="mark" [class]="result(f)"></i>
                  <div>
                    <b>{{ f.home }} {{ score(f) }} {{ f.away }}</b>
                    <em>{{ f.competition ?? 'League' }}{{ f.stage ? ' · ' + f.stage : '' }}</em>
                  </div>
                </div>
              } @empty {
                <p class="quiet">Nothing played yet. The matches you take charge of will be written here.</p>
              }
            </article>

            <div class="stack">
              <section class="panel rule-accent">
                <div class="panel-head"><h2 class="title">Career</h2></div>
                <table class="plain">
                  <thead><tr><th>Season</th><th>Club</th><th>Finish</th><th class="num">Pts</th><th class="num">Board</th></tr></thead>
                  <tbody>
                    @for (s of [...m.seasons].reverse(); track s.season + s.club) {
                      <tr><td>{{ s.season }}</td><td>{{ s.club }}</td>
                        <td [class.good]="s.position <= 3">{{ ordinal(s.position) }}</td>
                        <td class="num">{{ s.points }}</td><td class="num">{{ s.confidence }}</td></tr>
                    } @empty { <tr><td colspan="5" class="muted">No finished seasons yet.</td></tr> }
                  </tbody>
                </table>
              </section>

              <section class="panel rule-purple reputation">
                <div class="panel-head">
                  <h2 class="title">What your reputation is made of</h2>
                  <span class="chip">{{ m.reputation }} of 100</span>
                </div>
                <p class="muted lead">A season is worth what a season like it is worth: the size of the club that
                  normally finishes where you finished, plus what you won, plus how far you beat what was asked.
                  Your reputation moves part of the way toward it each year. Managing a country counts too, each
                  campaign written up when it ends — a qualifying group, a finals tournament — at half the weight
                  of a club season.</p>
                @for (r of m.history ?? []; track r.day + r.reason) {
                  <div class="move">
                    <b class="delta" [class.up]="r.delta > 0" [class.down]="r.delta < 0">{{ r.delta > 0 ? '+' : '' }}{{ r.delta }}</b>
                    <div>
                      <b>{{ r.reason }}</b>
                      <em>{{ r.detail }}</em>
                    </div>
                    <span class="after">{{ r.after }}</span>
                  </div>
                } @empty {
                  <p class="muted">Nothing has moved it yet. It will move when your first season is written up.</p>
                }
              </section>

              @if (m.spells?.length) {
                <section class="panel rule-info">
                  <div class="panel-head"><h2 class="title">Spells</h2></div>
                  <table class="plain">
                    <thead><tr><th>Club</th><th>From</th><th>To</th><th class="num">P</th><th class="num">W–D–L</th><th>How it ended</th></tr></thead>
                    <tbody>
                      @for (s of m.spells ?? []; track s.started + s.club) {
                        <tr><td>{{ s.club }}</td><td>{{ dayMonth(s.started) }}</td><td>{{ s.ended ? dayMonth(s.ended) : '–' }}</td>
                          <td class="num">{{ s.record.played }}</td>
                          <td class="num">{{ s.record.won }}–{{ s.record.drawn }}–{{ s.record.lost }}</td>
                          <td class="muted">{{ s.ended ? s.why : 'in the job' }}</td></tr>
                      }
                    </tbody>
                  </table>
                </section>
              }

              <section class="panel rule-loss end">
                <div class="panel-head"><h2 class="title">End career</h2></div>
                <p class="muted">Retire {{ m.name }}. This save is closed for good. The world keeps the transfers you made, and a
                  snapshot of the database is taken first. Other saves are not affected.</p>
                <div class="actions">
                  @if (confirm()) {
                    <button matButton="filled" class="danger-button" (click)="end()">Press again to end it</button>
                    <button matButton="outlined" (click)="confirm.set(false)">Keep playing</button>
                  } @else {
                    <button matButton="outlined" class="danger-button" (click)="confirm.set(true)">End this career…</button>
                  }
                </div>
              </section>
            </div>
          </div>
        </div>
      </div>
    }
  `,
  styles: `
    .manager { min-height: 0; }

    .hero { display: grid; grid-template-columns: auto 1fr minmax(260px, 360px); gap: 22px; align-items: center;
      padding: 18px 22px; border: 1px solid var(--line); border-radius: var(--radius);
      background: linear-gradient(100deg, var(--panel-2), #241a4e 70%); }
    .hero .plate { display: grid; place-items: center; width: 78px; height: 86px; background: var(--accent); color: var(--accent-ink);
      font: italic 700 32px var(--heading); clip-path: polygon(14% 0, 100% 0, 86% 100%, 0 100%); }
    .hero .eyebrow { display: block; font: 600 9.5px 'Barlow', sans-serif; text-transform: uppercase; letter-spacing: .12em; color: var(--muted); }
    .hero h1 { margin: 3px 0 0; font: italic 700 42px/1 var(--heading); text-transform: uppercase; }
    .hero p { margin: 6px 0 0; color: var(--muted); font-size: 13.5px; }

    .standing .steps { display: flex; gap: 3px; }
    .standing .steps i { flex: 1; height: 7px; border-radius: 2px; background: rgba(255, 255, 255, .1); }
    .standing .steps i.on { background: var(--step, var(--accent)); }
    .standing .names { display: flex; gap: 3px; margin-top: 4px; }
    .standing .names span { flex: 1; font: 600 8.5px 'Barlow', sans-serif; text-transform: uppercase; letter-spacing: .06em;
      color: var(--faint); text-align: center; }
    .standing .names span.on { color: var(--accent); }
    .standing b { display: block; margin-top: 8px; font: italic 700 26px var(--heading); text-transform: uppercase; color: var(--accent); text-align: right; }
    .standing small { display: block; margin-top: 2px; font-size: 11px; color: var(--muted); text-align: right; }

    .tile-strip b.win { color: var(--win); }
    .tile-strip b.loss { color: var(--loss); }
    .tile-strip b.accent { color: var(--accent); }

    .two { display: grid; grid-template-columns: minmax(0, 1fr) minmax(0, 1fr); gap: 14px; align-items: start; }

    /* the diary */
    .diary header { display: flex; align-items: baseline; gap: 12px; padding-bottom: 10px; border-bottom: 2px solid var(--paper-ink); }
    .diary .title { font: italic 700 22px var(--heading); text-transform: uppercase; }
    .diary .sig { margin-left: auto; font-family: var(--serif); font-style: italic; font-size: 19px; }
    .diary .strip { display: grid; grid-auto-flow: column; grid-auto-columns: 1fr; gap: 10px; margin: 12px 0 18px;
      padding: 10px 12px; background: #1e2a56; border-radius: 3px; }
    .diary .strip span { display: block; font: 600 8.5px 'Barlow', sans-serif; text-transform: uppercase; letter-spacing: .12em; color: #9fb0e0; }
    .diary .strip b { display: block; margin-top: 2px; font: italic 700 18px var(--heading); color: #f0e5cf; }
    .diary .month { margin: 0 0 8px; font-family: var(--serif); font-style: italic; font-size: 26px; color: var(--paper-red); font-weight: 400; }
    .diary .entry { display: grid; grid-template-columns: 64px 22px 1fr; gap: 12px; align-items: center; padding: 8px 0;
      border-bottom: 1px solid var(--paper-line); }
    .diary .date { display: grid; place-items: center; height: 22px; border: 1px solid var(--paper-red); border-radius: 2px;
      font: 700 9.5px 'Barlow', sans-serif; letter-spacing: .06em; color: var(--paper-red); text-transform: uppercase; }
    .diary .mark { width: 20px; height: 20px; border-radius: 3px; background: #8793bf; }
    .diary .mark.W { background: #2f9e5e; } .diary .mark.L { background: #c0394f; } .diary .mark.D { background: #6d79a8; }
    .diary .entry b { display: block; font-family: var(--serif); font-size: 16px; }
    .diary .entry em { font-family: var(--serif); font-size: 13px; color: var(--paper-muted); }
    .diary .quiet { color: var(--paper-muted); font-style: italic; }

    .reputation .lead { margin: 0 0 12px; font-size: 12.5px; line-height: 1.5; }
    .reputation .move { display: grid; grid-template-columns: 46px minmax(0, 1fr) 42px; gap: 12px; align-items: baseline;
      padding: 9px 0; border-top: 1px solid var(--line); }
    .reputation .delta { font: italic 700 20px var(--heading); color: var(--muted); text-align: right; }
    .reputation .delta.up { color: var(--good); }
    .reputation .delta.down { color: var(--loss); }
    .reputation .move b { display: block; font-size: 13px; }
    .reputation .move em { display: block; margin-top: 2px; font-size: 11.5px; color: var(--muted); font-style: normal; line-height: 1.45; }
    .reputation .after { font: 600 12px 'Barlow', sans-serif; color: var(--faint); text-align: right; }

    .good { color: var(--good); }
    .end .actions { margin-top: 10px; }

    @media (max-width: 1250px) { .two { grid-template-columns: minmax(0, 1fr); } .hero { grid-template-columns: auto 1fr; } }
  `,
})
export class ManagerPage extends CareerPage {
  private readonly router = inject(Router);
  protected override readonly hints = '';
  protected readonly m = signal<ManagerView | null>(null);
  protected readonly played = signal<Fixture[]>([]);
  protected readonly confirm = signal(false);
  protected readonly day = day;
  protected readonly ordinal = ordinal;
  protected readonly score = score;
  protected readonly standing = STANDING;
  protected readonly season = computed(() => this.state.info()?.season ?? '');
  protected readonly nation = computed(() => this.state.info()?.nation ?? '');

  /** Which of the five steps a reputation has reached. */
  protected readonly rank = computed(() => {
    const r = this.m()?.reputation ?? 0;
    return [...STANDING].reverse().find(s => r >= s.at)?.name ?? STANDING[0].name;
  });

  /** The last few matches, newest first: what the diary is a diary of. */
  protected readonly recent = computed(() =>
    this.played().filter(f => f.homeGoals !== null).slice(-7).reverse());

  protected readonly month = computed(() => {
    const d = this.recent()[0]?.date ?? this.state.info()?.date;
    return d ? new Date(d + 'T12:00:00').toLocaleDateString('en-GB', { month: 'long', year: 'numeric' }) : '';
  });

  protected result(f: Fixture): string {
    return outcome(f, this.state.info()?.clubId ?? null);
  }

  protected stepColour(at: number): string {
    return at >= 85 ? 'var(--purple)' : at >= 65 ? 'var(--info)' : at >= 40 ? 'var(--accent)' : at >= 20 ? 'var(--warning)' : 'var(--loss)';
  }

  protected initials(name: string): string {
    const words = name.split(' ').filter(w => w.length > 1);
    return (words.length > 1 ? words[0][0] + words[words.length - 1][0] : name.slice(0, 2)).toUpperCase();
  }

  protected surname(name: string): string {
    return name.split(' ').pop() ?? name;
  }

  protected dayMonth(iso: string): string {
    return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { day: '2-digit', month: 'short' }).toUpperCase();
  }

  protected async load() {
    const club = this.state.info()?.clubId ?? null;
    const [m, fixtures] = await Promise.all([
      this.api.manager(),
      this.api.fixtures({ clubId: club ?? undefined, all: true }).catch(() => [] as Fixture[]),
    ]);
    this.m.set(m);
    // `all` widens the answer to the whole competition, so the diary picks its own club back out
    this.played.set(club === null ? fixtures : fixtures.filter(f => f.homeId === club || f.awayId === club));
  }

  protected async end() {
    await this.notify.guard(async () => {
      const r = await this.api.end();
      this.notify.info(`Career ended. Snapshot: ${r.snapshot}`);
      await this.state.changed();
      this.router.navigateByUrl('/new');
    });
  }
}
