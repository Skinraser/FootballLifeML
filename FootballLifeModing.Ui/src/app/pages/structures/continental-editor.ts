import { Component, computed, input, output } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatTabsModule } from '@angular/material/tabs';
import { ContinentalBody, ContinentalSeat, CountryContinental, CountryStructure, PlaceRule, PlaceSource } from '../../core/models';
import { describeSource, PlaceSourceEditor } from './place-source';
import { TextList } from './text-list';

/**
 * Which club takes each continental place a country has (docs/continental-places.md). A body's
 * access list names the places; here the country says what each name means for it — a tournament's
 * champion, a cup's winner, a play-off's winner — and where a place goes when its club is in
 * already or may not enter. A name the country says nothing about keeps the body's meaning.
 */
@Component({
  selector: 'app-continental-editor',
  imports: [FormsModule, MatButtonModule, MatCheckboxModule, MatFormFieldModule, MatInputModule, MatSelectModule, MatTabsModule,
            PlaceSourceEditor, TextList],
  template: `
    <div class="title-row"><h2>Continental places</h2></div>
    <p class="muted described">The confederation's access list says how many places {{ structure().name }} gets and what each is
      called. Each name here can be given its own source; one left alone keeps the confederation's meaning, shown in grey.
      Places are filled in the order shown, the senior competition first, and a club takes only one.</p>
    @if (bodies().length === 0) {
      <p class="muted">No confederation gives this country a place: check its code in the database and the bodies' access lists.</p>
    } @else {
      <mat-tab-group animationDuration="0" mat-stretch-tabs="false">
        @for (b of bodies(); track b.id) {
          @let own = ownOf(b.id);
          <mat-tab [label]="b.name">
            <div class="tab">
              <p class="muted described">
                @if (b.rank) { {{ structure().name }} is {{ ord(b.rank) }} in the ranking the file holds. }
                Every place any rank can give is listed; the ones it gets now are marked.</p>
              @if (b.byRank) {
                <p class="described">{{ b.name }}'s ranking decides how many places this country gets and what each is called;
                  which club takes each one is said here, place by place. A play-off at home for one of them is set on the
                  league, under Play-offs for a continental place.</p>
              }

              @for (c of competitionsOf(b); track c.id) {
                <h3>{{ c.name }}</h3>
                <div class="rules">
                  @for (seat of c.seats; track seat.slot) {
                    @let rule = ruleOf(b.id, seat.slot);
                    <div class="rule seat" [class.off]="!seat.now">
                      <div class="text">
                        <span><strong>{{ seat.slot }}</strong> · {{ seat.stageName }}{{ seat.count > 1 ? ' × ' + seat.count : '' }}
                          @if (seat.now) { <span class="chip good">now</span> } @else { <span class="muted"> ({{ seat.when }})</span> }</span>
                        @if (rule) {
                          <app-place-source [source]="rule.source" [structure]="structure()" [version]="version()" (changed)="changed.emit()" />
                          @if (rule.slots.length > 1) { <span class="muted">Shared with {{ others(rule, seat.slot) }}</span> }
                          @if (rule.ifTaken) {
                            <app-place-source [source]="rule.ifTaken" [structure]="structure()" label="If it is in already" [version]="version()" (changed)="changed.emit()" />
                          }
                          @if (rule.ifIneligible) {
                            <app-place-source [source]="rule.ifIneligible" [structure]="structure()" label="If it may not enter" [version]="version()" (changed)="changed.emit()" />
                          }
                          <div class="flow">
                            <mat-form-field subscriptSizing="dynamic" class="grow"><mat-label>Note</mat-label>
                              <input matInput [ngModel]="rule.note" (ngModelChange)="rule.note = $event; changed.emit()" /></mat-form-field>
                            <mat-checkbox [checked]="!!rule.ifTaken" (change)="toggle(rule, 'ifTaken', $event.checked)">Its own rule if the club is in already</mat-checkbox>
                            <mat-checkbox [checked]="!!rule.ifIneligible" (change)="toggle(rule, 'ifIneligible', $event.checked)">… if it may not enter</mat-checkbox>
                            <button matButton (click)="useBody(b.id, seat.slot)">Use {{ b.name }}'s meaning</button>
                          </div>
                        } @else {
                          <span class="warning">Nothing here says which club takes it, so {{ b.name }}'s own meaning stands:
                            {{ cap(defaultOf(b, seat.slot)) }}.</span>
                        }
                      </div>
                      @if (!rule) { <button matButton="tonal" (click)="own_(b, seat.slot)">Say which club takes it</button> }
                    </div>
                  }
                </div>
              }

              <h3>When a place's club is in already</h3>
              <p class="muted described">Unless a place says otherwise. Left to {{ b.name }}, it goes to
                {{ b.passDown ? describe(b.passDown) : 'the next club down the same table, or for a cup\\'s place the best club not yet in' }}.</p>
              <mat-checkbox [checked]="!!own?.passDown" (change)="togglePassDown(b.id, $event.checked)">This country's own rule</mat-checkbox>
              @if (own?.passDown; as pd) {
                <app-place-source [source]="pd" [structure]="structure()" label="It goes to" [version]="version()" (changed)="changed.emit()" />
              }

              <h3>Which season feeds an edition</h3>
              <div class="line">
                <mat-form-field class="small"><mat-label>Years before it</mat-label>
                  <input matInput type="number" min="1" max="3" [ngModel]="own?.seasonsBefore ?? 1"
                         (ngModelChange)="ensure(b.id).seasonsBefore = Math.max(1, +$event || 1); changed.emit()" /></mat-form-field>
                <span class="muted">1: the 2026/27 season (or 2026) feeds the 2027 edition. 2: a season of two tournaments that ends
                  after the edition starts (Mexico).</span>
              </div>

              <h3>Places it gives itself</h3>
              <p class="muted described">Instead of what {{ b.name }}'s access list gives it: for the sandbox, or a country the
                list leaves out.</p>
              @for (o of own?.override ?? []; track $index; let i = $index) {
                <div class="flow">
                  <mat-form-field subscriptSizing="dynamic" class="medium"><mat-label>Competition</mat-label>
                    <mat-select [value]="o.competition" (selectionChange)="o.competition = $event.value; changed.emit()">
                      @for (c of b.competitions; track c.id) { <mat-option [value]="c.id">{{ c.name }}</mat-option> }
                    </mat-select></mat-form-field>
                  <mat-form-field subscriptSizing="dynamic" class="tiny"><mat-label>Name</mat-label>
                    <input matInput [ngModel]="o.slot" (ngModelChange)="o.slot = $event.trim(); changed.emit()" /></mat-form-field>
                  <mat-form-field subscriptSizing="dynamic" class="medium"><mat-label>Stage</mat-label>
                    <mat-select [value]="o.stage" (selectionChange)="o.stage = $event.value; changed.emit()">
                      @for (s of stagesOf(b, o.competition); track s.id) { <mat-option [value]="s.id">{{ s.name }}</mat-option> }
                    </mat-select></mat-form-field>
                  <mat-form-field subscriptSizing="dynamic" class="tiny"><mat-label>Clubs</mat-label>
                    <input matInput type="number" min="1" [ngModel]="o.count" (ngModelChange)="o.count = +$event || 1; changed.emit()" /></mat-form-field>
                  <button matButton class="icon" (click)="own!.override.splice(i, 1); changed.emit()" aria-label="Remove">✕</button>
                </div>
              }
              <button matButton="tonal" (click)="addOverride(b)">Add a place</button>

              <h3>To verify</h3>
              <app-text-list [items]="ensureList(b.id)" label="Something to check" empty="Nothing to verify." (changed)="changed.emit()" />
            </div>
          </mat-tab>
        }
      </mat-tab-group>
    }
  `,
  styleUrl: './body-editors.scss',
  styles: [`
    .seat { align-items: flex-start; }
    .seat.off { opacity: .75; }
    .seat .text { gap: 4px; }
    .chip.good { margin-left: 6px; }
  `],
})
export class ContinentalEditor {
  readonly structure = input.required<CountryStructure>();
  readonly bodies = input.required<ContinentalBody[]>();
  readonly version = input(0);
  readonly changed = output<void>();

