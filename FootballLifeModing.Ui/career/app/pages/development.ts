import { Component, computed, effect, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatSelectModule } from '@angular/material/select';
import { ratingClass } from '@ui/shared/data-list';
import { money } from '../core/format';
import { PlayerCard, SquadRow, StaffMember, StaffScreen, TrainingPlayer, TrainingView } from '../core/models';
import { BetweenJobs } from '../shared/between-jobs';
import { CareerPage } from '../shared/career-page';
import { PageHead } from '../shared/page-head';
import { TabBar } from '../shared/tab-bar';

/**
 * How the squad is worked and who works it (docs/training-and-staff.md): the training plan and
 * each player's own focus, the squad seen by age, and the staff you employ and can hire.
 */
@Component({
  selector: 'fl-development',
  imports: [BetweenJobs, FormsModule, MatButtonModule, MatFormFieldModule, MatSelectModule, PageHead, TabBar],
  template: `
    <div class="screen dev">
      <fl-page-head eyebrow="Team" heading="Development" tone="good"
                    text="What the squad works at, what each player works at, and who coaches them." />

      @if (state.info()?.managing === false) {
        <fl-between-jobs what="Training and staff" />
      } @else {
        @if (training(); as t) {
          <div class="banner">
            <i></i>
            <p><b>The squad is working at {{ title(t.emphasis).toLowerCase() }}, {{ title(t.intensity).toLowerCase() }}.</b>
              Players get back {{ t.recovery }} fitness a day, and there is about a {{ t.injuryRisk }}% chance each week that one of
              them is hurt in training. They grow on 1 January and 30 June.</p>
            <span class="spacer"></span>
            <span class="chip" [class.warn]="t.injuryRisk >= 8">Injury risk {{ t.injuryRisk }}%</span>
          </div>
        }

        <div class="row-2">
          <fl-tab-bar [tabs]="tabs" [selected]="tab()" (pick)="selectTab($event)" />
          <div class="tiles inline compact">
            <div class="tile"><span>Players</span><b>{{ squad().length }}</b></div>
            <div class="tile rule-good"><span>Gained</span><b>{{ gained() }}</b><small>this season</small></div>
            <div class="tile rule-loss"><span>Declined</span><b>{{ declined() }}</b><small>this season</small></div>
            <div class="tile rule-warning"><span>Unavailable</span><b>{{ hurt() }}</b></div>
            @if (training(); as t) { <div class="tile rule-info"><span>Coaching</span><b>{{ t.coaching }}</b><small>assistant {{ t.assistant }}</small></div> }
          </div>
        </div>

        @switch (tab()) {
          @case (0) {
            <div class="split">
              <section class="panel list rule-loss">
                <div class="panel-head"><h2 class="title">Players & training<span class="sub">{{ plan().length }}</span></h2></div>
                <div class="scroller">
                  <div class="head-row"><span>Player</span><span class="c">Pos</span><span class="c">Lvl</span><span class="c">±</span><span>Works at</span></div>
                  @for (p of plan(); track p.id) {
                    <button class="player-row" [class.on]="p.id === chosen()?.id" (click)="pick(p.id)">
                      <span class="name"><b>{{ p.name }}</b><small>{{ p.age }} y@if (p.potential) { · potential {{ p.potential }} }</small></span>
                      <span class="c pos">{{ p.position }}</span>
                      <span class="c"><i class="rating" [class]="rating(p.level)">{{ p.level }}</i></span>
                      <span class="c change" [class.up]="change(p.id) > 0" [class.down]="change(p.id) < 0">{{ change(p.id) > 0 ? '+' : '' }}{{ change(p.id) || '·' }}</span>
                      <span class="focus">{{ title(p.focus) }}</span>
                    </button>
                  }
                </div>
              </section>

              <section class="panel scroll detail">
                @if (chosen(); as p) {
                  <div class="who">
                    <span class="avatar">{{ initials(p.name) }}</span>
                    <div>
                      <h2 class="title big">{{ p.name }}</h2>
                      <p class="muted">{{ p.position }} · {{ p.age }} years old@if (p.potential) { · potential {{ p.potential }} }</p>
                    </div>
                    <span class="spacer"></span>
                    <span class="rating big" [class]="rating(p.level)">{{ p.level }}</span>
                  </div>

                  @if (row(p.id); as r) {
                    <div class="tiles">
                      <div class="tile"><span>Form</span><b>{{ r.form.toFixed(1) }}</b></div>
                      <div class="tile"><span>This season</span><b [class.good]="r.levelChange > 0">{{ r.levelChange > 0 ? '+' : '' }}{{ r.levelChange }}</b></div>
                      <div class="tile"><span>Fitness</span><b [class.bad]="r.fitness < 80">{{ r.fitness }}%</b></div>
                      <div class="tile"><span>Minutes</span><b>{{ r.minutes }}</b><small>{{ r.apps }} apps</small></div>
                    </div>
                  }

                  <h3 class="section">Training plan</h3>
                  @if (training(); as t) {
                    <div class="plan">
                      <mat-form-field subscriptSizing="dynamic"><mat-label>His own focus</mat-label>
                        <mat-select [ngModel]="p.focus" (ngModelChange)="setFocus(p.id, $event)">
                          @for (f of t.focuses; track f) { <mat-option [value]="f">{{ title(f) }}</mat-option> }
                        </mat-select>
                      </mat-form-field>
                      <mat-form-field subscriptSizing="dynamic"><mat-label>The squad works at</mat-label>
                        <mat-select [ngModel]="t.emphasis" (ngModelChange)="setPlan($event, t.intensity)">
                          @for (e of t.emphases; track e) { <mat-option [value]="e">{{ title(e) }}</mat-option> }
                        </mat-select>
                      </mat-form-field>
                      <mat-form-field subscriptSizing="dynamic"><mat-label>How hard</mat-label>
                        <mat-select [ngModel]="t.intensity" (ngModelChange)="setPlan(t.emphasis, $event)">
                          @for (i of t.intensities; track i) { <mat-option [value]="i">{{ title(i) }}</mat-option> }
                        </mat-select>
                      </mat-form-field>
                    </div>

                    <h3 class="section">Who is coaching him</h3>
                    <div class="tiles">
                      <div class="tile"><span>Coaching</span><b>{{ t.coaching }}</b></div>
                      <div class="tile"><span>Goalkeeping</span><b>{{ t.goalkeeping }}</b></div>
                      <div class="tile"><span>Fitness</span><b>{{ t.fitness }}</b></div>
                      <div class="tile"><span>Physio</span><b>{{ t.physio }}</b></div>
                      <div class="tile"><span>Youth</span><b>{{ t.youth }}</b></div>
                      <div class="tile"><span>Assistant</span><b>{{ t.assistant }}</b></div>
                    </div>
                  }
                  @if (attributes().length) {
                    <h3 class="section">Attributes</h3>
                    <div class="attr-groups">
                      @for (g of attributes(); track g.name) {
                        <section class="attr-group">
                          <h4 [style.background]="g.colour">{{ g.name }}</h4>
                          @for (a of g.rows; track a.label) {
                            <div class="attr">
                              <span>{{ a.label }}</span>
                              <span class="meter"><i [style.width.%]="a.value" [style.background]="a.colour"></i></span>
                              <b>{{ a.value }}</b>
                            </div>
                          }
                        </section>
                      }
                    </div>
                  }

                  <p class="note">The young grow towards their potential, the more they play and the better they are coached. From about
                    30 they decline, and good coaching slows that too. An ability is what FL26 itself holds for him, 40 to 99.</p>
                } @else {
                  <p class="empty-state">Pick a player to see how he is being brought on.</p>
                }
              </section>
            </div>
          }

          @case (1) {
            <div class="grid-2">
              <section class="panel">
                <div class="panel-head"><h2 class="title">Progress this season</h2></div>
                @for (p of progress(); track p.id) {
                  <div class="prog"><span class="rating" [class]="rating(p.level)">{{ p.level }}</span><b>{{ p.name }}</b>
                    <span class="muted">{{ p.position }} · {{ p.age }}{{ p.potential ? ' · potential ' + p.potential : '' }}</span>
                    <span class="change" [class.up]="p.levelChange > 0" [class.down]="p.levelChange < 0">{{ p.levelChange > 0 ? '+' : '' }}{{ p.levelChange }}</span></div>
                } @empty { <p class="empty-state">No players.</p> }
              </section>
              <section class="panel">
                <div class="panel-head"><h2 class="title">Squad by age</h2></div>
                @for (g of ages(); track g.label) {
                  <div class="age"><b>{{ g.label }}</b>
                    <div class="bar"><i [style.width.%]="squad().length ? g.count / squad().length * 100 : 0"></i></div>
                    <span class="muted">{{ g.count }}</span></div>
                }
                <h3 class="section">Youth academy</h3>
                <ul class="planned">
                  <li><b>A yearly intake</b> of youngsters, written into the world like any player</li>
                  <li><b>Development plans</b> with milestones: "ready for first-team minutes by 19"</li>
                  <li><b>U18 and U21 squads</b> playing their own matches</li>
                </ul>
                <p class="note">Your head of youth already decides how good the players your club brings through are, and gives anyone
                  21 or under extra growth.</p>
              </section>
            </div>
          }

          @case (2) {
            <div class="grid-2">
              <section class="panel">
                <div class="panel-head"><h2 class="title">Your staff</h2></div>
                @if (staff(); as s) {
                  @for (r of s.roles; track r.role) {
                    <div class="role"><b>{{ r.title }}</b>
                      <span class="muted">{{ r.what }}</span>
                      <span class="rating" [class]="rating(r.effective)">{{ r.effective }}</span>
                      <span class="muted count">{{ r.have }} / {{ r.room }}</span></div>
                  }
                  <h3 class="section">Employed</h3>
                  @for (m of s.mine; track m.id) {
                    <div class="staff-row">
                      <span class="rating" [class]="rating(m.quality)">{{ m.quality }}</span>
                      <b>{{ m.name }}</b>
                      <span class="muted">{{ m.title }} · {{ m.age }} · {{ money(m.wage) }}/wk{{ m.contractEnds ? ' · until ' + m.contractEnds : '' }}</span>
                      <button matButton="outlined" class="danger-button" (click)="sack(m)">Sack</button>
                    </div>
                  } @empty { <p class="empty-state">You employ nobody. Hire someone from the market.</p> }
                }
              </section>
              <section class="panel scroll">
                <div class="panel-head"><h2 class="title">Out of work</h2></div>
                @if (staff(); as s) {
                  @for (m of s.market; track m.id) {
                    <div class="staff-row">
                      <span class="rating" [class]="rating(m.quality)">{{ m.quality }}</span>
                      <b>{{ m.name }}</b>
                      <span class="muted">{{ m.title }} · {{ m.age }} · {{ money(m.wage) }}/wk</span>
                      <button matButton="filled" (click)="hire(m)">Hire</button>
                    </div>
                  } @empty { <p class="empty-state">Nobody is looking for work.</p> }
                }
              </section>
            </div>
          }
        }
      }
    </div>
  `,
  styles: `
    .dev { grid-template-rows: auto auto auto 1fr; }
    .spacer { flex: 1; }

    .banner { display: flex; align-items: center; gap: 12px; padding: 10px 14px; border: 1px solid var(--line);
      border-left: 3px solid var(--good); border-radius: 7px; background: var(--panel); }
    .banner i { width: 9px; height: 9px; border-radius: 2px; background: var(--good); flex: none; }
    .banner p { margin: 0; font-size: 12.5px; color: var(--muted); }
    .banner b { color: var(--text); }

    .row-2 { display: flex; align-items: flex-end; gap: 14px; flex-wrap: wrap; }
    .row-2 fl-tab-bar { flex: none; }
    .tiles.compact { flex: 1; grid-template-columns: repeat(auto-fit, minmax(150px, 1fr)); }

    .list { padding: 12px; background: #2a1028; border-color: #4a1e44; }
    .list .head-row { border-bottom-color: #4a1e44; }
    .scroller { overflow: auto; min-height: 0; }
    .head-row, .player-row { display: grid; grid-template-columns: 1fr 54px 48px 36px 128px; gap: 8px; align-items: center; }
    .head-row { padding: 0 8px 7px; border-bottom: 1px solid var(--line); font: 600 10px 'Barlow', sans-serif;
      text-transform: uppercase; letter-spacing: .1em; color: var(--faint); }
    .player-row { width: 100%; padding: 6px 8px; border: 0; border-bottom: 1px solid var(--line); background: none; color: var(--text);
      text-align: left; font: inherit; cursor: pointer; }
    .player-row:hover { background: var(--hover); }
    .player-row { border-bottom-color: #3a1836; }
    .player-row.on { background: #4a1e44; box-shadow: inset 4px 0 0 var(--accent); }
    .player-row .name b { display: block; font-size: 13px; font-weight: 600; }
    .player-row .name small { font-size: 11px; color: var(--muted); }
    .player-row .c { text-align: center; }
    .player-row .pos { color: var(--muted); font-size: 12px; }
    .player-row .focus { font-size: 12px; color: var(--muted); overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .change { font: 700 13px 'Barlow', sans-serif; color: var(--faint); }
    .change.up { color: var(--win); } .change.down { color: var(--loss); }

    .detail .who { display: flex; align-items: center; gap: 13px; margin-bottom: 14px; }
    .detail .avatar { display: grid; place-items: center; width: 54px; height: 54px; border-radius: 8px; background: #24305f;
      font: 700 19px 'Barlow', sans-serif; color: var(--muted); flex: none; }
    .detail h2.title.big { font: italic 700 30px/1 var(--heading); text-transform: uppercase; }
    .detail .muted { margin: 4px 0 0; font-size: 12.5px; }
    .detail .rating.big { min-width: 54px; height: 54px; border-radius: 9px; font-size: 26px; display: grid; place-items: center; }
    .plan { display: grid; grid-template-columns: repeat(auto-fit, minmax(170px, 1fr)); gap: 10px; }

    /* the artboard groups the abilities and gives each group a coloured header */
    .attr-groups { display: grid; grid-template-columns: repeat(auto-fit, minmax(250px, 1fr)); gap: 12px; }
    .attr-group { border: 1px solid var(--line-strong); }
    .attr-group h4 { margin: 0; padding: 7px 10px; font: italic 900 12px 'Barlow', sans-serif; letter-spacing: .08em;
      text-transform: uppercase; color: #fff; }
    .attr { display: grid; grid-template-columns: 1fr 70px 28px; gap: 8px; align-items: center; padding: 6px 10px;
      border-top: 1px solid var(--row-line); font-size: 13px; }
    .attr .meter { height: 5px; background: var(--line); display: flex; }
    .attr .meter i { display: block; height: 100%; }
    .attr b { text-align: right; font-variant-numeric: tabular-nums; }

    .prog { display: grid; grid-template-columns: 44px auto 1fr auto; gap: 12px; align-items: center; padding: 6px 0; border-bottom: 1px solid var(--line); }
    .age { display: grid; grid-template-columns: 96px 1fr 32px; gap: 10px; align-items: center; padding: 5px 0; }
    .age .muted { text-align: right; }
    .staff-row { display: grid; grid-template-columns: 44px auto 1fr auto; gap: 12px; align-items: center; padding: 6px 0; border-bottom: 1px solid var(--line); }
    .role { display: grid; grid-template-columns: 170px 1fr 44px 56px; gap: 12px; align-items: center; padding: 6px 0; border-bottom: 1px solid var(--line); }
    .role .count { text-align: right; }
  `,
})
export class DevelopmentPage extends CareerPage {
  protected override readonly tabs = ['Players & training', 'Squad by age', 'Coaching staff'];
  protected override readonly hints = 'A Open';
  protected readonly squad = signal<SquadRow[]>([]);
  protected readonly training = signal<TrainingView | null>(null);
  protected readonly staff = signal<StaffScreen | null>(null);
  protected readonly picked = signal<number | null>(null);
  /** The chosen player's full card, which is where his abilities are. */
  private readonly card = signal<PlayerCard | null>(null);
  protected readonly money = money;
  protected readonly rating = (v: number) => 'rating ' + ratingClass(v);
  protected readonly title = (s: string) => (s === 'none' ? 'Nothing of his own' : s.charAt(0).toUpperCase() + s.slice(1));

