import { Component, OnDestroy, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { DecimalPipe } from '@angular/common';
import { BadgeProgress, BadgeWhere, GameLinkStatus } from '../core/models';
import { CareerPage } from '../shared/career-page';
import { PageHead } from '../shared/page-head';

/**
 * The link to FL26: setting it up once (the two slot clubs, the Sider module), and what it's
 * doing: the last export and the results that came back.
 */
@Component({
  selector: 'fl-link',
  imports: [DecimalPipe, FormsModule, MatButtonModule, MatFormFieldModule, MatInputModule, PageHead],
  template: `
    <div class="link-screen">
      <fl-page-head eyebrow="Career" heading="FL26 link" tone="good"
                    text="The link to the game: the two slot clubs, the Sider module and the last export." />

      <!-- whether the game is there, and the one thing you would want to press -->
      <section class="state" [class.on]="status()?.installed">
        <span class="dot"></span>
        <div>
          <b>{{ status()?.installed ? 'Linked · game found' : 'Not linked' }}</b>
          <code>{{ status()?.config?.gameDir ?? 'Point the app at your FL26 folder below' }}</code>
        </div>
        <span class="spacer"></span>
        @if (status()?.installed) {
          <button matButton="outlined" (click)="importNow()">Re-scan for results</button>
        }
      </section>

      @if (status()?.config; as c) {
        <div class="slots">
          <section class="slot home">
            <span class="which">Slot A · your club</span>
            <b>Career Home</b>
            <dl><dt>Game slot</dt><dd>Team {{ c.homeTeam }}</dd>
              <dt>Players written</dt><dd>up to {{ c.slotSize }}</dd>
              <dt>Controlled by</dt><dd>You</dd></dl>
          </section>
          <section class="slot away">
            <span class="which">Slot B · opponent</span>
            <b>Career Away</b>
            <dl><dt>Game slot</dt><dd>Team {{ c.awayTeam }}</dd>
              <dt>Players written</dt><dd>up to {{ c.slotSize }}</dd>
              <dt>Controlled by</dt><dd>FL26 AI</dd></dl>
          </section>
        </div>
      }

      <div class="grid-2">
      <section class="panel">
        <div class="panel-head"><h2 class="title">Set up the link</h2><span class="spacer"></span>
          <span class="chip" [class.good]="status()?.installed" [class.warn]="!status()?.installed">{{ status()?.installed ? 'Set up' : 'Not set up' }}</span></div>
        <p class="muted">Your matches are played in FL26 by two slot clubs, Career Home and Career Away, which the app adds to the game through
          its own livecpk root (the game's files aren't changed). Before each match it writes your fixture's two squads into them, and a
          Sider module sends the result back.</p>
        <mat-form-field><mat-label>FL26 folder (with SiderAddons)</mat-label><input matInput [(ngModel)]="gameDir" /></mat-form-field>
        <mat-form-field><mat-label>The game's unpacked tables (Team.bin, Player.bin, PlayerAssignment.bin)</mat-label>
          <input matInput [(ngModel)]="tablesDir" /></mat-form-field>
        <div class="actions">
          <button matButton="filled" (click)="install()" [disabled]="busy()">{{ status()?.installed ? 'Set up again' : 'Set up the link' }}</button>
          @if (status()?.installed) { <button matButton class="danger-button" (click)="forget()">Forget it</button> }
        </div>
        @if (log().length) {
          <div class="log">@for (l of log(); track $index) { <div>{{ l }}</div> }</div>
        }
        @for (w of warnings(); track $index) { <p class="note warn-note">{{ w }}</p> }
      </section>

      <div class="stack">
        @if (status()?.config; as c) {
          <section class="panel">
            <div class="panel-head"><h2 class="title">Where things are</h2></div>
            <dl class="kv paths">
              <dt>Sider</dt><dd>{{ c.siderDir }}</dd>
              <dt>Slot tables</dt><dd>{{ c.tablesDir }}</dd>
              <dt>Next match file</dt><dd>{{ c.exchangeDir }}</dd>
              <dt>Results</dt><dd>{{ c.resultsDir }}</dd>
              <dt>Slot clubs</dt><dd>{{ c.homeTeam }} and {{ c.awayTeam }}, {{ c.slotSize }} players each</dd>
              <dt>Set up</dt><dd>{{ c.installedAt }}</dd>
            </dl>
          </section>
        }
        <section class="panel rule-info">
          <div class="panel-head"><h2 class="title">Last export</h2><span class="spacer"></span>
            <button matButton="outlined" (click)="importNow()" [disabled]="!status()?.installed">Import now</button></div>
          @if (status()?.lastExport; as e) {
            <div class="last-export">
              <b>Fixture {{ e.fixtureId }}</b>
              <span class="muted">{{ e.players }} players written · {{ e.at }}</span>
            </div>
          } @else {
            <p class="muted">Nothing exported yet. Export a match from Fixtures on the day it is played.</p>
          }
          @if (status()?.waiting?.length) {
            <p class="note">Waiting in the results folder: {{ status()?.waiting?.join(', ') }}</p>
          }

          <h3 class="section">Export history</h3>
          @for (r of status()?.recent ?? []; track $index) {
            <div class="history">
              <span class="file">{{ r.file }}</span>
              <span class="msg">{{ r.message }}</span>
              <span class="badge" [class.ok]="r.imported" [class.failed]="!r.imported">{{ r.imported ? 'Result in' : 'Failed' }}</span>
            </div>
          } @empty { <p class="muted">No results yet. The app checks the folder every few seconds.</p> }
        </section>
        <section class="panel">
          <div class="panel-head"><h2 class="title">Crests and logos</h2><span class="spacer"></span>
            @if (run(); as r) {
              <span class="chip" [class.good]="!r.running" [class.warn]="r.running">{{ r.running ? 'Downloading' : 'Idle' }}</span>
            }</div>
          @if (run(); as r) {
            <div class="tiles">
              <div class="tile"><span>Club crests</span><b>{{ r.have.clubs | number }}</b>@if (r.clubs) { <small>of {{ r.clubs | number }}</small> }</div>
              <div class="tile"><span>League logos</span><b>{{ r.have.competitions | number }}</b>@if (r.leagues) { <small>of {{ r.leagues | number }}</small> }</div>
              <div class="tile"><span>Cup badges</span><b>{{ r.have.cups | number }}</b></div>
              <div class="tile"><span>Flags</span><b>{{ r.have.nations | number }}</b></div>
            </div>
            @if (r.running || r.leaguesDone) {
              <div class="bar"><i [style.width.%]="r.leagues ? (r.leaguesDone / r.leagues) * 100 : 0"></i></div>
              <p class="muted small">{{ r.leaguesDone | number }} of {{ r.leagues | number }} leagues · {{ r.found | number }} found ·
                {{ r.missing | number }} without a crest@if (r.doing) { · {{ r.doing }} }</p>
            }
            @if (r.error) { <p class="note warn-note">{{ r.error }}</p> }
            <div class="actions">
              @if (r.running) {
                <button matButton="filled" (click)="stopBadges()">Stop</button>
              } @else {
                <button matButton="filled" (click)="startBadges(true)">Fill in what's missing</button>
                <button matButton (click)="startBadges(false)">Look everywhere again</button>
              }
            </div>
            @if (r.log.length) {
              <div class="log">@for (l of r.log.slice(0, 12); track $index) { <div>{{ l }}</div> }</div>
            }
          }
          <p class="note">Club crests, league logos and cup badges come from football-logos.cc, and whatever it hasn't got is looked up as the lead
            picture of the club's Wikipedia article, in the country's own language. They are saved in the project by our own id, ready to
            be put into FL26 later. A run can be stopped and started again; it only fetches what is missing.</p>
          @if (where(); as w) {
            <dl class="kv paths">
              <dt>Pictures</dt><dd>{{ w.dir }}</dd>
              <dt>Names to fix</dt><dd>{{ w.aliases }}</dd>
              <dt>Nothing found for</dt><dd>{{ w.unmatched }}</dd>
            </dl>
            <p class="note">FL26 renames the clubs it has no licence for, so no source knows them. Put the real name in
              <b>aliases.json</b> and run it again; <b>unmatched.json</b> lists the ones still without a picture.</p>
          }
        </section>

        <section class="panel">
          <div class="panel-head"><h2 class="title">Still to come</h2></div>
          <ul class="planned">
            <li><b>Reading the match from the game:</b> the Sider module's capture_result() (the score, and the players' stats, S5)</li>
            <li><b>Abilities in the slot players:</b> an IPlayerRecordWriter that knows Player.bin's ability, position and skill fields</li>
            <li><b>Kits and faces</b> for the two slot clubs, and putting the crests we have into the game</li>
          </ul>
        </section>
      </div>
      </div>
    </div>
  `,
  styles: `
    .last-export { display: flex; align-items: baseline; gap: 12px; padding: 9px 12px; border-radius: 6px; background: var(--panel-2); }
    .last-export b { font: italic 700 17px var(--heading); text-transform: uppercase; }
    .history { display: grid; grid-template-columns: auto 1fr auto; gap: 10px; align-items: center; padding: 7px 0;
      border-bottom: 1px solid var(--line); font-size: 12.5px; }
    .history .file { font-family: ui-monospace, SFMono-Regular, Menlo, monospace; font-size: 11.5px; color: var(--text); }
    .history .msg { color: var(--muted); overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .history .badge { padding: 2px 8px; border-radius: 4px; border: 1px solid var(--line-strong); font: 700 10px 'Barlow', sans-serif;
      text-transform: uppercase; letter-spacing: .08em; color: var(--muted); }
    .history .badge.ok { color: var(--info); border-color: rgba(74, 140, 255, .45); background: var(--info-soft); }
    .history .badge.failed { color: var(--loss); border-color: rgba(240, 80, 110, .45); background: var(--danger-soft); }

    .link-screen { display: flex; flex-direction: column; gap: 14px; height: 100%; min-height: 0; overflow: auto; }
    .link-screen > * { flex: none; }
    .spacer { flex: 1; }

    .state { display: flex; align-items: center; gap: 14px; padding: 14px 18px; border: 1px solid var(--line);
      border-left: 4px solid var(--faint); border-radius: var(--radius); background: var(--panel); }
    .state.on { border-left-color: var(--good); background: linear-gradient(100deg, rgba(53, 208, 127, .1), var(--panel) 45%); }
    .state .dot { width: 32px; height: 32px; border-radius: 50%; background: rgba(255, 255, 255, .07); flex: none; }
    .state.on .dot { background: var(--good-soft); box-shadow: inset 0 0 0 2px var(--good); }
    .state b { display: block; font: italic 700 21px var(--heading); text-transform: uppercase; letter-spacing: .03em; }
    .state code { display: block; margin-top: 2px; font-size: 12px; color: var(--muted); }

    .slots { display: grid; grid-template-columns: 1fr 1fr; gap: 14px; }
    .slot { position: relative; padding: 14px 18px; border: 1px solid var(--line); border-radius: var(--radius);
      background: var(--panel); overflow: hidden; }
    .slot::before { content: ''; position: absolute; inset: 0 auto 0 0; width: 4px; }
    .slot.home::before { background: var(--info); }
    .slot.away::before { background: var(--good); }
    .slot .which { font: 600 9.5px 'Barlow', sans-serif; text-transform: uppercase; letter-spacing: .12em; color: var(--faint); }
    .slot b { display: block; margin: 2px 0 10px; font: italic 700 25px var(--heading); text-transform: uppercase; }
    .slot dl { display: grid; grid-template-columns: auto 1fr; gap: 5px 14px; margin: 0; font-size: 13px; }
    .slot dt { color: var(--muted); }
    .slot dd { margin: 0; text-align: right; font-weight: 600; }

    .spacer { flex: 1; }
    .log { margin-top: 12px; font: 12px ui-monospace, Menlo, monospace; color: var(--muted); }
    .warn-note { color: var(--warning); margin-top: 8px; }
    .paths dd { font: 12px ui-monospace, Menlo, monospace; word-break: break-all; text-align: left; }
    .outcome { padding: 6px 0; border-top: 1px solid var(--line); font-size: 13px; }
    .outcome.bad b { color: var(--danger); }
    .small { font-size: 12px; }
    .bar { height: 6px; border-radius: 3px; background: var(--panel-2); overflow: hidden; margin: 10px 0 6px; }
    .bar i { display: block; height: 100%; background: var(--accent); transition: width .3s; }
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

  protected async load() {
    const s = await this.api.gameLink();
    this.status.set(s);
    if (s.config && !this.gameDir) this.gameDir = s.config.gameDir;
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