  protected readonly Math = Math;
  protected readonly describe = (s: PlaceSource | null | undefined) => describeSource(s, this.structure());
  protected readonly cap = (s: string) => s.charAt(0).toUpperCase() + s.slice(1);
  protected readonly ord = (n: number) => `${n}${n % 100 >= 11 && n % 100 <= 13 ? 'th' : ({ 1: 'st', 2: 'nd', 3: 'rd' } as Record<number, string>)[n % 10] ?? 'th'}`;

  /** The seats of a body by competition, in the order the body fills them. */
  protected competitionsOf(b: ContinentalBody) {
    return b.competitions
      .map(c => ({ id: c.id, name: c.name, seats: b.seats.filter((s: ContinentalSeat) => s.competition === c.id) }))
      .filter(c => c.seats.length > 0);
  }

  protected stagesOf(b: ContinentalBody, competition: string) {
    return b.competitions.find(c => c.id === competition)?.stages ?? [];
  }

  protected ownOf(bodyId: string): CountryContinental | undefined {
    this.version();
    return this.structure().continental?.[bodyId];
  }

  protected ensure(bodyId: string): CountryContinental {
    const s = this.structure();
    s.continental ??= {};
    return s.continental[bodyId] ??= { places: [], override: [], seasonsBefore: 1, feeds: [], verify: [] };
  }