  protected readonly plan = computed(() => this.training()?.squad ?? []);

  /**
   * His abilities, in the groups a team sheet would read them: what he does with the ball, what
   * his body does, and what he does without it — the five keeper ones instead for a keeper.
   * The names and the numbers are FL26's own (Schemas.Abilities); nothing here is invented.
   */
  protected readonly attributes = computed(() => {
    const all = this.card()?.abilities ?? [];
    if (all.length === 0) return [];
    const keeper = (this.card()?.position ?? '') === 'GK';
    const pick = (names: string[]) => all.filter(a => names.includes(a.label))
      .map(a => ({ ...a, colour: a.value >= 76 ? 'var(--good)' : a.value >= 66 ? 'var(--accent)' : 'var(--warning)' }));

    const technical = pick(['Offensive Awareness', 'Ball Control', 'Dribbling', 'Tight Possession', 'Low Pass',
      'Lofted Pass', 'Finishing', 'Heading', 'Place Kicking', 'Curl']);
    const physical = pick(['Speed', 'Acceleration', 'Kicking Power', 'Jump', 'Physical Contact', 'Balance', 'Stamina']);
    const defending = pick(['Defensive Awareness', 'Ball Winning', 'Aggression']);
    const goalkeeping = pick(['GK Awareness', 'GK Catching', 'GK Clearing', 'GK Reflexes', 'GK Reach']);

    const groups = keeper
      ? [{ name: 'Goalkeeping', colour: '#8a6a12', rows: goalkeeping }, { name: 'Physical', colour: '#2f4fa8', rows: physical }]
      : [{ name: 'Technical', colour: '#22924a', rows: technical }, { name: 'Physical', colour: '#2f4fa8', rows: physical },
         { name: 'Defending', colour: '#8a2a3a', rows: defending }];
    return groups.filter(g => g.rows.length > 0);
  });
  protected readonly chosen = computed<TrainingPlayer | null>(() => {
    const list = this.plan();
    return list.find(p => p.id === this.picked()) ?? list[0] ?? null;
  });

