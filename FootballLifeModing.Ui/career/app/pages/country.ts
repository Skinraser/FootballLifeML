import { Component, computed, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { Crest } from '@ui/shared/crest';
import { Column, DataList, ratingClass } from '@ui/shared/data-list';
import { day } from '../core/format';
import { CountryView, International, NationalPlayer } from '../core/models';
import { CareerPage } from '../shared/career-page';
import { TabBar } from '../shared/tab-bar';

/**
 * The country you manage, when you manage one. A national side plays only in its windows, so
 * most of the year this screen is the ranking and the pool; in a window it is the squad you pick
 * and the match waiting to be played.
 */
@Component({
  selector: 'fl-country',
  imports: [Crest, DataList, MatButtonModule, TabBar],
  template: `
    @if (country(); as k) {
      <div class="screen country-screen">
        <header class="nation-banner">
          <fl-crest kind="nations" [id]="k.id" [name]="k.name" style="--crest-size: 54px" />
          <div>
            <span class="eyebrow">National team · you manage them</span>
            <h1>{{ k.name }}</h1>
          </div>
          <span class="spacer"></span>
          <div class="facts">
            <div><span>World rank</span><b>{{ k.rank }}<i>{{ suffix(k.rank) }}</i></b><small>{{ k.points }} pts</small></div>
            <div><span>Squad named</span><b>{{ chosen().size }}<i>/23</i></b></div>
            <div><span>Window</span><b [class.accent]="k.window">{{ k.window ? 'Open' : 'Closed' }}</b></div>
          </div>
        </header>
        <div class="top-row">
          <fl-tab-bar [tabs]="tabs" [selected]="tab()" (pick)="selectTab($event)" />
        </div>
        <div class="split">
          <section class="panel">
            @switch (tab()) {
              @case (0) {
                <div class="panel-head">
                  <h2 class="title">Current squad<span class="sub">{{ chosen().size }} called up</span></h2>
                  <span class="spacer"></span>
                  <span class="chip" [class.good]="k.window" [class.warn]="!k.window">{{ k.window ?? 'No window' }}</span>
                </div>
                <div class="called scroller">
                  @for (g of lines; track g) {
                    @if (inLine(k.pool, g); as list) {
                      @if (list.length) {
                        <section class="group">
                          <h3 class="section">{{ g }}</h3>
                          @for (p of list; track p.id) {
                            <button class="cap" [class.on]="chosen().has(p.id)" [class.out]="!p.available"
                                    [disabled]="!p.available || !k.window" (click)="toggle(p)">
                              <span class="who">{{ initials(p.name) }}</span>
                              <span class="body"><b>{{ p.name }}</b><small>{{ p.club }} · {{ p.position }} · {{ p.age }}</small></span>
                              <span class="rating" [class]="rating(p.level)">{{ p.level }}</span>
                            </button>
                          }
                        </section>
                      }
                    }
                  }
                  @if (k.pool.length === 0) { <p class="empty-state">Nobody is eligible.</p> }
                </div>
                <p class="muted pick-note">Pick up to 23. Anyone hurt or banned cannot be taken.</p>
              }
              @case (1) {
                <app-data-list [items]="k.matches" [columns]="matchColumns" [idOf]="matchId"
                               [selectedId]="pickedMatch()" (select)="pickedMatch.set($event.id)"
                               emptyText="No internationals yet." />
              }
            }
          </section>
          <aside class="panel side">
            <div class="panel-head"><h2 class="title">{{ k.name }}<span class="sub">Manager since {{ day(k.since) }}</span></h2></div>
            <div class="tiles">
              <div class="tile"><span>Rank</span><b>{{ k.rank }}</b></div>
              <div class="tile"><span>Matches</span><b>{{ k.record.played }}</b></div>
              <div class="tile good"><span>Won</span><b>{{ k.record.won }}</b></div>
              <div class="tile"><span>Drawn</span><b>{{ k.record.drawn }}</b></div>
              <div class="tile bad"><span>Lost</span><b>{{ k.record.lost }}</b></div>
            </div>
            @if (tab() === 0) {
              <p class="muted">{{ chosen().size }} picked{{ k.window ? '' : ' — the squad can only be changed in a window' }}.</p>
              @if (k.window) {
                <div class="actions">
                  <button matButton="filled" [disabled]="chosen().size === 0" (click)="save()">Name the squad</button>
                  <button matButton (click)="reset()">Undo</button>
                </div>
              }
            }
            @if (tab() === 0 && recent(k).length) {
              <h3 class="section">Recent results</h3>
              @for (m of recent(k); track m.id) {
                <div class="result-row">
                  <span class="res" [class]="resultOf(k, m)">{{ resultOf(k, m) }}</span>
                  <span class="teams"><b>{{ m.home }} v {{ m.away }}</b><small>{{ m.kind }} · {{ day(m.date) }}</small></span>
                  <b class="sc">{{ m.homeGoals }}–{{ m.awayGoals }}</b>
                </div>
              }
            }
            @if (tab() === 1) {
              @if (unplayed(); as m) {
                <p>{{ m.home }} v {{ m.away }} on {{ day(m.date) }} is still to be played.</p>
                <div class="actions"><button matButton="filled" (click)="play(m)">Simulate it</button></div>
              } @else { <p class="muted">Nothing waiting to be played.</p> }
            }
          </aside>
        </div>
      </div>
    } @else {
      <div class="screen"><section class="panel"><p class="muted">
        You manage no country. National jobs appear on the Jobs screen alongside the club ones.
      </p></section></div>
    }
  `,
  styles: `
    .spacer { flex: 1; }
    .called { display: grid; grid-template-columns: repeat(auto-fit, minmax(240px, 1fr)); gap: 14px; align-content: start;
      overflow: auto; min-height: 0; }
    .called .section { margin-top: 0; }
    .cap { display: grid; grid-template-columns: 30px 1fr auto; gap: 9px; align-items: center; width: 100%; margin-bottom: 4px;
      padding: 6px 8px; border: 1px solid var(--line); border-radius: 6px; background: var(--panel-2); color: var(--text);
      text-align: left; font: inherit; cursor: pointer; }
    .cap:not(:disabled):hover { border-color: var(--accent-line); }
    .cap:disabled { cursor: default; opacity: .5; }
    .cap.on { border-color: var(--good); background: rgba(53, 208, 127, .1); }
    .cap .who { display: grid; place-items: center; width: 30px; height: 30px; border-radius: 50%; background: #24305f;
      font: 700 10.5px 'Barlow', sans-serif; color: var(--muted); }
    .cap b { display: block; font-size: 12.5px; font-weight: 600; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .cap small { display: block; font-size: 11px; color: var(--muted); overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .result-row { display: grid; grid-template-columns: 20px 1fr auto; gap: 9px; align-items: center; padding: 6px 0;
      border-bottom: 1px solid var(--line); }
    .result-row .teams b { display: block; font-size: 12.5px; }
    .result-row .teams small { display: block; font-size: 11px; color: var(--muted); }
    .result-row .sc { font: italic 700 16px var(--heading); }

    .country-screen { grid-template-rows: auto auto 1fr; }
    .nation-banner { display: flex; align-items: center; gap: 16px; padding: 14px 18px; border: 1px solid var(--line);
      border-radius: var(--radius); background: linear-gradient(100deg, #16305a, var(--panel) 62%); }
    .nation-banner .eyebrow { font: 600 9.5px 'Barlow', sans-serif; text-transform: uppercase; letter-spacing: .12em; color: var(--muted); }
    .nation-banner h1 { margin: 2px 0 0; font: italic 700 36px/1 var(--heading); text-transform: uppercase; }
    .nation-banner .spacer { flex: 1; }
    .nation-banner .facts { display: flex; gap: 10px; }
    .nation-banner .facts > div { min-width: 104px; padding: 7px 13px; border: 1px solid var(--line); border-radius: 7px;
      background: rgba(0, 0, 0, .25); }
    .nation-banner .facts span { display: block; font: 600 9px 'Barlow', sans-serif; text-transform: uppercase;
      letter-spacing: .12em; color: var(--faint); }
    .nation-banner .facts b { display: block; margin-top: 2px; font: italic 700 20px var(--heading); }
    .nation-banner .facts b i { font-style: normal; font-size: 12px; color: var(--muted); }
    .nation-banner .facts b.accent { color: var(--accent); }
    .nation-banner .facts small { display: block; font-size: 11px; color: var(--muted); }
.side { max-width: 380px } .actions { margin-top: 14px } .pick-note { margin: 0 0 8px }`,
})
export class CountryPage extends CareerPage {
  protected override readonly tabs = ['Squad', 'Matches'];
  protected override readonly hints = 'A Pick · X Name the squad';
  protected readonly country = signal<CountryView | null>(null);
  protected readonly chosen = signal<Set<number>>(new Set());
  protected readonly lines = ['Goalkeepers', 'Defenders', 'Midfielders', 'Forwards'];
  protected readonly rating = (v: number) => 'rating ' + ratingClass(v);

  /** The pool gathered the way a team sheet gathers it. */
  protected inLine(pool: NationalPlayer[], line: string): NationalPlayer[] {
    return pool.filter(p => p.line === line);
  }

  protected initials(name: string): string {
    const words = name.split(' ').filter(w => w.length > 1);
    return (words.length > 1 ? words[0][0] + words[words.length - 1][0] : name.slice(0, 2)).toUpperCase();
  }

  /** The last five internationals that were played, newest first. */
  protected recent(k: CountryView): International[] {
    return k.matches.filter(m => m.homeGoals !== null).slice(-5).reverse();
  }

  /** W, D or L for the country in a played international. */
  protected resultOf(k: CountryView, m: International): string {
    const home = m.homeId === k.id;
    const mine = home ? m.homeGoals! : m.awayGoals!;
    const theirs = home ? m.awayGoals! : m.homeGoals!;
    return mine > theirs ? 'W' : mine === theirs ? 'D' : 'L';
  }

  /** 1 → st, 2 → nd, 3 → rd: the rank reads as a place, not a count. */
  protected suffix(n: number) {
    return n % 100 >= 11 && n % 100 <= 13 ? 'th' : ({ 1: 'st', 2: 'nd', 3: 'rd' } as Record<number, string>)[n % 10] ?? 'th';
  }
  protected readonly pickedMatch = signal<number | null>(null);
  protected readonly day = day;
  protected readonly playerId = (p: NationalPlayer) => p.id;
  protected readonly matchId = (m: International) => m.id;

  protected readonly unplayed = computed(() => this.country()?.matches.find(m => m.homeGoals === null) ?? null);

  protected readonly poolColumns: Column<NationalPlayer>[] = [
    { label: 'Pos', value: p => p.position, width: '50px' },
    { label: 'Player', value: p => p.name, kind: 'strong' },
    { label: 'Age', value: p => p.age, width: '40px', align: 'end' },
    { label: 'Lvl', value: p => p.level, width: '44px', align: 'center', kind: 'rating' },
    { label: 'Club', value: p => p.club, kind: 'muted' },
    { label: '', value: p => (p.available ? '' : 'Unavailable'), width: '100px', kind: 'muted' },
  ];

  protected readonly matchColumns: Column<International>[] = [
    { label: 'Date', value: m => m.date, width: '110px', kind: 'muted' },
    { label: 'Home', value: m => m.home, kind: 'strong' },
    { label: 'Score', value: m => (m.homeGoals === null ? '–' : `${m.homeGoals} - ${m.awayGoals}`), width: '70px', align: 'center' },
    { label: 'Away', value: m => m.away, kind: 'strong' },
    { label: 'Kind', value: m => m.kind, width: '90px', kind: 'muted' },
  ];

  protected override async load() {
    const k = await this.api.country();
    this.country.set(k);
    this.chosen.set(new Set(k?.picked ?? []));
    if (k && !k.matches.some(m => m.id === this.pickedMatch())) this.pickedMatch.set(k.matches[0]?.id ?? null);
  }

  protected override primary() {
    if (this.tab() === 0 && this.country()?.window) void this.save();
  }

  protected toggle(p: NationalPlayer) {
    if (!p.available) return;
    this.chosen.update(set => {
      const next = new Set(set);
      if (next.has(p.id)) next.delete(p.id);
      else if (next.size < 23) next.add(p.id);
      return next;
    });
  }

  protected reset() {
    this.chosen.set(new Set(this.country()?.picked ?? []));
  }

  protected async save() {
    const ok = await this.notify.guard(() => this.api.pickNationalSquad([...this.chosen()]));
    if (ok) this.notify.info(`${this.chosen().size} named.`);
    await this.state.changed();
  }

  protected async play(m: International) {
    let said = '';
    const ok = await this.notify.guard(async () => { said = (await this.api.simulateInternational(m.id)).message; });
    if (ok && said) this.notify.info(said);
    await this.state.changed();
  }
}
