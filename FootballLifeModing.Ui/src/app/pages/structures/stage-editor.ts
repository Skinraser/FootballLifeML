import { Component, computed, input, model, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatTabsModule } from '@angular/material/tabs';
import { BodyData, BodyStructure, CompetitionDef, Flow, StageDef, StageInput } from '../../core/models';
import { allStages, idTaken, num, renameStage } from './body-rules';
import { TextList } from './text-list';

const TABLE_KINDS = ['groups', 'league_phase', 'column_league'];

/**
 * One stage of a confederation's competition: how it's played, how it's drawn and ordered,
 * where its clubs go, and its dates. Edits go straight into the stage and `changed` fires, so
 * the body is checked again (which also recounts every stage's incoming clubs).
 */
@Component({
  selector: 'app-stage-editor',
  imports: [FormsModule, MatTabsModule, MatFormFieldModule, MatInputModule, MatSelectModule, MatCheckboxModule, MatButtonModule, TextList],
  templateUrl: './stage-editor.html',
  styleUrl: './body-editors.scss',
})
export class StageEditor {
  readonly stage = input.required<StageDef>();
  readonly competition = input.required<CompetitionDef>();
  readonly body = input.required<BodyStructure>();
  readonly data = input.required<BodyData>();
  readonly inputs = input.required<Record<string, StageInput>>();
  readonly version = input(0);
  readonly tab = model(0);
  readonly changed = output<void>();

  protected readonly idError = signal<string | null>(null);
  protected tiebreakerToAdd: string | null = null;

  protected readonly isTable = computed(() => (this.version(), TABLE_KINDS.includes(this.stage().kind)));
  protected readonly input = computed(() => (this.version(), this.inputs()[this.stage().id] ?? null));

  /** Every stage clubs can be sent to: this body's, then other bodies' ("uefa/ucl-q1"). */
  protected readonly targets = computed(() => {
    this.version();
    const own = allStages(this.body()).map(x => ({ id: x.stage.id, name: `${x.competition.short || x.competition.name} ${x.stage.name}` }));
    return [...own, ...this.data().references.stages];
  });

  protected readonly tiebreakers = computed(() => (this.version(), this.stage().tiebreakers.map(k =>
    this.data().catalog.tiebreakers.find(t => t.key === k) ?? { key: k, label: k, description: 'Not a rule the career knows' })));
  protected readonly availableTiebreakers = computed(() => (this.version(),
    this.data().catalog.tiebreakers.filter(t => !this.stage().tiebreakers.includes(t.key))));

  protected readonly pointsText = computed(() => (this.version(),
    Object.entries(this.stage().points).map(([k, v]) => `${k}=${v}`).join(', ')));

  protected edit(write: (s: StageDef) => void) {
    write(this.stage());
    this.changed.emit();
  }

  protected num = num;

  protected firstGroupsText() { return (this.stage().firstGroups ?? []).map(g => g.join(', ')).join('\n'); }

  protected setFirstGroups(text: string) {
    // a group stage lists association codes; a column league, club names as the database spells them
    this.edit(s => {
      const codes = s.kind !== 'column_league';
      s.firstGroups = text.split('\n')
        .map(line => line.split(',').map(c => codes ? c.trim().toUpperCase() : c.trim()).filter(c => c.length > 0))
        .filter(g => g.length > 0);
    });
  }

  protected setSmallYears(years: number | null) {
    this.edit(s => { if (s.smallGroups) s.smallGroups.yearsBefore = years; });
  }

  /** The smaller groups' stages, as typed: comma-separated, older files' single stage included. */
  protected smallStagesText(): string {
    const small = this.stage().smallGroups;
    return small ? [...(small.stages ?? []), ...(small.stage ? [small.stage] : [])].join(', ') : '';
  }

