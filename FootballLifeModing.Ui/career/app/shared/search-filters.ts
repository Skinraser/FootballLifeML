import { Component, computed, input, model, output } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { SavedSearch, SearchOptions, SearchQuery } from '../core/models';

/** Where each position stands on the little pitch, in per cent of its width and height. */
const PITCH: { name: string; x: number; y: number }[] = [
  { name: 'GK', x: 50, y: 91 },
  { name: 'LB', x: 14, y: 72 }, { name: 'CB', x: 50, y: 76 }, { name: 'RB', x: 86, y: 72 },
  { name: 'DMF', x: 50, y: 60 },
  { name: 'LMF', x: 14, y: 46 }, { name: 'CMF', x: 50, y: 46 }, { name: 'RMF', x: 86, y: 46 },
  { name: 'AMF', x: 50, y: 32 },
  { name: 'LWF', x: 15, y: 19 }, { name: 'SS', x: 50, y: 20 }, { name: 'RWF', x: 85, y: 19 },
  { name: 'CF', x: 50, y: 8 },
];

export const AVAILABILITY: { key: string | null; label: string }[] = [
  { key: null, label: 'Anyone' }, { key: 'listed', label: 'Listed' }, { key: 'loan', label: 'Up for loan' },
  { key: 'expiring', label: 'Contract ≤ 6 months' }, { key: 'free', label: 'Free agents' },
];

/**
 * The transfer search's filters (docs/transfers-search.md), in folding sections that each say in
 * their heading what is set. Every change goes straight into the query, which the page searches on;
 * the saved searches are the same queries kept under a name.
 */
