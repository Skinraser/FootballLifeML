import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { Router } from '@angular/router';
import { Notify } from '@ui/core/notify';
import { CareerApi } from '../core/career-api';
import { CareerState } from '../core/career-state';
import { money } from '../core/format';
import { BadgeReport, ClubChoice, LeagueChoice, NationChoice } from '../core/models';
import { Crest } from '@ui/shared/crest';

/**
 * A new career, chosen the way the game does it: the country first, then one of its leagues,
 * then a club. Flags and crests come from data/badges; the ones a country or league needs are
 * downloaded in the background the first time you look at it.
 */
@Component({
  selector: 'fl-new-career',
  imports: [FormsModule, MatButtonModule, MatFormFieldModule, MatInputModule, Crest],
  template: `
    <div class="nc-screen">
      <header class="top">
        <span class="logo">FL</span>
        <span class="h">New career</span>
        <span class="spacer"></span>
        <ol class="steps">
          <li class="step" [class.done]="!!nation()" [class.on]="!nation()">
            <span class="n i">{{ nation() ? '✓' : 1 }}</span><span class="t">Country<small>{{ nation()?.name ?? 'choose one' }}</small></span>
          </li>
          <li class="step" [class.done]="!!league()" [class.on]="!!nation() && !league()">
            <span class="n i">{{ league() ? '✓' : 2 }}</span><span class="t">League<small>{{ league()?.name ?? 'choose one' }}</small></span>
          </li>
          <li class="step" [class.done]="!!club()" [class.on]="!!league() && !club()">
            <span class="n i">{{ club() ? '✓' : 3 }}</span><span class="t">Club<small>{{ club()?.name ?? 'choose one' }}</small></span>
          </li>
          <li class="step" [class.on]="!!club()">
            <span class="n i">4</span><span class="t">Manager<small>name and save</small></span>
          </li>
        </ol>
        <span class="spacer"></span>
        <button class="link" (click)="router.navigateByUrl('/saves')">Cancel</button>
      </header>

      <main class="body">
        <!-- where you want to work -->
        <section class="panel rail">
          <span class="k">Choose a country</span>
          <input class="search" type="search" placeholder="Search countries…" data-search
                 [ngModel]="search()" (ngModelChange)="search.set($event)" aria-label="Search countries" />
          <div class="list">
            @for (n of shownNations(); track n.id) {
              <button class="lg" [class.on]="nation()?.id === n.id" [attr.aria-pressed]="nation()?.id === n.id" (click)="pickNation(n)">
                <fl-crest kind="nations" [id]="n.id" [name]="n.name" [version]="badgeVersion()" style="--crest-size: 20px" />
                <span class="nm">{{ n.name }}</span>
                <span class="count">{{ n.leagues }}</span>
              </button>
            } @empty { <p class="empty-state">No playable leagues: import a world in the database editor first.</p> }
          </div>
          @if (leagues().length) {
            <span class="k gap">And a league</span>
            <div class="list short">
              @for (l of leagues(); track l.id) {
                <button class="lg" [class.on]="league()?.id === l.id" [attr.aria-pressed]="league()?.id === l.id" (click)="pickLeague(l)">
                  <fl-crest kind="competitions" [id]="l.id" [name]="l.name" [version]="badgeVersion()" style="--crest-size: 20px" />
                  <span class="nm">{{ l.name }}</span>
                  <span class="count">{{ l.clubs }}</span>
                </button>
              }
            </div>
          }
          <div class="box note">Countries, leagues and clubs are read from the world in your database — whatever you imported into it.</div>
        </section>

        <!-- who you want to manage -->
        <section class="panel pick">
          <div class="head-row">
            <h1 class="h big">Pick your club</h1>
            <span class="muted">{{ league()?.name ?? 'choose a league first' }}@if (clubs().length) { <span> · strongest first</span> }</span>
          </div>
          <div class="club-grid">
            @for (c of clubs(); track c.id) {
              <button class="cl" [class.on]="club()?.id === c.id" [attr.aria-pressed]="club()?.id === c.id" (click)="pick(c)">
                <fl-crest kind="clubs" [id]="c.id" [name]="c.name" [version]="badgeVersion()" style="--crest-size: 46px" />
                <span class="nm">{{ c.name }}</span>
                <span class="stars" [attr.aria-label]="'Squad ' + c.strength + ' of 99'">
                  @for (x of [1, 2, 3, 4, 5]; track x) { <i [class.on]="stars(c) >= x" [class]="stars(c) >= x ? 'on b' + stars(c) : ''"></i> }
                </span>
              </button>
            } @empty {
              <p class="empty-state">{{ league() ? 'This league has no club that can be played.' : 'Choose a country and a league.' }}</p>
            }
          </div>
        </section>

        <!-- and what you are taking on -->
        <section class="panel chosen">
          @if (club(); as c) {
            <div class="who">
              <fl-crest kind="clubs" [id]="c.id" [name]="c.name" [version]="badgeVersion()" style="--crest-size: 80px" />
              <div><div class="h big2">{{ c.name }}</div>
                <div class="muted">{{ league()?.name }} · {{ nation()?.name }}</div></div>
            </div>
            <div class="three">
              <div class="box"><span class="k tiny">Squad rating</span><b class="n teal">{{ c.strength }}</b></div>
              <div class="box"><span class="k tiny">Squad value</span><b class="n blue">{{ money(c.squadValue) }}</b></div>
              <div class="box"><span class="k tiny">Players</span><b class="n">{{ c.players }}</b></div>
            </div>
            <div>
              <span class="k">The board expects</span>
              <div class="box expect">{{ c.expectation }}</div>
            </div>
          } @else {
            <div class="who empty"><div class="h big2">No club yet</div></div>
            <p class="muted">Choose a country, then a league, then the club you want. The season starts on 1 July.</p>
          }

          <label class="field"><span class="k tiny">Manager name</span>
            <input class="search" [(ngModel)]="manager" aria-label="Manager name" /></label>
          <label class="field"><span class="k tiny">Save name</span>
            <input class="search" [ngModel]="saveName()" (ngModelChange)="saveName.set($event)"
                   [placeholder]="club()?.name ?? 'My career'" aria-label="Save name" /></label>

          @if (fetching(); as what) { <p class="muted small">Downloading crests for {{ what }}…</p> }
          @if (notFound().length) {
            <p class="muted small">No crest found for: {{ notFound().join(', ') }}. They keep their initials.</p>
          }

          <div class="acts">
            <button class="ghost" (click)="router.navigateByUrl('/saves')">Back</button>
            <button class="primary" (click)="start()" [disabled]="!club() || !manager.trim() || starting()">
              {{ starting() ? 'Starting…' : club() ? 'Start with ' + club()!.name : 'Start career' }}
            </button>
          </div>
          <p class="muted small">The career runs on a copy of the world, kept as a save of its own — as many careers as you like,
            none of them touching each other.</p>
        </section>
      </main>
    </div>
  `,
  styles: `
    .nc-screen { display: flex; flex-direction: column; height: 100%; min-height: 0;
      background: radial-gradient(1100px 700px at 50% -10%, rgba(245, 184, 61, .1), transparent 65%),
                  radial-gradient(800px 600px at 0% 100%, rgba(61, 217, 193, .06), transparent 70%); }
    .k { font: 600 11px var(--body-font); letter-spacing: .16em; text-transform: uppercase; color: var(--muted); }
    .k.tiny { font-size: 9px; } .k.gap { margin-top: 14px; display: block; }
    .h { font: 700 24px/1 var(--heading); margin: 0; }
    .h.big { font-size: 30px; } .h.big2 { font-size: 28px; }
    .muted { color: var(--muted); font-size: 12px; }
    .small { font-size: 11.5px; }
    .spacer { flex: 1; }
    .teal { color: #6FE6D3; } .blue { color: #8CC4FF; }
    .box { padding: 12px 14px; border-radius: 12px; background: rgba(255, 255, 255, .03); border: 1px solid var(--line); }
    .box b { display: block; font: 700 24px var(--heading); margin-top: 3px; }

    .top { flex: none; display: flex; align-items: center; gap: 18px; padding: 16px 32px;
      border-bottom: 1px solid var(--line); }
    .logo { width: 40px; height: 40px; border-radius: 12px; display: grid; place-items: center;
      background: linear-gradient(160deg, #FFCD63, #EFA42A); color: #1A1205; font: 700 16px var(--heading); }
    .steps { display: flex; gap: 6px; list-style: none; margin: 0; padding: 0; }
    .step { display: flex; align-items: center; gap: 10px; padding: 8px 16px 8px 8px; border-radius: 12px; }
    .step.on { background: var(--accent-soft); }
    .step .i { width: 28px; height: 28px; border-radius: 9px; display: grid; place-items: center; font-size: 15px;
      background: rgba(255, 255, 255, .06); color: var(--muted); }
    .step.on .i { background: var(--accent); color: #1A1205; }
    .step.done .i { background: rgba(61, 217, 193, .18); color: #6FE6D3; }
    .step .t { font: 600 13px var(--body-font); color: var(--muted); }
    .step.on .t, .step.done .t { color: var(--text); }
    .step small { display: block; font-size: 11px; color: var(--faint); font-weight: 400; max-width: 150px;
      white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .link { border: 0; background: none; color: var(--muted); font: inherit; font-size: 13px; cursor: pointer; }

    .body { flex: 1; min-height: 0; display: grid; grid-template-columns: 300px minmax(0, 1fr) 460px; gap: 22px;
      padding: 22px 32px 26px; }
    .rail { min-height: 0; gap: 8px; }
    .rail .search { width: 100%; box-sizing: border-box; }
    .list { flex: 1; min-height: 0; overflow-y: auto; display: flex; flex-direction: column; gap: 3px; }
    .list.short { flex: 0 1 180px; }
    .lg { display: flex; align-items: center; gap: 10px; width: 100%; padding: 9px 12px; border-radius: 10px;
      border: 1px solid transparent; background: transparent; color: var(--muted); font: 600 13px var(--body-font);
      text-align: left; cursor: pointer; }
    .lg:hover { background: var(--hover); }
    .lg.on { background: var(--accent-soft); border-color: var(--accent-line); color: var(--accent); }
    .lg .nm { flex: 1; min-width: 0; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .lg .count { font-size: 11px; color: var(--faint); }
    .rail .note { margin-top: auto; font-size: 12px; color: var(--muted); line-height: 1.5; }

    .pick { min-height: 0; }
    .head-row { display: flex; align-items: baseline; gap: 14px; padding-bottom: 16px; }
    .club-grid { flex: 1; min-height: 0; overflow-y: auto; display: grid; gap: 12px; align-content: start;
      grid-template-columns: repeat(auto-fill, minmax(150px, 1fr)); }
    .cl { display: flex; flex-direction: column; align-items: center; gap: 8px; padding: 14px; border-radius: 14px;
      text-align: center; cursor: pointer; font: inherit; color: var(--text);
      background: rgba(255, 255, 255, .025); border: 1px solid var(--line); }
    .cl:hover { background: var(--hover); }
    .cl.on { background: var(--accent-soft); border-color: var(--accent); }
    .cl .nm { font: 600 13px/1.2 var(--body-font); }
    .stars { display: flex; gap: 3px; }
    .stars i { width: 8px; height: 8px; border-radius: 2px; transform: rotate(45deg); background: rgba(255, 255, 255, .1); }
    .stars i.on { background: #3DD9C1; }
    .stars i.on.b3 { background: #F5B83D; }
    .stars i.on.b2, .stars i.on.b1 { background: #FF8C97; }

    .chosen { min-height: 0; gap: 14px; overflow-y: auto; }
    .who { display: flex; align-items: center; gap: 18px; }
    .who.empty { color: var(--faint); }
    .three { display: grid; grid-template-columns: repeat(3, 1fr); gap: 10px; }
    .box.expect { font: 600 14px var(--body-font); margin-top: 8px; }
    .field { display: block; }
    .field .search { width: 100%; box-sizing: border-box; margin-top: 6px; }
    .acts { display: flex; gap: 10px; margin-top: auto; }
    .ghost { font: 600 14px var(--body-font); padding: 13px 20px; border-radius: 12px; border: 1px solid var(--line);
      background: rgba(255, 255, 255, .04); color: var(--text); cursor: pointer; }
    .primary { flex: 1; font: 700 15px var(--body-font); padding: 14px 26px; border: 0; border-radius: 12px; cursor: pointer;
      background: linear-gradient(180deg, #FFCD63, #EFA42A); color: #1A1205; }
    .primary:disabled { opacity: .45; cursor: default; }

    @media (max-width: 1500px) { .body { grid-template-columns: 260px minmax(0, 1fr) 380px; } }
  `,
})
export class NewCareerPage implements OnInit {
  private readonly api = inject(CareerApi);
  private readonly state = inject(CareerState);
  private readonly notify = inject(Notify);
  protected readonly router = inject(Router);