  protected setSmall(key: 'competition' | 'stages', value: string) {
    this.edit(s => {
      const stages = key === 'stages'
        ? value.split(',').map(x => x.trim()).filter(x => x.length > 0)
        : [...(s.smallGroups?.stages ?? []), ...(s.smallGroups?.stage ? [s.smallGroups.stage] : [])];
      const competition = key === 'competition' ? value.trim() : s.smallGroups?.competition ?? '';
      s.smallGroups = competition || stages.length > 0
        ? { competition, stages, yearsBefore: s.smallGroups?.yearsBefore ?? null }
        : null;
    });
  }

  /** Sets one field of the stage or of one of its parts. */
  protected set<T extends object, K extends keyof T>(target: T, key: K, value: T[K]) {
    target[key] = value;
    this.changed.emit();
  }

  protected rename(value: string) {
    const to = value.trim();
    const s = this.stage();
    this.idError.set(null);
    if (to === s.id) return;
    if (!to) return this.idError.set('An id is needed');
    if (idTaken(this.body(), to)) return this.idError.set(`${to} is already used`);
    renameStage(this.body(), s.id, to);
    this.changed.emit();
  }

  /** A new kind starts from sensible values for it. */
  protected setKind(kind: string) {
    this.edit(s => {
      s.kind = kind;
      if (kind === 'final') { s.clubs = 2; s.legs = 1; }
      if (kind === 'groups') { s.groups ??= 4; s.meetings ??= 2; }
      if (kind === 'league_phase' || kind === 'column_league') s.matches ??= 8;
      if (TABLE_KINDS.includes(kind) && s.tiebreakers.length === 0) s.tiebreakers = ['points', 'goal_difference', 'goals_for', 'draw_lots'];
      if (!TABLE_KINDS.includes(kind)) s.out = s.out.filter(f => f.who !== 'places');
      else s.out = s.out.filter(f => f.who === 'places');
    });
  }

  protected setPoints(text: string) {
    this.edit(s => {
      s.points = {};
      for (const part of text.split(',')) {
        const [k, v] = part.split('=').map(x => x.trim());
        if (k && v !== undefined && Number.isFinite(Number(v))) s.points[k] = Number(v);
      }
    });
  }

  // draw rules and tiebreakers

  protected toggleRule(key: string, on: boolean) {
    this.edit(s => {
      s.drawRules = s.drawRules.filter(r => r !== key);
      if (on) s.drawRules.push(key);
    });
  }

  protected moveTiebreaker(i: number, step: number) {
    const list = this.stage().tiebreakers;
    const j = i + step;
    if (j < 0 || j >= list.length) return;
    this.edit(() => ([list[i], list[j]] = [list[j], list[i]]));
  }

  protected removeTiebreaker(i: number) {
    this.edit(s => s.tiebreakers.splice(i, 1));
  }

  protected addTiebreaker() {
    const key = this.tiebreakerToAdd;
    if (!key) return;
    this.tiebreakerToAdd = null;
    this.edit(s => s.tiebreakers.push(key));
  }

  // where clubs go

  protected addFlow(who: Flow['who']) {
    this.edit(s => s.out.push({ who, places: who === 'places' ? [1, 1] : [], best: null, to: '', next: false }));
  }

  /** A range of the winners or losers ranked across the ties; both ends empty means all of them. */
  protected setRanked(f: Flow, which: 0 | 1, value: string | number | null) {
    const v = num(value, 1, true);
    const range: (number | null)[] = [f.places[0] ?? null, f.places[1] ?? null];
    range[which] = v;
    if (range[0] == null && range[1] == null) return this.set(f, 'places', []);
    this.set(f, 'places', [range[0] ?? range[1]!, range[1] ?? range[0]!]);
  }

  protected removeFlow(i: number) {
    this.edit(s => s.out.splice(i, 1));
  }


  // dates

  protected addDate() {
    this.edit(s => s.dates.push(s.dates[s.dates.length - 1] ?? ''));
  }

  protected setDate(i: number, v: string) {
    this.edit(s => (s.dates[i] = v));
  }

  protected removeDate(i: number) {
    this.edit(s => s.dates.splice(i, 1));
  }
}
