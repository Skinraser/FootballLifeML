import { Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { debounce } from '@ui/shared/debounce';
import { money } from '../../core/format';
import { SearchQuery } from '../../core/models';
import { AVAILABILITY } from '../../shared/search-filters';
import { MatDialog } from '@angular/material/dialog';
import { firstValue, openCareerDialog } from '../../shared/dialogs';
import { ListPickData, ListPickDialog } from '../../shared/list-pick-dialog';
import { ChoiceRow } from '../../shared/stepper';
import { NEW_QUERY, Stepper, TransferStep, TxBar, TX_STYLES, moneyLadder, worthLabel } from './common';

type Group = 'position' | 'age' | 'money' | 'availability' | 'where' | 'profile' | 'scouting';

/** Where each position stands on the little pitch, in per cent of its width and height. */
const PITCH: { name: string; x: number; y: number }[] = [
  { name: 'CF', x: 50, y: 9 },
  { name: 'LWF', x: 16, y: 19 }, { name: 'SS', x: 50, y: 22 }, { name: 'RWF', x: 84, y: 19 },
  { name: 'AMF', x: 50, y: 35 },
  { name: 'LMF', x: 16, y: 48 }, { name: 'CMF', x: 50, y: 48 }, { name: 'RMF', x: 84, y: 48 },
  { name: 'DMF', x: 50, y: 61 },
  { name: 'LB', x: 16, y: 73 }, { name: 'CB', x: 50, y: 76 }, { name: 'RB', x: 84, y: 73 },
  { name: 'GK', x: 50, y: 91 },
];

/**
 * The search's filters, one group at a time: seven rows that each say what is set, and A opens
 * the one you want beside them. Numbers are stepped with left and right, choices are pressed, and
 * the count of who matches moves as you go; X shows them.
 */
@Component({
  selector: 'fl-transfers-refine',
  imports: [Stepper, ChoiceRow, TxBar],
  template: `
    <div class="tx">
      <fl-tx-bar [crumbs]="['Transfers', 'Search', flow.title()]" />
      <div class="refine">
        <div class="rows">
          @for (g of groups; track g.key; let i = $index) {
            <button type="button" class="frow" [class.open]="open() === g.key" [attr.data-row]="g.key" [attr.data-first]="i === 0 ? '' : null"
                    (click)="openGroup(g.key)" (keydown.arrowright)="openGroup(g.key); $event.preventDefault()">
              <b>{{ g.label }}</b>
              <span [class.set]="summary()[g.key] !== g.none">{{ summary()[g.key] }}</span>
              <em>›</em>
            </button>
          }
          <button type="button" class="frow reset" (click)="reset()"><b>Clear every filter</b></button>
        </div>

        <section class="sheet" data-sheet>
          @switch (open()) {
            @case ('position') {
              <h3>Position</h3>
              <div class="pitch">
                <i class="half"></i><i class="box high"></i><i class="box low"></i>
                @for (p of pitch; track p.name) {
                  <button type="button" class="spot" [class.on]="has(p.name)" [style.left.%]="p.x" [style.top.%]="p.y"
                          (click)="togglePosition(p.name)">{{ p.name }}</button>
                }
              </div>
              <fl-choice label="Who counts" [options]="canPlay" [value]="!!q().canPlay" (valueChange)="set({ canPlay: !!$event })" />
            }
            @case ('age') {
              <h3>Age and ability</h3>
              <fl-stepper label="Age from" [start]="18" [min]="15" [max]="45" [value]="q().minAge ?? null" (valueChange)="set({ minAge: $event })" />
              <fl-stepper label="Age up to" [start]="30" [min]="15" [max]="45" [value]="q().maxAge ?? null" (valueChange)="set({ maxAge: $event })" />
              <fl-stepper label="Level at least" [start]="60" [min]="40" [max]="99" [value]="q().minLevel ?? null" (valueChange)="set({ minLevel: $event })" />
              <fl-stepper label="Potential at least" [start]="70" [min]="40" [max]="99" [value]="q().minPotential ?? null" (valueChange)="set({ minPotential: $event })" />
              <p class="fine">Level is as your scouts read him: a man you have never watched counts by the middle of his range.</p>
            }
            @case ('money') {
              <h3>Money</h3>
              <button type="button" class="toggle" [class.on]="q().affordable" (click)="set({ affordable: !q().affordable })">
                <i></i>Affordable now<small>the fee in your budget, his wage in your wage room</small></button>
              <fl-stepper label="Fee up to" [values]="fees" [format]="fmt" [value]="q().maxFee ?? null" (valueChange)="set({ maxFee: $event })" />
              <fl-stepper label="Wage up to, a week" [values]="wages" [format]="fmt" [value]="q().maxWage ?? null" (valueChange)="set({ maxWage: $event })" />
              <fl-stepper label="Worth from" [values]="fees" [format]="fmt" [value]="q().minValue ?? null" (valueChange)="set({ minValue: $event })" />
              <fl-stepper label="Worth up to" [values]="fees" [format]="fmt" [value]="q().maxValue ?? null" (valueChange)="set({ maxValue: $event })" />
              <p class="fine">The fee is what his club would ask. What he is worth is as your scouts read him.</p>
            }
            @case ('availability') {
              <h3>Availability</h3>
              <fl-choice label="Who" [options]="availability" [value]="q().availability ?? null" (valueChange)="set({ availability: $event ?? null })" />
              <button type="button" class="toggle" [class.on]="q().willing" (click)="set({ willing: !q().willing })"><i></i>Would consider joining you</button>
              <button type="button" class="toggle" [class.on]="q().hideInjured" (click)="set({ hideInjured: !q().hideInjured })"><i></i>Leave out the injured</button>
              <button type="button" class="toggle" [class.on]="q().hideRivals" (click)="set({ hideRivals: !q().hideRivals })"><i></i>Leave out your league's rivals</button>
            }
            @case ('where') {
              <h3>Where he plays</h3>
              <fl-choice label="Confederation" [options]="confederations()" [value]="q().confederation ?? null" (valueChange)="setConfederation($event ?? null)" />
              <div class="levels">
                <span class="lbl">His club, against yours</span>
                @for (l of clubLevels; track l.key) {
                  <button type="button" [class.on]="hasLevel(l.key)" (click)="toggleLevel(l.key)">{{ l.label }}</button>
                }
              </div>
              <button type="button" class="list-row" (click)="pickCountries()"><span>Countries</span><b [class.set]="(q().countries ?? []).length">{{ countriesShown() }}</b><em>A ›</em></button>
              <button type="button" class="list-row" (click)="pickLeague()"><span>League</span><b [class.set]="q().league != null">{{ leagueShown() }}</b><em>A ›</em></button>
              <button type="button" class="list-row" (click)="pickClub()"><span>Club</span><b [class.set]="q().club != null">{{ clubShown() }}</b><em>A ›</em></button>
              <button type="button" class="list-row" (click)="pickNation()"><span>His nationality</span><b [class.set]="q().nationality != null">{{ nationShown() }}</b><em>A ›</em></button>
            }
            @case ('profile') {
              <h3>Profile</h3>
              <fl-choice label="Stronger foot" [options]="feet" [value]="q().foot ?? null" (valueChange)="set({ foot: $event ?? null })" />
              <fl-stepper label="Height from (cm)" [start]="180" [min]="150" [max]="210" [value]="q().minHeight ?? null" (valueChange)="set({ minHeight: $event })" />
              <button type="button" class="list-row" (click)="pickWord('skill')"><span>Skill</span><b [class.set]="!!q().skill">{{ q().skill ?? 'any' }}</b><em>A ›</em></button>
              <button type="button" class="list-row" (click)="pickWord('personality')"><span>Personality</span><b [class.set]="!!q().personality">{{ q().personality ?? 'any' }}</b><em>A ›</em></button>
            }
            @case ('scouting') {
              <h3>Scouting</h3>
              <fl-choice label="How well you know him" [options]="knowledge" [value]="q().knowledge ?? null" (valueChange)="set({ knowledge: $event ?? null })" />
              <button type="button" class="toggle" [class.on]="q().shortlistOnly" (click)="set({ shortlistOnly: !q().shortlistOnly })"><i></i>Only players on my shortlist</button>
            }
          }
          <button type="button" class="match" (click)="see()">
            <b>{{ count() === null ? '…' : count()! >= 5000 ? '5,000+' : count()!.toLocaleString('en-GB') }}</b>
            <span>players match<small>X to see them</small></span>
          </button>
        </section>
      </div>
    </div>
  `,
  styles: [TX_STYLES, `
    .refine { flex: 1; min-height: 0; display: grid; grid-template-columns: minmax(0, 1fr) minmax(420px, 1.05fr); gap: 18px; }
    .rows { display: flex; flex-direction: column; gap: 8px; min-height: 0; overflow: auto; }
    .frow { display: flex; align-items: center; gap: 14px; padding: 0 20px; min-height: 50px; border-radius: 13px; text-align: left;
      background: linear-gradient(180deg, var(--panel), var(--panel-2)); border: 1px solid var(--line); color: var(--text); cursor: pointer; }
    .frow b { font: 700 19px var(--heading); width: 170px; flex: none; }
    .frow span { flex: 1; color: var(--muted); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .frow span.set { color: var(--accent); font-weight: 600; }
    .frow em { font-style: normal; color: var(--faint); font-size: 20px; }
    .frow.open { border-color: var(--accent-line); background: var(--accent-soft); }
    .frow.reset { min-height: 46px; background: none; border-style: dashed; }
    .frow.reset b { width: auto; font-size: 15px; color: var(--muted); }
    .sheet { min-height: 0; overflow: auto; display: flex; flex-direction: column; gap: 14px; padding: 20px 22px; border-radius: 18px;
      background: var(--panel-2); border: 1px solid var(--accent-line); }
    .sheet h3 { margin: 0; font: 800 26px var(--heading); }
    .fine { margin: 0; color: var(--faint); font-size: 12.5px; }
    .toggle { display: flex; align-items: center; gap: 12px; flex-wrap: wrap; padding: 12px 16px; border-radius: 12px; text-align: left;
      background: var(--inset); border: 1px solid var(--line); color: var(--text); font: 600 15px var(--body-font); cursor: pointer; }
    .toggle i { width: 20px; height: 20px; border-radius: 6px; border: 2px solid var(--line-strong); flex: none; }
    .toggle.on i { background: var(--accent); border-color: var(--accent); box-shadow: inset 0 0 0 3px var(--panel-2); }
    .toggle small { flex-basis: 100%; margin-left: 32px; color: var(--faint); font-weight: 500; font-size: 12.5px; }
    .choices { display: flex; flex-wrap: wrap; gap: 6px; align-items: center; }
    .choices .k { flex-basis: 100%; }
    .choices button, .seg button { height: 40px; padding: 0 14px; border-radius: 10px; border: 1px solid var(--line); background: var(--inset);
      color: var(--muted); font: 600 14px var(--body-font); cursor: pointer; }
    .choices button.on, .seg button.on { background: var(--info-soft); color: var(--info); border-color: color-mix(in srgb, var(--info) 45%, transparent); }
    .seg { display: flex; gap: 6px; }
    .lists { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 10px; min-height: 150px; flex: 1 1 0; }
    .lists.two { grid-template-columns: repeat(2, minmax(0, 1fr)); }
    .pick { display: flex; flex-direction: column; gap: 6px; min-height: 0; }
    .pick .scroll { flex: 1; min-height: 0; overflow: auto; display: flex; flex-direction: column; gap: 3px; padding: 2px; }
    .pick button { text-align: left; padding: 8px 10px; border-radius: 8px; border: 1px solid transparent; background: var(--inset); color: var(--muted);
      font: 500 13px var(--body-font); cursor: pointer; }
    .pick button.on { background: var(--info-soft); color: var(--info); border-color: color-mix(in srgb, var(--info) 45%, transparent); font-weight: 600; }
    .pitch { position: relative; height: 340px; border-radius: 12px; overflow: hidden; flex: none;
      background: linear-gradient(180deg, #123826, #0f2f20); border: 1px solid rgba(255, 255, 255, .1); }
    .pitch i { position: absolute; border: 1px solid rgba(255, 255, 255, .16); }
    .pitch .half { left: 8%; right: 8%; top: 50%; border-width: 1px 0 0; }
    .pitch .box { left: 30%; right: 30%; height: 14%; }
    .pitch .box.low { bottom: 0; border-bottom: 0; }
    .pitch .box.high { top: 0; border-top: 0; }
    .spot { position: absolute; transform: translate(-50%, -50%); height: 34px; min-width: 54px; padding: 0 8px; border-radius: 9px; border: 0; cursor: pointer;
      font: 700 13px var(--body-font); background: rgba(7, 10, 18, .75); color: #c9d0dc; box-shadow: inset 0 0 0 1px rgba(255, 255, 255, .2); }
    .spot.on { background: var(--accent); color: var(--accent-ink); box-shadow: none; }
    .levels { display: flex; align-items: center; gap: 8px; padding: 8px 10px 8px 16px; border-radius: 12px; background: var(--inset); border: 1px solid var(--line); }
    .levels .lbl { flex: 1; color: var(--muted); font-size: 14px; }
    .levels button { height: 38px; padding: 0 14px; border-radius: 10px; border: 1px solid var(--line); background: var(--fill); color: var(--muted); font: 600 14px var(--body-font); cursor: pointer; }
    .levels button.on { background: var(--info-soft); color: var(--info); border-color: color-mix(in srgb, var(--info) 45%, transparent); }
    .list-row { display: flex; align-items: center; gap: 12px; padding: 12px 16px; border-radius: 12px; background: var(--inset); border: 1px solid var(--line);
      color: var(--text); font: inherit; text-align: left; cursor: pointer; }
    .list-row span { flex: 1; color: var(--muted); font-size: 14px; }
    .list-row b { font: 700 18px var(--heading); color: var(--faint); max-width: 60%; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .list-row b.set { color: var(--accent); }
    .list-row em { font-style: normal; color: var(--faint); font-size: 13px; }
    .match { position: sticky; bottom: 0; margin-top: auto; display: flex; align-items: center; gap: 16px; padding: 14px 18px; border-radius: 14px; border: 1px solid transparent;
      background: color-mix(in srgb, var(--purple) 22%, var(--panel-2)); color: var(--text); text-align: left; cursor: pointer; flex: none; }
    .match b { font: 800 40px/1 var(--heading); color: var(--purple); }
    .match span { display: flex; flex-direction: column; font-size: 15px; }
    .match small { color: var(--faint); font-size: 12.5px; }
  `],
})
export class TransfersRefinePage extends TransferStep {
  protected override readonly hints = 'A Open / choose · X See the players · Y Save this search · B Back';
  protected override readonly hasSecondary = true;
  protected override readonly up = '/transfers/search';
  protected readonly q = this.flow.query;
  protected readonly options = this.flow.options;
  protected readonly open = signal<Group>('position');
  protected readonly count = signal<number | null>(null);
  protected readonly pitch = PITCH;
  protected readonly availability = AVAILABILITY;
  protected readonly fees = moneyLadder(50_000, 200_000_000);
  protected readonly wages = moneyLadder(500, 500_000);
  protected readonly fmt = (v: number) => money(v);
  protected readonly clubLevels = [{ key: 'stronger', label: 'Stronger' }, { key: 'similar', label: 'Similar' }, { key: 'weaker', label: 'Weaker' }];
  protected readonly knowledge: { key: string | null; label: string }[] = [
    { key: null, label: 'Any' }, { key: 'well', label: 'Known well' }, { key: 'partly', label: 'Partly known' }, { key: 'unknown', label: 'Not scouted' },
  ];
  protected readonly groups: { key: Group; label: string; none: string }[] = [
    { key: 'position', label: 'Position', none: 'any' }, { key: 'age', label: 'Age and ability', none: 'any' },
    { key: 'money', label: 'Money', none: 'any' }, { key: 'availability', label: 'Availability', none: 'anyone' },
    { key: 'where', label: 'Where', none: 'the whole world' }, { key: 'profile', label: 'Profile', none: 'any' },
    { key: 'scouting', label: 'Scouting', none: 'known or not' },
  ];

  private readonly dialog = inject(MatDialog);
  protected readonly canPlay = [{ key: false, label: 'Plays it naturally' }, { key: true, label: 'Can play there' }];
  protected readonly feet: { key: number | null; label: string }[] = [{ key: null, label: 'Either' }, { key: 0, label: 'Right' }, { key: 1, label: 'Left' }];
  protected readonly confederations = computed(() => [{ key: null as number | null, label: 'Anywhere' },
    ...(this.options()?.confederations ?? []).map(c => ({ key: c.id as number | null, label: c.name }))]);
  protected readonly countriesShown = computed(() => {
    const ids = this.q().countries ?? [];
    if (!ids.length) return 'any';
    const names = (this.options()?.countries ?? []).filter(c => ids.includes(c.id)).map(c => c.name);
    return names.length <= 3 ? names.join(', ') : `${names.length} picked`;
  });
  protected readonly leagueShown = computed(() => this.options()?.leagues.find(l => l.id === this.q().league)?.name ?? 'any league');
  protected readonly clubShown = computed(() => this.q().club == null ? 'any club' : this.flow.clubName() ?? 'one club');
  protected readonly nationShown = computed(() => this.options()?.countries.find(c => c.id === this.q().nationality)?.name ?? 'any');

  private readonly recount = debounce(() => void this.countNow(), 250);

  constructor() {
    super();
    effect(() => {
      this.q();
      untracked(() => { this.count.set(null); this.recount(); });
    });
  }

  protected async load() {
    await this.flow.loadLists();
    this.focus('[data-first]');
  }

  private async countNow() {
    const asked = this.q();
    const n = await this.flow.count(asked).catch(() => null);
    if (this.q() === asked) this.count.set(n);
  }

  protected readonly summary = computed<Record<Group, string>>(() => {
    const q = this.q();
    const o = this.options();
    const age = q.minAge || q.maxAge ? (q.minAge && q.maxAge ? `${q.minAge}–${q.maxAge}` : q.maxAge ? `up to ${q.maxAge}` : `${q.minAge}+`) : '';
    const conf = o?.confederations.find(c => c.id === q.confederation)?.name;
    const nc = (q.countries ?? []).length;
    return {
      position: (q.positions ?? []).join(', ') + (q.positions?.length && q.canPlay ? ' (can play)' : '') || 'any',
      age: [age && `age ${age}`, q.minLevel ? `level ${q.minLevel}+` : '', q.minPotential ? `potential ${q.minPotential}+` : ''].filter(Boolean).join(' · ') || 'any',
      money: [q.affordable ? 'affordable now' : '', q.maxFee ? `fee ≤ ${money(q.maxFee)}` : '', q.maxWage ? `wage ≤ ${money(q.maxWage)}` : '', worthLabel(q)].filter(Boolean).join(' · ') || 'any',
      availability: [(AVAILABILITY.find(a => a.key === (q.availability ?? null))?.label ?? 'Anyone').toLowerCase(),
        q.willing ? 'would come' : '', q.hideInjured ? 'fit' : '', q.hideRivals ? 'no rivals' : ''].filter(x => x && x !== 'anyone').join(' · ') || 'anyone',
      where: [conf, nc ? `${nc} countr${nc === 1 ? 'y' : 'ies'}` : '', q.league ? o?.leagues.find(l => l.id === q.league)?.name : '', q.club ? this.clubShown() : '',
        q.nationality ? `${o?.countries.find(c => c.id === q.nationality)?.name ?? ''} nationality` : '',
        (q.clubLevels ?? []).join('/')].filter(Boolean).join(' · ') || 'the whole world',
      profile: [q.foot === 1 ? 'left foot' : q.foot === 0 ? 'right foot' : '', q.minHeight ? `${q.minHeight}cm+` : '', q.skill ?? '', q.personality ?? '']
        .filter(Boolean).join(' · ') || 'any',
      scouting: [this.knowledge.find(k => k.key === (q.knowledge ?? null))?.label.toLowerCase(), q.shortlistOnly ? 'shortlist only' : '']
        .filter(x => x && x !== 'any').join(' · ') || 'known or not',
    };
  });

  protected readonly countryChoices = computed(() => {
    const conf = this.q().confederation;
    return (this.options()?.countries ?? []).filter(c => conf == null || c.group === conf);
  });
  protected readonly nationChoices = this.countryChoices;
  /** The leagues of the countries picked, else of the confederation, else all of them. */
  protected readonly leagueChoices = computed(() => {
    const o = this.options();
    if (!o) return [];
    const ids = this.q().countries ?? [];
    const conf = this.q().confederation;
    const inConf = new Set(o.countries.filter(c => conf == null || c.group === conf).map(c => c.id));
    return o.leagues.filter(l => ids.length ? ids.includes(l.group) : inConf.has(l.group));
  });

  protected set(patch: Partial<SearchQuery>) { this.flow.set(patch); }
  protected has(p: string) { return (this.q().positions ?? []).includes(p); }
  protected togglePosition(p: string) {
    const now = this.q().positions ?? [];
    this.set({ positions: now.includes(p) ? now.filter(x => x !== p) : [...now, p] });
  }
  protected hasLevel(k: string) { return (this.q().clubLevels ?? []).includes(k); }
  protected toggleLevel(k: string) {
    const now = this.q().clubLevels ?? [];
    this.set({ clubLevels: now.includes(k) ? now.filter(x => x !== k) : [...now, k] });
  }
  protected setConfederation(id: number | null) { this.set({ confederation: id, countries: null, league: null, club: null }); }
  protected toggleCountry(id: number) {
    const now = this.q().countries ?? [];
    this.set({ countries: now.includes(id) ? now.filter(x => x !== id) : [...now, id], league: null, club: null });
  }
  /** A long list in a popup; resolves to what was picked, or undefined when left with B. */
  private async list<T>(data: ListPickData<T>): Promise<T[] | undefined> {
    const ref = openCareerDialog<ListPickDialog<T>, ListPickData<T>, T[] | undefined>(this.dialog, ListPickDialog, data,
      { width: 'min(860px, 92vw)', autoFocus: false });
    const r = await firstValue(ref.afterClosed());
    return r;
  }

  private sheetBack(label: string) {
    setTimeout(() => Array.from(document.querySelectorAll<HTMLElement>('.tx [data-sheet] .list-row'))
      .find(b => b.querySelector('span')?.textContent === label)?.focus(), 30);
  }

  protected async pickCountries() {
    const conf = this.options()?.confederations.find(c => c.id === this.q().confederation)?.name;
    const r = await this.list<number>({ title: 'Countries', sub: conf ? `in ${conf}` : 'anywhere', multi: true,
      options: this.countryChoices().map(c => ({ key: c.id, label: c.name })), picked: this.q().countries ?? [] });
    if (r) this.set({ countries: r.length ? r : null, league: null, club: null });
    this.sheetBack('Countries');
  }

  protected async pickLeague() {
    const r = await this.list<number>({ title: 'League', multi: false, anyLabel: 'Any league',
      options: this.leagueChoices().map(l => ({ key: l.id, label: l.name })), picked: this.q().league != null ? [this.q().league!] : [] });
    if (r) this.set({ league: r[0] ?? null, club: null });
    this.sheetBack('League');
  }

  /** A club is picked from its league: the one set, or one asked for first. */
  protected async pickClub() {
    let league = this.q().league;
    if (league == null) {
      const l = await this.list<number>({ title: 'Club', sub: 'which league is it in?', multi: false, anyLabel: 'Any club',
        options: this.leagueChoices().map(x => ({ key: x.id, label: x.name })), picked: [] });
      if (l && !l.length) this.set({ club: null });
      league = l?.[0] ?? null;
    }
    if (league != null) {
      const from = league;
      await this.notify.guard(async () => {
        const clubs = await this.flow.clubsOf(from);
        const r = await this.list<number>({ title: 'Club', sub: this.options()?.leagues.find(l => l.id === from)?.name, multi: false, anyLabel: 'Any club',
          options: clubs.map(c => ({ key: c.id, label: c.name })), picked: this.q().club != null ? [this.q().club!] : [] });
        if (r) this.set(r.length ? { league: from, club: r[0] } : { club: null });
      });
    }
    this.sheetBack('Club');
  }

  protected async pickNation() {
    const r = await this.list<number>({ title: 'His nationality', multi: false,
      options: this.nationChoices().map(c => ({ key: c.id, label: c.name })), picked: this.q().nationality != null ? [this.q().nationality!] : [] });
    if (r) this.set({ nationality: r[0] ?? null });
    this.sheetBack('His nationality');
  }

  protected async pickWord(what: 'skill' | 'personality') {
    const all = (what === 'skill' ? this.options()?.skills : this.options()?.personalities) ?? [];
    const now = this.q()[what];
    const r = await this.list<string>({ title: what === 'skill' ? 'Skill' : 'Personality', multi: false,
      options: all.map(x => ({ key: x, label: x })), picked: now ? [now] : [] });
    if (r) this.set({ [what]: r[0] ?? null });
    this.sheetBack(what === 'skill' ? 'Skill' : 'Personality');
  }

  protected reset() { this.flow.query.set({ ...NEW_QUERY, sort: this.q().sort }); }

  /** Opens a group beside its row and puts the pad on its first control. */
  protected openGroup(g: Group) {
    this.open.set(g);
    setTimeout(() => document.querySelector<HTMLElement>('.tx [data-sheet] button')?.focus(), 30);
  }

  /** B in a group goes back to its row before it leaves the screen. */
  protected override backInside(): boolean {
    const sheet = document.querySelector('.tx [data-sheet]');
    if (!sheet?.contains(document.activeElement)) return false;
    document.querySelector<HTMLElement>(`.tx [data-row="${this.open()}"]`)?.focus();
    return true;
  }

  protected see() { void this.router.navigateByUrl('/transfers/results'); }
  protected override primary() { this.see(); }

  protected override async secondary() {
    const name = prompt('Save this search as…');
    if (!name?.trim()) return;
    await this.notify.guard(async () => {
      await this.api.saveSearch(name.trim(), this.q());
      this.flow.saved.set(await this.api.savedSearches());
      this.notify.info(`Saved “${name.trim()}”`);
    });
  }
}