  protected readonly money = money;
  protected manager = 'Manager';
  protected readonly search = signal('');
  protected readonly nations = signal<NationChoice[]>([]);
  protected readonly nation = signal<NationChoice | null>(null);
  protected readonly leagues = signal<LeagueChoice[]>([]);
  protected readonly league = signal<LeagueChoice | null>(null);
  protected readonly clubs = signal<ClubChoice[]>([]);
  protected readonly club = signal<ClubChoice | null>(null);
  protected readonly starting = signal(false);
  /** What the save is called; the club's name unless you say otherwise. */
  protected readonly saveName = signal('');
  /** Bumped when new pictures land, so the crests already on screen are asked for again. */
  protected readonly badgeVersion = signal(0);
  protected readonly fetching = signal<string | null>(null);
  protected readonly notFound = signal<string[]>([]);

  /** How many stars a club gets, from its strength: the same five bands the game shows. */
  protected stars(c: ClubChoice): number {
    return c.strength >= 80 ? 5 : c.strength >= 75 ? 4 : c.strength >= 70 ? 3 : c.strength >= 64 ? 2 : 1;
  }

  /** Picking a club also names the save after it, unless you have renamed it yourself. */
  protected pick(c: ClubChoice) {
    const previous = this.club();
    if (!this.saveName().trim() || this.saveName() === previous?.name) this.saveName.set(c.name);
    this.club.set(c);
  }

