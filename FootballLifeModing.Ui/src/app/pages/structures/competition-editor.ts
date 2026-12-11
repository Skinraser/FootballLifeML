import { Component, computed, input, model, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatTabsModule } from '@angular/material/tabs';
import { AccessRow, BodyData, BodyStructure, CompetitionDef, HolderEntry } from '../../core/models';
import { allStages, codes, idTaken, num, renameCompetition } from './body-rules';
import { TextList } from './text-list';

/**
 * A confederation's competition: its name and kind, and who enters where. The access list is
 * rows of places, by rank in a ranking (UEFA, AFC, CAF) or by member (CONMEBOL, CONCACAF, FIFA's
 * confederations), plus title holders, extra places and per-member rules.
 */
@Component({
  selector: 'app-competition-editor',
  imports: [FormsModule, MatTabsModule, MatFormFieldModule, MatInputModule, MatSelectModule, MatCheckboxModule, MatButtonModule, TextList],
  templateUrl: './competition-editor.html',
  styleUrl: './body-editors.scss',
})
export class CompetitionEditor {
  readonly competition = input.required<CompetitionDef>();
  readonly body = input.required<BodyStructure>();
  readonly data = input.required<BodyData>();
  readonly version = input(0);
  readonly tab = model(0);
  readonly changed = output<void>();

  protected readonly idError = signal<string | null>(null);
  protected readonly num = num;

  protected readonly stages = computed(() => (this.version(),
    allStages(this.body()).map(x => ({ id: x.stage.id, name: `${x.competition.short || x.competition.name} ${x.stage.name}` }))));

  /** Competitions a holder can come from: this body's, then other bodies' ("uefa/ucl"). */
  protected readonly holderSources = computed(() => (this.version(), [
    ...this.body().competitions.map(c => ({ id: c.id, name: c.name })),
    ...this.data().references.competitions,
  ]));

  protected readonly rankings = computed(() => (this.version(), this.body().rankings.filter(r => r.of === 'association')));

  protected set<T extends object, K extends keyof T>(target: T, key: K, value: T[K]) {
    target[key] = value;
    this.changed.emit();
  }

  protected edit(write: (c: CompetitionDef) => void) {
    write(this.competition());
    this.changed.emit();
  }

  protected rename(value: string) {
    const to = value.trim();
    const c = this.competition();
    this.idError.set(null);
    if (to === c.id) return;
    if (!to) return this.idError.set('An id is needed');
    if (idTaken(this.body(), to)) return this.idError.set(`${to} is already used`);
    renameCompetition(this.body(), c.id, to);
    this.changed.emit();
  }

  // the access list

  protected rowLabel(r: AccessRow) {
    return r.members.length || !r.ranks.length ? 'By member' : 'By rank';
  }

  protected addRow(byRank: boolean) {
    const rows = this.competition().entry.rows;
    const last = rows[rows.length - 1]?.ranks[1] ?? 0;
    this.edit(c => c.entry.rows.push(byRank
      ? { ranks: [last + 1, last + 1], region: null, members: [], places: [] }
      : { ranks: [], region: null, members: [], places: [] }));
  }

  protected moveRow(i: number, step: number) {
    const rows = this.competition().entry.rows;
    const j = i + step;
    if (j < 0 || j >= rows.length) return;
    this.edit(() => ([rows[i], rows[j]] = [rows[j], rows[i]]));
  }

  protected removeRow(i: number) {
    this.edit(c => c.entry.rows.splice(i, 1));
  }

  protected setRank(r: AccessRow, which: 0 | 1, v: string | number) {
    const n = num(v, 1)!;
    const ranks = [r.ranks[0] ?? n, r.ranks[1] ?? n];
    ranks[which] = n;
    this.set(r, 'ranks', ranks);
  }

  protected setMembers(r: AccessRow, text: string) {
    this.set(r, 'members', codes(text));
  }

  /** The clubs an edition row names, one per line, as the database names them. */
  protected setClubs(r: AccessRow, text: string) {
    const clubs = text.split('\n').map(x => x.trim()).filter(x => x.length > 0);
    this.set(r, 'clubs', clubs.length ? clubs : null);
  }

  protected addPlace(r: AccessRow) {
    const previous = r.places[r.places.length - 1];
    r.places.push({ slot: '', stage: previous?.stage ?? '', count: 1 });
    this.changed.emit();
  }

  protected removePlace(r: AccessRow, i: number) {
    r.places.splice(i, 1);
    this.changed.emit();
  }

  // holders, extra places, member rules

  /** The countries a national-team competition leaves out, made a list to edit when it has none. */
  protected excluded(c: CompetitionDef): string[] {
    return (c.entry.exclude ??= []);
  }

  protected addPastWinner() {
    this.edit(c => (c.pastWinners ??= []).push({ edition: new Date().getFullYear() - 1, club: '' }));
  }

  /** The stages a vacated holder's place takes its club from, typed as a list; empty clears it. */
  protected setVacated(h: HolderEntry, text: string) {
    const stages = text.split(',').map(x => x.trim()).filter(Boolean);
    this.set(h, 'vacatedFrom', stages.length ? stages : undefined);
  }

    protected addHolder() {
    this.edit(c => c.entry.holders.push({ of: c.id, place: 'winner', stage: '', byRegion: false, adds: true, note: '' }));
  }

  protected addExtra() {
    this.edit(c => c.entry.extra.push({ name: 'Extra places', count: 1, stage: '', rule: '' }));
  }

  protected setFrom(x: CompetitionDef['entry']['extra'][number], from: string) {
    this.edit(() => {
      x.from = from.trim() || null;
      if (x.from) {
        x.stages ??= [];
        x.places = x.places?.length === 2 ? x.places : [1, 1];
        x.fallback ??= [];
      }
    });
  }

  protected list(text: string) { return text.split(',').map(t => t.trim()).filter(t => t.length > 0); }

  protected addMember() {
    this.edit(c => c.entry.members.push({ code: '', only: [], note: '' }));
  }

  protected remove<T>(list: T[], i: number) {
    list.splice(i, 1);
    this.changed.emit();
  }

  protected codes = codes;
}
