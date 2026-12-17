import { Component, computed, effect, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatSelectModule } from '@angular/material/select';
import { money } from '../core/format';
import { Fixture, LearningView, PlayerCard, SquadRow, StaffMember, StaffScreen, TrainingPlayer, TrainingView } from '../core/models';
import { BetweenJobs } from '../shared/between-jobs';
import { CareerPage } from '../shared/career-page';

/**
 * How the squad is worked and who works it (docs/training-and-staff.md): the training plan and
 * each player's own focus, the squad seen by age, and the staff you employ and can hire.
 */
@Component({
  selector: 'fl-development',
  imports: [BetweenJobs, FormsModule, MatButtonModule, MatFormFieldModule, MatSelectModule],
  template: `
    <div class="dev-screen">
      @if (state.info()?.managing === false) {
        <fl-between-jobs what="Training and staff" />
      } @else {
      <!-- the week: how the squad is, and what each of the next seven days holds -->
      <section class="panel week">
        <div class="week-left">
          <div>
            <div class="k purple">{{ weekLabel() }}</div>
            <h1 class="h">Training week</h1>
          </div>
          <div class="rings">
            @for (c of condition(); track c.k) {
              <div class="ring" role="img" [attr.aria-label]="c.k + ' ' + c.v + '%'">
                <span class="dial" [style.background]="'conic-gradient(' + c.c + ' 0 ' + c.v + '%, rgba(255,255,255,.07) ' + c.v + '% 100%)'">
                  <span class="n">{{ c.v }}</span>
                </span>
                <span class="cap">{{ c.k }}</span>
              </div>
            }
          </div>
        </div>
        <div class="days">
          @for (d of days(); track d.iso) {
            <div class="day" [class.today]="d.today" [class.match]="d.match">
              <div class="day-head"><span class="h dow">{{ d.dow }}</span><span class="date">{{ d.date }}</span></div>
              @for (s of d.items; track s.t) {
                <div class="session" [style.--tint]="s.c"><div class="t">{{ s.t }}</div><div class="d">{{ s.d }}</div></div>
              }
              <div class="load" [attr.aria-label]="'Training load ' + d.load + ' of 5'">
                @for (i of [1, 2, 3, 4, 5]; track i) { <span [class.on]="i <= d.load" [style.background]="i <= d.load ? d.loadColour : null"></span> }
              </div>
            </div>
          }
        </div>
      </section>

      <div class="dev-row">
        <!-- every man and what he is working at -->
        <section class="panel plans">
          <div class="plans-head"><span class="k">Individual plans · {{ plan().length }}</span>
            <span class="muted">{{ gained() }} players have gained a level this season</span></div>
          <div class="plan-head-row"><span></span><span>PLAYER</span><span>LEVEL → POTENTIAL</span><span>FOCUS NOW</span><span class="end">SEASON</span></div>
          <div class="plan-rows">
            @for (p of plan(); track p.id) {
              <button class="prow" [class.on]="p.id === chosen()?.id" (click)="pick(p.id)" [attr.aria-current]="p.id === chosen()?.id">
                <span class="ini" [style.--pc]="lineColour(p.position)">{{ initials(p.name) }}</span>
                <span class="who"><b>{{ p.name }}</b><small>{{ p.position }} · {{ p.age }} · {{ title(p.focus) }}</small></span>
                <span class="ovr"><b class="n">{{ p.level }}</b><i>→</i><b class="n to">{{ topOf(p.potential) || p.level }}</b></span>
                <span class="prog"><i><b [style.width.%]="focusAt(p.id)"></b></i><span class="n">{{ focusAt(p.id) || '—' }}</span></span>
                <span class="n grew" [class.up]="change(p.id) > 0" [class.down]="change(p.id) < 0">{{ change(p.id) > 0 ? '+' : '' }}{{ change(p.id) || '·' }}</span>
              </button>
            } @empty { <p class="empty-state">No players.</p> }
          </div>
        </section>

        <!-- the man himself: where he has got to, and where he is going -->
        <section class="panel player">
          @if (chosen(); as p) {
            <div class="who-head">
              <span class="avatar" [style.--pc]="lineColour(p.position)">{{ initials(p.name) }}</span>
              <div class="name"><div class="h big">{{ p.name }}</div>
                <div class="muted">{{ p.position }} · {{ p.age }} years · coached by {{ coachFor(p.position) }}</div></div>
              <div class="pot"><div class="k">Potential</div><div class="n val">{{ p.potential || '—' }}</div></div>
            </div>

            <div class="box curve">
              <div class="curve-head"><span class="k">Growth curve</span><span class="muted">— this season · ┄ what he could reach</span></div>
              <svg role="img" [attr.aria-label]="curveLabel(p)" width="100%" height="140" viewBox="0 0 400 140" preserveAspectRatio="none">
                <path d="M0 35h400M0 70h400M0 105h400" stroke="rgba(255,255,255,.05)" />
                <polygon [attr.points]="area()" fill="rgba(139,124,255,.14)" />
                <polyline [attr.points]="actual()" fill="none" stroke="#B3A8FF" stroke-width="2.5" stroke-linejoin="round" vector-effect="non-scaling-stroke" />
                <polyline [attr.points]="projected()" fill="none" stroke="#B3A8FF" stroke-width="2" stroke-dasharray="5 5" vector-effect="non-scaling-stroke" opacity=".7" />
              </svg>
              <div class="curve-foot"><span>1 July</span><span>today</span><span>his ceiling</span></div>
            </div>

            <div class="areas">
              @for (a of areas(); track a.k) {
                <div class="box"><div class="line"><span>{{ a.k }}</span><b class="n">{{ a.v }}</b></div>
                  <div class="meter"><i [style.width.%]="a.v" [style.background]="a.c"></i></div></div>
              }
            </div>

            @if (row(p.id); as r) {
              <div class="areas">
                <div class="box"><div class="line"><span>Form</span><b class="n">{{ r.form.toFixed(1) }}</b></div></div>
                <div class="box"><div class="line"><span>Fitness</span><b class="n">{{ r.fitness }}%</b></div></div>
                <div class="box"><div class="line"><span>Minutes</span><b class="n">{{ r.minutes }}</b></div></div>
              </div>
            }

            @if (training(); as t) {
              <div class="plan-controls">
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
              <!-- what he learns on the training ground: a skill and a position (docs/facilities-plan.md) -->
              @if (learning(); as l) {
                <div class="plan-controls learn">
                  <mat-form-field subscriptSizing="dynamic"><mat-label>Skill he works on</mat-label>
                    <mat-select [ngModel]="l.skill" (ngModelChange)="setLearning(p.id, $event, l.position)">
                      <mat-option [value]="null">None</mat-option>
                      @for (s of l.skills; track s.name) {
                        <mat-option [value]="s.name" [disabled]="!!s.missing || s.months === null">{{ s.name }} · {{ s.effort }} · {{ s.missing ?? (s.months === null ? 'too old to learn it' : 'about ' + s.months + ' months here') }}</mat-option>
                      }
                    </mat-select>
                  </mat-form-field>
                  <mat-form-field subscriptSizing="dynamic"><mat-label>New position</mat-label>
                    <mat-select [ngModel]="l.position" (ngModelChange)="setLearning(p.id, l.skill, $event)">
                      <mat-option [value]="null">None</mat-option>
                      @for (x of l.positions; track x.index) {
                        <mat-option [value]="x.index" [disabled]="x.months === null">{{ x.name }} · {{ x.distance }} · {{ x.months === null ? 'too old to learn it' : 'about ' + x.months + ' months' }}</mat-option>
                      }
                    </mat-select>
                  </mat-form-field>
                </div>
                <p class="learn-note">
                  @if (l.skill) { {{ l.skill }}: {{ l.skillDone }}% done. }
                  @if (l.positionName) { {{ l.positionName }}: {{ l.positionDone }}% done. }
                  At a level-{{ l.groundLevel }} training ground he learns {{ l.groundPc === 0 ? 'as fast as at an average one'
                    : (l.groundPc > 0 ? l.groundPc + '% faster' : -l.groundPc + '% slower') + ' than at an average one' }}; how long it takes is his.</p>
              }
            }
          } @else {
            <p class="empty-state">Pick a player to see how he is being brought on.</p>
          }
        </section>

        <!-- who does the coaching -->
        <section class="panel staff">
          <div class="staff-head"><span class="k">Coaching staff</span>
            <button class="hire-btn" (click)="hiring.set(!hiring())">{{ hiring() ? 'Your staff' : 'Hire' }}</button></div>
          <div class="staff-list">
            @if (staff(); as s) {
              @if (!hiring()) {
                @for (m of s.mine; track m.id) {
                  <div class="box person">
                    <span class="badge" [style.--pc]="roleColour(m.role)">{{ initials(m.name) }}</span>
                    <div class="about">
                      <div class="line"><span class="nm">{{ m.name }}</span>
                        <span class="stars" [attr.aria-label]="stars(m.quality) + ' of 5 stars'">{{ starText(m.quality) }}</span></div>
                      <div class="sub">{{ m.title }} · {{ m.age }} · {{ money(m.wage) }}/wk</div>
                    </div>
                    <button class="small danger" (click)="sack(m)">Sack</button>
                  </div>
                } @empty { <p class="empty-state">You employ nobody.</p> }
                <div class="roles">
                  @for (r of s.roles; track r.role) {
                    <div class="role"><span class="nm">{{ r.title }}</span>
                      <span class="meter"><i [style.width.%]="r.effective" [style.background]="roleColour(r.role)"></i></span>
                      <span class="n">{{ r.effective }}</span><span class="have">{{ r.have }}/{{ r.room }}</span></div>
                  }
                </div>
              } @else {
                @for (m of s.market; track m.id) {
                  <div class="box person">
                    <span class="badge" [style.--pc]="roleColour(m.role)">{{ initials(m.name) }}</span>
                    <div class="about">
                      <div class="line"><span class="nm">{{ m.name }}</span>
                        <span class="stars">{{ starText(m.quality) }}</span></div>
                      <div class="sub">{{ m.title }} · {{ m.age }} · {{ money(m.wage) }}/wk</div>
                    </div>
                    <button class="small" (click)="hire(m)">Hire</button>
                  </div>
                } @empty { <p class="empty-state">Nobody is looking for work.</p> }
              }
            }
          </div>
        </section>
      </div>
      }
    </div>
  `,
  styles: `
    .dev-screen { display: flex; flex-direction: column; gap: 18px; height: 100%; min-height: 0; }
    .k { font: 600 11px var(--body-font); letter-spacing: .16em; text-transform: uppercase; color: var(--muted); }
    .k.purple { color: #B3A8FF; }
    .h { font-family: var(--heading); font-weight: 700; line-height: 1; margin: 0; }

    /* ------------------------------------------------------------------------------- the week */
    .week { flex: none; flex-direction: row; gap: 18px; padding: 16px 18px; }
    .week-left { flex: 0 0 230px; display: flex; flex-direction: column; justify-content: space-between; gap: 14px; }
    .week-left .h { font-size: 34px; margin-top: 8px; }
    .rings { display: flex; gap: 14px; }
    .ring { display: flex; flex-direction: column; align-items: center; gap: 4px; }
    .dial { width: 52px; height: 52px; border-radius: 50%; display: grid; place-items: center; }
    .dial .n { width: 42px; height: 42px; border-radius: 50%; background: #10172A; display: grid; place-items: center;
      font: 700 14px var(--heading); }
    .ring .cap { font-size: 10px; color: var(--faint); }
    .days { flex: 1; display: grid; grid-template-columns: repeat(7, minmax(0, 1fr)); gap: 8px; }
    .day { border-radius: 12px; padding: 10px; background: rgba(255, 255, 255, .025); border: 1px solid var(--line);
      display: flex; flex-direction: column; gap: 6px; min-height: 142px; }
    .day.match { border-color: rgba(245, 184, 61, .2); }
    .day.today { background: var(--accent-soft); border-color: var(--accent-line); }
    .day.today .dow { color: var(--accent); }
    .day-head { display: flex; justify-content: space-between; align-items: baseline; }
    .day-head .dow { font-size: 18px; }
    .day-head .date { font-size: 11px; color: var(--faint); }
    .session { border-radius: 8px; padding: 7px 9px; background: color-mix(in srgb, var(--tint) 13%, transparent); }
    .session .t { font: 600 12px var(--body-font); color: var(--tint); }
    .session .d { font-size: 11px; color: var(--muted); margin-top: 2px; }
    .load { margin-top: auto; display: flex; gap: 2px; }
    .load span { flex: 1; height: 4px; border-radius: 2px; background: rgba(255, 255, 255, .07); }

    /* ------------------------------------------------------- the plans, the man, and the staff */
    .dev-row { flex: 1; min-height: 0; display: grid; grid-template-columns: minmax(0, 1.15fr) minmax(0, 1fr) 360px; gap: 18px; }
    .dev-row > .panel { min-height: 0; }
    .plans { padding: 16px 12px 12px; }
    .plans-head { display: flex; justify-content: space-between; align-items: baseline; padding: 0 8px 10px; }
    .plans-head .muted { font-size: 12px; }
    .plan-head-row, .prow { display: grid; grid-template-columns: 38px minmax(0, 1fr) 104px 118px 50px; gap: 12px; align-items: center; }
    .plan-head-row { padding: 0 10px 6px; font: 600 10px var(--body-font); letter-spacing: .12em; color: var(--faint); }
    .plan-head-row .end, .prow .grew { text-align: right; }
    .plan-rows { flex: 1; min-height: 0; overflow-y: auto; display: flex; flex-direction: column; gap: 3px; }
    .prow { width: 100%; padding: 8px 10px; border: 1px solid transparent; border-radius: 11px; background: transparent;
      color: var(--text); text-align: left; font: inherit; cursor: pointer; }
    .prow:hover { background: var(--hover); }
    .prow.on { background: rgba(139, 124, 255, .1); border-color: rgba(139, 124, 255, .35); }
    .ini { width: 38px; height: 38px; border-radius: 50%; background: #1A2234; box-shadow: inset 0 0 0 2px var(--pc, var(--line-strong));
      display: grid; place-items: center; font: 700 11px var(--body-font); }
    .prow .who { min-width: 0; }
    .prow .who b { display: block; font-weight: 600; font-size: 14px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .prow .who small { display: block; font-size: 12px; color: var(--faint); margin-top: 2px;
      white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .ovr { display: flex; align-items: center; gap: 6px; font-size: 18px; }
    .ovr i { color: var(--faint); font-style: normal; }
    .ovr .to { color: #B3A8FF; }
    .prog { display: flex; align-items: center; gap: 8px; }
    .prog i { flex: 1; height: 6px; border-radius: 3px; background: rgba(255, 255, 255, .07); display: block; }
    .prog i b { display: block; height: 100%; border-radius: 3px; background: linear-gradient(90deg, #8B7CFF, #B3A8FF); }
    .prog .n { font-size: 13px; color: var(--muted); width: 26px; text-align: right; }
    .grew { font-size: 17px; color: var(--faint); }
    .grew.up { color: #6FE6D3; } .grew.down { color: #FF8C97; }

    .player { gap: 14px; overflow-y: auto; }
    .who-head { display: flex; align-items: center; gap: 14px; }
    .avatar { width: 60px; height: 60px; border-radius: 50%; display: grid; place-items: center; flex: none;
      background: radial-gradient(circle at 35% 30%, #26304A, #121A2C); box-shadow: inset 0 0 0 2px var(--pc, var(--line-strong));
      font: 700 20px var(--heading); }
    .who-head .name { flex: 1; min-width: 0; }
    .who-head .h.big { font-size: 28px; }
    .who-head .muted { font-size: 12px; margin-top: 4px; }
    .pot { text-align: right; }
    .pot .val { font: 700 26px var(--heading); color: #B3A8FF; margin-top: 2px; }
    .box { padding: 12px 14px; border-radius: 12px; background: rgba(255, 255, 255, .03); border: 1px solid var(--line); }
    .curve-head { display: flex; justify-content: space-between; align-items: baseline; }
    .curve-head .muted { font-size: 11px; }
    .curve-foot { display: flex; justify-content: space-between; font-size: 10px; color: var(--faint); }
    .areas { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 8px; }
    .areas .line { display: flex; justify-content: space-between; align-items: baseline; font-size: 12px; }
    .areas .line b { font-size: 14px; }
    .meter { height: 5px; border-radius: 3px; background: rgba(255, 255, 255, .07); margin-top: 8px; }
    .meter i { display: block; height: 100%; border-radius: 3px; }
    .plan-controls { display: grid; grid-template-columns: repeat(auto-fit, minmax(150px, 1fr)); gap: 10px; margin-top: auto; }
    .plan-controls.learn { margin-top: 0; grid-template-columns: repeat(2, minmax(0, 1fr)); }
    .learn-note { margin: 0; font-size: 12.5px; color: var(--faint); line-height: 1.45; }

    .staff { padding: 16px; }
    .staff-head { display: flex; justify-content: space-between; align-items: center; padding: 0 4px 10px; }
    .hire-btn { height: 32px; padding: 0 12px; border-radius: 11px; border: 1px solid var(--line);
      background: rgba(255, 255, 255, .04); color: var(--text); font: 600 12px var(--body-font); cursor: pointer; }
    .staff-list { flex: 1; min-height: 0; overflow-y: auto; display: flex; flex-direction: column; gap: 8px; }
    .person { display: grid; grid-template-columns: 40px minmax(0, 1fr) auto; gap: 12px; align-items: center; }
    .person .badge { width: 40px; height: 40px; border-radius: 12px; display: grid; place-items: center;
      background: color-mix(in srgb, var(--pc) 18%, transparent); color: var(--pc); font: 700 13px var(--body-font); }
    .person .about { min-width: 0; }
    .person .line { display: flex; justify-content: space-between; gap: 8px; }
    .person .nm { font-weight: 600; font-size: 13px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .person .stars { color: var(--accent); font-size: 11px; letter-spacing: 1px; }
    .person .sub { font-size: 11px; color: var(--faint); margin-top: 3px; }
    .person .small { height: 28px; padding: 0 10px; border-radius: 8px; border: 1px solid var(--line);
      background: rgba(255, 255, 255, .04); color: var(--text); font: 600 11px var(--body-font); cursor: pointer; }
    .person .small.danger { color: var(--danger); border-color: var(--danger-soft); }
    .roles { display: flex; flex-direction: column; gap: 6px; margin-top: 4px; }
    .role { display: grid; grid-template-columns: minmax(0, 1fr) 70px 28px 34px; gap: 8px; align-items: center; font-size: 12px; }
    .role .meter { margin: 0; }
    .role .have { text-align: right; color: var(--faint); }
  `,
})
export class DevelopmentPage extends CareerPage {
  protected override readonly hints = 'A Open';
  protected readonly squad = signal<SquadRow[]>([]);
  protected readonly training = signal<TrainingView | null>(null);
  protected readonly staff = signal<StaffScreen | null>(null);
  protected readonly fixtures = signal<Fixture[]>([]);
  protected readonly picked = signal<number | null>(null);
  /** Whether the staff column is showing your own people or the men out of work. */
  protected readonly hiring = signal(false);
  /** The chosen player's full card, which is where his abilities are. */
  private readonly card = signal<PlayerCard | null>(null);
  /** What the chosen player is learning, and could. */
  protected readonly learning = signal<LearningView | null>(null);
  protected readonly money = money;
  protected readonly title = (s: string) => (s === 'none' ? 'Nothing of his own' : s.charAt(0).toUpperCase() + s.slice(1));

