import { Component, computed, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { ratingClass } from '@ui/shared/data-list';
import { ordinal } from '../core/format';
import { INSTRUCTION_CHOICES, INSTRUCTION_SHORT, InstructionKey, Instructions, SquadRow, Tactics } from '../core/models';
import { BetweenJobs } from '../shared/between-jobs';
import { CareerPage } from '../shared/career-page';
import { PageHead } from '../shared/page-head';

/** The bench, gathered the way a team sheet gathers it. */
const GROUPS = ['Goalkeepers', 'Defenders', 'Midfielders', 'Forwards'];

/**
 * The formation and the XI on a pitch, the bench beside it and the instructions to its right.
 * Choose a place (A), then a player from the bench or another place to put there; the change is
 * saved at once and plays in the next match.
 */
@Component({
  selector: 'fl-tactics',
  imports: [MatButtonModule, BetweenJobs, PageHead],
  template: `
    @if (state.info()?.managing === false) {
      <fl-between-jobs what="Picking a side" />
    } @else if (t(); as t) {
      <div class="tactics-screen">
        <fl-page-head eyebrow="Team" heading="Squad & tactics"
                      text="Choose a place on the pitch, then the player to put there — from the bench, or another place to swap them.">
          <button matButton="filled" (click)="auto()">Pick the best XI</button>
        </fl-page-head>

        <div class="tactics">
          <!-- the XI -->
          <section class="panel xi rule-loss">
            <div class="panel-head">
              <h2 class="title">Starting XI<span class="sub">{{ t.formation }} · strength {{ t.strength }} · {{ ordinal(t.strengthRank) }} of {{ t.clubs }}</span></h2>
              <span class="spacer"></span>
              <span class="chip" [class.good]="complete()" [class.warn]="!complete()">{{ complete() ? 'Eleven named' : 'Places empty' }}</span>
            </div>

            <div class="formations">
              <span class="label">Formation</span>
              @for (f of t.formations; track f) {
                <button [class.on]="f === t.formation" (click)="formation(f)">{{ f }}</button>
              }
            </div>

            <div class="pitch">
              <div class="line half"></div><div class="circle"></div><div class="box top"></div><div class="box bottom"></div>
              <span class="attack">Attack →</span>
              @for (s of t.slots; track s.index) {
                <button class="slot" [class.selected]="slot() === s.index" [style.left.%]="s.x" [style.bottom.%]="s.y" (click)="pickSlot(s.index)">
                  <span class="ring" [class]="band(s.levelThere ?? 40)">
                    <i class="who">{{ s.player ? initials(s.player.name) : '—' }}</i>
                    <i class="ovr">{{ s.levelThere ?? '–' }}</i>
                  </span>
                  <b>{{ s.player ? surname(s.player.name) : 'Nobody' }}</b>
                  <small>{{ s.position }}@if (s.player && s.player.fitness < 85) { <em> · {{ s.player.fitness }}%</em> }</small>
                </button>
              }
            </div>
            <div class="key">
              <span><i class="b80"></i>76+</span><span><i class="b70"></i>70–75</span><span><i class="b60"></i>under 70</span>
              <span class="spacer"></span>
              <span class="muted">Click a place, then a player from the bench to swap them.</span>
            </div>
          </section>

          <!-- the bench -->
          <section class="panel bench rule-good">
            <div class="panel-head">
              <h2 class="title">Substitutes<span class="sub">{{ available() }} / {{ t.bench.length }} fit</span></h2>
            </div>
            <div class="bench-list">
              @for (g of groups; track g) {
                @if (inLine(g); as list) {
                  @if (list.length) {
                    <h3 class="section">{{ g }}</h3>
                    <div class="cards">
                      @for (p of list; track p.id) {
                        <button class="sub-card" [class.out]="p.unavailable" [disabled]="slot() === null || !!p.unavailable"
                                (click)="pickPlayer(p)" [title]="p.unavailable ?? 'Put him in the chosen place'">
                          <span class="who">{{ initials(p.name) }}</span>
                          <span class="body">
                            <b>{{ p.name }}</b>
                            <small>Lvl {{ p.level }} · age {{ p.age }}@if (p.fitness < 85) { · <em>{{ p.fitness }}%</em> }</small>
                            <span class="pills">
                              <i class="pos">{{ p.position }}</i>
                              <i class="rating" [class]="band(p.level)">{{ p.level }}</i>
                              @if (p.unavailable) { <i class="inj">{{ p.unavailable.startsWith('Banned') ? 'BAN' : 'INJ' }}</i> }
                            </span>
                          </span>
                        </button>
                      }
                    </div>
                  }
                }
              }
              @if (t.bench.length === 0) { <p class="empty-state">Everyone is in the eleven.</p> }
            </div>
          </section>

          <!-- the instructions -->
          <section class="panel my-tactics rule-warning">
            <div class="panel-head"><h2 class="title">My tactics</h2></div>

            <span class="label">Mentality</span>
            <div class="segments mentality">
              @for (c of short.mentality; track $index) {
                <button [class.on]="t.instructions.mentality === $index" [title]="choices.mentality[$index]"
                        (click)="set('mentality', $index)">{{ c }}</button>
              }
            </div>

            @for (k of meters; track k) {
              <div class="meter">
                <span class="name">{{ titles[k] }}</span>
                <b>{{ choices[k][t.instructions[k]] }}</b>
                <div class="ticks">
                  @for (c of short[k]; track $index) { <i [class.on]="$index <= t.instructions[k]"></i> }
                </div>
              </div>
              <div class="segments ghost">
                @for (c of short[k]; track $index) {
                  <button [class.on]="t.instructions[k] === $index" [title]="choices[k][$index]" (click)="set(k, $index)">{{ c }}</button>
                }
              </div>
            }

            <div class="pair">
              <div class="box-note">
                <span class="label">Build-up</span>
                <b>{{ choices.passing[t.instructions.passing] }}</b>
                <div class="segments ghost">
                  @for (c of short.passing; track $index) {
                    <button [class.on]="t.instructions.passing === $index" (click)="set('passing', $index)">{{ c }}</button>
                  }
                </div>
              </div>
              <button class="box-note toggle" [class.on]="t.instructions.counter" (click)="toggleCounter()">
                <span class="label">Counter-attack</span>
                <b>{{ t.instructions.counter ? 'On' : 'Off' }}</b>
                <small>Break fast when a team that has committed men forward loses the ball.</small>
              </button>
            </div>

            <h3 class="section">Shape</h3>
            <div class="shape">
              @for (s of t.shape; track s.label) {
                <div class="shape-bar"><span>{{ s.label }}</span><b>{{ s.value }}</b><i [style.width.%]="Math.min(100, s.value)"></i></div>
              }
            </div>

            <p class="note">Instructions move the match a little each: how many chances both sides get and how good they are, who
              keeps the ball, how quickly your players tire, and how many fouls you give away. Nothing here decides a match on its own.</p>
          </section>
        </div>
      </div>
    }
  `,
  styles: `
    .tactics-screen { display: flex; flex-direction: column; gap: 14px; height: 100%; min-height: 0; }
    .tactics { display: grid; grid-template-columns: minmax(0, 1fr) 300px 300px; gap: 14px; flex: 1; min-height: 0; }
    .spacer { flex: 1; }

    /* the XI */
    .xi { display: flex; flex-direction: column; min-height: 0; }
    .formations { display: flex; align-items: center; gap: 4px; margin-bottom: 10px; }
    .formations .label { margin-right: 6px; }
    .formations button { height: 28px; padding: 0 12px; border: 1px solid var(--line-strong); border-radius: 5px; background: var(--panel);
      color: var(--muted); font: 600 12.5px 'Barlow', sans-serif; cursor: pointer; }
    .formations button:hover { color: var(--text); }
    .formations button.on { background: #f2f5fb; border-color: transparent; color: #0d1738; font-weight: 700; }

    /* the artboards stripe the pitch down its length and draw the lines in a soft white */
    .pitch { position: relative; flex: 1; min-height: 300px; overflow: hidden;
      background: repeating-linear-gradient(90deg, #1e7a35 0 70px, #22863b 70px 140px); border: 2px solid var(--good); }
    .pitch .line.half { position: absolute; left: 22px; right: 22px; top: 50%; border-top: 2px solid #d9eedc; }
    .pitch .circle { position: absolute; left: 50%; top: 50%; width: 120px; height: 120px; margin: -60px 0 0 -60px;
      border: 2px solid #d9eedc; border-radius: 50%; }
    .pitch .box { position: absolute; left: 26%; right: 26%; height: 13%; border: 2px solid #d9eedc; }
    .pitch .box.top { top: 22px; border-top: 0; }
    .pitch .box.bottom { bottom: 22px; border-bottom: 0; }
    .attack { position: absolute; right: 30px; top: 30px; font: 700 11px 'Barlow', sans-serif; text-transform: uppercase;
      letter-spacing: .14em; color: #d9eedc; }

    .slot { position: absolute; transform: translate(-50%, 50%); display: flex; flex-direction: column; align-items: center;
      width: 120px; padding: 2px; border: 0; background: none; color: #fff; cursor: pointer; font: inherit; }
    .slot .ring { position: relative; display: grid; place-items: center; width: 52px; height: 52px; border-radius: 50%;
      background: var(--good); box-shadow: 0 4px 10px rgba(0, 0, 0, .35); }
    .slot .ring.b70 { background: var(--accent); }
    .slot .ring.b60 { background: var(--warning); }
    .slot .who { display: grid; place-items: center; width: 44px; height: 44px; border-radius: 50%; background: #1a2650;
      font: 800 14px 'Barlow', sans-serif; font-style: normal; color: #fff; }
    .slot .ovr { position: absolute; right: -10px; bottom: -6px; display: grid; place-items: center; width: 26px; height: 26px;
      border-radius: 50%; background: var(--inset); border: 2px solid #fff; font: 900 12px 'Barlow', sans-serif;
      font-style: normal; font-variant-numeric: tabular-nums; }
    .slot b { margin-top: 8px; font: 800 14px 'Barlow', sans-serif; max-width: 116px; overflow: hidden; text-overflow: ellipsis;
      white-space: nowrap; text-shadow: 0 1px 3px #000; }
    .slot small { font: 800 11px 'Barlow', sans-serif; color: #ff8c9c; text-shadow: 0 1px 2px #000; }
    .slot small em { font-style: normal; color: var(--accent); }
    .slot.selected .ring { box-shadow: 0 0 0 4px var(--accent), 0 4px 10px rgba(0, 0, 0, .35); }

    .key { display: flex; align-items: center; gap: 14px; margin-top: 9px; font-size: 11px; color: var(--muted); }
    .key span { display: flex; align-items: center; gap: 5px; }
    .key i { width: 10px; height: 10px; }
    .key .b80 { background: var(--good); } .key .b70 { background: var(--accent); } .key .b60 { background: var(--warning); }
    .key, .key span { color: var(--muted); }
    .key .spacer { flex: 1; }

    /* the bench */
    .bench { display: flex; flex-direction: column; min-height: 0; }
    .bench-list { overflow: auto; min-height: 0; }
    .bench .section:first-child { margin-top: 0; }
    .cards { display: flex; flex-direction: column; gap: 5px; }
    .sub-card { display: grid; grid-template-columns: 36px 1fr; gap: 9px; align-items: center; padding: 7px 8px; border: 1px solid var(--line);
      border-radius: 7px; background: var(--panel-2); color: var(--text); text-align: left; font: inherit; cursor: pointer; }
    .sub-card:not(:disabled):hover { border-color: var(--accent-line); background: var(--hover); }
    .sub-card:disabled { cursor: default; }
    .sub-card.out { opacity: .55; }
    .sub-card .who { display: grid; place-items: center; width: 36px; height: 36px; border-radius: 5px; background: #24305f;
      font: 700 12px 'Barlow', sans-serif; color: var(--muted); }
    .sub-card b { display: block; font-size: 12.5px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .sub-card small { display: block; font-size: 11px; color: var(--muted); }
    .sub-card small em { font-style: normal; color: var(--warning); }
    .sub-card .pills { display: flex; gap: 4px; margin-top: 4px; }
    .sub-card .pills i { font: 700 10px 'Barlow', sans-serif; font-style: normal; padding: 1px 5px; border-radius: 3px; }
    .sub-card .pos { background: #24305f; color: var(--muted); }
    .sub-card .inj { background: var(--danger-soft); color: var(--loss); }

    /* the instructions */
    .my-tactics { overflow: auto; }
    .segments { display: flex; gap: 3px; margin: 4px 0 12px; }
    .segments.mentality { display: grid; grid-template-columns: repeat(5, minmax(0, 1fr)); }
    .segments.mentality button { height: 32px; padding: 0 2px; font: 800 11px 'Barlow', sans-serif; font-style: normal; }
    .segments button { flex: 1; padding: 6px 2px; border: 1px solid var(--line); border-radius: 5px; background: var(--panel-2);
      color: var(--muted); font: 600 11px 'Barlow', sans-serif; cursor: pointer; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .segments button:hover { color: var(--text); }
    .segments button.on { background: var(--accent); border-color: transparent; color: var(--accent-ink); font-weight: 700; }
    .segments.ghost { margin: 3px 0 11px; }
    .segments.ghost button { padding: 4px 2px; font-size: 10.5px; }

    .meter { display: grid; grid-template-columns: 1fr auto; gap: 2px 8px; align-items: baseline; }
    .meter .name { font-size: 12.5px; color: var(--muted); }
    .meter b { font-size: 12.5px; }
    .meter .ticks { grid-column: 1 / -1; margin-top: 3px; }

    .pair { display: grid; grid-template-columns: 1fr 1fr; gap: 8px; margin-top: 4px; }
    .box-note { padding: 9px 11px; border: 1px solid var(--line); border-radius: 7px; background: var(--panel-2); text-align: left;
      color: var(--text); font: inherit; }
    .box-note b { display: block; margin-top: 2px; font: italic 700 15px var(--heading); }
    .box-note small { display: block; margin-top: 4px; font-size: 10.5px; color: var(--muted); line-height: 1.35; }
    .toggle { cursor: pointer; }
    .toggle.on { border-color: var(--accent-line); background: var(--accent-soft); }
    .toggle.on b { color: var(--accent); }

    .shape { display: flex; flex-direction: column; gap: 4px; }
    .shape-bar { position: relative; display: grid; grid-template-columns: 1fr auto; align-items: center; padding: 4px 9px;
      border-radius: 5px; background: var(--panel-2); font-size: 11.5px; overflow: hidden; }
    .shape-bar span, .shape-bar b { position: relative; z-index: 1; }
    .shape-bar i { position: absolute; inset: 0 auto 0 0; background: var(--accent-soft); }

    @media (max-width: 1400px) {
      .tactics { grid-template-columns: minmax(0, 1fr) 270px; }
      .my-tactics { grid-column: 1 / -1; }
    }
  `,
})
export class TacticsPage extends CareerPage {
  protected override readonly hints = 'A Choose · X Best XI';
  protected readonly t = signal<Tactics | null>(null);
  protected readonly slot = signal<number | null>(null);
  protected readonly ordinal = ordinal;
  protected readonly Math = Math;
  protected readonly groups = GROUPS;
  protected readonly choices = INSTRUCTION_CHOICES;
  protected readonly short = INSTRUCTION_SHORT;
  protected readonly meters: InstructionKey[] = ['pressing', 'width', 'line', 'tempo'];
  protected readonly titles: Record<InstructionKey, string> = {
    mentality: 'Mentality', pressing: 'Pressing', line: 'Defensive line', tempo: 'Tempo', width: 'Width', passing: 'Build-up',
  };

  /** Which of the three bands a level is in, for the ring round a disc and the bench pill. */
  protected readonly band = (v: number) => (v >= 76 ? 'b80' : v >= 70 ? 'b70' : 'b60');
  protected readonly complete = computed(() => this.t()?.slots.every(s => s.player) ?? false);
  protected readonly available = computed(() => this.t()?.bench.filter(p => !p.unavailable).length ?? 0);

  protected inLine(line: string): SquadRow[] {
    return this.t()?.bench.filter(p => p.line === line) ?? [];
  }

  protected surname(name: string): string {
    return name.split(' ').pop() ?? name;
  }

  protected initials(name: string): string {
    const words = name.split(' ').filter(w => w.length > 1);
    return (words.length > 1 ? words[0][0] + words[words.length - 1][0] : name.slice(0, 2)).toUpperCase();
  }

  protected async set(key: InstructionKey, value: number) {
    await this.instructions({ ...this.t()!.instructions, [key]: value });
  }

  protected async toggleCounter() {
    const i = this.t()!.instructions;
    await this.instructions({ ...i, counter: !i.counter });
  }

  private async instructions(i: Instructions) {
    await this.notify.guard(async () => this.t.set(await this.api.setInstructions(i)));
  }

  protected async load() {
    this.t.set(await this.api.tactics());
  }

  private ids(): (number | null)[] {
    return this.t()?.slots.map(s => s.player?.id ?? null) ?? [];
  }

  private async save(formation: string, players: (number | null)[]) {
    await this.notify.guard(async () => this.t.set(await this.api.setTactics(formation, players)));
    this.slot.set(null);
  }

  protected async formation(f: string) {
    await this.save(f, this.ids());
  }

  protected async auto() {
    await this.notify.guard(async () => this.t.set(await this.api.autoPick(this.t()?.formation)));
    this.slot.set(null);
  }

  protected override primary() {
    void this.auto();
  }

  /** A place: choose it, or swap it with the place already chosen. */
  protected async pickSlot(i: number) {
    const chosen = this.slot();
    if (chosen === null || chosen === i) {
      this.slot.set(chosen === i ? null : i);
      return;
    }
    const ids = this.ids();
    [ids[chosen], ids[i]] = [ids[i], ids[chosen]];
    await this.save(this.t()!.formation, ids);
  }

  protected async pickPlayer(p: SquadRow) {
    const chosen = this.slot();
    if (chosen === null) return;
    const ids = this.ids();
    ids[chosen] = p.id;
    await this.save(this.t()!.formation, ids);
  }
}
