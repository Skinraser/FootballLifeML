import { Component, computed, effect, inject, input, output, signal } from '@angular/core';
import { MatAutocompleteModule } from '@angular/material/autocomplete';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { Api } from '../core/api';
import { EntitySchema, FieldDef, RefOption, Value } from '../core/models';
import { Notify } from '../core/notify';
import { Schemas } from '../core/schemas';
import { Crest } from './crest';

type GroupKind = 'fields' | 'stats' | 'skills' | 'positions';
interface Group { name: string; kind: GroupKind; fields: FieldDef[]; pitch: FieldDef[]; }

/** Where each position sits on the pitch: [row, column] in a 7 × 5 grid, attack at the top. */
const PITCH: Record<string, [number, number]> = {
  pos_lwf: [1, 1], pos_cf: [1, 3], pos_rwf: [1, 5],
  pos_ss: [2, 3],
  pos_lmf: [3, 1], pos_amf: [3, 3], pos_rmf: [3, 5],
  pos_cmf: [4, 3],
  pos_dmf: [5, 3],
  pos_lb: [6, 1], pos_cb: [6, 3], pos_rb: [6, 5],
  pos_gk: [7, 3],
};

/**
 * Edits one record of any entity, built from its schema: one control per field, grouped as
 * the schema groups them. Save sends only the fields that changed; the API checks them.
 */
@Component({
  selector: 'app-record-editor',
  imports: [MatFormFieldModule, MatInputModule, MatSelectModule, MatCheckboxModule, MatAutocompleteModule, MatButtonModule, Crest],
  templateUrl: './record-editor.html',
  styleUrl: './record-editor.scss',
})
export class RecordEditor {
  private readonly api = inject(Api);
  private readonly schemas = inject(Schemas);
  private readonly notify = inject(Notify);

  readonly entity = input.required<string>();
  readonly recordId = input<number | null>(null);
  readonly saved = output<void>();

  protected readonly schema = signal<EntitySchema | null>(null);
  protected readonly title = signal('');
  protected readonly values = signal<Record<string, Value>>({});
  protected readonly refNames = signal<Record<string, string | null>>({});
  protected readonly refOptions = signal<Record<string, RefOption[] | undefined>>({});
  private original: Record<string, Value> = {};

  protected readonly groups = computed<Group[]>(() => {
    const s = this.schema();
    if (!s) return [];
    const names = [...new Set(s.fields.map(f => f.group))];
    return names.map(name => {
      const all = s.fields.filter(f => f.group === name);
      const pitch = all.filter(f => f.column in PITCH);
      const fields = all.filter(f => !(f.column in PITCH));
      const kind: GroupKind = pitch.length ? 'positions'
        : all.length > 8 && all.every(f => f.kind === 'bool') ? 'skills'
        : all.length >= 5 && all.every(f => f.kind === 'int' && f.min === 40 && f.max === 99) ? 'stats'
        : 'fields';
      return { name, kind, fields, pitch };
    });
  });

  /** A player's level as the database works it out (Career/Schema/PlayerLevel.cs), for the header. */
  protected readonly level = computed(() => {
    const s = this.schema();
    const v = this.values();
    if (s?.name !== 'player') return null;
    const stats = s.fields.filter(f => f.kind === 'int' && f.min === 40 && f.max === 99);
    const gk = stats.filter(f => f.group === 'Goalkeeping').map(f => Number(v[f.column] ?? 40));
    const out = stats.filter(f => f.group !== 'Goalkeeping').map(f => Number(v[f.column] ?? 40)).sort((a, b) => b - a).slice(0, 10);
    const mean = (xs: number[]) => xs.reduce((a, b) => a + b, 0) / Math.max(1, xs.length);
    return v['registered_position'] === 0 ? Math.max(40, Math.round(mean(gk)) - 8) : Math.round(mean(out));
  });

  // ---------------------------------------------------------------------- the crest, by hand

  /** Which folder of data/badges this record's picture lives in, if it has one at all. */
  protected readonly badgeKind = computed<'nations' | 'competitions' | 'clubs' | null>(() => {
    switch (this.schema()?.name) {
      case 'club': return 'clubs';
      case 'nation': return 'nations';
      case 'competition': return 'competitions';
      default: return null;
    }
  });

  /** Bumped after a crest changes, so the browser asks for the picture again instead of its copy. */
  protected readonly crestVersion = signal(0);
  protected readonly busy = signal(false);