@Component({
  selector: 'fl-search-filters',
  imports: [FormsModule],
  template: `
    <form class="rail" aria-label="Filters" (submit)="$event.preventDefault()">
      <div class="top">
        <span class="title">Find players</span>
        <button type="button" class="link" (click)="reset()">Reset all</button>
      </div>
      <label class="fl">Name
        <input class="in" type="search" placeholder="Any player" data-search [ngModel]="q().text ?? ''"
               (ngModelChange)="set({ text: $event || null })" name="text" />
      </label>
      <div class="saved">
        <label class="fl">Saved searches
          <select class="in" [ngModel]="null" (ngModelChange)="loadSaved($event)" name="saved">
            <option [ngValue]="null">{{ saved().length ? 'Choose one…' : 'None saved yet' }}</option>
            @for (s of saved(); track s.id) { <option [ngValue]="s.id">{{ s.name }}</option> }
          </select>
        </label>
        <button type="button" class="btn" (click)="saveAs()">Save</button>
      </div>
      @if (saved().length) {
        <div class="saved-list">
          @for (s of saved(); track s.id) {
            <span class="tag">{{ s.name }}<button type="button" [attr.aria-label]="'Delete ' + s.name" (click)="forget.emit(s.id)">×</button></span>
          }
        </div>
      }

      <details open>
        <summary><span class="lbl">Position</span><span class="set">{{ (q().positions ?? []).join(', ') || 'any' }}</span></summary>
        <div class="pitch">
          <i class="half" aria-hidden="true"></i><i class="box low" aria-hidden="true"></i><i class="box high" aria-hidden="true"></i>
          @for (p of pitch; track p.name) {
            <button type="button" class="spot" [class.on]="has(p.name)" [style.left.%]="p.x" [style.top.%]="p.y"
                    [attr.aria-pressed]="has(p.name)" (click)="togglePosition(p.name)">{{ p.name }}</button>
          }
        </div>
        <div class="seg" role="group" aria-label="How well he plays there">
          <button type="button" [class.on]="!q().canPlay" (click)="set({ canPlay: false })">Natural</button>
          <button type="button" [class.on]="q().canPlay" (click)="set({ canPlay: true })">Can play there</button>
        </div>
      </details>

      <details open>
        <summary><span class="lbl">Age and ability</span><span class="set">{{ ageSummary() }}</span></summary>
        <div class="two">
          <label class="fl">Age from<input class="in" type="number" min="15" max="45" placeholder="Any" [ngModel]="q().minAge"
                 (ngModelChange)="set({ minAge: num($event) })" name="minAge" /></label>
          <label class="fl">to<input class="in" type="number" min="15" max="45" placeholder="Any" [ngModel]="q().maxAge"
                 (ngModelChange)="set({ maxAge: num($event) })" name="maxAge" /></label>
          <label class="fl">Level at least<input class="in" type="number" min="40" max="99" placeholder="Any" [ngModel]="q().minLevel"
                 (ngModelChange)="set({ minLevel: num($event) })" name="minLevel" /></label>
          <label class="fl">Potential at least<input class="in" type="number" min="40" max="99" placeholder="Any" [ngModel]="q().minPotential"
                 (ngModelChange)="set({ minPotential: num($event) })" name="minPotential" /></label>
        </div>
        <p class="note">Level is what your scouts reckon. Potential counts only for a man they have watched enough to judge.</p>
      </details>

      <details open>
        <summary><span class="lbl">Money</span><span class="set">{{ moneySummary() }}</span></summary>
        <div class="two">
          <label class="fl">Fee up to (€k)<input class="in" type="number" min="0" placeholder="Any" [ngModel]="thousands(q().maxFee)"
                 (ngModelChange)="set({ maxFee: fromThousands($event) })" name="maxFee" /></label>
          <label class="fl">Wage up to (€/wk)<input class="in" type="number" min="0" placeholder="Any" [ngModel]="q().maxWage"
                 (ngModelChange)="set({ maxWage: num($event) })" name="maxWage" /></label>
        </div>
        <label class="chk"><input type="checkbox" [ngModel]="q().affordable" (ngModelChange)="set({ affordable: $event })" name="affordable" />
          Affordable now: fee in the budget, wage in the wage room</label>
      </details>

      <details open>
        <summary><span class="lbl">Availability</span><span class="set">{{ availabilityLabel() }}</span></summary>
        <div class="seg" role="group" aria-label="Availability">
          @for (a of availability; track a.label) {
            <button type="button" [class.on]="(q().availability ?? null) === a.key" (click)="set({ availability: a.key })">{{ a.label }}</button>
          }
        </div>
        <div class="checks">
          <label class="chk"><input type="checkbox" [ngModel]="q().willing" (ngModelChange)="set({ willing: $event })" name="willing" />Would consider joining us</label>
          <label class="chk"><input type="checkbox" [ngModel]="q().hideInjured" (ngModelChange)="set({ hideInjured: $event })" name="hideInjured" />Hide injured players</label>
          <label class="chk"><input type="checkbox" [ngModel]="q().hideRivals" (ngModelChange)="set({ hideRivals: $event })" name="hideRivals" />Hide players at league rivals</label>
        </div>
      </details>

      <details open>
        <summary><span class="lbl">Where</span><span class="set">{{ whereSummary() }}</span></summary>
        <div class="stack">
          <label class="fl">Confederation
            <select class="in" [ngModel]="q().confederation ?? null" (ngModelChange)="set({ confederation: $event, league: null })" name="conf">
              <option [ngValue]="null">Anywhere</option>
              @for (c of options()?.confederations ?? []; track c.id) { <option [ngValue]="c.id">{{ c.name }}</option> }
            </select>
          </label>
          <div class="fl">Countries
            <div class="tags">
              @for (c of chosenCountries(); track c.id) {
                <span class="tag">{{ c.name }}<button type="button" [attr.aria-label]="'Remove ' + c.name" (click)="removeCountry(c.id)">×</button></span>
              }
              <select class="in add" [ngModel]="null" (ngModelChange)="addCountry($event)" name="addCountry" aria-label="Add a country">
                <option [ngValue]="null">+ Add a country</option>
                @for (c of countryChoices(); track c.id) { <option [ngValue]="c.id">{{ c.name }}</option> }
              </select>
            </div>
          </div>
          <label class="fl">League
            <select class="in" [ngModel]="q().league ?? null" (ngModelChange)="set({ league: $event })" name="league">
              <option [ngValue]="null">Any league</option>
              @for (l of leagueChoices(); track l.id) { <option [ngValue]="l.id">{{ l.name }}</option> }
            </select>
          </label>
          <label class="fl">Nationality
            <select class="in" [ngModel]="q().nationality ?? null" (ngModelChange)="set({ nationality: $event })" name="nationality">
              <option [ngValue]="null">Any</option>
              @for (c of options()?.countries ?? []; track c.id) { <option [ngValue]="c.id">{{ c.name }}</option> }
            </select>
          </label>
          <div class="fl">His club, against yours
            <div class="seg" role="group" aria-label="Club level">
              @for (l of clubLevels; track l.key) {
                <button type="button" [class.on]="hasLevel(l.key)" (click)="toggleLevel(l.key)">{{ l.label }}</button>
              }
            </div>
          </div>
        </div>
      </details>

      <details>
        <summary><span class="lbl">Profile</span><span class="set">{{ profileSummary() }}</span></summary>
        <div class="stack">
          <div class="fl">Stronger foot
            <div class="seg" role="group" aria-label="Foot">
              <button type="button" [class.on]="q().foot == null" (click)="set({ foot: null })">Any</button>
              <button type="button" [class.on]="q().foot === 1" (click)="set({ foot: 1 })">Left</button>
              <button type="button" [class.on]="q().foot === 0" (click)="set({ foot: 0 })">Right</button>
            </div>
          </div>
          <label class="fl">Height from (cm)<input class="in" type="number" min="150" max="210" placeholder="Any" [ngModel]="q().minHeight"
                 (ngModelChange)="set({ minHeight: num($event) })" name="minHeight" /></label>
          <label class="fl">Skill
            <select class="in" [ngModel]="q().skill ?? null" (ngModelChange)="set({ skill: $event })" name="skill">
              <option [ngValue]="null">Any</option>
              @for (s of options()?.skills ?? []; track s) { <option [ngValue]="s">{{ s }}</option> }
            </select>
          </label>
          <label class="fl">Personality
            <select class="in" [ngModel]="q().personality ?? null" (ngModelChange)="set({ personality: $event })" name="personality">
              <option [ngValue]="null">Any</option>
              @for (p of options()?.personalities ?? []; track p) { <option [ngValue]="p">{{ p }}</option> }
            </select>
          </label>
          <p class="note">A personality is known only for a man your staff have watched enough of.</p>
        </div>
      </details>

      <details>
        <summary><span class="lbl">Scouting</span><span class="set">{{ knowledgeLabel() }}</span></summary>
        <div class="seg" role="group" aria-label="How well you know him">
          @for (k of knowledge; track k.label) {
            <button type="button" [class.on]="(q().knowledge ?? null) === k.key" (click)="set({ knowledge: k.key })">{{ k.label }}</button>
          }
        </div>
        <label class="chk"><input type="checkbox" [ngModel]="q().shortlistOnly" (ngModelChange)="set({ shortlistOnly: $event })" name="shortlistOnly" />On my shortlist only</label>
      </details>
    </form>
  `,
  styles: `
    :host { display: block; width: 100%; min-width: 0; min-height: 0; overflow: auto; }
    .in, select, input { max-width: 100%; }
    .rail { display: flex; flex-direction: column; gap: 10px; }
    .top { display: flex; justify-content: space-between; align-items: center; }
    .title { font: 700 19px var(--heading); }
    .link { background: none; border: 0; color: var(--accent); font: 600 12px var(--body-font); cursor: pointer; padding: 6px 0; }
    .fl { display: flex; flex-direction: column; gap: 5px; font-size: 12px; color: var(--muted); min-width: 0; }
    .in { height: 36px; box-sizing: border-box; padding: 0 10px; border-radius: 9px; border: 1px solid var(--line-strong);
      background: var(--fill); color: var(--text); font: inherit; font-size: 13px; min-width: 0; }
    .in:focus { outline: none; border-color: var(--accent-line); }
    .saved { display: flex; gap: 6px; align-items: flex-end; }
    .saved .fl { flex: 1; }
    .btn { height: 36px; padding: 0 12px; border-radius: 9px; border: 1px solid var(--line-strong); background: transparent;
      color: var(--text); font: 600 12px var(--body-font); cursor: pointer; }
    .saved-list, .tags { display: flex; flex-wrap: wrap; gap: 5px; align-items: center; }
    .tag { display: inline-flex; align-items: center; gap: 5px; height: 26px; padding: 0 4px 0 9px; border-radius: 999px;
      background: var(--accent-soft); color: var(--accent); font-size: 12px; font-weight: 600; }
    .tag button { width: 18px; height: 18px; border-radius: 50%; border: 0; background: rgba(255, 255, 255, .08); color: inherit;
      cursor: pointer; font: 700 11px/18px sans-serif; padding: 0; }
    .tags .add { height: 28px; flex: 1 1 140px; font-size: 12px; }
    details { border-top: 1px solid var(--line); padding: 10px 0 2px; }
    summary { list-style: none; cursor: pointer; display: flex; justify-content: space-between; align-items: center; gap: 8px; padding-bottom: 8px; }
    summary::-webkit-details-marker { display: none; }
    .lbl { font: 700 10.5px var(--body-font); letter-spacing: .12em; text-transform: uppercase; color: var(--faint); }
    .set { font-size: 11.5px; color: var(--accent); text-align: right; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .pitch { position: relative; height: 230px; border-radius: 10px; overflow: hidden; margin-bottom: 8px;
      background: linear-gradient(180deg, #123826, #0f2f20); border: 1px solid rgba(255, 255, 255, .1); }
    .pitch i { position: absolute; border: 1px solid rgba(255, 255, 255, .16); }
    .pitch .half { left: 8%; right: 8%; top: 50%; border-width: 1px 0 0; }
    .pitch .box { left: 30%; right: 30%; height: 15%; }
    .pitch .box.low { bottom: 0; border-bottom: 0; }
    .pitch .box.high { top: 0; border-top: 0; }
    .spot { position: absolute; transform: translate(-50%, -50%); height: 26px; min-width: 40px; padding: 0 6px; border-radius: 7px;
      border: 0; cursor: pointer; font: 700 10.5px var(--body-font); background: rgba(7, 10, 18, .72); color: #c9d0dc;
      box-shadow: inset 0 0 0 1px rgba(255, 255, 255, .18); }
    .spot.on { background: var(--accent); color: var(--accent-ink); box-shadow: none; }
    .seg { display: flex; flex-wrap: wrap; gap: 4px; margin-bottom: 8px; }
    .seg button { height: 30px; padding: 0 10px; border-radius: 8px; border: 0; cursor: pointer; font: 600 12px var(--body-font);
      background: var(--fill); color: #9aa4b6; }
    .seg button.on { background: rgba(90, 169, 255, .16); color: #8cc4ff; box-shadow: inset 0 0 0 1px rgba(90, 169, 255, .4); }
    .two { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 8px; }
    .stack, .checks { display: flex; flex-direction: column; gap: 8px; }
    .checks { margin-bottom: 8px; }
    .chk { display: flex; align-items: flex-start; gap: 8px; font-size: 12.5px; color: var(--text); cursor: pointer; line-height: 1.35; margin-bottom: 6px; }
    .chk input { accent-color: var(--accent); width: 15px; height: 15px; margin: 1px 0 0; flex: none; }
    .note { margin: 6px 0 8px; font-size: 11.5px; color: var(--faint); line-height: 1.45; }
  `,
})
export class SearchFilters {
  readonly q = model.required<SearchQuery>({ alias: 'query' });
  readonly options = input<SearchOptions | null>(null);
  readonly saved = input<SavedSearch[]>([]);
  readonly save = output<string>();
  readonly forget = output<number>();

