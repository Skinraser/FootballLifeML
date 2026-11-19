import { Component, computed, input, output } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { CountryStructure, PlaceSource } from '../../core/models';

/** The kinds of source, in words. */
export const SOURCE_KINDS: { key: string; label: string; country: boolean }[] = [
  { key: 'table', label: 'A place on a table', country: false },
  { key: 'champion', label: 'The champions', country: false },
  { key: 'cup', label: 'A cup', country: false },
  { key: 'best', label: 'The best club not yet in', country: false },
  { key: 'tournament', label: 'A tournament of the season', country: true },
  { key: 'playoff', label: 'A continental play-off', country: true },
  { key: 'competition', label: 'Another competition\'s winner', country: true },
];

const ord = (n: number) => `${n}${n % 100 >= 11 && n % 100 <= 13 ? 'th' : ({ 1: 'st', 2: 'nd', 3: 'rd' } as Record<number, string>)[n % 10] ?? 'th'}`;

/** A source in words, for where a source is shown rather than edited: "3rd on the table", "Copa Argentina winners". */
export function describeSource(s: PlaceSource | null | undefined, structure?: CountryStructure | null): string {
  if (!s) return 'the best club not yet in';
  const league = s.league ? structure?.leagues.find(l => l.id === s.league)?.name ?? s.league : null;
  const on = `${s.table && s.table !== 'final' && s.table !== 'aggregate' ? ` of the ${s.table}` : ''}${league ? ` in ${league}` : ''}`;
  const lost = s.result === 'runner_up' || s.result === 'loser';
  switch (s.kind) {
    case 'table': return `${ord(s.place ?? 1)}${on || ' on the table'}`;
    case 'champion': return `champions${league ? ` of ${league}` : ''}`;
    case 'tournament': return `${s.tournament ?? '?'} ${lost ? 'runners-up' : 'champions'}`;
    case 'cup': {
      const cup = !s.cup ? 'cup' : s.cup.startsWith('#') ? `${ord(Number(s.cup.slice(1)))} cup's`
        : structure?.cups.find(c => c.id === s.cup)?.name ?? s.cup;
      return `${cup} ${lost ? 'runners-up' : 'winners'}`;
    }
    case 'playoff': return `${s.playoff ?? '?'} play-off ${lost ? 'losers' : 'winners'}`;
    case 'best': return `the best club not yet in${on}`;
    case 'competition': return `${s.competition ?? '?'} winners`;
    default: return s.kind;
  }
}

/**
 * Where the club of a continental place comes from: a table, a champion, a cup, a tournament, a
 * play-off. Without a country it edits a confederation's default for a name, which can only speak
 * of the top league's table and champion and of the cups by their order. Edits go straight into
 * the source and `changed` fires.
 */
