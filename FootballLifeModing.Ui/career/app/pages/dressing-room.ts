import { Component, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { day } from '../core/format';
import { DressingRoomPlayer, PromiseView } from '../core/models';
import { BetweenJobs } from '../shared/between-jobs';
import { CareerPage } from '../shared/career-page';

/** The standings a player can have, in the order the room is read: the men who play first. */
const STANDINGS: { id: string; label: string }[] = [
  { id: 'key', label: 'Key players' },
  { id: 'regular', label: 'Regulars' },
  { id: 'rotation', label: 'Rotation' },
  { id: 'backup', label: 'Backups' },
  { id: 'youth', label: 'Youth' },
];

type Filter = 'all' | 'attention' | 'under';

/** The two lines on every morale bar: below 30 he says so, 65 is settled (docs/dressing-room.md). */
const ASKS = 30;
const SETTLED = 65;

/** A playing-time promise is kept at 80% of the minutes his standing expects (CareerGame.Promises). */
const KEPT_AT = 0.8;

/**
 * What your players feel about being here, and what you have told them
 * (FootballLifeModing.Engine/CareerGame.Dressing.cs, docs/dressing-room.md).
 *
 * Read from the top down: how the room is, who is waiting on an answer — answered right there,
 * without having to find his row first — and then the squad by standing, least happy first, with
 * morale and minutes drawn as bars against the lines that matter. The man you pick and the promises
 * you have made sit beside the list, so nothing is a tab away.
 */
@Component({
  selector: 'fl-dressing-room',
  imports: [BetweenJobs, RouterLink],
  template: `
    @if (state.info()?.managing === false) {
      <div class="screen no-tabs"><fl-between-jobs what="A dressing room" /></div>
    } @else {
    <div class="scroll-all dr">

      <!-- the room at a glance -->
      <section class="panel room">
        <div class="gauge">
          <div class="k">Room morale <span>{{ all().length }} players</span></div>
          <div class="big"><b class="n">{{ morale() }}</b><span>{{ cap(mood()) }}</span></div>
          <div class="track wide"><i class="fill" [style.width.%]="morale()" [style.background]="tone(morale())"></i>
            <i class="tick dim" [style.left.%]="asks"></i><i class="tick" [style.left.%]="settled"></i></div>
          <div class="scale"><span [style.left.%]="asks">30 · asks to leave</span><span [style.left.%]="settled">65 · settled</span></div>
          <p>{{ summary() }}</p>
        </div>
        <div class="tiles">
          <button type="button" (click)="pickFirstAsked()">
            <span class="k">Waiting on you</span>
            <b class="n" [class.bad]="asked().length > 0">{{ asked().length }}</b>
            <small>{{ asked().length ? names(asked()) + ' asked for a move' : 'Nobody has asked for anything' }}</small>
          </button>
          <button type="button" (click)="setFilter('attention')">
            <span class="k">Unhappy</span>
            <b class="n" [class.warn]="unhappy().length > 0">{{ unhappy().length }}</b>
            <small>Below 45 — close to saying so</small>
          </button>
          <button type="button" (click)="setFilter('under')">
            <span class="k">Under-played</span>
            <b class="n">{{ under().length }}</b>
            <small>Under 80% of the minutes they expect</small>
          </button>
          <button type="button" (click)="pickFirstPromise()">
            <span class="k">Promises</span>
            <b class="n">{{ open().length }}</b>
            <small>{{ nextDue() }}</small>
          </button>
        </div>
      </section>

      <div class="cols">
        <div class="main">

          <!-- waiting on you: answered here, no row to pick first -->
          @for (p of asked(); track p.id) {
            <section class="panel ask">
              <div class="ask-head"><span class="k">Waiting on your answer</span></div>
              <div class="ask-body">
                <div class="who">
                  <div class="name"><span class="pos">{{ p.position }}</span>
                    <span><b>{{ p.name }}</b><small>{{ p.age }} · level {{ p.level }} · {{ p.status }} · the staff call him {{ p.person }}</small></span>
                  </div>
                  <p>He has asked for a move, and he is waiting on your answer.</p>
                  <div class="bars">
                    <span>Morale</span>
                    <span class="track"><i class="fill" [style.width.%]="p.morale" [style.background]="tone(p.morale)"></i><i class="tick dim" [style.left.%]="asks"></i><i class="tick" [style.left.%]="settled"></i></span>
                    <span><b class="n">{{ p.morale }}</b> <em [style.color]="ink(p.morale)">{{ p.mood }}</em></span>
                    <span>Minutes</span>
                    <span class="track"><i class="fill" [style.width.%]="pct(p.share)" [style.background]="shareTone(p)"></i><i class="tick" [style.left.%]="pct(p.expected)"></i></span>
                    <span><b class="n">{{ pc(p.share) }}</b> <em>of {{ pc(p.expected) }}</em></span>
                  </div>
                </div>
                <div class="answers">
                  <button type="button" class="answer" [disabled]="state.busy()" (click)="refuse(p, 'playing_time')">
                    Stay, and you will play
                    <small>A promise: {{ pc(p.expected * keptAt) }} of the minutes within 90 days. Turning him down this way costs a third as much — he waits to see.</small>
                  </button>
                  <button type="button" class="answer" [disabled]="state.busy()" (click)="refuse(p, 'sell')">
                    Stay, you can go next window
                    <small>A promise: he is no longer yours when the next window closes. Kept +14 to his mood, broken −32.</small>
                  </button>
                  <button type="button" class="answer" [disabled]="state.busy()" (click)="grant(p)">
                    Let him go
                    <small>He settles at once, and the club listens to offers for him.</small>
                  </button>
                  <button type="button" class="answer plain" [disabled]="state.busy()" (click)="refuse(p)">
                    Simply no
                    <small>Costs him the most — the more he wanted it, the more it hurts.</small>
                  </button>
                </div>
              </div>
            </section>
          }

          <!-- the squad, by standing -->
          <section class="panel list">
            <div class="panel-head">
              <h2 class="title">The squad<span class="sub">by standing · least happy first</span></h2>
              <span class="spacer"></span>
              <button type="button" class="chip" [class.on]="filter() === 'all'" (click)="setFilter('all')">All <b>{{ all().length }}</b></button>
              <button type="button" class="chip" [class.on]="filter() === 'attention'" (click)="setFilter('attention')">Needs attention <b>{{ attention().length }}</b></button>
              <button type="button" class="chip" [class.on]="filter() === 'under'" (click)="setFilter('under')">Under-played <b>{{ under().length }}</b></button>
            </div>
            <div class="table">
              <div class="row head">
                <span>Player</span><span class="r">Lvl</span>
                <span>Morale <i>· 30 ¦ 65</i></span><span>Minutes <i>· tick = expects</i></span><span>The staff say</span>
              </div>
              @for (g of groups(); track g.id) {
                <button type="button" class="group" (click)="toggle(g.id)" [attr.aria-expanded]="g.open">
                  <svg viewBox="0 0 12 12" aria-hidden="true" [class.open]="g.open"><path d="M4 2l4 4-4 4" /></svg>
                  <b>{{ g.label }}</b>
                  <span class="muted">{{ g.count }} · expect {{ pc(g.expects) }} of the minutes</span>
                  <span class="spacer"></span>
                  <span class="muted">average morale</span>
                  <b class="n" [style.color]="ink(g.avg)">{{ g.avg }}</b>
                </button>
                @if (g.open) {
                  @for (p of g.rows; track p.id) {
                    <button type="button" class="row" [class.on]="p.id === picked()" (click)="picked.set(p.id)">
                      <span class="name"><span class="pos">{{ p.position }}</span><b>{{ p.name }}</b><span class="muted">{{ p.age }}</span>
                        @if (flag(p); as f) { <span class="flag" [class]="f.cls">{{ f.text }}</span> }
                      </span>
                      <span class="r n">{{ p.level }}</span>
                      <span class="bar">
                        <span class="track"><i class="fill" [style.width.%]="p.morale" [style.background]="tone(p.morale)"></i><i class="tick dim" [style.left.%]="asks"></i><i class="tick dim" [style.left.%]="settled"></i></span>
                        <b class="n v">{{ p.morale }}</b><em [style.color]="ink(p.morale)">{{ p.mood }}</em>
                      </span>
                      <span class="bar">
                        <span class="track"><i class="fill" [style.width.%]="pct(p.share)" [style.background]="shareTone(p)"></i><i class="tick" [style.left.%]="pct(p.expected)"></i></span>
                        <b class="n v">{{ pc(p.share) }}</b><em>of {{ pc(p.expected) }}</em>
                      </span>
                      <span class="muted">{{ p.person }}</span>
                    </button>
                  }
                }
              } @empty {
                <p class="note">Nobody here: every man is where he wants to be.</p>
              }
            </div>
          </section>
        </div>

        <aside class="side">
          <!-- the man you picked, beside the list rather than under it -->
          @if (selected(); as p) {
            <section class="panel pick">
              <div class="name"><span class="pos">{{ p.position }}</span>
                <span><b>{{ p.name }}</b><small>{{ p.age }} · level {{ p.level }} · {{ p.status }}</small></span>
              </div>
              <div class="pair">
                <div><span class="k">Morale</span><span><b class="n" [style.color]="ink(p.morale)">{{ p.morale }}</b><em [style.color]="ink(p.morale)">{{ p.mood }}</em></span></div>
                <div><span class="k">Minutes</span><span><b class="n">{{ pc(p.share) }}</b><em>expects {{ pc(p.expected) }}</em></span></div>
              </div>
              <div><span class="k">What it means</span><p>{{ reading(p) }}</p></div>
              <div><span class="k">The staff say</span><span class="chip info">{{ p.person }}</span></div>
              <div class="links">
                <a [routerLink]="['/squad']" [queryParams]="{ player: p.id }">Open in Squad</a>
                <a routerLink="/tactics">Tactics</a>
              </div>
            </section>
          }

          <!-- your word, on the same screen instead of a second tab -->
          <section class="panel word">
            <div class="panel-head">
              <h2 class="title">Your word<span class="sub">{{ open().length }} open · {{ kept() }} kept · {{ broken() }} broken</span></h2>
            </div>
            @for (w of open(); track w.id) {
              <button type="button" class="promise" (click)="picked.set(w.playerId)">
                <span class="line"><b>{{ w.player }}</b><span class="spacer"></span><span class="due">{{ left(w.due) }}</span></span>
                <span class="muted">{{ w.detail }}</span>
                @if (progress(w); as g) {
                  <span class="bar">
                    <span class="track"><i class="fill" [style.width.%]="pct(g.share)" [style.background]="g.ok ? 'var(--good)' : 'var(--warning)'"></i><i class="tick" [style.left.%]="pct(g.target)"></i></span>
                    <b class="n v">{{ pc(g.share) }}</b><em>needs {{ pc(g.target) }}</em>
                  </span>
                  <span [class]="g.ok ? 'ok' : 'off'">{{ g.ok ? 'On track to keep it.' : 'Off track: he needs more minutes before ' + date(w.due) + '.' }}</span>
                } @else {
                  <span class="muted">Due {{ date(w.due) }}</span>
                }
              </button>
            } @empty {
              <p class="note">You have promised nobody anything.</p>
            }
            @for (w of settledPromises(); track w.id) {
              <div class="past"><b>{{ w.player }}</b><span class="muted">{{ w.detail }}</span><span class="chip" [class.good]="w.status === 'kept'" [class.bad]="w.status === 'broken'">{{ w.status }}</span></div>
            }
            <p class="note">Judged on the day it falls due, whatever has happened since. Kept +14 to his mood, broken −32.</p>
          </section>
        </aside>
      </div>
    </div>
    }
  `,
  styles: `
    .dr { height: 100%; }
    .dr .k { font: 600 11px var(--body-font); letter-spacing: .12em; text-transform: uppercase; color: var(--faint); }
    .dr .n { font-family: var(--heading); font-weight: 700; font-variant-numeric: tabular-nums; }
    .dr .muted { color: var(--faint); }
    .dr .spacer { flex: 1; }
    .dr .note { margin: 10px 0 0; font-size: 12px; color: var(--faint); }
    .dr em { font-style: normal; font-size: 12px; color: var(--faint); }

    .track { display: block; position: relative; flex: 1; min-width: 60px; height: 8px; border-radius: 4px; background: rgba(255,255,255,.08); }
    .track.wide { flex: none; height: 10px; }
    .track .fill { position: absolute; inset: 0 auto 0 0; border-radius: 4px; max-width: 100%; }
    .track .tick { position: absolute; top: -3px; bottom: -3px; width: 2px; margin-left: -1px; border-radius: 1px; background: var(--text); }
    .track .tick.dim { background: rgba(255,255,255,.35); }
    .pos { display: inline-flex; justify-content: center; min-width: 40px; padding: 2px 6px; border-radius: 4px; background: var(--fill); color: var(--muted); font: 600 11px var(--body-font); letter-spacing: .04em; }

    /* the room */
    .room { display: flex; flex-direction: row; flex-wrap: wrap; padding: 0 !important; }
    .gauge { flex: 2 1 380px; display: flex; flex-direction: column; gap: 10px; padding: 18px 22px; border-right: 1px solid var(--line); }
    .gauge .k span { text-transform: none; letter-spacing: 0; font-weight: 400; margin-left: 8px; }
    .gauge .big { display: flex; align-items: baseline; gap: 14px; }
    .gauge .big b { font-size: 46px; line-height: 1; }
    .gauge .big span { font: 600 22px var(--heading); color: var(--muted); }
    .gauge .scale { position: relative; height: 16px; font-size: 11px; color: var(--faint); }
    .gauge .scale span { position: absolute; transform: translateX(-50%); white-space: nowrap; }
    .gauge p { margin: 0; font-size: 13px; line-height: 1.5; color: var(--muted); }
    .tiles { flex: 3 1 520px; display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); }
    .tiles button { display: flex; flex-direction: column; justify-content: space-between; gap: 8px; padding: 18px; border: 0; border-left: 1px solid var(--line); background: transparent; color: var(--text); text-align: left; cursor: pointer; font-family: var(--body-font); }
    .tiles button:hover, .tiles button:focus-visible { background: var(--hover); }
    .tiles b { font-size: 38px; line-height: 1; }
    .tiles b.bad { color: var(--pink); }
    .tiles b.warn { color: var(--accent-2); }
    .tiles small { font-size: 12px; line-height: 1.4; color: var(--muted); }

    .cols { display: flex; flex-wrap: wrap; gap: 14px; align-items: flex-start; }
    .main { flex: 999 1 640px; min-width: 0; display: flex; flex-direction: column; gap: 14px; }
    .side { flex: 1 1 340px; min-width: 0; display: flex; flex-direction: column; gap: 14px; }

    /* waiting on you */
    .ask { display: block; padding: 0 !important; border-color: rgba(255,92,108,.45) !important; }
    .ask-head { padding: 12px 18px; background: var(--danger-soft); }
    .ask-head .k { color: var(--pink); }
    .ask-body { display: flex; flex-wrap: wrap; gap: 22px; padding: 18px; }
    .who { flex: 1 1 260px; display: flex; flex-direction: column; gap: 12px; }
    .who p { margin: 0; font-size: 14px; color: var(--text-2); }
    .name { display: flex; align-items: center; gap: 12px; min-width: 0; }
    .name > span:last-child { display: flex; flex-direction: column; min-width: 0; }
    .name b { font: 700 22px/1.1 var(--heading); }
    .name small { font-size: 13px; color: var(--muted); }
    .bars { display: grid; grid-template-columns: 70px minmax(0, 1fr) 96px; gap: 8px 12px; align-items: center; font-size: 13px; color: var(--faint); }
    .bars b { font-size: 16px; color: var(--text); }
    .answers { flex: 2 1 380px; display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 10px; }
    .answer { display: flex; flex-direction: column; align-items: flex-start; gap: 4px; min-height: 64px; padding: 12px 14px; border-radius: 10px; border: 1px solid var(--line-strong); background: var(--panel-3); color: var(--text); font: 600 14px var(--body-font); text-align: left; cursor: pointer; }
    .answer:hover:not(:disabled), .answer:focus-visible { border-color: var(--accent-line); }
    .answer.plain { background: transparent; }
    .answer:disabled { opacity: .5; cursor: default; }
    .answer small { font-weight: 400; font-size: 12px; line-height: 1.4; color: var(--muted); }

    /* the list */
    .list { padding-bottom: 6px !important; }
    .list .chip { cursor: pointer; font-family: var(--body-font); }
    .list .chip b { margin-left: 4px; opacity: .8; }
    .list .chip.on { background: var(--accent-soft); border-color: var(--accent-line); color: var(--accent-2); }
    .table { overflow-x: auto; margin: 0 -18px; }
    .row { display: grid; grid-template-columns: minmax(220px, 2.2fr) 44px minmax(170px, 1.5fr) minmax(170px, 1.5fr) minmax(120px, 1fr); gap: 16px; align-items: center; width: 100%; min-width: 820px; min-height: 46px; padding: 6px 18px; border: 0; border-top: 1px solid var(--row-line); background: transparent; color: var(--text); text-align: left; font: 14px var(--body-font); cursor: pointer; }
    .row:hover, .row:focus-visible { background: var(--hover); }
    .row.on { background: var(--accent-soft); box-shadow: inset 3px 0 0 var(--accent); }
    .row.head { cursor: default; min-height: 34px; font: 600 11px var(--body-font); letter-spacing: .1em; text-transform: uppercase; color: var(--faint); }
    .row.head:hover { background: transparent; }
    .row.head i { font-style: normal; text-transform: none; letter-spacing: 0; font-weight: 400; }
    .row .r { text-align: right; }
    .row .name { gap: 10px; }
    .row .name b { font: 600 14px var(--body-font); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .bar { display: flex; align-items: center; gap: 10px; }
    .bar .v { width: 38px; text-align: right; font-size: 15px; }
    .bar em { width: 60px; }
    .flag { padding: 1px 6px; border-radius: 4px; font-size: 11px; font-weight: 600; white-space: nowrap; }
    .flag.bad { background: var(--danger-soft); color: var(--pink); }
    .flag.warn { background: var(--warning-soft); color: var(--accent-2); }
    .group { display: flex; align-items: center; gap: 12px; width: 100%; min-width: 820px; padding: 11px 18px; border: 0; border-top: 1px solid var(--line); background: var(--panel-head); color: var(--text); font: 13px var(--body-font); cursor: pointer; text-align: left; }
    .group:hover, .group:focus-visible { background: var(--hover); }
    .group svg { width: 12px; height: 12px; fill: none; stroke: var(--muted); stroke-width: 1.6; stroke-linecap: round; stroke-linejoin: round; transition: transform .15s; }
    .group svg.open { transform: rotate(90deg); }
    .group .n { font-size: 16px; }

    /* the side */
    .pick { display: flex; flex-direction: column; gap: 14px; }
    .pick .k { display: block; margin-bottom: 6px; }
    .pick p { margin: 0; font-size: 13px; line-height: 1.55; color: var(--text-2); }
    .pair { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 10px; }
    .pair > div { padding: 12px; border-radius: 10px; background: var(--inset); }
    .pair > div > span:last-child { display: flex; align-items: baseline; gap: 8px; }
    .pair b { font-size: 30px; }
    .links { display: flex; flex-wrap: wrap; gap: 8px; }
    .links a { display: inline-flex; align-items: center; height: 38px; padding: 0 14px; border-radius: 10px; border: 1px solid var(--line-strong); color: var(--text); text-decoration: none; font-weight: 500; }
    .links a:hover, .links a:focus-visible { border-color: var(--accent-line); }
    .promise { display: flex; flex-direction: column; gap: 8px; width: 100%; margin-bottom: 10px; padding: 12px 14px; border-radius: 10px; border: 1px solid transparent; background: var(--inset); color: var(--text); font: 13px var(--body-font); text-align: left; cursor: pointer; }
    .promise:hover, .promise:focus-visible { border-color: var(--accent-line); }
    .promise .line { display: flex; align-items: baseline; gap: 8px; }
    .promise .due { font-size: 12px; color: var(--accent-2); }
    .promise .ok { font-size: 12px; color: var(--good); }
    .promise .off { font-size: 12px; color: var(--pink); }
    .word h2.title { flex-wrap: wrap; row-gap: 4px; }
    .past { display: flex; align-items: center; gap: 10px; padding: 8px 0; border-top: 1px solid var(--row-line); font-size: 13px; }
    .past .muted { flex: 1; min-width: 0; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .past .chip { padding: 2px 10px; font-size: 12px; }
  `,
})
export class DressingRoomPage extends CareerPage {
  protected override readonly hints = 'A Open';
  private readonly route = inject(ActivatedRoute);

  protected readonly all = signal<DressingRoomPlayer[]>([]);
  protected readonly promises = signal<PromiseView[]>([]);
  protected readonly morale = signal(0);
  protected readonly mood = signal('');
  protected readonly picked = signal<number | null>(null);
  protected readonly filter = signal<Filter>('all');
  /** Groups folded away. Youth starts folded: a youth expects a twentieth of the minutes and is rarely the problem. */
  protected readonly closed = signal<Set<string>>(new Set(['youth']));

  protected readonly asks = ASKS;
  protected readonly settled = SETTLED;
  protected readonly keptAt = KEPT_AT;

  protected readonly asked = computed(() => this.all().filter(p => p.asked));
  protected readonly unhappy = computed(() => this.all().filter(p => p.morale < 45));
  protected readonly under = computed(() => this.all().filter(p => this.isUnder(p)));
  protected readonly attention = computed(() => this.all().filter(p => p.asked || p.unhappy || p.morale < 55));
  protected readonly open = computed(() => this.promises().filter(p => p.status === 'open'));
  protected readonly settledPromises = computed(() => this.promises().filter(p => p.status !== 'open').slice(0, 5));
  protected readonly kept = computed(() => this.promises().filter(p => p.status === 'kept').length);
  protected readonly broken = computed(() => this.promises().filter(p => p.status === 'broken').length);

  protected readonly selected = computed(() => this.all().find(p => p.id === this.picked()) ?? null);

  /** The squad by standing, least happy first in each, narrowed by the filter. */
  protected readonly groups = computed(() => {
    const keep = (p: DressingRoomPlayer) =>
      this.filter() === 'all' ? true : this.filter() === 'attention' ? this.attention().includes(p) : this.isUnder(p);
    // a standing the list doesn't know yet still gets a group, after the known ones
    const known = new Set(STANDINGS.map(s => s.id));
    const extra = [...new Set(this.all().map(p => p.status).filter(s => !known.has(s)))].map(id => ({ id, label: this.cap(id) }));
    return [...STANDINGS, ...extra].map(s => {
      const members = this.all().filter(p => p.status === s.id);
      const rows = members.filter(keep).sort((a, b) => a.morale - b.morale);
      const avg = members.length ? Math.round(members.reduce((t, p) => t + p.morale, 0) / members.length) : 0;
      return {
        id: s.id, label: s.label, rows, avg,
        count: `${members.length} ${members.length === 1 ? 'player' : 'players'}`,
        expects: members[0]?.expected ?? 0,
        // a filter opens every group it leaves something in: that is what you asked to see
        open: this.filter() !== 'all' || !this.closed().has(s.id),
      };
    }).filter(g => g.rows.length > 0);
  });

  /** One line under the gauge: where the trouble is, if there is any. */
  protected readonly summary = computed(() => {
    const under = this.under();
    if (this.all().length === 0) return '';
    if (under.length === 0) return 'Everybody is playing about what his standing expects.';
    const top = under.filter(p => p.status === 'key' || p.status === 'regular').length;
    return top > 0
      ? `${under.length} ${under.length === 1 ? 'man is' : 'men are'} playing well under what they expect — ${top} of them regulars or key players.`
      : `Your starters are getting their minutes. The trouble is on the fringe: ${under.length} ${under.length === 1 ? 'man has' : 'men have'} played well under what they expect.`;
  });

  protected readonly nextDue = computed(() => {
    const next = [...this.open()].sort((a, b) => a.due.localeCompare(b.due))[0];
    return next ? `Next due ${this.left(next.due)}` : 'None open';
  });

  // ------------------------------------------------------------------ reading

  protected readonly pc = (v: number) => `${Math.round(v * 100)}%`;
  protected readonly pct = (v: number) => Math.min(100, Math.max(0, v * 100));
  protected readonly date = (d: string) => day(d);
  protected cap(s: string) { return s ? s[0].toUpperCase() + s.slice(1) : s; }

  /** Played under 80% of what his standing expects — the line a playing-time promise is judged by. Youth aside. */
  private isUnder(p: DressingRoomPlayer) {
    return p.status !== 'youth' && p.share < p.expected * KEPT_AT;
  }

  /** A bar's colour by morale: red below 30, amber below 55, grey around settled, teal when happy. */
  protected tone(m: number) {
    return m < ASKS ? 'var(--loss)' : m < 55 ? 'var(--warning)' : m < 75 ? 'var(--faint)' : 'var(--good)';
  }

  /** The same, for words. */
  protected ink(m: number) {
    return m < ASKS ? 'var(--pink)' : m < 55 ? 'var(--accent-2)' : m < 75 ? 'var(--muted)' : 'var(--good)';
  }

  protected shareTone(p: DressingRoomPlayer) {
    return this.isUnder(p) ? 'var(--warning)' : 'var(--info)';
  }

  protected flag(p: DressingRoomPlayer): { text: string; cls: string } | null {
    if (p.asked) return { text: 'asked to leave', cls: 'flag bad' };
    if (p.morale < ASKS) return { text: 'below 30', cls: 'flag bad' };
    if (this.open().some(w => w.playerId === p.id)) return { text: 'promised', cls: 'flag warn' };
    return null;
  }

  protected reading(p: DressingRoomPlayer): string {
    const gap = Math.round((p.expected - p.share) * 100);
    if (p.asked) return `He has asked for a move and is waiting on your answer. He expects ${this.pc(p.expected)} of the minutes and has had ${this.pc(p.share)}.`;
    if (p.morale < ASKS) return `Below 30: he has said so. He hasn't asked for a move yet — you can't answer what he hasn't asked, but minutes would mend it.`;
    if (this.isUnder(p)) return `${gap} points short of the minutes his standing expects. Playing him mends it; his last five matches count as much as the season.`;
    if (p.morale >= 75) return `Getting at least the minutes he expects. A happy player plays a little above himself — up to half a level.`;
    return `Settled. Nothing to do: 65 changes nothing on the pitch.`;
  }

  protected names(ps: DressingRoomPlayer[]) {
    return ps.length === 1 ? ps[0].name : `${ps.length} players`;
  }

  /** "38 days left", "due today", "3 days late". */
  protected left(due: string) {
    const today = this.state.info()?.date;
    if (!today) return `due ${day(due)}`;
    const days = Math.round((Date.parse(due) - Date.parse(today)) / 86_400_000);
    return days > 1 ? `${days} days left` : days === 1 ? '1 day left' : days === 0 ? 'due today' : `${-days} days late`;
  }

  /** How a playing-time promise stands: his share against the 80% of what he expects it needs. */
  protected progress(w: PromiseView) {
    if (w.kind !== 'playing_time') return null;
    const p = this.all().find(x => x.id === w.playerId);
    if (!p) return null;
    const target = p.expected * KEPT_AT;
    return { share: p.share, target, ok: p.share >= target };
  }

  // ------------------------------------------------------------------ doing

  protected setFilter(f: Filter) { this.filter.set(f); }

  protected toggle(id: string) {
    if (this.filter() !== 'all') return;
    const s = new Set(this.closed());
    if (s.has(id)) s.delete(id); else s.add(id);
    this.closed.set(s);
  }

  protected pickFirstAsked() {
    const p = this.asked()[0];
    if (p) this.picked.set(p.id);
  }

  protected pickFirstPromise() {
    const w = [...this.open()].sort((a, b) => a.due.localeCompare(b.due))[0];
    if (w) this.picked.set(w.playerId);
  }

  protected async grant(p: DressingRoomPlayer) {
    if (await this.notify.guard(async () => this.notify.info((await this.api.grantRequest(p.id)).message))) {
      await this.state.changed();
    }
  }

  protected async refuse(p: DressingRoomPlayer, promise?: string) {
    if (await this.notify.guard(async () => this.notify.info((await this.api.refuseRequest(p.id, promise)).message))) {
      await this.state.changed();
    }
  }

  protected async load() {
    const [room, promises] = await Promise.all([this.api.dressingRoom(), this.api.promises()]);
    const players = room?.players ?? [];
    this.all.set(players);
    this.morale.set(room?.morale ?? 0);
    this.mood.set(room?.mood ?? '');
    this.promises.set(promises);
    // the one you had; on opening, the man the inbox sent you about (?player=); else whoever most needs you
    const asked = Number(this.route.snapshot.queryParamMap.get('player'));
    const keep = players.find(p => p.id === this.picked())
      ?? (this.picked() === null ? players.find(p => p.id === asked) : undefined)
      ?? players.find(p => p.asked)
      ?? [...players].sort((a, b) => a.morale - b.morale)[0];
    this.picked.set(keep?.id ?? null);
  }
}
