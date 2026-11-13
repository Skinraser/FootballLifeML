import { Component, computed, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { Crest } from '@ui/shared/crest';

import { day, reason, reasonTag } from '../core/format';
import { CountryView, International, NationalPlayer } from '../core/models';
import { CareerPage } from '../shared/career-page';

/**
 * The country you manage, when you manage one. A national side plays only in its windows, so
 * most of the year this screen is the ranking and the pool; in a window it is the squad you pick
 * and the match waiting to be played.
 */
@Component({
  selector: 'fl-country',
  imports: [Crest, MatButtonModule],
  template: `
    @if (country(); as k) {
      <div class="nat-screen">
        <!-- the country, the window ahead of you, and how it has gone -->
        <div class="nat-col">
          <section class="panel badge">
            <div class="who">
              <fl-crest kind="nations" [id]="k.id" [name]="k.name" style="--crest-size: 56px" />
              <div class="name">
                <h1 class="h">{{ k.name }}</h1>
                <div class="muted">{{ state.info()?.manager || 'You' }}@if (k.since) { <span> · since {{ day(k.since) }}</span> }</div>
              </div>
              <div class="rank">
                <div class="k">World rank</div>
                <div class="n val">{{ k.rank }}<i>{{ suffix(k.rank) }}</i></div>
              </div>
            </div>
            <div class="four">
              <div class="box"><span class="k tiny">Record</span><b class="n">{{ k.record.won }}-{{ k.record.drawn }}-{{ k.record.lost }}</b></div>
              <div class="box"><span class="k tiny">Goals</span><b class="n">{{ goals().for }}:{{ goals().against }}</b></div>
              <div class="box"><span class="k tiny">Ranking points</span><b class="n teal">{{ k.points }}</b></div>
              <div class="box"><span class="k tiny">Window</span><b class="n" [class.gold]="k.window">{{ k.window ?? 'Closed' }}</b></div>
            </div>
          </section>

          <section class="panel next">
            <div class="head-row"><span class="k">Next window</span>
              <span class="chip" [class.on]="k.window">{{ k.window ? 'Squad can be named now' : 'Squad locked until the window' }}</span></div>
            <div class="list">
              @for (m of coming(k); track m.id) {
                <div class="box fixture">
                  <span class="when"><b class="n">{{ dayOf(m.date) }}</b><small>{{ monthOf(m.date) }}</small></span>
                  <fl-crest kind="nations" [id]="opponentId(k, m)" [name]="opponent(k, m)" style="--crest-size: 24px" />
                  <span class="what"><b>{{ opponent(k, m) }}</b><small>{{ m.kind }} · {{ m.homeId === k.id ? 'home' : 'away' }}</small></span>
                  <span class="muted">{{ m.window }}</span>
                </div>
              } @empty { <p class="empty-state">Nothing in the diary.</p> }
            </div>
            @if (unplayed(); as m) {
              <button matButton="filled" (click)="play(m)">Play {{ opponent(k, m) }}</button>
            }
          </section>

          <section class="panel results">
            <div class="head-row"><span class="k">Recent results</span><span class="muted">{{ k.record.played }} played</span></div>
            <div class="list">
              @for (m of recent(k); track m.id) {
                <div class="result">
                  <span class="res" [class]="resultOf(k, m)">{{ resultOf(k, m) }}</span>
                  <span class="teams"><b>{{ m.home }} v {{ m.away }}</b><small>{{ m.kind }} · {{ day(m.date) }}</small></span>
                  <b class="n sc">{{ m.homeGoals }}–{{ m.awayGoals }}</b>
                </div>
              } @empty { <p class="empty-state">You have not played yet.</p> }
            </div>
          </section>
        </div>

        <!-- the side those you have named would make -->
        <section class="panel pitch-card">
          <div class="head-row">
            <span class="k">The side they would put out · {{ shape }}</span>
            <span class="spacer"></span>
            <span class="muted">{{ named() ? 'Team level' : 'If you named it today' }}</span><b class="n teal big">{{ teamLevel() }}</b>
          </div>
          <div class="pitch">
            <svg width="100%" height="100%" viewBox="0 0 100 140" preserveAspectRatio="none" aria-hidden="true">
              <g fill="none" stroke="rgba(255,255,255,.22)" stroke-width=".4">
                <rect x="3" y="3" width="94" height="134" /><line x1="3" y1="70" x2="97" y2="70" />
                <circle cx="50" cy="70" r="11" /><rect x="25" y="115" width="50" height="22" /><rect x="25" y="3" width="50" height="22" />
              </g>
            </svg>
            @for (p of eleven(); track p.id) {
              <div class="tok" [style.left.%]="p.x" [style.top.%]="p.y">
                <span class="n ovr" [style.--ring]="p.ring">{{ p.level }}</span>
                <span class="nm">{{ p.last }}</span>
                <span class="club">{{ p.club }}</span>
              </div>
            }
            @if (eleven().length === 0) {
              <p class="empty-state over">Nobody is available to pick.</p>
            }
          </div>
          <p class="note">{{ named()
            ? 'The eleven your staff would pick from the men you have named: the best of them in a ' + shape + ', nobody hurt or banned.'
            : 'No squad is named, so this is the side your staff would put out of everyone eligible today — a ' + shape + ', nobody hurt or banned.' }}</p>
        </section>

        <!-- everyone eligible, and who you take -->
        <section class="panel calls">
          <div class="head-row"><span class="k">Call-ups</span>
            <span class="n count" [class.over]="chosen().size > limit">{{ chosen().size }} / {{ limit }}</span></div>
          <div class="count-bar"><i [style.width.%]="Math.min(100, chosen().size / limit * 100)"></i></div>
          <div class="pool">
            @for (g of lines; track g) {
              @if (inLine(k.pool, g); as list) {
                @if (list.length) {
                  <span class="line-label">{{ g }}</span>
                  @for (p of list; track p.id) {
                    <button class="pl" [class.on]="chosen().has(p.id)" [class.out]="!p.available"
                            [disabled]="!p.available || !k.window" [attr.aria-pressed]="chosen().has(p.id)" (click)="toggle(p)">
                      <span class="pos">{{ p.position }}</span>
                      <span class="n lvl" [class]="'n lvl ' + band(p.level)">{{ p.level }}</span>
                      <span class="who"><b>{{ p.name }}</b>
                        <small>{{ p.available ? p.club + ' · ' + p.age : reason(p.unavailable) || 'unavailable' }}</small></span>
                      <span class="state" [title]="reason(p.unavailable)">{{ p.available ? '' : reasonTag(p.unavailable) || 'OUT' }}</span>
                      <span class="tick" [class.on]="chosen().has(p.id)">{{ chosen().has(p.id) ? '✓' : '' }}</span>
                    </button>
                  }
                }
              }
            }
            @if (k.pool.length === 0) { <p class="empty-state">Nobody is eligible.</p> }
          </div>
          <div class="acts">
            <button matButton [disabled]="!k.window" (click)="autoPick(k)">Auto-pick</button>
            <button matButton="filled" [disabled]="!k.window || chosen().size === 0" (click)="save()">Name the squad</button>
          </div>
        </section>
      </div>
    } @else {
      <div class="nat-screen empty">
        <section class="panel"><p class="muted">
          You manage no country. National jobs appear on the Jobs screen alongside the club ones.
        </p></section>
      </div>
    }
  `,
  styles: `
    .nat-screen { display: grid; grid-template-columns: 420px minmax(0, 1fr) 400px; gap: 18px; height: 100%; min-height: 0; }
    .nat-screen.empty { display: block; }
    .k { font: 600 11px var(--body-font); letter-spacing: .16em; text-transform: uppercase; color: var(--muted); }
    .k.tiny { font-size: 9px; }
    .h { font: 700 34px/1 var(--heading); margin: 0; }
    .spacer { flex: 1; }
    .teal { color: #6FE6D3; } .gold { color: var(--accent); }
    .head-row { display: flex; align-items: center; gap: 10px; }
    .head-row .muted { font-size: 12px; }
    .box { padding: 12px 14px; border-radius: 12px; background: rgba(255, 255, 255, .03); border: 1px solid var(--line); }
    .box b { display: block; font: 700 22px var(--heading); margin-top: 4px; }

    .nat-col { display: flex; flex-direction: column; gap: 18px; min-height: 0; }
    .badge { flex: none; background: linear-gradient(135deg, rgba(0, 87, 183, .3), var(--card-face) 55%); }
    .badge .who { display: flex; align-items: center; gap: 16px; }
    .badge .name { flex: 1; min-width: 0; }
    .badge .muted { font-size: 12px; margin-top: 5px; }
    .badge .rank { text-align: right; }
    .badge .rank .val { font: 700 34px var(--heading); color: var(--accent); }
    .badge .rank i { font-style: normal; font-size: 14px; color: var(--muted); }
    .four { display: grid; grid-template-columns: repeat(4, 1fr); gap: 10px; margin-top: 16px; }
    .four .box b { font-size: 18px; }

    .next { flex: none; gap: 12px; }
    .chip { font: 600 11px var(--body-font); padding: 4px 10px; border-radius: 6px;
      background: rgba(139, 124, 255, .15); color: #B3A8FF; margin-left: auto; }
    .chip.on { background: var(--accent-soft); color: var(--accent); }
    .list { display: flex; flex-direction: column; gap: 8px; min-height: 0; overflow-y: auto; }
    .fixture { display: grid; grid-template-columns: 50px 24px minmax(0, 1fr) auto; gap: 12px; align-items: center; }
    .fixture .when { text-align: center; }
    .fixture .when b { font-size: 22px; margin: 0; }
    .fixture .when small { font-size: 10px; color: var(--faint); }
    .fixture .what { min-width: 0; }
    .fixture .what b { display: block; font: 600 14px var(--body-font); margin: 0; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .fixture .what small { display: block; font-size: 11px; color: var(--faint); margin-top: 2px; }
    .fixture .muted { font-size: 11px; color: var(--faint); }

    .results { flex: 1; min-height: 0; gap: 10px; }
    .result { display: grid; grid-template-columns: 22px minmax(0, 1fr) auto; gap: 10px; align-items: center;
      padding: 7px 0; border-bottom: 1px solid var(--row-line); }
    .result .res { width: 22px; height: 22px; border-radius: 7px; display: grid; place-items: center;
      font: 700 11px var(--body-font); background: rgba(255, 255, 255, .07); color: var(--muted); }
    .result .res.W { background: rgba(61, 217, 193, .16); color: #6FE6D3; }
    .result .res.L { background: rgba(255, 107, 122, .16); color: #FF8C97; }
    .result .teams b { display: block; font-size: 13px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .result .teams small { display: block; font-size: 11px; color: var(--faint); }
    .result .sc { font-size: 16px; }

    /* ------------------------------------------------------------------------------ the pitch */
    .pitch-card { min-height: 0; }
    .pitch-card .big { font-size: 24px; }
    .pitch { position: relative; flex: 1; min-height: 0; margin-top: 12px; border-radius: 14px; overflow: hidden;
      background: repeating-linear-gradient(180deg, #11301F 0 64px, #133621 64px 128px); }
    .pitch svg { position: absolute; inset: 0; }
    .tok { position: absolute; transform: translate(-50%, -50%); display: flex; flex-direction: column; align-items: center; gap: 4px; }
    .tok .ovr { width: 46px; height: 46px; border-radius: 50%; display: grid; place-items: center; font-size: 17px;
      background: linear-gradient(180deg, #0B63CE, #003E8A); color: #FFD700;
      box-shadow: 0 0 0 3px var(--ring, rgba(245, 184, 61, .6)), 0 8px 16px rgba(0, 0, 0, .4); }
    .tok .nm { font: 600 12px var(--body-font); padding: 2px 8px; border-radius: 6px;
      background: rgba(7, 10, 18, .75); white-space: nowrap; }
    .tok .club { font-size: 10px; color: #B8C0CF; white-space: nowrap; }
    .empty-state.over { position: absolute; inset: 0; display: grid; place-items: center; text-align: center; }
    .note { margin: 10px 0 0; font-size: 11.5px; color: var(--faint); }

    /* -------------------------------------------------------------------------- the call-ups */
    .calls { min-height: 0; padding-left: 16px; padding-right: 16px; }
    .count { font: 700 20px var(--heading); margin-left: auto; }
    .count.over { color: var(--danger); }
    .count-bar { height: 6px; border-radius: 3px; background: rgba(255, 255, 255, .06); margin: 10px 2px 12px; }
    .count-bar i { display: block; height: 100%; border-radius: 3px; background: linear-gradient(90deg, #0057B7, #FFD700); }
    .pool { flex: 1; min-height: 0; overflow-y: auto; display: flex; flex-direction: column; gap: 2px; }
    .line-label { margin: 10px 0 2px; font: 600 9px var(--body-font); letter-spacing: .14em;
      text-transform: uppercase; color: var(--faint); }
    .pl { display: grid; grid-template-columns: 30px 40px minmax(0, 1fr) 48px 22px; align-items: center; gap: 10px;
      padding: 5px 10px; border: 0; border-radius: 9px; background: transparent; color: var(--text);
      font: inherit; text-align: left; cursor: pointer; width: 100%; }
    .pl:not(:disabled):hover { background: var(--hover); }
    .pl:disabled { cursor: default; opacity: .45; }
    .pl.on { background: rgba(0, 87, 183, .16); }
    .pl .pos { font: 700 10px var(--body-font); color: var(--faint); }
    .pl .lvl { text-align: center; padding: 3px 0; border-radius: 6px; font-size: 14px;
      background: rgba(255, 255, 255, .07); color: var(--muted); }
    .pl .lvl.good { background: rgba(61, 217, 193, .16); color: #6FE6D3; }
    .pl .lvl.fair { background: rgba(245, 184, 61, .16); color: #F5B83D; }
    .pl .lvl.poor { background: rgba(255, 162, 122, .16); color: #FFA27A; }
    .pl .who { min-width: 0; }
    .pl .who b { display: block; font-size: 13px; font-weight: 600; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .pl .who small { display: block; font-size: 10px; color: var(--faint); }
    .pl .state { font: 700 8px var(--body-font); letter-spacing: .08em; color: var(--danger); text-align: right; }
    .pl .tick { width: 20px; height: 20px; border-radius: 6px; display: grid; place-items: center;
      font: 700 12px var(--body-font); background: rgba(255, 255, 255, .08); color: #1A1205; }
    .pl .tick.on { background: var(--accent); }
    .acts { display: flex; gap: 10px; padding-top: 12px; }
    .acts button { flex: 1; }
  `,
})
export class CountryPage extends CareerPage {
  protected override readonly hints = 'A Pick · X Name the squad';
  protected readonly Math = Math;
  /** How many a national squad may hold (CareerGame.Internationals). */
  protected readonly limit = 23;
  protected readonly shape = '4-3-3';
  protected readonly country = signal<CountryView | null>(null);
  protected readonly chosen = signal<Set<number>>(new Set());
  protected readonly lines = ['Goalkeepers', 'Defenders', 'Midfielders', 'Forwards'];


  /** What the country has scored and let in, over the internationals it has played. */
  protected readonly goals = computed(() => {
    const k = this.country();
    if (!k) return { for: 0, against: 0 };
    return k.matches.filter(m => m.homeGoals !== null).reduce((n, m) => {
      const home = m.homeId === k.id;
      return { for: n.for + (home ? m.homeGoals! : m.awayGoals!), against: n.against + (home ? m.awayGoals! : m.homeGoals!) };
    }, { for: 0, against: 0 });
  });

  /** The internationals still to be played, soonest first. */
  protected coming(k: CountryView): International[] {
    return k.matches.filter(m => m.homeGoals === null).slice(0, 4);
  }

  protected opponent(k: CountryView, m: International) {
    return m.homeId === k.id ? m.away : m.home;
  }

  protected opponentId(k: CountryView, m: International) {
    return m.homeId === k.id ? m.awayId : m.homeId;
  }

  protected dayOf(iso: string) {
    return new Date(iso + 'T12:00:00').getDate();
  }

  protected monthOf(iso: string) {
    return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { month: 'short' }).toUpperCase();
  }

  /** How a level reads on a chip: good, fair, or the rest. */
  protected band(level: number) {
    return level >= 76 ? 'good' : level >= 70 ? 'fair' : 'poor';
  }

  /**
   * The eleven the staff would put out of the men you have named: the best of each line in a
   * 4-3-3. It is read off the squad rather than kept anywhere — a country has no saved line-up,
   * and the side that plays is picked when the match is.
   */
  private readonly SLOTS: { line: string; x: number; y: number }[] = [
    { line: 'Goalkeepers', x: 50, y: 91 },
    { line: 'Defenders', x: 18, y: 71 }, { line: 'Defenders', x: 38, y: 77 },
    { line: 'Defenders', x: 62, y: 77 }, { line: 'Defenders', x: 82, y: 71 },
    { line: 'Midfielders', x: 30, y: 51 }, { line: 'Midfielders', x: 50, y: 57 }, { line: 'Midfielders', x: 70, y: 51 },
    { line: 'Forwards', x: 20, y: 26 }, { line: 'Forwards', x: 50, y: 19 }, { line: 'Forwards', x: 80, y: 26 },
  ];

  protected readonly eleven = computed(() => {
    const k = this.country();
    if (!k) return [];
    // with a squad named it is the best of those men; with none it is the best of everyone
    // eligible, which is the side that would go out if the window opened today
    const picked = this.chosen();
    const pool = k.pool.filter(p => p.available && (picked.size === 0 || picked.has(p.id)))
      .sort((a, b) => b.level - a.level);
    const used = new Set<number>();
    const out: { id: number; last: string; club: string; level: number; x: number; y: number; ring: string }[] = [];
    for (const slot of this.SLOTS) {
      const man = pool.find(p => p.line === slot.line && !used.has(p.id))
        ?? pool.find(p => !used.has(p.id));
      if (!man) continue;
      used.add(man.id);
      const words = man.name.split(' ');
      out.push({
        id: man.id, last: words[words.length - 1], club: man.club, level: man.level,
        x: slot.x, y: slot.y,
        ring: man.level >= 80 ? 'rgba(61, 217, 193, .7)' : 'rgba(245, 184, 61, .6)',
      });
    }
    return out;
  });

  /** Whether a squad has actually been named, which is what the pitch is read against. */
  protected readonly named = computed(() => this.chosen().size > 0);

  protected readonly teamLevel = computed(() => {
    const xi = this.eleven();
    return xi.length ? Math.round(xi.reduce((n, p) => n + p.level, 0) / xi.length) : 0;
  });

  /** The squad the staff would name: the best of each line, up to the 23 a country may take. */
  protected autoPick(k: CountryView) {
    const want: Record<string, number> = { Goalkeepers: 3, Defenders: 8, Midfielders: 7, Forwards: 5 };
    const picked = new Set<number>();
    for (const line of this.lines) {
      const men = k.pool.filter(p => p.line === line && p.available).sort((a, b) => b.level - a.level);
      for (const p of men.slice(0, want[line] ?? 0)) picked.add(p.id);
    }
    // whatever is left over goes to the best men still standing
    const rest = k.pool.filter(p => p.available && !picked.has(p.id)).sort((a, b) => b.level - a.level);
    for (const p of rest) {
      if (picked.size >= this.limit) break;
      picked.add(p.id);
    }
    this.chosen.set(picked);
  }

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
  protected readonly day = day;
  protected readonly reason = reason;
  protected readonly reasonTag = reasonTag;

  protected readonly unplayed = computed(() => this.country()?.matches.find(m => m.homeGoals === null) ?? null);

  protected override async load() {
    const k = await this.api.country();
    this.country.set(k);
    this.chosen.set(new Set(k?.picked ?? []));
  }

  protected override primary() {
    if (this.country()?.window) void this.save();
  }

  protected toggle(p: NationalPlayer) {
    if (!p.available) return;
    this.chosen.update(set => {
      const next = new Set(set);
      if (next.has(p.id)) next.delete(p.id);
      else if (next.size < this.limit) next.add(p.id);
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
