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
    <div class="new stage">
      <!-- the four steps, with the one you are on lit -->
      <nav class="steps">
        <a class="back" (click)="router.navigateByUrl('/saves')">‹ Saves</a>
        <span class="brand"><i class="mark"></i>Touchline</span>
        <span class="spacer"></span>
        <span class="step" [class.done]="!!nation()"><i>1</i><span><b>Country</b><small>{{ nation()?.name ?? 'choose one' }}</small></span></span>
        <span class="step" [class.done]="!!league()"><i>2</i><span><b>League</b><small>{{ league()?.name ?? 'choose one' }}</small></span></span>
        <span class="step" [class.on]="!!club()"><i>3</i><span><b>Club</b><small>{{ club()?.name ?? 'choose one' }}</small></span></span>
        <span class="step"><i>4</i><span><b>Manager</b><small>name & save</small></span></span>
      </nav>

      <div class="body">
        <header class="head">
          <span class="eyebrow">New career</span>
          <h1>Choose your club</h1>
          <p>Pick a country, then a league, then the club you want to manage. Your save gets its own copy of the world.</p>
        </header>

        <div class="columns">
          <section class="col">
            <h2 class="col-head">1 · Country</h2>
            <input class="search" type="search" placeholder="Search countries…" data-search
                   [ngModel]="search()" (ngModelChange)="search.set($event)" aria-label="Search countries" />
            <div class="list">
              @for (n of shownNations(); track n.id) {
                <button class="row" [class.selected]="nation()?.id === n.id" (click)="pickNation(n)">
                  <fl-crest kind="nations" [id]="n.id" [name]="n.name" [version]="badgeVersion()" />
                  <span class="name">{{ n.name }}</span>
                  <span class="count">{{ n.leagues }} league{{ n.leagues === 1 ? '' : 's' }}</span>
                </button>
              } @empty { <p class="note">No playable leagues: import a world in the database editor first.</p> }
            </div>
          </section>

          <section class="col">
            <h2 class="col-head">2 · League</h2>
            <div class="list">
              @for (l of leagues(); track l.id) {
                <button class="row" [class.selected]="league()?.id === l.id" (click)="pickLeague(l)">
                  <fl-crest kind="competitions" [id]="l.id" [name]="l.name" [version]="badgeVersion()" />
                  <span class="name">{{ l.name }}<small>{{ l.clubs }} clubs</small></span>
                </button>
              } @empty { <p class="note">Choose a country first.</p> }
            </div>
          </section>

          <section class="col wide">
            <h2 class="col-head">3 · Club</h2>
            <div class="club-grid">
              @for (c of clubs(); track c.id) {
                <button class="club-card" [class.selected]="club()?.id === c.id" (click)="pick(c)">
                  <span class="ovr">{{ c.strength }}<i>OVR</i></span>
                  <fl-crest kind="clubs" [id]="c.id" [name]="c.name" [version]="badgeVersion()" style="--crest-size: 44px" />
                  <b>{{ c.name }}</b>
                  <span class="stars">@for (x of [1,2,3,4,5]; track x) { <i [class.on]="stars(c) >= x">★</i> }</span>
                </button>
              } @empty { <p class="note">Choose a league first.</p> }
            </div>
          </section>

          <aside class="chosen-col">
            @if (club(); as c) {
              <div class="banner">
                <fl-crest kind="clubs" [id]="c.id" [name]="c.name" [version]="badgeVersion()" style="--crest-size: 46px" />
                <div><span class="eyebrow">{{ league()?.name }}</span><b>{{ c.name }}</b></div>
              </div>
              <dl class="facts">
                <dt>Squad rating</dt><dd>{{ c.strength }}</dd>
                <dt>Players</dt><dd>{{ c.players }}</dd>
                <dt>Squad value</dt><dd>{{ money(c.squadValue) }}</dd>
                <dt>Board expects</dt><dd>{{ c.expectation }}</dd>
                <dt>Country</dt><dd>{{ nation()?.name }}</dd>
              </dl>
            } @else {
              <div class="banner empty"><b>No club yet</b></div>
              <p class="note">Choose a country, then a league, then your club. The season starts on 1 July.</p>
            }

            <label class="field"><span>Manager name</span>
              <input class="search" [(ngModel)]="manager" aria-label="Manager name" /></label>
            <label class="field"><span>Save name</span>
              <input class="search" [ngModel]="saveName()" (ngModelChange)="saveName.set($event)"
                     [placeholder]="club()?.name ?? 'My career'" aria-label="Save name" /></label>

            <p class="note small">The career runs on a copy of the world in your database, kept as a save of its own, so you can
              have as many careers as you like.</p>

            @if (fetching(); as what) { <p class="note fetching">Downloading crests for {{ what }}…</p> }
            @if (notFound().length) {
              <p class="note small">No crest found for: {{ notFound().join(', ') }}. They keep their initials; the rest came from
                football-logos.cc and are saved in data/badges.</p>
            }

            <span class="grow"></span>
            <button class="start" (click)="start()" [disabled]="!club() || !manager.trim() || starting()">
              {{ starting() ? 'Starting…' : 'Start career' }}</button>
          </aside>
        </div>
      </div>
    </div>
  `,
  styles: `
    .new { display: flex; flex-direction: column; height: 100%; min-height: 0; }

    .steps { display: flex; align-items: center; gap: 9px; padding: 0 18px; height: 66px; background: var(--bar);
      border-bottom: 2px solid transparent;
      border-image: linear-gradient(90deg, #f0506e, #ff9f43, #ffc82d, #35d07f, #4a8cff, #8b5cf6) 1; }
    .steps .back { color: var(--accent); font-size: 12.5px; cursor: pointer; }
    .steps .brand { display: flex; align-items: center; gap: 11px; font: 700 15px 'Barlow', sans-serif; letter-spacing: .3em;
      text-transform: uppercase; color: var(--bar-text); }
    .steps .brand .mark { width: 22px; height: 14px; background: #d9e2f5; clip-path: polygon(22% 0, 100% 0, 78% 100%, 0 100%); }
    .steps .spacer { flex: 1; }
    .step { display: flex; align-items: center; gap: 9px; padding: 7px 14px; border: 1px solid var(--bar-line); border-radius: 6px; }
    .step i { display: grid; place-items: center; width: 20px; height: 20px; border-radius: 4px; background: var(--panel-3);
      color: var(--muted); font: 700 11px 'Barlow', sans-serif; font-style: normal; }
    .step.done i { background: var(--good); color: #06230f; }
    .step.on { background: var(--paper); border-color: transparent; }
    .step.on i { background: var(--loss); color: #fff; }
    .step.on b, .step.on small { color: var(--paper-ink); }
    .step b { display: block; font: 600 11px 'Barlow', sans-serif; text-transform: uppercase; letter-spacing: .1em; color: var(--bar-text); }
    .step small { display: block; font-size: 11px; color: var(--bar-muted); max-width: 150px; overflow: hidden;
      text-overflow: ellipsis; white-space: nowrap; }

    .body { flex: 1; min-height: 0; display: flex; flex-direction: column; gap: 14px; padding: 20px 22px 22px; }
    .head { padding-left: 16px; border-left: 4px solid var(--accent); flex: none; }
    .head .eyebrow { font: 600 10px 'Barlow', sans-serif; text-transform: uppercase; letter-spacing: .14em; color: var(--accent); }
    .head h1 { margin: 2px 0 0; font: italic 700 48px/.95 var(--heading); text-transform: uppercase; }
    .head p { margin: 8px 0 0; color: var(--muted); font-size: 13.5px; }

    .columns { flex: 1; min-height: 0; display: grid; grid-template-columns: 250px 230px minmax(0, 1fr) 330px; gap: 14px; }
    .col, .chosen-col { display: flex; flex-direction: column; gap: 9px; min-height: 0; padding: 12px;
      border: 1px solid var(--line); border-radius: var(--radius); background: var(--panel); }
    .col-head { font: 600 10px 'Barlow', sans-serif; text-transform: uppercase; letter-spacing: .12em; color: var(--faint);
      font-style: normal; }
    .list { overflow: auto; min-height: 0; display: flex; flex-direction: column; gap: 2px; }
    .row { display: grid; grid-template-columns: 22px 1fr auto; gap: 10px; align-items: center; padding: 7px 10px; border: 0;
      border-radius: 6px; background: transparent; color: var(--text); text-align: left; font: inherit; cursor: pointer; }
    .row:hover { background: var(--hover); }
    .row.selected { background: var(--accent-soft); box-shadow: inset 3px 0 0 var(--accent); }
    .row .name { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; font-size: 13px; }
    .row .name small { display: block; font-size: 11px; color: var(--muted); }
    .row .count { color: var(--faint); font-size: 11px; white-space: nowrap; }

    .club-grid { overflow: auto; min-height: 0; display: grid; grid-template-columns: repeat(auto-fill, minmax(165px, 1fr));
      gap: 10px; align-content: start; }
    .club-card { position: relative; display: flex; flex-direction: column; align-items: flex-start; gap: 7px; padding: 13px;
      border: 1px solid var(--line); border-radius: 8px; background: var(--panel-2); color: var(--text); text-align: left;
      font: inherit; cursor: pointer; overflow: hidden; }
    .club-card:hover { border-color: var(--line-strong); }
    .club-card.selected { border-color: var(--accent); box-shadow: 0 0 0 1px var(--accent); }
    .club-card .ovr { position: absolute; top: 0; right: 0; display: grid; place-items: center; padding: 6px 10px 7px;
      border-radius: 0 0 0 10px; background: var(--accent); color: var(--accent-ink); font: 700 17px 'Barlow', sans-serif; }
    .club-card .ovr i { display: block; font: 700 8px 'Barlow', sans-serif; font-style: normal; letter-spacing: .1em; }
    .club-card b { font: italic 700 15px/1.1 var(--heading); text-transform: uppercase; }
    .club-card .stars i { font-style: normal; font-size: 12px; color: var(--line-strong); }
    .club-card .stars i.on { color: var(--accent); }

    .chosen-col { padding: 0; overflow: auto; }
    .banner { display: flex; align-items: center; gap: 12px; padding: 14px 16px; background: linear-gradient(100deg, #4a3016, #2a1a10); }
    .banner .eyebrow { font: 600 9px 'Barlow', sans-serif; text-transform: uppercase; letter-spacing: .12em; color: #c9b89a; }
    .banner b { display: block; font: italic 700 23px/1 var(--heading); text-transform: uppercase; color: #f3e9d8; }
    .banner.empty { justify-content: center; }
    .facts { display: grid; grid-template-columns: auto 1fr; gap: 7px 14px; margin: 0; padding: 0 16px; font-size: 13px; }
    .facts dt { color: var(--muted); }
    .facts dd { margin: 0; text-align: right; font-weight: 600; }
    .field { display: block; padding: 0 16px; }
    .field span { display: block; margin-bottom: 4px; font: 600 9.5px 'Barlow', sans-serif; text-transform: uppercase;
      letter-spacing: .12em; color: var(--faint); }
    .field .search { width: 100%; }
    .chosen-col .note { margin: 0 16px; }
    .note.small { font-size: 11.5px; }
    .fetching { color: var(--muted); font-style: italic; }
    .grow { flex: 1; min-height: 8px; }
    .start { margin: 0 16px 16px; height: 46px; border: 0; border-radius: 6px; background: var(--accent); color: var(--accent-ink);
      font: italic 700 18px var(--heading); text-transform: uppercase; letter-spacing: .06em; cursor: pointer; }
    .start:hover:not(:disabled) { background: var(--accent-2); }
    .start:disabled { opacity: .45; cursor: default; }

    @media (max-width: 1500px) { .columns { grid-template-columns: 210px 200px minmax(0, 1fr) 300px; } }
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