  protected readonly pitch = PITCH;
  protected readonly availability = AVAILABILITY;
  protected readonly clubLevels = [
    { key: 'stronger', label: 'Stronger' }, { key: 'similar', label: 'Similar' }, { key: 'weaker', label: 'Weaker' },
  ];
  protected readonly knowledge: { key: string | null; label: string }[] = [
    { key: null, label: 'Any' }, { key: 'well', label: 'Known well' }, { key: 'partly', label: 'Partly' }, { key: 'unknown', label: 'Not scouted' },
  ];

  protected set(patch: Partial<SearchQuery>) {
    this.q.set({ ...this.q(), ...patch, page: 0 });
  }

  protected reset() {
    this.q.set({ sort: this.q().sort, pageSize: this.q().pageSize, page: 0 });
  }

  protected num(v: unknown): number | null {
    const n = typeof v === 'number' ? v : Number(v);
    return v === null || v === '' || !Number.isFinite(n) ? null : n;
  }

  protected thousands(v: number | null | undefined) { return v == null ? null : Math.round(v / 1000); }
  protected fromThousands(v: unknown) { const n = this.num(v); return n == null ? null : n * 1000; }

  protected has(position: string) { return (this.q().positions ?? []).includes(position); }

  protected togglePosition(position: string) {
    const now = this.q().positions ?? [];
    this.set({ positions: now.includes(position) ? now.filter(p => p !== position) : [...now, position] });
  }

