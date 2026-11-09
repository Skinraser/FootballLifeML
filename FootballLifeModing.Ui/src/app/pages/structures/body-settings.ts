import { Component, input, output } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { BodyStructure } from '../../core/models';
import { codes } from './body-rules';
import { TextList } from './text-list';

/** The body itself: its name, where its rules are written up, its regions, and what's left to verify. */
@Component({
  selector: 'app-body-settings',
  imports: [FormsModule, MatButtonModule, MatFormFieldModule, MatInputModule, TextList],
  template: `
    @let b = body();
    <div class="title-row"><h2>{{ b.name }}</h2><span class="chip">{{ b.kind === 'world' ? 'World' : 'Confederation' }}</span></div>
    <div class="tab narrow">
      <div class="line">
        <mat-form-field class="grow"><mat-label>Name</mat-label>
          <input matInput [ngModel]="b.name" (ngModelChange)="set(b, 'name', $event)" /></mat-form-field>
        <mat-form-field class="id"><mat-label>Id</mat-label><input matInput [value]="b.id" disabled /></mat-form-field>
      </div>
      <p class="muted described">The id can't change: other bodies refer to its competitions by it (like {{ b.id }}/…).</p>
      <mat-form-field class="full"><mat-label>Written up in</mat-label>
        <input matInput [ngModel]="b.reference" (ngModelChange)="set(b, 'reference', $event)" /></mat-form-field>

      <h3>Regions</h3>
      <p class="muted described">Parts of the body whose clubs only meet each other until a late stage (the AFC's West and East).</p>
      @for (r of b.regions; track $index; let i = $index) {
        <div class="card">
          <div class="flow">
            <mat-form-field subscriptSizing="dynamic" class="small"><mat-label>Id</mat-label>
              <input matInput [ngModel]="r.id" (ngModelChange)="set(r, 'id', $event.trim())" /></mat-form-field>
            <mat-form-field subscriptSizing="dynamic" class="grow"><mat-label>Name</mat-label>
              <input matInput [ngModel]="r.name" (ngModelChange)="set(r, 'name', $event)" /></mat-form-field>
            <button matButton class="icon" (click)="removeRegion(i)" aria-label="Remove region">✕</button>
          </div>
          <mat-form-field subscriptSizing="dynamic" class="full"><mat-label>Members</mat-label>
            <textarea matInput rows="2" [value]="r.members.join(' ')" (change)="set(r, 'members', codes($any($event.target).value))"></textarea></mat-form-field>
        </div>
      }
      <button matButton="tonal" (click)="addRegion()">Add a region</button>

      <h3>To verify</h3>
      <app-text-list [items]="b.verify" label="Something to check" empty="Nothing to verify." (changed)="changed.emit()" />
    </div>
  `,
  styleUrl: './body-editors.scss',
})
export class BodySettings {
  readonly body = input.required<BodyStructure>();
  readonly version = input(0);
  readonly changed = output<void>();

  protected readonly codes = codes;

  protected set<T extends object, K extends keyof T>(target: T, key: K, value: T[K]) {
    target[key] = value;
    this.changed.emit();
  }

  protected addRegion() {
    this.body().regions.push({ id: `region${this.body().regions.length + 1}`, name: 'New region', members: [] });
    this.changed.emit();
  }

  protected removeRegion(i: number) {
    this.body().regions.splice(i, 1);
    this.changed.emit();
  }
}
