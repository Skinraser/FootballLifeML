import { Component, computed, input, model, output } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatTabsModule } from '@angular/material/tabs';
import { CountryStructure, LeagueStructure, Playoff, PlayoffStage, StageSource } from '../../core/models';

/** Where a round's winners or losers can be sent: another round of the same play-off, or a league. */
export interface Destination { id: string; label: string; }

/**
 * One play-off, written out as the rounds it is played in: a tab per round, saying who enters it
 * and what becomes of the clubs that win and lose it. Edits go straight into the structure and
 * `changed` fires, so the country is checked and previewed again.
 */
@Component({
  selector: 'app-playoff-editor',
  imports: [FormsModule, MatTabsModule, MatFormFieldModule, MatInputModule, MatSelectModule, MatButtonModule],
  templateUrl: './playoff-editor.html',
  styleUrl: './league-editor.scss',
})
export class PlayoffEditor {
  readonly playoff = input.required<Playoff>();
  readonly league = input.required<LeagueStructure>();
  readonly structure = input.required<CountryStructure>();
  readonly version = input(0);
  readonly tab = model(0);
  readonly changed = output<void>();

  protected readonly stages = computed(() => (this.version(), this.playoff().stages ?? []));

  /** Every league of this country, as somewhere a round's clubs can be sent. */
  protected readonly leagues = computed<Destination[]>(() => {
    this.version();
    return this.structure().leagues.map(l => ({
      id: l.id,
      label: l.id === this.league().id ? `${l.name} (stay in this league)` : l.name,
    }));
  });

  /** The other rounds of this play-off, as somewhere its clubs can carry on to. */
  // reads version() itself: stages() hands back the same array each time it is edited in place,
  // so a computed built on it alone would never be told the rounds had changed.
  protected readonly rounds = computed<Destination[]>(() => (this.version(),
    this.stages().map(s => ({ id: s.id, label: s.name || s.id }))));

  /**
   * The rounds a round can take its clubs from: only the ones played before it, since nobody can
   * come out of a round that hasn't been played. A round already named keeps its place in the
   * list even if it sits later, so an older file still shows what it says rather than a blank.
   */
  protected from(stage: PlayoffStage, chosen: string | null): Destination[] {
    const all = this.rounds();
    const here = all.findIndex(r => r.id === stage.id);
    return all.filter((r, k) => k < here || (chosen != null && r.id === chosen));
  }

  /** Who a round can take its clubs from: a table of this country, or an earlier round. */
  protected readonly tables = computed<Destination[]>(() => {
    this.version();
    const list: Destination[] = [];
    for (const l of this.structure().leagues) {
      list.push({ id: `${l.id}|`, label: l.name });
      for (const stage of l.phases?.stages ?? [])
        for (const g of stage.groups) if (g.name) list.push({ id: `${l.id}|${g.name}`, label: `${g.name} of ${l.name}` });
      for (const g of l.phases?.groups ?? []) if (g.name) list.push({ id: `${l.id}|${g.name}`, label: `${g.name} of ${l.name}` });
    }
    return list;
  });

  protected keyOf(from: StageSource) {
    return `${from.league ?? this.league().id}|${from.group ?? ''}`;
  }

  protected setSource(from: StageSource, key: string) {
    const [league, group] = key.split('|');
    from.league = league === this.league().id ? null : league;
    from.group = group || null;
    this.changed.emit();
  }

  /** A name the screen gave a round, which it may give again when the rounds are renumbered. */
  private ours(name: string) {
    return name === '' || name === 'Final' || name === 'Semi-finals' || /^Round \d+$/.test(name);
  }

  /**
   * Numbers the rounds forwards, in the order they are played: Round 1 is the first played, not
   * the first counted back from the final. A name you typed yourself is left alone, so a bracket
   * can still end in a round called the Final if that is what you call it.
   */
  private renumber(stages: PlayoffStage[]) {
    stages.forEach((s, k) => {
      if (this.ours(s.name)) s.name = `Round ${k + 1}`;
    });
  }

  protected addRound() {
    const stages = this.playoff().stages ??= [];
    const n = stages.length;
    // ids stay as they are made, because the rounds before them point at them by id, so a new one
    // takes the first number nothing is using rather than the count, which repeats after a removal
    let next = n + 1;
    while (stages.some(s => s.id === `po-r${next}`)) next++;
    stages.push({
      id: `po-r${next}`,
      name: '',
      legs: 1,
      date: null,
      from: n === 0 ? [{ league: null, group: null, places: [1, 2], stage: null, of: null }]
                    : [{ league: null, group: null, places: [], stage: stages[n - 1].id, of: 'winners' }],
      winnersTo: null,
      losersTo: null,
    });
    this.renumber(stages);
    this.tab.set(stages.length - 1);
    this.changed.emit();
  }

  protected removeRound(i: number) {
    const stages = this.playoff().stages ?? [];
    const gone = stages[i]?.id;
    stages.splice(i, 1);
    // nothing may be left pointing at a round that is no longer there
    for (const s of stages) s.from = s.from.filter(f => f.stage !== gone);
    this.renumber(stages);
    this.tab.set(Math.max(0, Math.min(i, stages.length - 1)));
    this.changed.emit();
  }

  /** What the play-off is for. A continental one sends nobody to a league, so its rounds' destinations are cleared. */
  protected setFor(value: string) {
    const po = this.playoff();
    po.for = value;
    if (value === 'continental') {
      po.to = '';
      po.id ??= `${this.league().id}-continental`;
      for (const s of po.stages ?? []) {
        if (s.winnersTo && !(po.stages ?? []).some(x => x.id === s.winnersTo)) s.winnersTo = null;
        if (s.losersTo && !(po.stages ?? []).some(x => x.id === s.losersTo)) s.losersTo = null;
      }
    }
    this.changed.emit();
  }

  /** The best clubs not yet in: a continental play-off's field after the places before it are handed out. */
  protected addBest(stage: PlayoffStage) {
    stage.from.push({ league: null, group: null, places: [], stage: null, of: null, best: 2 });
    this.changed.emit();
  }

  protected addPool(stage: PlayoffStage) {
    stage.from.push({ league: null, group: null, places: [1, 2], stage: null, of: null });
    this.changed.emit();
  }

  protected addFromRound(stage: PlayoffStage) {
    // the round just before this one, which is what a bracket almost always means: Round 3 takes
    // Round 2's winners. Falling back to the first round only when this is the first.
    const stages = this.stages();
    const here = stages.findIndex(s => s.id === stage.id);
    if (here <= 0) return;
    stage.from.push({ league: null, group: null, places: [], stage: stages[here - 1].id, of: 'winners' });
    this.changed.emit();
  }

  protected removePool(stage: PlayoffStage, i: number) {
    stage.from.splice(i, 1);
    this.changed.emit();
  }

  protected set<K extends keyof PlayoffStage>(stage: PlayoffStage, key: K, value: PlayoffStage[K]) {
    stage[key] = value;
    this.changed.emit();
  }

  protected setPlaces(from: StageSource, which: 0 | 1, value: string | number) {
    const n = Math.max(1, Number(value) || 1);
    const places = from.places.length === 2 ? [...from.places] : [n, n];
    places[which] = n;
    if (places[1] < places[0]) places[which === 0 ? 1 : 0] = n;
    from.places = places;
    this.changed.emit();
  }

  protected setSeeding(value: string) {
    this.playoff().seeding = value;
    this.changed.emit();
  }

  protected num(v: string | number, fallback: number) {
    const n = Number(v);
    return Number.isFinite(n) ? n : fallback;
  }
}