  protected readonly plan = computed(() => this.training()?.squad ?? []);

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

  // --------------------------------------------------------------------------------- the week

  /** The week the career is in, as the card's eyebrow reads it. */
  protected readonly weekLabel = computed(() => {
    const days = this.days();
    if (days.length === 0) return '';
    return `${days[0].date} – ${days[days.length - 1].date}`;
  });

  /** How the squad is: how fit, how many can play, and how likely somebody is hurt this week. */
  protected readonly condition = computed(() => {
    const squad = this.squad();
    const fitness = squad.length ? Math.round(squad.reduce((n, p) => n + p.fitness, 0) / squad.length) : 0;
    const fit = squad.length ? Math.round((squad.filter(p => !p.unavailable).length / squad.length) * 100) : 0;
    return [
      { k: 'Fitness', v: fitness, c: '#3DD9C1' },
      { k: 'Fit to play', v: fit, c: '#5AA9FF' },
      { k: 'Injury risk', v: this.training()?.injuryRisk ?? 0, c: '#FF6B7A' },
    ];
  });

  /** How hard the week is, as the plan has it: what the load pips count. */
  private readonly intensityLoad: Record<string, number> = { light: 2, normal: 3, hard: 4, brutal: 5 };

  /**
   * The seven days ahead: your matches among them, and on every other day the work the squad is
   * set. The engine trains the squad the same way each day, so a day carries the plan itself
   * rather than a session invented for it.
   */
  protected readonly days = computed(() => {
    const today = this.state.info()?.date ?? '';
    const t = this.training();
    if (!today) return [];
    const clubId = this.state.info()?.clubId ?? null;
    const base = this.intensityLoad[t?.intensity ?? 'normal'] ?? 3;
    return Array.from({ length: 7 }, (_, i) => {
      const d = new Date(Date.parse(today + 'T12:00:00') + i * 86_400_000);
      const iso = `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
      const match = this.fixtures().find(f => f.date === iso) ?? null;
      const items: { t: string; d: string; c: string }[] = [];
      if (match) {
        const home = match.homeId === clubId;
        items.push({
          t: 'Match day', c: '#F5B83D',
          d: `${home ? match.away : match.home} · ${home ? 'home' : 'away'}`,
        });
      } else if (t) {
        items.push({ t: this.title(t.emphasis), d: `squad · ${t.intensity}`, c: '#B3A8FF' });
        items.push({ t: 'Individual work', d: `each man's own focus`, c: '#6FE6D3' });
      }
      const load = match ? 5 : base;
      return {
        iso, today: i === 0, match: !!match, load,
        loadColour: load >= 4 ? '#FF6B7A' : load >= 3 ? '#F5B83D' : '#3DD9C1',
        dow: d.toLocaleDateString('en-GB', { weekday: 'short' }),
        date: d.toLocaleDateString('en-GB', { day: 'numeric', month: 'short' }),
        items,
      };
    });
  });

  // ---------------------------------------------------------------------------- the man himself

  /** The top of a potential range ("72–78" → 78), which is what the curve is drawn towards. */
  protected topOf(potential: string | null): number {
    const numbers = (potential ?? '').match(/\d+/g);
    return numbers ? Number(numbers[numbers.length - 1]) : 0;
  }

  /** The ability his own focus works at, 0–99, which is what the plan row's bar shows. */
  protected focusAt(id: number): number {
    const p = this.plan().find(x => x.id === id);
    const card = this.card();
    if (!p || !card || card.id !== id) return 0;
    const want = p.focus.toLowerCase();
    const hit = card.abilities.find(a => a.label.toLowerCase().includes(want));
    return hit?.value ?? 0;
  }

  /** The three bars under the curve: what he is working at, and the two every player lives on. */
  protected readonly areas = computed(() => {
    const card = this.card();
    const p = this.chosen();
    if (!card || !p) return [];
    const of = (label: string) => card.abilities.find(a => a.label === label)?.value ?? 0;
    const focus = p.focus === 'none' ? null
      : card.abilities.find(a => a.label.toLowerCase().includes(p.focus.toLowerCase()));
    const keeper = card.position === 'GK';
    return [
      { k: focus ? focus.label : 'No focus of his own', v: focus?.value ?? 0, c: '#B3A8FF' },
      { k: 'Stamina', v: of('Stamina'), c: '#3DD9C1' },
      keeper ? { k: 'GK Reflexes', v: of('GK Reflexes'), c: '#5AA9FF' } : { k: 'Ball Control', v: of('Ball Control'), c: '#5AA9FF' },
    ];
  });

  /** Where the curve is drawn: 40 at the bottom of the box, 99 at the top. */
  private y(level: number) {
    return Math.round(140 - ((Math.max(40, Math.min(99, level)) - 40) / 59) * 140);
  }

  /** What he was on 1 July, and what he is on now. */
  protected readonly actual = computed(() => {
    const p = this.chosen();
    if (!p) return '';
    const began = p.level - this.change(p.id);
    return `0,${this.y(began)} 200,${this.y(p.level)}`;
  });

  protected readonly area = computed(() => {
    const p = this.chosen();
    return p ? `0,140 ${this.actual()} 200,140` : '';
  });

  /** Where he could get to, which is his potential rather than anything already happened. */
  protected readonly projected = computed(() => {
    const p = this.chosen();
    if (!p) return '';
    const top = this.topOf(p.potential) || p.level;
    return `200,${this.y(p.level)} 300,${this.y((p.level + top) / 2)} 400,${this.y(top)}`;
  });

  protected curveLabel(p: TrainingPlayer) {
    return `${p.name}: ${p.level - this.change(p.id)} on 1 July, ${p.level} now, ${this.topOf(p.potential) || p.level} at best`;
  }

  /** Who works with him: the coach whose job covers his position. */
  protected coachFor(position: string) {
    const s = this.staff();
    const role = position === 'GK' ? 'goalkeeping' : 'coach';
    return s?.mine.find(m => m.role === role)?.name ?? s?.mine.find(m => m.role === 'assistant')?.name ?? 'nobody';
  }

  // -------------------------------------------------------------------------------- the colours

  /** A player's line, as the squad screen colours it. */
  protected lineColour(position: string) {
    return position === 'GK' ? '#F5B83D'
      : ['CB', 'LB', 'RB', 'LWB', 'RWB'].includes(position) ? '#5AA9FF'
        : ['CM', 'DMF', 'AMF', 'CMF', 'LMF', 'RMF'].includes(position) ? '#3DD9C1' : '#FF6B7A';
  }

  protected roleColour(role: string) {
    return role === 'coach' ? '#8B7CFF' : role === 'goalkeeping' ? '#F5B83D' : role === 'fitness' ? '#3DD9C1'
      : role === 'physio' ? '#6FE6D3' : role === 'youth' ? '#5AA9FF' : role === 'scout' ? '#B3A8FF' : '#9AA4B6';
  }

  /** A quality out of 100 as the stars a staff screen draws, 1 to 5. */
  protected stars(quality: number) {
    return Math.max(1, Math.min(5, Math.round(quality / 20)));
  }

  protected starText(quality: number) {
    const n = this.stars(quality);
    return '★'.repeat(n) + '☆'.repeat(5 - n);
  }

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
        if (id === null) { this.card.set(null); this.learning.set(null); return; }
        if (this.card()?.id === id) return;
        void this.notify.guard(async () => this.card.set(await this.api.player(id)));
        this.learning.set(null);
        void this.api.learning(id).then(l => { if (this.chosen()?.id === id) this.learning.set(l); }, () => this.learning.set(null));
      });
    });
  }

  protected pick(id: number) {
    this.picked.set(id);
  }

  protected async load() {
    const [squad, training, staff, fixtures] = await Promise.all([
      this.api.squad(), this.api.training(), this.api.staff(), this.api.fixtures(),
    ]);
    this.squad.set(squad);
    this.training.set(training);
    this.staff.set(staff);
    this.fixtures.set(fixtures);
  }

  protected async setPlan(emphasis: string, intensity: string) {
    await this.notify.guard(async () => this.training.set(await this.api.setTraining(emphasis, intensity)));
  }

  protected async setLearning(playerId: number, skill: string | null, position: number | null) {
    await this.notify.guard(async () => this.learning.set(await this.api.setLearning(playerId, skill, position)));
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