  protected hasLevel(key: string) { return (this.q().clubLevels ?? []).includes(key); }

  protected toggleLevel(key: string) {
    const now = this.q().clubLevels ?? [];
    this.set({ clubLevels: now.includes(key) ? now.filter(l => l !== key) : [...now, key] });
  }

  protected readonly chosenCountries = computed(() => {
    const ids = this.q().countries ?? [];
    return (this.options()?.countries ?? []).filter(c => ids.includes(c.id));
  });

  protected readonly countryChoices = computed(() => {
    const conf = this.q().confederation;
    const ids = this.q().countries ?? [];
    return (this.options()?.countries ?? []).filter(c => !ids.includes(c.id) && (conf == null || c.group === conf));
  });

  /** The leagues of the countries picked, else of the confederation, else all of them. */
  protected readonly leagueChoices = computed(() => {
    const opts = this.options();
    if (!opts) return [];
    const ids = this.q().countries ?? [];
    const conf = this.q().confederation;
    const inConf = new Set(opts.countries.filter(c => conf == null || c.group === conf).map(c => c.id));
    return opts.leagues.filter(l => ids.length ? ids.includes(l.group) : inConf.has(l.group));
  });

  protected addCountry(id: number | null) {
    if (id == null) return;
    this.set({ countries: [...(this.q().countries ?? []), id], league: null });
  }