  /**
   * Puts a picture on by hand. The fetcher finds most crests, but a few thousand clubs have no
   * logo anywhere in the world — a Nigerian third-tier side, a reserve team — and those are
   * exactly the ones somebody has a PNG of and nowhere to put it.
   */
  protected async putCrest(input: HTMLInputElement) {
    const file = input.files?.[0];
    const kind = this.badgeKind();
    const id = this.recordId();
    input.value = '';
    if (!file || !kind || id === null) return;
    this.busy.set(true);
    try {
      await this.api.uploadBadge(kind, id, file);
      this.crestVersion.update(v => v + 1);
      this.notify.info(`Crest saved for ${this.asText(this.values()['name'])}`);
    } catch (e) {
      this.notify.error(e);
    } finally {
      this.busy.set(false);
    }
  }

  /** Takes one off again: a wrong crest is worse than none, because the initials never claim to be somebody else. */
  protected async dropCrest() {
    const kind = this.badgeKind();
    const id = this.recordId();
    if (!kind || id === null) return;
    this.busy.set(true);
    try {
      const { removed } = await this.api.removeBadge(kind, id);
      this.crestVersion.update(v => v + 1);
      this.notify.info(removed ? 'Crest removed' : 'There was no crest to remove');
    } catch (e) {
      this.notify.error(e);
    } finally {
      this.busy.set(false);
    }
  }

  protected readonly subtitle = computed(() => {
    const s = this.schema();
    const v = this.values();
    if (s?.name !== 'player') return null;
    const pos = s.fields.find(f => f.column === 'registered_position')?.choices?.[Number(v['registered_position'])] ?? '';
    return [pos, this.refNames()['club_id'] ?? 'Free agent', this.refNames()['nation_id']].filter(x => x).join(' · ');
  });

  protected pitchArea(f: FieldDef) {
    const [row, col] = PITCH[f.column];
    return `${row} / ${col}`;
  }

  /** A position rating: 0 none → 1 can play → 2 natural → 0. */
  protected cycle(f: FieldDef) {
    if (f.readOnly) return;
    this.set(f, (Number(this.values()[f.column] ?? 0) + 1) % 3);
  }

  protected bar(v: Value) {
    return Math.max(0, Math.min(100, ((Number(v ?? 40) - 40) / 59) * 100));
  }

  protected ratingClass(v: Value) {
    return 'r' + Math.max(40, Math.min(90, Math.floor(Number(v ?? 40) / 10) * 10));
  }

  readonly changes = computed(() => {
    const v = this.values();
    return Object.fromEntries(Object.entries(v).filter(([k, x]) => x !== this.original[k]));
  });
  readonly dirty = computed(() => Object.keys(this.changes()).length > 0);

  constructor() {
    effect(() => {
      const id = this.recordId();
      const entity = this.entity();
      if (id === null) {
        this.schema.set(null);
        return;
      }
      this.load(entity, id);
    });
  }

  private async load(entity: string, id: number) {
    await this.notify.guard(async () => {
      const [schema, rec] = await Promise.all([this.schemas.get(entity), this.api.record(entity, id)]);
      this.original = { ...rec.values };
      this.values.set({ ...rec.values });
      this.refNames.set(rec.refNames);
      this.title.set(rec.title);
      this.schema.set(schema);
    });
  }

  protected set(f: FieldDef, raw: Value) {
    this.values.update(v => ({ ...v, [f.column]: raw }));
  }

  protected setNumber(f: FieldDef, text: string) {
    this.set(f, text === '' ? (f.nullable ? null : f.min) : Number(text));
  }

  protected setText(f: FieldDef, text: string) {
    this.set(f, text === '' && f.nullable ? null : text);
  }

  protected async searchRef(f: FieldDef, text: string) {
    const options = await this.api.refs(f.refEntity!, text);
    this.refOptions.update(o => ({ ...o, [f.column]: f.nullable ? [{ id: null, name: '(none)' }, ...options] : options }));
  }

  protected pickRef(f: FieldDef, option: RefOption) {
    this.set(f, option.id);
    this.refNames.update(n => ({ ...n, [f.column]: option.id === null ? null : option.name }));
  }

  protected readonly refDisplay = (o: RefOption | string | null) => (typeof o === 'string' ? o : o?.name ?? '');

  protected refText(f: FieldDef) {
    return this.refNames()[f.column] ?? '';
  }

  protected asBool(v: Value) {
    return v === 1;
  }

  protected asText(v: Value) {
    return v === null ? '' : String(v);
  }

  async save() {
    const id = this.recordId();
    if (id === null || !this.dirty()) return;
    const changes = this.changes();
    const ok = await this.notify.guard(() => this.api.saveRecord(this.entity(), id, changes));
    if (!ok) return;
    const n = Object.keys(changes).length;
    this.notify.info(`Saved ${n} change${n === 1 ? '' : 's'}`);
    await this.load(this.entity(), id);
    this.saved.emit();
  }

  revert() {
    this.values.set({ ...this.original });
  }
}