@Component({
  selector: 'app-place-source',
  imports: [FormsModule, MatFormFieldModule, MatInputModule, MatSelectModule],
  template: `
    @let s = source();
    <div class="flow">
      <mat-form-field subscriptSizing="dynamic" class="medium"><mat-label>{{ label() }}</mat-label>
        <mat-select [value]="s.kind" (selectionChange)="setKind($event.value)">
          @for (k of kinds(); track k.key) { <mat-option [value]="k.key">{{ k.label }}</mat-option> }
        </mat-select></mat-form-field>

      @if (structure() && ['table', 'champion', 'tournament', 'best'].includes(s.kind)) {
        <mat-form-field subscriptSizing="dynamic" class="medium"><mat-label>League</mat-label>
          <mat-select [value]="s.league ?? ''" (selectionChange)="set('league', $event.value || null)">
            <mat-option value="">The top league</mat-option>
            @for (l of leagues(); track l.id) { <mat-option [value]="l.id">{{ l.name }}</mat-option> }
          </mat-select></mat-form-field>
      }
      @if (structure() && (s.kind === 'table' || s.kind === 'best')) {
        <mat-form-field subscriptSizing="dynamic" class="medium"><mat-label>Table</mat-label>
          <mat-select [value]="s.table ?? ''" (selectionChange)="set('table', $event.value || null)">
            <mat-option value="">The season's final table</mat-option>
            @for (t of tables(); track t) { <mat-option [value]="t">{{ t }}</mat-option> }
          </mat-select></mat-form-field>
      }
      @if (s.kind === 'table') {
        <mat-form-field subscriptSizing="dynamic" class="tiny"><mat-label>Place</mat-label>
          <input matInput type="number" min="1" [ngModel]="s.place ?? 1" (ngModelChange)="set('place', +$event || 1)" /></mat-form-field>
      }
      @if (s.kind === 'tournament') {
        <mat-form-field subscriptSizing="dynamic" class="medium"><mat-label>Tournament</mat-label>
          <mat-select [value]="s.tournament ?? ''" (selectionChange)="set('tournament', $event.value)">
            @for (t of tournaments(); track t) { <mat-option [value]="t">{{ t }}</mat-option> }
          </mat-select></mat-form-field>
      }
      @if (s.kind === 'cup') {
        <mat-form-field subscriptSizing="dynamic" class="medium"><mat-label>Cup</mat-label>
          <mat-select [value]="s.cup ?? ''" (selectionChange)="set('cup', $event.value || null)">
            <mat-option value="">The first knockout cup</mat-option>
            <mat-option value="#2">The second knockout cup</mat-option>
            @for (c of cups(); track c.id) { <mat-option [value]="c.id">{{ c.name }}</mat-option> }
          </mat-select></mat-form-field>
      }
      @if (s.kind === 'playoff') {
        <mat-form-field subscriptSizing="dynamic" class="medium"><mat-label>Play-off</mat-label>
          <mat-select [value]="s.playoff ?? ''" (selectionChange)="set('playoff', $event.value)">
            @for (p of playoffs(); track p.id) { <mat-option [value]="p.id">{{ p.label }}</mat-option> }
          </mat-select></mat-form-field>
      }
      @if (s.kind === 'competition') {
        <mat-form-field subscriptSizing="dynamic" class="medium"><mat-label>Competition</mat-label>
          <input matInput [ngModel]="s.competition ?? ''" (ngModelChange)="set('competition', $event.trim() || null)"
                 placeholder="concacaf/leagues-cup" /></mat-form-field>
      }
      @if (['cup', 'tournament', 'playoff'].includes(s.kind)) {
        <mat-form-field subscriptSizing="dynamic" class="small"><mat-label>Who</mat-label>
          <mat-select [value]="lost() ? 'runner_up' : 'winner'" (selectionChange)="set('result', $event.value === 'winner' ? null : $event.value)">
            <mat-option value="winner">{{ s.kind === 'tournament' ? 'Champions' : 'Winners' }}</mat-option>
            <mat-option value="runner_up">{{ s.kind === 'playoff' ? 'Losers' : 'Runners-up' }}</mat-option>
          </mat-select></mat-form-field>
      }
    </div>
  `,
  styleUrl: './body-editors.scss',
  styles: [':host { display: block; height: auto; }'],
})
export class PlaceSourceEditor {
  readonly source = input.required<PlaceSource>();
  /** The country whose leagues, cups and play-offs it can name; none for a confederation's default. */
  readonly structure = input<CountryStructure | null>(null);
  readonly label = input('Comes from');
  readonly version = input(0);
  readonly changed = output<void>();

  protected readonly kinds = computed(() => SOURCE_KINDS.filter(k => this.structure() || !k.country));
  protected readonly leagues = computed(() => (this.version(), this.structure()?.leagues ?? []));
  protected readonly cups = computed(() => (this.version(), (this.structure()?.cups ?? []).filter(c => c.kind === 'knockout')));

  protected league() {
    const s = this.source();
    const all = this.structure()?.leagues ?? [];
    return s.league ? all.find(l => l.id === s.league) : [...all].sort((a, b) => a.level - b.level)[0];
  }

  /** The tables of the chosen league besides its final one: its tournaments and its groups. */
  protected tables() {
    const l = this.league();
    if (!l?.phases) return [] as string[];
    return [
      ...(l.phases.tournaments ?? []).map(t => t.name),
      ...(l.phases.groups ?? []).map(g => g.name),
      ...(l.phases.stages ?? []).flatMap(st => st.groups.map(g => g.name)),
    ].filter(n => !!n);
  }

  protected tournaments() {
    return (this.league()?.phases?.tournaments ?? []).map(t => t.name);
  }

  /** The country's continental play-offs, by the id a place points at them with. */
  protected readonly playoffs = computed(() => {
    this.version();
    return (this.structure()?.leagues ?? []).flatMap(l => l.playoffs
      .filter(p => p.for === 'continental' && p.id)
      .map(p => ({ id: p.id!, label: `${p.id} (${l.name})` })));
  });

  protected lost() {
    const r = this.source().result;
    return r === 'runner_up' || r === 'loser';
  }

  protected setKind(kind: string) {
    const s = this.source();
    for (const k of ['league', 'table', 'place', 'tournament', 'result', 'cup', 'playoff', 'competition'] as const) delete s[k];
    s.kind = kind;
    if (kind === 'table') s.place = 1;
    this.changed.emit();
  }

  protected set<K extends keyof PlaceSource>(key: K, value: PlaceSource[K]) {
    const s = this.source();
    if (value === null || value === undefined) delete s[key];
    else s[key] = value;
    this.changed.emit();
  }
}
