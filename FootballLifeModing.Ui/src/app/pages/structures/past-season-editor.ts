import { Component, computed, input, output } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { CountryStructure, PastSeason } from '../../core/models';
import { TextList } from './text-list';

/**
 * How the season before a career really ended (docs/real-past.md): the final tables and the cup
 * winners a career's first season hands its places out from. Clubs are named as the database
 * names them; a league or cup left empty is read by the clubs' strength instead.
 */
@Component({
  selector: 'app-past-season-editor',
  imports: [FormsModule, MatButtonModule, MatFormFieldModule, MatInputModule, TextList],
  template: `
    <div class="title-row"><h2>The season before</h2></div>
    <p class="muted described">How the season before a career's first one really ended. A career starts from it: its first
      continental places, super cups and holders come from these tables and winners. Name each club as the database does.
      A league or cup left empty falls back on the clubs' strength.</p>
    @if (past(); as p) {
      <mat-form-field class="medium"><mat-label>Season</mat-label>
        <input matInput [ngModel]="p.label" (ngModelChange)="p.label = $event; changed.emit()" placeholder="2025/26" /></mat-form-field>

      <h3>Final tables</h3>
      @for (l of leagues(); track l.id) {
        <mat-form-field class="full"><mat-label>{{ l.name }}: champion first, one club a line</mat-label>
          <textarea matInput rows="6" [ngModel]="tableOf(l.id)" (change)="setTable(l.id, $any($event.target).value)"></textarea>
        </mat-form-field>
      }

      <h3>Cup winners</h3>
      @for (c of cups(); track c.id) {
        <div class="flow">
          <span class="cup">{{ c.name }}</span>
          <mat-form-field subscriptSizing="dynamic" class="grow"><mat-label>Winner</mat-label>
            <input matInput [ngModel]="cupOf(c.id)?.winner ?? ''" (change)="setCup(c.id, 'winner', $any($event.target).value)" /></mat-form-field>
          <mat-form-field subscriptSizing="dynamic" class="grow"><mat-label>Runner-up</mat-label>
            <input matInput [ngModel]="cupOf(c.id)?.runnerUp ?? ''" (change)="setCup(c.id, 'runnerUp', $any($event.target).value)" /></mat-form-field>
        </div>
      }

      <h3>To verify</h3>
      <app-text-list [items]="p.verify" label="Something to check" empty="Nothing to verify." (changed)="changed.emit()" />
      <button matButton (click)="clear()">Remove the season before</button>
    } @else {
      <p class="muted">Not given: the first season's places go by the clubs' strength.</p>
      <button matButton="tonal" (click)="create()">Give the season before</button>
    }
  `,
  styles: `
    :host { display: block; }
    .full { width: 100%; }
    .medium { width: 200px; }
    .flow { display: flex; align-items: center; gap: 8px; margin-bottom: 8px; }
    .grow { flex: 1; }
    .cup { width: 180px; }
  `,
})
export class PastSeasonEditor {
  readonly structure = input.required<CountryStructure>();
  readonly version = input(0);
  readonly changed = output<void>();

  protected readonly past = computed(() => (this.version(), this.structure().before ?? null));
  protected readonly leagues = computed(() => (this.version(), this.structure().leagues.filter(l => l.level === 1)));
  protected readonly cups = computed(() => (this.version(), this.structure().cups.filter(c => c.kind !== 'single_match')));

  protected tableOf(league: string) {
    return (this.structure().before?.tables.find(t => t.league === league)?.clubs ?? []).join('\n');
  }

  protected setTable(league: string, text: string) {
    const p = this.structure().before!;
    const clubs = text.split('\n').map(s => s.trim()).filter(s => s.length > 0);
    p.tables = p.tables.filter(t => t.league !== league);
    if (clubs.length) p.tables.push({ league, clubs });
    this.changed.emit();
  }

  protected cupOf(cup: string) {
    return this.structure().before?.cups.find(c => c.cup === cup);
  }

  protected setCup(cup: string, field: 'winner' | 'runnerUp', value: string) {
    const p = this.structure().before!;
    let c = p.cups.find(x => x.cup === cup);
    if (!c) { c = { cup, winner: '' }; p.cups.push(c); }
    c[field] = value.trim();
    if (!c.winner && !c.runnerUp) p.cups = p.cups.filter(x => x !== c);
    this.changed.emit();
  }

  protected create() {
    this.structure().before = { label: '', tables: [], cups: [], verify: [] } satisfies PastSeason;
    this.changed.emit();
  }

  protected clear() {
    this.structure().before = null;
    this.changed.emit();
  }
}
