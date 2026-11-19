import { Component, input, output } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { BodyStructure, CapRule, SlotDef } from '../../core/models';
import { codes } from './body-rules';
import { describeSource, PlaceSourceEditor } from './place-source';
import { TextList } from './text-list';

/** The body itself: its name, where its rules are written up, its regions, and what's left to verify. */
@Component({
  selector: 'app-body-settings',
  imports: [FormsModule, MatButtonModule, MatCheckboxModule, MatFormFieldModule, MatInputModule, MatSelectModule, PlaceSourceEditor, TextList],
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

      <h3>Place names</h3>
      <p class="muted described">The names the access lists give places, and what each means where a country's own file does
        not say (docs/continental-places.md). A name not listed goes to the best club of the country not yet in.</p>
      @for (s of slots(); track $index; let i = $index) {
        <div class="card">
          <div class="flow">
            <mat-form-field subscriptSizing="dynamic" class="small"><mat-label>Name</mat-label>
              <input matInput [ngModel]="s.id" (ngModelChange)="set(s, 'id', $event.trim())" /></mat-form-field>
            <mat-form-field subscriptSizing="dynamic" class="grow"><mat-label>In words</mat-label>
              <input matInput [ngModel]="s.label" (ngModelChange)="set(s, 'label', $event)" /></mat-form-field>
            <button matButton class="icon" (click)="removeSlot(i)" aria-label="Remove name">✕</button>
          </div>
          @if (s.source) {
            <app-place-source [source]="s.source" label="Means" [version]="version()" (changed)="changed.emit()" />
          }
          @if (s.ifTaken) {
            <app-place-source [source]="s.ifTaken" label="If it is in already" [version]="version()" (changed)="changed.emit()" />
          }
          <mat-checkbox [checked]="!!s.ifTaken" (change)="toggleTaken(s, $event.checked)">Its own rule if the club is in already</mat-checkbox>
        </div>
      }
      <button matButton="tonal" (click)="addSlot()">Add a place name</button>

      <h3>When a place's club is in already</h3>
      <mat-form-field class="full"><mat-label>It goes to</mat-label>
        <mat-select [value]="b.passDown ? 'best' : ''" (selectionChange)="setPassDown($event.value)">
          <mat-option value="">The next club down the same table (a cup's place: the best club not yet in)</mat-option>
          <mat-option value="best">The best club of the country not yet in</mat-option>
        </mat-select></mat-form-field>
      @if (b.passDown && b.passDown.kind !== 'best') { <p class="muted described">{{ describe(b.passDown) }}</p> }

      <h3>Who may not take a place</h3>
      <mat-checkbox [checked]="(b.exclude ?? []).includes('relegated')" (change)="setRelegated($event.checked)">
        A club relegated at the end of the season that earned it</mat-checkbox>

      <h3>Caps</h3>
      <p class="muted described">At most so many clubs of one association; past it, its last places are given up.</p>
      @for (c of caps(); track $index; let i = $index) {
        <div class="flow">
          <mat-form-field subscriptSizing="dynamic" class="grow"><mat-label>In</mat-label>
            <mat-select multiple [value]="c.competitions" (selectionChange)="set(c, 'competitions', $event.value)" placeholder="Every club competition">
              @for (x of clubCups(); track x.id) { <mat-option [value]="x.id">{{ x.name }}</mat-option> }
            </mat-select></mat-form-field>
          <mat-form-field subscriptSizing="dynamic" class="tiny"><mat-label>At most</mat-label>
            <input matInput type="number" min="1" [ngModel]="c.max" (ngModelChange)="set(c, 'max', +$event || 1)" /></mat-form-field>
          <mat-checkbox [checked]="c.holders" (change)="set(c, 'holders', $event.checked)">Holders count</mat-checkbox>
          <mat-form-field subscriptSizing="dynamic" class="grow"><mat-label>Note</mat-label>
            <input matInput [ngModel]="c.note" (ngModelChange)="set(c, 'note', $event)" /></mat-form-field>
          <button matButton class="icon" (click)="removeCap(i)" aria-label="Remove cap">✕</button>
        </div>
      }
      <button matButton="tonal" (click)="addCap()">Add a cap</button>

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

  protected readonly describe = describeSource;

  protected slots(): SlotDef[] { this.version(); return this.body().slots ??= []; }
  protected caps(): CapRule[] { this.version(); return this.body().caps ??= []; }
  protected clubCups() { return this.body().competitions.filter(c => c.kind === 'club'); }

  protected addSlot() {
    this.slots().push({ id: `P${this.slots().length + 1}`, label: '', source: { kind: 'best' } });
    this.changed.emit();
  }

  protected removeSlot(i: number) {
    this.slots().splice(i, 1);
    this.changed.emit();
  }

  protected toggleTaken(s: SlotDef, on: boolean) {
    if (on) s.ifTaken = { kind: 'best' };
    else delete s.ifTaken;
    this.changed.emit();
  }

  protected setPassDown(v: string) {
    if (v === 'best') this.body().passDown = { kind: 'best' };
    else delete this.body().passDown;
    this.changed.emit();
  }

  protected setRelegated(on: boolean) {
    const b = this.body();
    b.exclude = (b.exclude ?? []).filter(e => e !== 'relegated');
    if (on) b.exclude.push('relegated');
    this.changed.emit();
  }

  protected addCap() {
    this.caps().push({ competitions: [], max: 2, holders: true, note: '' });
    this.changed.emit();
  }

  protected removeCap(i: number) {
    this.caps().splice(i, 1);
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