  protected readonly shownNations = computed(() => {
    const t = this.search().trim().toLowerCase();
    return t ? this.nations().filter(n => n.name.toLowerCase().includes(t)) : this.nations();
  });

  async ngOnInit() {
    await this.notify.guard(async () => this.nations.set(await this.api.nations()));
    void this.fetchBadges('the countries', () => this.api.fetchNationBadges());
  }

  protected async pickNation(n: NationChoice) {
    if (this.nation()?.id === n.id) return;
    this.nation.set(n);
    this.league.set(null);
    this.clubs.set([]);
    this.club.set(null);
    await this.notify.guard(async () => this.leagues.set(await this.api.leagues(n.id)));
  }

  protected async pickLeague(l: LeagueChoice) {
    if (this.league()?.id === l.id) return;
    this.league.set(l);
    this.club.set(null);
    await this.notify.guard(async () => this.clubs.set(await this.api.clubs(l.id)));
    // the league's logo and its clubs' crests, then the country's cup badges
    void this.fetchBadges(l.name, async () => {
      const league = await this.api.fetchCompetitionBadges(l.id);
      const cups = await this.api.fetchCupBadges(l.nation);
      return { ...league, found: league.found + cups.found, notFound: [...league.notFound, ...cups.notFound] };
    });
  }

  /** Downloads what is missing and leaves the rest alone; a failure is quiet, since crests are decoration. */
  private async fetchBadges(what: string, run: () => Promise<BadgeReport>) {
    if (this.fetching()) return;
    this.fetching.set(what);
    this.notFound.set([]);
    try {
      const report = await run();
      if (report.found > 0) this.badgeVersion.update(v => v + 1);
      this.notFound.set(report.notFound);
    } catch {
      // no network, or the picture service is down: the initials stand in
    } finally {
      this.fetching.set(null);
    }
  }

  protected async start() {
    const c = this.club();
    if (!c) return;
    this.starting.set(true);
    const name = this.saveName().trim() || c.name;
    if (await this.notify.guard(() => this.api.newSave(name, this.manager, c.id))) {
      await this.state.changed();
      this.router.navigateByUrl('/');
    }
    this.starting.set(false);
  }
}