  protected ensureList(bodyId: string) {
    return this.ensure(bodyId).verify;
  }

  protected ruleOf(bodyId: string, slot: string): PlaceRule | undefined {
    return this.ownOf(bodyId)?.places.find(r => r.slots.includes(slot));
  }

  protected others(rule: PlaceRule, slot: string) {
    return rule.slots.filter(x => x !== slot).join(', ');
  }

  /** What the body makes of a name: its own default, else the old reading of names. */
  protected defaultOf(b: ContinentalBody, slot: string) {
    const def = b.slots.find(s => s.id === slot);
    if (def) return describeSource(def.source ?? { kind: 'best' });
    if (slot === 'CH') return 'champions';
    if (slot === 'CW') return 'cup winners';
    const n = slot.startsWith('N') ? Number(slot.slice(1)) : Number(slot);
    return Number.isInteger(n) && n > 0 ? describeSource({ kind: 'table', place: n }) : 'the best club not yet in';
  }

  /** A name given its own source, starting from what the body makes of it. */
  protected own_(b: ContinentalBody, slot: string) {
    const def = b.slots.find(s => s.id === slot)?.source;
    const n = slot.startsWith('N') ? Number(slot.slice(1)) : Number(slot);
    const source: PlaceSource = def ? { ...def } : Number.isInteger(n) && n > 0 ? { kind: 'table', place: n } : { kind: 'best' };
    this.ensure(b.id).places.push({ slots: [slot], source, note: '' });
    this.changed.emit();
  }

  /** Back to the body's meaning: the name leaves its rule, and a rule left with no names goes. */
  protected useBody(bodyId: string, slot: string) {
    const own = this.ensure(bodyId);
    for (const r of own.places) r.slots = r.slots.filter(x => x !== slot);
    own.places = own.places.filter(r => r.slots.length > 0);
    this.changed.emit();
  }

  protected toggle(rule: PlaceRule, key: 'ifTaken' | 'ifIneligible', on: boolean) {
    if (on) rule[key] = { kind: 'best' };
    else delete rule[key];
    this.changed.emit();
  }

  protected togglePassDown(bodyId: string, on: boolean) {
    const own = this.ensure(bodyId);
    if (on) own.passDown = { kind: 'best' };
    else delete own.passDown;
    this.changed.emit();
  }

  protected addOverride(b: ContinentalBody) {
    const c = b.competitions[0];
    this.ensure(b.id).override.push({ competition: c?.id ?? '', slot: 'CH', stage: c?.stages[0]?.id ?? '', count: 1 });
    this.changed.emit();
  }
}
