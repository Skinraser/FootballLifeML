import { Component, computed, input, model, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatTabsModule } from '@angular/material/tabs';
import { BodyData, BodyStructure, RankingDef, RankingRow } from '../../core/models';
import { idTaken, num, rankRows, rankingFloor, renameRanking } from './body-rules';
import { TextList } from './text-list';

/**
 * One of a body's rankings: its formula and columns, its table as the body publishes it (every
 * value editable, the totals and places worked out as you type), the formula's numbers, and what's
 * left to verify. The table seeds the career, and its order is what the access list's ranks count.
 */
@Component({
  selector: 'app-ranking-editor',
  imports: [FormsModule, MatTabsModule, MatFormFieldModule, MatInputModule, MatSelectModule, MatCheckboxModule, MatButtonModule, TextList],
  templateUrl: './ranking-editor.html',
  styleUrls: ['./body-editors.scss', './ranking-editor.scss'],
})
export class RankingEditor {
  readonly ranking = input.required<RankingDef>();
  readonly body = input.required<BodyStructure>();
  readonly data = input.required<BodyData>();
  readonly version = input(0);
  readonly tab = model(0);
  readonly changed = output<void>();

  protected readonly idError = signal<string | null>(null);
  protected readonly num = num;
  /** "cl, cc" as the ids it names; nothing for one column a season. */
  protected splitIds(text: string): string[] {
    return text.split(/[,\s]+/).map(x => x.trim()).filter(x => x.length > 0);
  }
  protected readonly find = signal('');
  protected newPoint = '';

  protected readonly points = computed(() => (this.version(), Object.entries(this.ranking().points).map(([key, value]) => ({ key, value }))));
  protected readonly method = computed(() => (this.version(), this.data().catalog.rankingMethods.find(m => m.key === this.ranking().method) ?? null));
  protected readonly ofClubs = computed(() => (this.version(), this.ranking().of === 'club'));

  /** The table in rank order, with totals. */
  protected readonly ranked = computed(() => (this.version(), rankRows(this.ranking(), rankingFloor(this.body(), this.ranking()))));

  protected readonly shown = computed(() => {
    const text = this.find().trim().toLowerCase();
    if (!text) return this.ranked();
    return this.ranked().filter(x =>
      x.row.code.toLowerCase().includes(text) || (x.row.name ?? '').toLowerCase().includes(text) || this.nation(x.row.code).toLowerCase().includes(text));
  });

  /**
   * For a ranking of associations that an access list uses: the places each row gets in each
   * competition, as a column per competition (like the CL / EL / ECL columns of UEFA's table).
   * Ranks count by position, as the access list does.
   */
  protected readonly places = computed(() => {
    this.version();
    const r = this.ranking();
    if (r.of !== 'association') return null;
    const competitions = this.body().competitions.filter(c => c.entry.rows.some(row =>
      row.ranks.length === 2 && (row.region ? row.region === r.region : c.entry.ranking === r.id)));
    if (competitions.length === 0) return null;
    const counts = new Map<RankingRow, number[]>();
    this.ranked().forEach((x, i) => {
      const position = i + 1;
      counts.set(x.row, competitions.map(c => {
        let n = 0;
        for (const row of c.entry.rows) {
          const uses = row.region ? row.region === r.region : c.entry.ranking === r.id;
          if (!uses || row.ranks.length !== 2 || position < row.ranks[0] || position > row.ranks[1]) continue;
          const rule = c.entry.members.find(m => m.code === x.row.code);
          for (const p of row.places) if (!rule || rule.only.includes(p.slot)) n += p.count;
        }
        return n;
      }));
    });
    return { columns: competitions.map(c => c.short || c.name), counts };
  });

  protected nation(code: string) {
    return this.data().nations[code] ?? '';
  }

  /** A total as the body prints it: with the ranking's decimals (21.000, 1157.6, 1283). */
  protected format(total: number) {
    const d = this.ranking().decimals;
    return d === null ? String(Math.round(total * 1000) / 1000) : total.toFixed(d);
  }

  protected value(v: number | null) {
    return v === null ? '' : this.format(v);
  }

  protected set<T extends object, K extends keyof T>(target: T, key: K, value: T[K]) {
    target[key] = value;
    this.changed.emit();
  }

  protected rename(value: string) {
    const to = value.trim();
    const r = this.ranking();
    this.idError.set(null);
    if (to === r.id) return;
    if (!to) return this.idError.set('An id is needed');
    if (idTaken(this.body(), to)) return this.idError.set(`${to} is already used`);
    renameRanking(this.body(), r.id, to);
    this.changed.emit();
  }

  // columns: each value of a row belongs to the column at the same place

  protected addColumn() {
    const r = this.ranking();
    r.columns.push({ label: 'New season', weight: 1 });
    for (const row of r.table) row.values.push(null);
    this.changed.emit();
  }

  protected removeColumn(i: number) {
    const r = this.ranking();
    if (!confirm(`Remove the column ${r.columns[i].label} and its values?`)) return;
    r.columns.splice(i, 1);
    for (const row of r.table) row.values.splice(i, 1);
    this.changed.emit();
  }

  // the table

  protected setValue(row: RankingRow, i: number, v: string) {
    while (row.values.length <= i) row.values.push(null);
    const n = v.trim() === '' ? null : Number(v.replace(',', '.'));
    row.values[i] = n === null || Number.isFinite(n) ? n : row.values[i];
    this.changed.emit();
  }

  protected setCode(row: RankingRow, v: string) {
    this.set(row, 'code', v.trim().toUpperCase());
  }

  protected setName(row: RankingRow, v: string) {
    this.set(row, 'name', v.trim() || null);
  }

  protected addRow() {
    const r = this.ranking();
    r.table.push({ code: '', name: this.ofClubs() ? '' : null, values: r.columns.map(() => null) });
    this.find.set('');
    this.changed.emit();
  }

  protected removeRow(row: RankingRow) {
    const r = this.ranking();
    r.table.splice(r.table.indexOf(row), 1);
    this.changed.emit();
  }

  // the formula's numbers, kept in their order when a name changes

  protected renamePoint(from: string, to: string) {
    to = to.trim();
    const r = this.ranking();
    if (!to || to === from || to in r.points) return;
    r.points = Object.fromEntries(Object.entries(r.points).map(([k, v]) => [k === from ? to : k, v]));
    this.changed.emit();
  }

  protected setPoint(key: string, v: string | number) {
    const n = Number(v);
    if (!Number.isFinite(n)) return;
    this.ranking().points[key] = n;
    this.changed.emit();
  }

  protected removePoint(key: string) {
    delete this.ranking().points[key];
    this.changed.emit();
  }

  protected addPoint() {
    const key = this.newPoint.trim().replace(/\s+/g, '_');
    if (!key || key in this.ranking().points) return;
    this.newPoint = '';
    this.ranking().points[key] = 0;
    this.changed.emit();
  }
}
