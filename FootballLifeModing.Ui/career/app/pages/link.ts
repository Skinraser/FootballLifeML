import { Component, OnDestroy, computed, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { DecimalPipe } from '@angular/common';
import { BadgeProgress, BadgeWhere, GameLinkStatus } from '../core/models';
import { CareerPage } from '../shared/career-page';

/**
 * The link to FL26: setting it up once (the two slot clubs, the Sider module), and what it's
 * doing: the last export and the results that came back.
 */
@Component({
  selector: 'fl-link',
  imports: [DecimalPipe, FormsModule, MatFormFieldModule, MatInputModule],
  template: `
    <div class="link-screen">
      <!-- the two ends of the link, and whether they are talking -->
      <section class="panel wire">
        <div class="end">
          <span class="badge app">APP</span>
          <div><b>Career companion</b><small>{{ state.info()?.club ?? 'no career open' }}</small></div>
        </div>
        <div class="thread" [class.on]="status()?.installed">
          <span class="state">{{ status()?.installed ? 'LINKED' : 'NOT LINKED' }}</span>
        </div>
        <div class="end">
          <span class="badge game">FL26</span>
          <div><b>Football Life 2026</b><small>{{ status()?.config?.gameDir ?? 'point the app at the folder below' }}</small></div>
        </div>
        <div class="thread dashed"></div>
        <div class="end">
          <span class="badge slots">SLOT</span>
          <div><b>Career Home &amp; Away</b>
            <small>@if (status()?.config; as c) { teams {{ c.homeTeam }} and {{ c.awayTeam }} · {{ c.slotSize }} players } @else { not written yet }</small></div>
        </div>
        <button class="primary" (click)="importNow()" [disabled]="!status()?.installed">Check for results</button>
      </section>

      <div class="cols">
        <div class="col">
          <!-- what the app has matched up, as pictures: the one mapping that really exists -->
          <section class="panel maps">
            <span class="k">Pictures matched</span>
            <div class="rings">
              @for (m of coverage(); track m.k) {
                <div class="box ring-box">
                  <span class="ring" role="img" [attr.aria-label]="m.k + ' ' + m.pct + ' per cent'"
                        [style.background]="'conic-gradient(' + m.c + ' 0 ' + m.pct + '%, rgba(255,255,255,.07) ' + m.pct + '%)'">
                    <span class="hole n">{{ m.pct }}%</span>
                  </span>
                  <span class="what"><b>{{ m.k }}</b><small>{{ m.s }}</small></span>
                </div>
              }
            </div>
            @if (run(); as r) {
              @if (r.running || r.leaguesDone) {
                <div class="bar"><i [style.width.%]="r.leagues ? (r.leaguesDone / r.leagues) * 100 : 0"></i></div>
                <p class="muted small">{{ r.leaguesDone | number }} of {{ r.leagues | number }} leagues · {{ r.found | number }} found ·
                  {{ r.missing | number }} without a crest@if (r.doing) { · {{ r.doing }} }</p>
              }
              @if (r.error) { <p class="note warn-note">{{ r.error }}</p> }
              <div class="acts">
                @if (r.running) {
                  <button class="ghost" (click)="stopBadges()">Stop the run</button>
                } @else {
                  <button class="ghost gold" (click)="startBadges(true)">Fill in what's missing</button>
                  <button class="ghost" (click)="startBadges(false)">Look everywhere again</button>
                }
              </div>
            }
          </section>

          <!-- what needs a look: results waiting, and the ones that did not go in -->
          <section class="panel review">
            <div class="head-row"><span class="k">Needs a look</span>
              <span class="muted">{{ (status()?.waiting?.length ?? 0) + failed().length }} to sort out</span></div>
            <div class="list">
              @for (w of status()?.waiting ?? []; track w) {
                <div class="box row">
                  <span class="what"><b>{{ w }}</b><small>waiting in the results folder</small></span>
                  <span class="arrow">→</span>
                  <span class="what"><b class="mono teal">read it in</b><small>the app checks every few seconds</small></span>
                  <button class="ghost" (click)="importNow()">Import now</button>
                </div>
              }
              @for (r of failed(); track r.file) {
                <div class="box row bad">
                  <span class="what"><b>{{ r.file }}</b><small>{{ r.message }}</small></span>
                  <span class="arrow">→</span>
                  <span class="what"><b class="mono">not imported</b><small>{{ r.fixtureId ? 'fixture ' + r.fixtureId : 'no fixture matched' }}</small></span>
                  <button class="ghost" (click)="importNow()">Try again</button>
                </div>
              }
              @if ((status()?.waiting?.length ?? 0) + failed().length === 0) {
                <p class="empty-state">Nothing waiting. Results come back by themselves once a match is played in FL26.</p>
              }
            </div>

            <span class="k gap">Paths</span>
            @if (status()?.config; as c) {
              <div class="paths">
                @for (p of paths(c); track p.k) {
                  <div class="path"><span class="label">{{ p.k }}</span>
                    <span class="mono v" [title]="p.v">{{ p.v }}</span>
                    <span class="tick">✓</span></div>
                }
              </div>
            } @else {
              <p class="empty-state">Nothing is set up yet — the form beside this writes these.</p>
            }
          </section>
        </div>

        <div class="col">
          <!-- how the link is set up -->
          <section class="panel setup">
            <div class="head-row"><span class="k">Set up the link</span>
              <span class="chip" [class.on]="status()?.installed">{{ status()?.installed ? 'Set up' : 'Not set up' }}</span></div>
            <p class="muted">Your matches are played in FL26 by two slot clubs, Career Home and Career Away, which the app adds through
              its own livecpk root — the game's own files are not changed. Before a match it writes the two squads into them, and a Sider
              module sends the result back.</p>
            <mat-form-field subscriptSizing="dynamic"><mat-label>FL26 folder (with SiderAddons)</mat-label>
              <input matInput [(ngModel)]="gameDir" /></mat-form-field>
            <mat-form-field subscriptSizing="dynamic"><mat-label>Unpacked tables (Team.bin, Player.bin, PlayerAssignment.bin)</mat-label>
              <input matInput [(ngModel)]="tablesDir" /></mat-form-field>
            <p class="muted">Or play through the match runner: the app starts each match itself, in the game's two test clubs, and
              changes none of the game's files. It needs only the game folder above and the runner's.</p>
            <mat-form-field subscriptSizing="dynamic"><mat-label>Match runner folder (blank for the usual one)</mat-label>
              <input matInput [(ngModel)]="runnerDir" /></mat-form-field>
            <div class="acts">
              <button class="primary" (click)="install()" [disabled]="busy()">{{ status()?.installed ? 'Set it up again' : 'Set up the link' }}</button>
              <button class="ghost gold" (click)="installRunner()" [disabled]="busy()">Use the match runner</button>
              @if (status()?.installed) { <button class="ghost danger" (click)="forget()">Forget it</button> }
            </div>
            @for (w of warnings(); track $index) { <p class="note warn-note">{{ w }}</p> }
          </section>

          <!-- what it has been doing -->
          <section class="panel log-card">
            <div class="head-row"><span class="k">Link log</span>
              @if (status()?.lastExport; as e) { <span class="muted">last export {{ e.at }}</span> }</div>
            <div class="log-list">
              @for (l of lines(); track l.key) {
                <div class="log-row">
                  <span class="mono t">{{ l.at }}</span>
                  <span class="tag" [class]="'tag ' + l.kind">{{ l.tag }}</span>
                  <span class="msg">{{ l.msg }}</span>
                </div>
              } @empty { <p class="empty-state">Nothing yet. Export a match from Fixtures on the day it is played.</p> }
            </div>
          </section>
        </div>
      </div>
    </div>
  `,
  styles: `
    .link-screen { display: flex; flex-direction: column; gap: 18px; height: 100%; min-height: 0; }
    .k { font: 600 11px var(--body-font); letter-spacing: .16em; text-transform: uppercase; color: var(--muted); }
    .k.gap { margin-top: 16px; display: block; }
    .muted { color: var(--muted); font-size: 12px; }
    .small { font-size: 11.5px; }
    .mono { font-family: ui-monospace, SFMono-Regular, Menlo, monospace; }
    .teal { color: #6FE6D3; }
    .head-row { display: flex; align-items: center; gap: 10px; }
    .head-row .muted { margin-left: auto; }
    .box { padding: 12px 14px; border-radius: 12px; background: rgba(255, 255, 255, .03); border: 1px solid var(--line); }
    .ghost { font: 600 12px var(--body-font); padding: 9px 14px; border-radius: 10px; border: 1px solid var(--line);
      background: rgba(255, 255, 255, .04); color: var(--text); cursor: pointer; }
    .ghost.gold { color: var(--accent); border-color: var(--accent-line); }
    .ghost.danger { color: var(--danger); border-color: var(--danger-soft); }
    .primary { font: 700 13px var(--body-font); padding: 12px 18px; border: 0; border-radius: 12px; cursor: pointer;
      background: linear-gradient(180deg, #FFCD63, #EFA42A); color: #1A1205; }
    .primary:disabled { opacity: .45; cursor: default; }
    .acts { display: flex; gap: 10px; flex-wrap: wrap; margin-top: auto; padding-top: 12px; }

    .wire { flex: none; display: grid; grid-template-columns: auto 1fr auto 1fr auto auto; align-items: center; gap: 22px;
      padding: 20px 24px; }
    .end { display: flex; align-items: center; gap: 14px; min-width: 0; }
    .end b { font: 600 15px var(--body-font); }
    .end small { display: block; font-size: 11.5px; color: var(--faint); margin-top: 3px; max-width: 240px;
      white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .badge { width: 54px; height: 54px; border-radius: 16px; display: grid; place-items: center;
      font: 700 15px var(--heading); flex: none; }
    .badge.app { background: linear-gradient(160deg, #F5B83D, #B97A12); color: #1A1205; }
    .badge.game { background: linear-gradient(160deg, #3DD9C1, #148B7A); color: #04211C; }
    .badge.slots { background: rgba(139, 124, 255, .18); border: 1px solid rgba(139, 124, 255, .4); color: #B3A8FF; }
    .thread { position: relative; height: 4px; border-radius: 2px; background: rgba(255, 255, 255, .12); }
    .thread.on { background: linear-gradient(90deg, #F5B83D, #3DD9C1); }
    .thread.dashed { background: repeating-linear-gradient(90deg, rgba(255, 255, 255, .18) 0 8px, transparent 8px 14px); }
    .thread .state { position: absolute; left: 50%; top: 50%; transform: translate(-50%, -50%); white-space: nowrap;
      font: 700 11px var(--body-font); padding: 4px 10px; border-radius: 8px; background: var(--panel);
      border: 1px solid var(--line-strong); color: var(--muted); }
    .thread.on .state { border-color: rgba(61, 217, 193, .4); color: #6FE6D3; }

    .cols { flex: 1; min-height: 0; display: grid; grid-template-columns: minmax(0, 1fr) 520px; gap: 18px; }
    .col { display: flex; flex-direction: column; gap: 18px; min-height: 0; }
    .maps { flex: none; }
    .rings { display: grid; grid-template-columns: repeat(auto-fit, minmax(190px, 1fr)); gap: 12px; margin-top: 14px; }
    .ring-box { display: flex; align-items: center; gap: 14px; }
    .ring { width: 56px; height: 56px; border-radius: 50%; display: grid; place-items: center; flex: none; }
    .ring .hole { width: 42px; height: 42px; border-radius: 50%; background: #111827; display: grid; place-items: center;
      font: 700 13px var(--heading); }
    .ring-box .what b { display: block; font: 600 14px var(--body-font); }
    .ring-box .what small { display: block; font-size: 12px; color: var(--faint); margin-top: 3px; }
    .bar { height: 6px; border-radius: 3px; background: rgba(255, 255, 255, .06); margin-top: 12px; }
    .bar i { display: block; height: 100%; border-radius: 3px; background: linear-gradient(90deg, #3DD9C1, #8B7CFF); }

    .review { flex: 1; min-height: 0; overflow-y: auto; }
    .list { display: flex; flex-direction: column; gap: 8px; margin-top: 12px; }
    .row { display: grid; grid-template-columns: minmax(0, 1fr) 26px minmax(0, 1fr) auto; gap: 14px; align-items: center; }
    .row.bad { border-color: var(--danger-soft); }
    .row .what b { display: block; font: 600 13px var(--body-font); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .row .what small { display: block; font-size: 11px; color: var(--faint); margin-top: 2px;
      white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .row .arrow { text-align: center; color: var(--accent); }
    .paths { display: flex; flex-direction: column; gap: 8px; margin-top: 10px; }
    .path { display: grid; grid-template-columns: 130px minmax(0, 1fr) 22px; gap: 12px; align-items: center; font-size: 13px; }
    .path .label { color: var(--muted); }
    .path .v { font-size: 12px; padding: 8px 10px; border-radius: 8px; background: rgba(0, 0, 0, .25);
      color: #C9D0DC; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .path .tick { width: 18px; height: 18px; border-radius: 50%; display: grid; place-items: center;
      font: 700 11px var(--body-font); background: rgba(61, 217, 193, .18); color: #6FE6D3; }

    .setup { flex: none; gap: 10px; }
    .chip { font: 600 11px var(--body-font); padding: 4px 10px; border-radius: 6px; margin-left: auto;
      background: rgba(255, 255, 255, .07); color: var(--muted); }
    .chip.on { background: rgba(61, 217, 193, .15); color: #6FE6D3; }
    .warn-note { color: var(--warning); font-size: 12px; margin: 4px 0 0; }

    .log-card { flex: 1; min-height: 0; }
    .log-list { flex: 1; min-height: 0; overflow-y: auto; margin-top: 12px; display: flex; flex-direction: column; gap: 2px; }
    .log-row { display: grid; grid-template-columns: 64px 74px minmax(0, 1fr); gap: 10px; align-items: center;
      padding: 6px 4px; font-size: 12px; border-bottom: 1px solid var(--row-line); }
    .log-row .t { color: var(--faint); font-size: 11px; }
    .tag { font: 700 9px var(--body-font); letter-spacing: .1em; padding: 3px 6px; border-radius: 5px; text-align: center;
      background: rgba(255, 255, 255, .07); color: var(--muted); }
    .tag.ok { background: rgba(61, 217, 193, .15); color: #6FE6D3; }
    .tag.warn { background: rgba(245, 184, 61, .15); color: #F5B83D; }
    .tag.export { background: rgba(90, 169, 255, .15); color: #8CC4FF; }
    .tag.import { background: rgba(139, 124, 255, .15); color: #B3A8FF; }
    .log-row .msg { color: #C9D0DC; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }

    @media (max-width: 1500px) { .cols { grid-template-columns: minmax(0, 1fr) 420px; } }
  `,
})
export class LinkPage extends CareerPage implements OnDestroy {
  protected override readonly hints = 'X Import now';
  protected readonly run = signal<BadgeProgress | null>(null);
  protected readonly where = signal<BadgeWhere | null>(null);
  private watching: ReturnType<typeof setTimeout> | null = null;
  protected readonly status = signal<GameLinkStatus | null>(null);
  protected readonly log = signal<string[]>([]);
  protected readonly warnings = signal<string[]>([]);
  protected readonly busy = signal(false);
  protected gameDir = '';
  protected tablesDir = '';
  protected runnerDir = '';


  /** What the app has pictures for, as the rings read it. */
  protected readonly coverage = computed(() => {
    const r = this.run();
    if (!r) return [];
    const pct = (have: number, of: number) => (of > 0 ? Math.min(100, Math.round((have / of) * 100)) : have > 0 ? 100 : 0);
    return [
      { k: 'Club crests', s: `${r.have.clubs.toLocaleString()}${r.clubs ? ' of ' + r.clubs.toLocaleString() : ''}`, c: '#3DD9C1', pct: pct(r.have.clubs, r.clubs) },
      { k: 'League logos', s: `${r.have.competitions.toLocaleString()}${r.leagues ? ' of ' + r.leagues.toLocaleString() : ''}`, c: '#8CC4FF', pct: pct(r.have.competitions, r.leagues) },
      { k: 'Cup badges', s: `${r.have.cups.toLocaleString()} saved`, c: '#F5B83D', pct: r.have.cups > 0 ? 100 : 0 },
      { k: 'Flags', s: `${r.have.nations.toLocaleString()} saved`, c: '#B3A8FF', pct: r.have.nations > 0 ? 100 : 0 },
    ];
  });

  /** The results that came back but did not go in: the only thing here that needs a decision. */
  protected readonly failed = computed(() => (this.status()?.recent ?? []).filter(r => !r.imported));

  /** Where the link keeps its things, as the list under it reads them. */
  protected paths(c: NonNullable<GameLinkStatus['config']>) {
    return [
      { k: 'Game folder', v: c.gameDir },
      { k: 'Sider', v: c.siderDir },
      c.runnerDir ? { k: 'Match runner', v: c.runnerDir } : { k: 'Slot tables', v: c.tablesDir },
      { k: 'Next match file', v: c.exchangeDir },
      { k: 'Results', v: c.resultsDir },
    ];
  }

  /** Everything the link has done lately, newest first: exports, results, and the crest run. */
  protected readonly lines = computed(() => {
    const out: { key: string; at: string; tag: string; kind: string; msg: string }[] = [];
    const s = this.status();
    const last = s?.lastExport;
    if (last) {
      out.push({
        key: 'export', at: this.clock(last.at), tag: 'EXPORT', kind: 'export',
        msg: `Fixture ${last.fixtureId} · ${last.players} players written`,
      });
    }
    for (const w of s?.waiting ?? []) {
      out.push({ key: 'wait-' + w, at: '', tag: 'WAIT', kind: 'warn', msg: `${w} is waiting in the results folder` });
    }
    for (const r of s?.recent ?? []) {
      out.push({
        key: 'recent-' + r.file, at: '', tag: r.imported ? 'IMPORT' : 'FAILED', kind: r.imported ? 'import' : 'warn',
        msg: `${r.file} · ${r.message}`,
      });
    }
    for (const [i, l] of (this.run()?.log ?? []).slice(0, 12).entries()) {
      out.push({ key: 'badge-' + i, at: '', tag: 'CRESTS', kind: 'ok', msg: l });
    }
    for (const [i, l] of this.log().entries()) {
      out.push({ key: 'setup-' + i, at: '', tag: 'SET-UP', kind: 'ok', msg: l });
    }
    return out;
  });

  /** "2026-11-14T13:20:11" → "13:20": the time a log line is read by. */
  private clock(at: string) {
    const when = Date.parse(at);
    return Number.isNaN(when) ? at : new Date(when).toLocaleTimeString('en-GB', { hour: '2-digit', minute: '2-digit' });
  }

  protected async load() {
    const s = await this.api.gameLink();
    this.status.set(s);
    if (s.config && !this.gameDir) this.gameDir = s.config.gameDir;
    if (s.config?.runnerDir && !this.runnerDir) this.runnerDir = s.config.runnerDir;
    await this.badges();
  }

  override ngOnDestroy() {
    if (this.watching !== null) clearTimeout(this.watching);
    super.ngOnDestroy();
  }

  /** Reads how the crest run is going, and keeps reading while one is on. */
  private async badges() {
    const r = await this.api.badgeRun();
    this.run.set(r);
    this.where.set(await this.api.badgesWhere());
    if (this.watching !== null) clearTimeout(this.watching);
    this.watching = r.running ? setTimeout(() => void this.badges(), 2000) : null;
  }

  /**
   * Filling in gaps asks the lists only, and passes over anything that already has a picture, so
   * it takes minutes; looking everywhere again adds Wikipedia, which is a second a club.
   */
  protected async startBadges(onlyMissing: boolean) {
    await this.notify.guard(async () => this.run.set(await this.api.startBadgeRun(onlyMissing)));
    await this.badges();
  }

  protected async stopBadges() {
    await this.notify.guard(async () => this.run.set(await this.api.stopBadgeRun()));
    await this.badges();
  }

  protected async install() {
    this.busy.set(true);
    await this.notify.guard(async () => {
      const r = await this.api.installGameLink(this.gameDir, this.tablesDir);
      this.log.set(r.log);
      this.warnings.set(r.warnings);
      this.notify.info('The game link is set up');
      await this.load();
    });
    this.busy.set(false);
  }

  protected async installRunner() {
    this.busy.set(true);
    await this.notify.guard(async () => {
      const r = await this.api.installRunnerLink(this.gameDir, this.runnerDir);
      this.log.set(r.log);
      this.warnings.set(r.warnings);
      this.notify.info('Matches will be played through the match runner');
      await this.load();
    });
    this.busy.set(false);
  }

  protected async forget() {
    await this.notify.guard(async () => {
      await this.api.forgetGameLink();
      await this.load();
    });
  }

  protected async importNow() {
    await this.notify.guard(async () => {
      const outcomes = await this.api.importResults();
      if (outcomes.some(o => o.imported)) await this.state.changed();
      else await this.load();
      if (outcomes.length === 0) this.notify.info('No result files waiting');
    });
  }

  protected override primary() {
    void this.importNow();
  }
}