  /** The squad row behind a training row: the form, fitness and minutes the plan view leaves out. */
  protected row(id: number): SquadRow | undefined {
    return this.squad().find(p => p.id === id);
  }

  protected change(id: number): number {
    return this.row(id)?.levelChange ?? 0;
  }

  protected readonly gained = computed(() => this.squad().filter(p => p.levelChange > 0).length);
  protected readonly declined = computed(() => this.squad().filter(p => p.levelChange < 0).length);
  protected readonly hurt = computed(() => this.squad().filter(p => p.unavailable).length);

  protected readonly progress = computed(() =>
    [...this.squad()].sort((a, b) => Math.abs(b.levelChange) - Math.abs(a.levelChange) || a.age - b.age).slice(0, 30));

  protected readonly ages = computed(() => {
    const groups = [['Under 21', 0, 20], ['21–24', 21, 24], ['25–29', 25, 29], ['30 and over', 30, 99]] as const;
    return groups.map(([label, lo, hi]) => ({ label, count: this.squad().filter(p => p.age >= lo && p.age <= hi).length }));
  });

  protected initials(name: string): string {
    const words = name.split(' ').filter(w => w.length > 1);
    return (words.length > 1 ? words[0][0] + words[words.length - 1][0] : name.slice(0, 2)).toUpperCase();
  }

