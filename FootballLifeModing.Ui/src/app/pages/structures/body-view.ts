import { Component, computed, effect, inject, input, output, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { Api } from '../../core/api';
import { BodyData, BodyProblem, BodyStructure, CompetitionDef, RankingDef, StageDef, StageInput } from '../../core/models';
import { Notify } from '../../core/notify';
import { debounce } from '../../shared/debounce';
import { BodySettings } from './body-settings';
import { allStages, blankCompetition, blankRanking, blankStage, newId } from './body-rules';
import { CompetitionEditor } from './competition-editor';
import { RankingEditor } from './ranking-editor';
import { StageEditor } from './stage-editor';

/** What the right panel edits. Held by object, not id, so renaming one keeps it selected. */
type Selection =
  | { kind: 'body' }
  | { kind: 'ranking'; ranking: RankingDef }
  | { kind: 'competition'; competition: CompetitionDef }
  | { kind: 'stage'; stage: StageDef };

const TABS = { body: 1, ranking: 4, competition: 4, stage: 4 };

/**
 * A confederation or FIFA (docs/continental-competitions.md): its rankings and competitions in
 * the middle, each competition's stages in order with their problems, and the chosen part's
 * editor on the right. Like a country, it's edited as a copy that the API checks after every
 * change (recounting every stage's incoming clubs) and saved to its file with X. Its two panels
 * sit in the Structures page's grid.
 */
@Component({
  selector: 'app-body-view',
  imports: [MatButtonModule, BodySettings, RankingEditor, CompetitionEditor, StageEditor],
  templateUrl: './body-view.html',
  styleUrl: './body-view.scss',
})
export class BodyView {
  private readonly api = inject(Api);
  private readonly notify = inject(Notify);

  readonly id = input.required<string>();
  /** After a save, so the page can refresh the list's problem counts. */
  readonly saved = output<void>();

  protected readonly data = signal<BodyData | null>(null);
  /** The copy being edited; the editors change it in place. */
  protected readonly body = signal<BodyStructure | null>(null);
  protected readonly problems = signal<BodyProblem[]>([]);
  protected readonly inputs = signal<Record<string, StageInput>>({});
  readonly dirty = signal(false);
  protected readonly version = signal(0);
  protected readonly selected = signal<Selection>({ kind: 'body' });
  protected readonly tab = signal(0);

  private readonly check = debounce(() => this.runCheck(), 250);

  constructor() {
    effect(() => {
      const id = this.id();
      this.data.set(null);
      this.body.set(null);
      this.dirty.set(false);
      void this.notify.guard(async () => {
        const d = await this.api.body(id);
        if (this.id() === id) this.show(d);
      });
    });
  }

  private show(d: BodyData) {
    const before = this.selected();
    this.data.set(d);
    this.body.set(d.structure);
    this.problems.set(d.problems);
    this.inputs.set(d.inputs);
    // the file was read again: find the same part by id in the new copy
    const b = d.structure;
    let next: Selection = b.competitions[0] ? { kind: 'competition', competition: b.competitions[0] } : { kind: 'body' };
    if (before.kind === 'ranking') { const r = b.rankings.find(x => x.id === before.ranking.id); if (r) next = { kind: 'ranking', ranking: r }; }
    if (before.kind === 'competition') { const c = b.competitions.find(x => x.id === before.competition.id); if (c) next = { kind: 'competition', competition: c }; }
    if (before.kind === 'stage') { const s = allStages(b).find(x => x.stage.id === before.stage.id); if (s) next = { kind: 'stage', stage: s.stage }; }
    if (before.kind === 'body' && this.version() > 0) next = before;
    this.selected.set(next);
    this.version.update(v => v + 1);
  }

  // ---- what's chosen ----

  protected readonly stage = computed(() => {
    this.version();
    const sel = this.selected();
    const b = this.body();
    return sel.kind === 'stage' && b ? allStages(b).find(x => x.stage === sel.stage) ?? null : null;
  });

  protected readonly competition = computed(() => {
    const sel = this.selected();
    return sel.kind === 'competition' ? sel.competition : this.stage()?.competition ?? null;
  });

  protected readonly ranking = computed(() => {
    const sel = this.selected();
    return sel.kind === 'ranking' ? sel.ranking : null;
  });

  /** A ranking's table (its second tab) is wide: it takes the middle column too. */
  protected readonly wide = computed(() => this.selected().kind === 'ranking' && this.tab() === 1);

  protected select(sel: Selection) {
    this.selected.set(sel);
    this.tab.set(0);
  }

  protected selectBody() { this.select({ kind: 'body' }); }
  protected selectRanking(ranking: RankingDef) { this.select({ kind: 'ranking', ranking }); }
  protected selectCompetition(competition: CompetitionDef) { this.select({ kind: 'competition', competition }); }
  protected selectStage(stage: StageDef) { this.select({ kind: 'stage', stage }); }

  protected isSelected(x: RankingDef | CompetitionDef | StageDef | null) {
    const sel = this.selected();
    if (x === null) return sel.kind === 'body';
    return (sel.kind === 'ranking' && sel.ranking === x) || (sel.kind === 'competition' && sel.competition === x) || (sel.kind === 'stage' && sel.stage === x);
  }

  /** LT / RT: the chosen editor's tabs. */
  tabStep(step: number) {
    const n = TABS[this.selected().kind];
    if (n <= 1) return false;
    this.tab.update(t => (t + step + n) % n);
    return true;
  }

  // ---- problems ----

  protected problemsOf(stageId: string) {
    this.version();
    return this.problems().filter(p => p.stageId === stageId).length;
  }

  protected entryProblems(c: CompetitionDef) {
    this.version();
    return this.problems().filter(p => p.competitionId === c.id && !p.stageId).length;
  }

  protected selectProblem(p: BodyProblem) {
    const b = this.body();
    if (!b) return;
    const s = p.stageId ? allStages(b).find(x => x.stage.id === p.stageId) : null;
    const c = p.competitionId ? b.competitions.find(x => x.id === p.competitionId) : null;
    if (s) this.select({ kind: 'stage', stage: s.stage });
    else if (c) this.select({ kind: 'competition', competition: c });
    else this.select({ kind: 'body' });
  }

  protected stageLine(s: StageDef) {
    const clubs = s.clubs == null ? 'size varies' : `${s.clubs} clubs`;
    switch (s.kind) {
      case 'groups': return `${clubs} · ${s.groups ?? '?'} groups`;
      case 'league_phase':
      case 'column_league': return `${clubs} · ${s.matches ?? '?'} matches each`;
      case 'final': return s.legs === 1 ? 'one match' : 'two legs';
      default: return `${clubs} · ${s.legs === 1 ? 'one match' : 'two legs'}`;
    }
  }

  protected tags(s: StageDef) {
    return [s.path && `${s.path} path`, s.region].filter((x): x is string => !!x);
  }

  // ---- editing ----

  /** After any edit: redraw, mark unsaved, and have the API check it. */
  protected changed() {
    this.dirty.set(true);
    this.version.update(v => v + 1);
    this.check();
  }

  private async runCheck() {
    const b = this.body();
    if (!b) return;
    try {
      const r = await this.api.checkBody(this.id(), b);
      if (this.body() !== b) return;
      this.problems.set(r.problems);
      this.inputs.set(r.inputs);
      this.version.update(v => v + 1);
    } catch (e) {
      this.notify.error(e);
    }
  }

  protected addRanking() {
    const b = this.body()!;
    const r = blankRanking(newId(b, `${b.id}-ranking`));
    b.rankings.push(r);
    this.select({ kind: 'ranking', ranking: r });
    this.changed();
  }

  protected addCompetition() {
    const b = this.body()!;
    const c = blankCompetition(newId(b, `${b.id}-cup`));
    b.competitions.push(c);
    this.select({ kind: 'competition', competition: c });
    this.changed();
  }

  /** A new stage after the chosen one, or at the end of the chosen competition. */
  protected addStage() {
    const b = this.body()!;
    const c = this.competition();
    if (!c) return;
    const s = blankStage(newId(b, `${c.id}-s`));
    const at = this.stage() ? c.stages.indexOf(this.stage()!.stage) + 1 : c.stages.length;
    c.stages.splice(at, 0, s);
    this.select({ kind: 'stage', stage: s });
    this.changed();
  }

  protected moveStage(step: number) {
    const x = this.stage();
    if (!x) return;
    const list = x.competition.stages;
    const i = list.indexOf(x.stage);
    const j = i + step;
    if (j < 0 || j >= list.length) return;
    [list[i], list[j]] = [list[j], list[i]];
    this.changed();
  }

  protected remove() {
    const b = this.body()!;
    const sel = this.selected();
    if (sel.kind === 'stage') {
      const x = this.stage();
      if (!x || !confirm(`Remove ${x.competition.short || x.competition.name} ${sel.stage.name}? Places and flows that send clubs to it stay, and are listed as problems.`)) return;
      x.competition.stages.splice(x.competition.stages.indexOf(sel.stage), 1);
      this.select({ kind: 'competition', competition: x.competition });
    } else if (sel.kind === 'competition') {
      if (!confirm(`Remove ${sel.competition.name} and all its stages?`)) return;
      b.competitions.splice(b.competitions.indexOf(sel.competition), 1);
      this.select({ kind: 'body' });
    } else if (sel.kind === 'ranking') {
      if (!confirm(`Remove ${sel.ranking.name}?`)) return;
      b.rankings.splice(b.rankings.indexOf(sel.ranking), 1);
      this.select({ kind: 'body' });
    } else return;
    this.changed();
  }

  // ---- saving ----

  async save() {
    const b = this.body();
    if (!b || !this.dirty()) return;
    await this.notify.guard(async () => {
      this.show(await this.api.saveBody(this.id(), b));
      this.dirty.set(false);
      this.notify.info(`Saved ${b.name}`);
      this.saved.emit();
    });
  }

  protected async revert() {
    if (!confirm(`Discard the unsaved changes to ${this.body()?.name}?`)) return;
    await this.notify.guard(async () => {
      this.show(await this.api.body(this.id()));
      this.dirty.set(false);
    });
  }
}
