import { Component, computed, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { CountryData, CountryStructure, StructureProblem } from '../../core/models';
import { relationIcon, relationsOf, shapeOf } from './relations';
import { cupDots, levelsOf, niceDate, playoffSpan, stageSpans } from './season-rows';
import { Timeline, TimelineRow } from './timeline';

/**
 * A country at a glance: its year drawn month by month (transfer windows, each league's phases
 * and play-offs, the cup rounds), every league and cup in one table, what leads from one
 * competition into another, and the country's own notes. The season and its windows are edited
 * here too.
 */
@Component({
  selector: 'app-country-overview',
  imports: [FormsModule, MatButtonModule, MatFormFieldModule, MatInputModule, Timeline],
  template: `
    @let s = structure();
    <div class="page">
      <div class="top">
        <div class="who">
          <div class="crumb">Country {{ s.country }}</div>
          <h1>{{ s.name }}</h1>
          <div class="facts">
            <span class="chip">{{ levels().length }} level{{ levels().length === 1 ? '' : 's' }}</span>
            <span class="chip">{{ clubs() }} clubs</span>
            <span class="chip">{{ s.cups.length }} cup{{ s.cups.length === 1 ? '' : 's' }}</span>
            <span class="chip">{{ s.season.windows.length }} transfer window{{ s.season.windows.length === 1 ? '' : 's' }}</span>
          </div>
        </div>
        <div class="state">
          @if (problems().length) { <span class="chip bad">{{ problems().length }} to fix</span> }
          @else { <span class="chip good">No problems</span> }
          @if (verifyCount()) { <span class="chip warn">{{ verifyCount() }} to verify</span> }
        </div>
      </div>

      @if (problems().length) {
        <section class="box problems">
          <div class="box-head"><h3>To fix before it can be played</h3></div>
          @for (p of problems(); track $index) {
            <button class="link-card" (click)="p.leagueId && open.emit(p.leagueId)"><span class="warning">{{ p.message }}</span></button>
          }
        </section>
      }

      <section class="box">
        <div class="box-head">
          <h3>The country's year</h3>
          <span class="hint">{{ nice(s.season.starts) }} – {{ nice(s.season.ends) }}</span>
          <button matButton="tonal" (click)="editing.set(!editing())">{{ editing() ? 'Done' : 'Edit season and windows' }}</button>
        </div>
        @if (editing()) {
          <div class="season-edit">
            <div class="line">
              <mat-form-field subscriptSizing="dynamic" class="grow"><mat-label>Season starts</mat-label>
                <input matInput type="date" [value]="s.season.starts" (change)="setSeason('starts', $any($event.target).value)" /></mat-form-field>
              <mat-form-field subscriptSizing="dynamic" class="grow"><mat-label>Season ends</mat-label>
                <input matInput type="date" [value]="s.season.ends" (change)="setSeason('ends', $any($event.target).value)" /></mat-form-field>
              <mat-form-field subscriptSizing="dynamic" class="grow"><mat-label>Average top-flight wage (€ a week)</mat-label>
                <input matInput type="number" min="0" placeholder="From its strength" [value]="s.averageWage ?? ''"
                       (change)="setAverageWage($any($event.target).value)" /></mat-form-field>
            </div>
            @for (w of s.season.windows; track $index) {
              <div class="line">
                <mat-form-field subscriptSizing="dynamic" class="grow"><mat-label>Window {{ $index + 1 }} opens</mat-label>
                  <input matInput type="date" [value]="w.opens" (change)="setWindow($index, 'opens', $any($event.target).value)" /></mat-form-field>
                <mat-form-field subscriptSizing="dynamic" class="grow"><mat-label>closes</mat-label>
                  <input matInput type="date" [value]="w.closes" (change)="setWindow($index, 'closes', $any($event.target).value)" /></mat-form-field>
                <button matButton class="icon" (click)="removeWindow($index)" aria-label="Remove window">✕</button>
              </div>
            }
            <button matButton="tonal" (click)="addWindow()">Add a window</button>
          </div>
        }
        <app-timeline [start]="s.season.starts" [end]="s.season.ends" [rows]="year()" />
      </section>

      <section class="box">
        <div class="box-head"><h3>Leagues and cups</h3><span class="hint">Click one to open it</span></div>
        <div class="scroll">
          <table class="comps">
            <thead><tr><th>Competition</th><th>Clubs</th><th>Season</th><th>Up · down</th><th>State</th></tr></thead>
            <tbody>
              @for (r of rows(); track r.id) {
                <tr (click)="open.emit(r.id)" tabindex="0" (keydown.enter)="open.emit(r.id)">
                  <td><b>{{ r.name }}</b><small>{{ r.kind }}</small></td>
                  <td>{{ r.clubs }}</td>
                  <td>{{ r.season }}</td>
                  <td>@for (m of r.moves; track $index) { @if ($index) { · } <span [class]="m.cls">{{ m.text }}</span> } @empty { <span class="muted">—</span> }</td>
                  <td>
                    @if (r.problems) { <span class="chip bad">{{ r.problems }} to fix</span> }
                    @if (r.verify) { <span class="chip warn">{{ r.verify }} to verify</span> }
                    @if (!r.problems && !r.verify) { <span class="chip good">Done</span> }
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      </section>

      <div class="cols">
        <section class="box main-col">
          <div class="box-head"><h3>What leads where</h3></div>
          <div class="leads">
            @for (l of leads(); track $index) {
              <div class="lead" [attr.data-kind]="l.kind"><b>{{ l.icon }}</b><span>{{ l.text }}</span></div>
            } @empty { <p class="hint-text">No competition sends clubs into another.</p> }
          </div>
        </section>
        <section class="box side-col checklist">
          <div class="box-head"><h3>Country notes to verify</h3></div>
          @for (n of s.season.verify; track $index) {
            <label><input type="checkbox" (change)="removeNote($index)" /><span>{{ n }}</span><span></span></label>
          } @empty { <p class="hint-text">Nothing to verify.</p> }
          <div class="line add">
            <mat-form-field subscriptSizing="dynamic" class="grow"><mat-label>Something to check</mat-label>
              <input matInput [(ngModel)]="newNote" (keydown.enter)="addNote()" /></mat-form-field>
            <button matButton="tonal" (click)="addNote()" [disabled]="!newNote.trim()">Add</button>
          </div>
        </section>
      </div>
    </div>
  `,
  styleUrls: ['./ui.scss'],
  styles: `
    .season-edit { display: flex; flex-direction: column; gap: 10px; margin-bottom: 16px; padding-bottom: 16px; border-bottom: 1px solid var(--line); }
    .scroll { overflow-x: auto; }
    .comps { width: 100%; border-collapse: collapse; min-width: 700px;
      th { font-size: 11px; font-weight: 600; letter-spacing: .06em; text-transform: uppercase; color: var(--muted); text-align: left; padding: 8px 10px; border-bottom: 1px solid var(--line); }
      td { padding: 10px; border-bottom: 1px solid var(--line); font-size: 13px; vertical-align: top; }
      td small { display: block; color: var(--muted); font-size: 12px; }
      td .chip { margin: 0 4px 4px 0; }
      tbody tr { cursor: pointer; &:hover, &:focus-visible { background: var(--hover); outline: none; } } }
    .leads { display: flex; flex-direction: column; gap: 6px; }
    .lead { display: flex; gap: 10px; align-items: baseline; padding: 8px 12px; border-radius: 9px; background: var(--panel); font-size: 13px; line-height: 1.45;
      b { width: 16px; flex: none; text-align: center; } }
    .lead[data-kind='joins'] b { color: #93c5fd; }
    .lead[data-kind='cup'] b { color: #fde047; }
    .lead[data-kind='playoff'] b { color: #fdba74; }
    .add { margin-top: 10px; }
    .mv-up { color: #6ee7b7; } .mv-po { color: #fdba74; } .mv-down { color: #fca5a5; }
    .problems .link-card { margin-bottom: 6px; }
  `,
})
export class CountryOverview {
  readonly structure = input.required<CountryStructure>();
  readonly problems = input<StructureProblem[]>([]);
  readonly leaguePreviews = input<CountryData['leaguePreviews']>({});
  readonly playoffPreviews = input<CountryData['playoffPreviews']>({});
  readonly cupPreviews = input<CountryData['cupPreviews']>({});
  readonly version = input(0);
  readonly open = output<string>();
  readonly changed = output<void>();

  protected readonly editing = signal(false);
  protected newNote = '';
  protected readonly nice = niceDate;

  protected readonly levels = computed(() => (this.version(), levelsOf(this.structure())));
  protected readonly clubs = computed(() => (this.version(), this.structure().leagues.reduce((n, l) => n + l.clubs, 0)));
  protected readonly verifyCount = computed(() => {
    this.version();
    const s = this.structure();
    return s.season.verify.length + s.leagues.reduce((n, l) => n + l.verify.length, 0) + s.cups.reduce((n, c) => n + c.verify.length, 0);
  });

  /** The year: windows first, then each league top down with its play-offs, then the cups. */
  protected readonly year = computed<TimelineRow[]>(() => {
    this.version();
    const s = this.structure();
    const rows: TimelineRow[] = [{
      label: 'Transfer windows',
      spans: s.season.windows.map((w, i) => ({ from: w.opens < s.season.starts ? s.season.starts : w.opens, to: w.closes, kind: 'window' as const,
        text: `${i === 0 ? 'Summer' : i === 1 ? 'Winter' : 'Window'} · until ${niceDate(w.closes).replace(/ \d{4}$/, '')}` })),
    }];
    for (const l of [...s.leagues].sort((a, b) => a.level - b.level || a.name.localeCompare(b.name)))
      rows.push({
        label: l.name, sub: `Level ${l.level} · ${l.clubs} clubs`,
        spans: [...stageSpans(l, this.leaguePreviews()[l.id] ?? [], 'stage'), ...playoffSpan(this.playoffPreviews()[l.id] ?? [], 'Play-off')],
      });
    for (const c of s.cups) rows.push({ label: c.name, sub: c.kind === 'single_match' ? 'One match' : `${c.rounds.length} rounds`, spans: [], dots: cupDots(c) });
    return rows;
  });

  protected readonly rows = computed(() => {
    this.version();
    const s = this.structure();
    const all = relationsOf(s);
    const problemsOf = (id: string) => this.problems().filter(p => p.leagueId === id).length;
    const leagues = [...s.leagues].sort((a, b) => a.level - b.level || a.name.localeCompare(b.name)).map(l => {
      const mine = all.filter(r => r.owner === l.id);
      const up = mine.filter(r => r.kind === 'up').reduce((n, r) => n + r.up, 0);
      const down = mine.filter(r => r.kind === 'down').reduce((n, r) => n + r.down, 0);
      const po = all.filter(r => r.kind === 'playoff' && r.leagues.includes(l.id)).length;
      const parts = [up ? { cls: 'mv-up', text: `▲${up}` } : null, po ? { cls: 'mv-po', text: `⇅${po}` } : null,
        down ? { cls: 'mv-down', text: `▼${down}` } : null].filter(x => x !== null);
      return {
        id: l.id, name: l.name, kind: `Level ${l.level}${l.bottom ? ' · bottom' : ''}`, clubs: `${l.clubs}`,
        season: shapeOf(l).join(', '), moves: parts,
        problems: problemsOf(l.id), verify: l.verify.length,
      };
    });
    const cups = s.cups.map(c => {
      const p = this.cupPreviews()[c.id];
      const clubs = c.kind === 'single_match' ? 2 : (p?.reduce((n, r) => n + r.entering, 0) ?? 0);
      return {
        id: c.id, name: c.name, kind: c.kind === 'single_match' ? 'One match' : 'Knockout', clubs: `${clubs}`,
        season: c.kind === 'single_match' ? `On ${niceDate(c.rounds[0]?.date)}` : `${c.rounds.length} rounds · final ${niceDate(c.rounds[c.rounds.length - 1]?.date)}`,
        moves: this.cupLeadsTo(c.id) ? [{ cls: 'muted', text: this.cupLeadsTo(c.id) }] : [], problems: problemsOf(c.id), verify: c.verify.length,
      };
    });
    return [...leagues, ...cups];
  });

  /** Every way one competition sends clubs into another, beyond plain up and down. */
  protected readonly leads = computed(() => {
    this.version();
    const s = this.structure();
    const name = (id: string | null | undefined) => s.leagues.find(l => l.id === id)?.name ?? s.cups.find(c => c.id === id)?.name
      ?? s.groups.find(g => g.id === id)?.leagues.map(x => s.leagues.find(l => l.id === x)?.name ?? x).join(' / ') ?? id ?? '?';
    const out: { kind: string; icon: string; text: string }[] = [];
    for (const r of relationsOf(s).filter(r => r.kind === 'joins' || (r.kind === 'playoff' && !r.plain)))
      out.push({ kind: r.kind, icon: relationIcon(r), text: r.text });
    for (const c of s.cups) {
      if (c.kind === 'single_match') {
        const who = c.participants.map(p => (p.kind === 'cup_winner' ? `${name(p.cup)}'s winner` : `${name(p.league)}'s ${p.place ?? '?'}${suffix(p.place)}`));
        out.push({ kind: 'cup', icon: '●', text: `${c.name}: ${who.join(' v ') || 'nobody set yet'}` + (c.fallback ? `; if they are the same club, ${name(c.fallback.league)}'s ${c.fallback.place}${suffix(c.fallback.place)} plays` : '') });
        continue;
      }
      const byRound = c.rounds.map(r => ({ r, who: c.entries.filter(e => e.round === r.id).map(e => (e.selection === 'all' ? name(e.league) : `${e.count ?? '?'} of ${name(e.league)}`)) }))
        .filter(x => x.who.length);
      const named = new Set(c.entries.map(e => e.league));
      const out2 = s.leagues.filter(l => !named.has(l.id) && !s.groups.some(g => named.has(g.id) && g.leagues.includes(l.id)));
      out.push({ kind: 'cup', icon: '●', text: `${c.name}: ` + (byRound.map(x => `${x.who.join(' and ')} enter in the ${x.r.name.toLowerCase()}`).join('; ') || 'nobody enters yet')
        + (out2.length ? `; ${out2.map(l => l.name).join(', ')} ${out2.length === 1 ? 'does' : 'do'} not enter` : '') });
    }
    return out;
  });

  private cupLeadsTo(id: string) {
    const to = this.structure().cups.filter(c => c.participants.some(p => p.cup === id)).map(c => c.name);
    return to.length ? `Winner → ${to.join(', ')}` : '';
  }

  protected setSeason(which: 'starts' | 'ends', v: string) { this.structure().season[which] = v; this.changed.emit(); }
  /** What a top-flight player really earns a week; empty to go by the league's strength. Its clubs' money is brought down to it where the game pays far more. */
  protected setAverageWage(v: string) {
    const n = v === '' ? null : Math.max(0, Math.round(Number(v)));
    this.structure().averageWage = n === null || Number.isNaN(n) ? null : n;
    this.changed.emit();
  }
  protected setWindow(i: number, which: 'opens' | 'closes', v: string) { this.structure().season.windows[i][which] = v; this.changed.emit(); }
  protected removeWindow(i: number) { this.structure().season.windows.splice(i, 1); this.changed.emit(); }
  protected addWindow() {
    const s = this.structure();
    s.season.windows.push({ opens: s.season.starts, closes: s.season.starts });
    this.changed.emit();
  }

  protected removeNote(i: number) { this.structure().season.verify.splice(i, 1); this.changed.emit(); }
  protected addNote() {
    const n = this.newNote.trim();
    if (!n) return;
    this.newNote = '';
    this.structure().season.verify.push(n);
    this.changed.emit();
  }
}

function suffix(n: number | null | undefined) {
  if (n == null) return '';
  const t = n % 100;
  return t >= 11 && t <= 13 ? 'th' : ['th', 'st', 'nd', 'rd'][n % 10] ?? 'th';
}
