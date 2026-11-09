import { Component, input, output } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';

/** A list of short texts (notes, things to verify): each one editable or removable, and a field to add one. */
@Component({
  selector: 'app-text-list',
  imports: [FormsModule, MatButtonModule, MatFormFieldModule, MatInputModule],
  template: `
    @for (item of items(); track $index; let i = $index) {
      <div class="item">
        <mat-form-field subscriptSizing="dynamic" class="grow">
          <input matInput [ngModel]="item" (ngModelChange)="set(i, $event)" /></mat-form-field>
        <button matButton class="icon" (click)="remove(i)" [attr.aria-label]="'Remove ' + label()">✕</button>
      </div>
    } @empty { <p class="muted">{{ empty() }}</p> }
    <div class="item">
      <mat-form-field subscriptSizing="dynamic" class="grow"><mat-label>{{ label() }}</mat-label>
        <input matInput [(ngModel)]="draft" (keydown.enter)="add()" /></mat-form-field>
      <button matButton="tonal" (click)="add()" [disabled]="!draft.trim()">Add</button>
    </div>
  `,
  styles: `
    :host { display: block; margin-bottom: 12px; }
    .item { display: flex; align-items: center; gap: 8px; margin-bottom: 8px; }
    .grow { flex: 1; }
    .icon { min-width: 40px; padding: 0 8px; font-size: 18px; }
  `,
})
export class TextList {
  readonly items = input.required<string[]>();
  readonly label = input('Add a note');
  readonly empty = input('None.');
  readonly changed = output<void>();

  protected draft = '';

  protected set(i: number, v: string) {
    this.items()[i] = v;
    this.changed.emit();
  }

  protected remove(i: number) {
    this.items().splice(i, 1);
    this.changed.emit();
  }

  protected add() {
    const text = this.draft.trim();
    if (!text) return;
    this.draft = '';
    this.items().push(text);
    this.changed.emit();
  }
}