  constructor() {
    super();
    // the plan view has no abilities on it, so the chosen player's own card is fetched for them
    effect(() => {
      const id = this.chosen()?.id ?? null;
      untracked(() => {
        if (id === null) { this.card.set(null); return; }
        if (this.card()?.id === id) return;
        void this.notify.guard(async () => this.card.set(await this.api.player(id)));
      });
    });
  }

  protected pick(id: number) {
    this.picked.set(id);
  }

  protected async load() {
    const [squad, training, staff] = await Promise.all([this.api.squad(), this.api.training(), this.api.staff()]);
    this.squad.set(squad);
    this.training.set(training);
    this.staff.set(staff);
  }

  protected async setPlan(emphasis: string, intensity: string) {
    await this.notify.guard(async () => this.training.set(await this.api.setTraining(emphasis, intensity)));
  }

  protected async setFocus(playerId: number, focus: string) {
    await this.notify.guard(async () => this.training.set(await this.api.setFocus(playerId, focus)));
  }

  protected async hire(m: StaffMember) {
    await this.notify.guard(async () => {
      this.staff.set(await this.api.hireStaff(m.id));
      this.notify.info(`${m.name} joins as ${m.title.toLowerCase()}`);
      await this.state.changed();
    });
  }

  protected async sack(m: StaffMember) {
    await this.notify.guard(async () => {
      this.staff.set(await this.api.sackStaff(m.id));
      this.notify.info(`${m.name} has left`);
      await this.state.changed();
    });
  }
}