  protected removeCountry(id: number) {
    this.set({ countries: (this.q().countries ?? []).filter(c => c !== id), league: null });
  }

  protected loadSaved(id: number | null) {
    const s = this.saved().find(x => x.id === id);
    if (s) this.q.set({ ...s.query, sort: s.query.sort ?? this.q().sort, pageSize: this.q().pageSize, page: 0 });
  }

  protected saveAs() {
    const name = prompt('Save this search as…');
    if (name?.trim()) this.save.emit(name.trim());
  }

  protected readonly ageSummary = computed(() => {
    const q = this.q();
    const age = q.minAge || q.maxAge ? `${q.minAge ?? 'any'}–${q.maxAge ?? 'any'}` : '';
    const lvl = q.minLevel ? `${q.minLevel}+` : '';
    const pot = q.minPotential ? `pot ${q.minPotential}+` : '';
    return [age, lvl, pot].filter(Boolean).join(' · ') || 'any';
  });

  protected readonly moneySummary = computed(() => {
    const q = this.q();
    return [q.affordable ? 'affordable' : '', q.maxFee ? `≤ €${Math.round(q.maxFee / 1000)}k` : '', q.maxWage ? `≤ €${q.maxWage}/wk` : '']
      .filter(Boolean).join(' · ') || 'any';
  });

  protected readonly availabilityLabel = computed(() =>
    (AVAILABILITY.find(a => a.key === (this.q().availability ?? null))?.label ?? 'Anyone').toLowerCase());

  protected readonly whereSummary = computed(() => {
    const q = this.q();
    const conf = this.options()?.confederations.find(c => c.id === q.confederation)?.name;
    const n = (q.countries ?? []).length;
    return [conf, n ? `${n} countr${n === 1 ? 'y' : 'ies'}` : '', q.league ? 'one league' : '', q.nationality ? 'nationality' : '',
      (q.clubLevels ?? []).join('/')].filter(Boolean).join(' · ') || 'anywhere';
  });

  protected readonly profileSummary = computed(() => {
    const q = this.q();
    return [q.foot === 1 ? 'left foot' : q.foot === 0 ? 'right foot' : '', q.minHeight ? `${q.minHeight}cm+` : '', q.skill ?? '', q.personality ?? '']
      .filter(Boolean).join(' · ') || 'any';
  });

  protected readonly knowledgeLabel = computed(() => {
    const k = this.knowledge.find(x => x.key === (this.q().knowledge ?? null))?.label ?? 'Any';
    return (k + (this.q().shortlistOnly ? ' · shortlist' : '')).toLowerCase();
  });
}
