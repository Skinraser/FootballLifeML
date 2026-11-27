import { Component, computed, input, model, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatTabsModule } from '@angular/material/tabs';
import { CountryStructure, CupEntry, CupRound, CupRoundPreview, CupSlot, CupStructure, StructureCatalog } from '../../core/models';
import { niceDate } from './season-rows';

/**
 * One cup of a structure. A knockout cup is its rounds (dates, legs, what decides a level tie)
 * and who enters at which round; the bracket tab shows what the league sizes make of it. A
 * super cup is one match between two places earned elsewhere. Edits go straight into the cup
 * and `changed` fires, so the page re-checks the country and the API redraws the bracket.
 */
@Component({
  selector: 'app-cup-editor',
  imports: [FormsModule, MatTabsModule, MatFormFieldModule, MatInputModule, MatSelectModule, MatButtonModule],
  templateUrl: './cup-editor.html',
  styleUrls: ['./ui.scss', './cup-editor.scss'],
})
export class CupEditor {
  readonly cup = input.required<CupStructure>();
  readonly structure = input.required<CountryStructure>();
  readonly catalog = input.required<StructureCatalog>();
  readonly preview = input<CupRoundPreview[] | undefined>();
  readonly version = input(0);
  readonly tab = model(0);
  readonly changed = output<void>();
  /** How many problems the country's check found in this cup. */
  readonly problems = input(0);
  /** A league or cup to open, from a link on this page. */
  readonly open = output<string>();
  readonly remove = output<void>();
  /** Each club an entry names, with the league the data has it in (null: not in the data). */
  readonly namedClubs = input<Record<string, string | null>>({});

  protected readonly nice = niceDate;
  /** The round open in the round editor. */
  protected readonly roundAt = signal(0);
  protected readonly round = computed(() => {
    this.version();
    const rounds = this.cup().rounds;
    return rounds[Math.min(this.roundAt(), rounds.length - 1)] ?? null;
  });

  protected nameOf(id: string | null | undefined) {
    const s = this.structure();
    return s.leagues.find(l => l.id === id)?.name ?? s.cups.find(c => c.id === id)?.name
      ?? (s.groups.find(g => g.id === id) ? `All of level ${s.groups.find(g => g.id === id)!.level}` : id ?? '?');
  }

  /** Each round as a column: who comes in at it, what the league sizes make of it, how it is decided. */
  protected readonly roundCards = computed(() => {
    this.version();
    const c = this.cup();
    const cat = this.catalog();
    return c.rounds.map((r, i) => {
      const p = this.preview()?.find(x => x.round === r.id) ?? this.preview()?.[i] ?? null;
      const last = i === c.rounds.length - 1;
      return {
        r, i, last, p,
        entering: c.entries.filter(e => e.round === r.id).map(e => e.clubs?.length ? `${e.clubs.length} named clubs` : `${this.nameOf(e.league)} · ${e.selection === 'all' ? 'all' : (e.count ?? '?') + ' ' + (this.choice(cat.cupSelections, e.selection)?.label ?? e.selection).toLowerCase()}`),
        ties: p ? `${p.matches} ${last ? (p.matches === 1 ? 'match' : 'matches') : p.matches === 1 ? 'tie' : 'ties'}` : '',
        clubs: p ? `${p.clubs} clubs${p.byes ? ` · ${p.byes} bye${p.byes === 1 ? '' : 's'}` : ''}` : '',
        dates: r.legs === 2 ? `${niceDate(r.date)} · ${niceDate(r.secondDate)}` : niceDate(r.date),
        legs: r.legs === 2 ? 'Two legs' : 'One match',
        level: this.choice(cat.cupLevelRules, r.ifLevel)?.label ?? r.ifLevel,
        venue: this.choice(cat.cupVenues, r.venue)?.label ?? r.venue,
        after: last ? 'The winner' : p ? `→ ${p.through} go through` : '',
      };
    });
  });

  /** What winning it, or a place in it, leads to: the super cups that take its winner. */
  protected readonly leadsTo = computed(() => {
    this.version();
    const id = this.cup().id;
    return this.structure().cups.filter(c => c.participants.some(p => p.cup === id) || c.fallback?.cup === id)
      .map(c => ({ id: c.id, text: `Its winner plays the ${c.name}`, date: c.rounds[0]?.date ?? null }));
  });

  /** The clubs that enter it in all, as the bracket counts them. */
  protected readonly entering = computed(() => (this.version(), this.preview()?.reduce((n, r) => n + r.entering, 0) ?? 0));

  protected newNote = '';

  protected readonly isSuper = computed(() => (this.version(), this.cup().kind === 'single_match'));

  /** Every league and parallel-league group, top level first, for entries and super cup places. */
  protected readonly leagueChoices = computed(() => {
    this.version();
    const s = this.structure();
    const leagues = [...s.leagues].sort((a, b) => a.level - b.level || a.name.localeCompare(b.name))
      .map(l => ({ id: l.id, label: `${l.name}  ·  level ${l.level}` }));
    const groups = s.groups.map(g => ({ id: g.id, label: `All of level ${g.level} (${g.leagues.length} leagues)` }));
    // clubs named one by one, from whatever league they play in: a country whose clubs play in
    // another's (Liechtenstein's, in Switzerland)
    return [...leagues, ...groups, { id: '', label: 'Named clubs, from any league' }];
  });

  protected readonly otherCups = computed(() => (this.version(), this.structure().cups.filter(c => c !== this.cup() && c.kind === 'knockout')));

  /** Leagues of the country that no entry names. */
  protected readonly leftOut = computed(() => {
    this.version();
    const named = new Set(this.cup().entries.map(e => e.league));
    const groups = this.structure().groups.filter(g => named.has(g.id)).flatMap(g => g.leagues);
    return this.structure().leagues.filter(l => !named.has(l.id) && !groups.includes(l.id)).sort((a, b) => a.level - b.level);
  });

  protected readonly finalProblem = computed(() => {
    const p = this.preview();
    const last = p?.[p.length - 1];
    return last && last.clubs !== 2 ? `The final would have ${last.clubs} clubs, not 2.` : null;
  });

  protected readonly summary = computed(() => {
    this.version();
    const c = this.cup();
    const final = c.rounds[c.rounds.length - 1];
    if (c.kind === 'single_match') return final ? `One match on ${final.date || 'a date to set'}` : 'No match day yet';
    const p = this.preview();
    const clubs = p?.reduce((n, r) => n + r.entering, 0) ?? 0;
    return `${c.rounds.length} rounds · ${clubs} clubs enter · final ${final?.date || 'not dated'}`;
  });

  /** The winner's prize: a real figure, or nothing to have it estimated. */
  protected setPrize(value: number | string | null) {
    const n = value === null || value === '' ? null : Math.max(0, Math.round(Number(value)));
    this.edit(() => { this.cup().prize = n === null || Number.isNaN(n) ? null : n; });
  }

  protected edit(write: () => void) {
    write();
    this.changed.emit();
  }

  // writers for the template, which can't assign

  protected nameWriter(v: string) { return () => (this.cup().name = v); }

  protected kindWriter(kind: 'knockout' | 'single_match') {
    return () => {
      const c = this.cup();
      c.kind = kind;
      if (kind === 'single_match') {
        c.entries = [];
        c.rounds = c.rounds.slice(-1);
        if (c.rounds.length === 0) c.rounds = [{ id: 'f', name: c.name, date: this.structure().season.starts, legs: 1, ifLevel: 'penalties', venue: 'neutral', draw: 'open' }];
      } else {
        c.participants = [];
        c.fallback = null;
      }
    };
  }

  protected roundWriter<K extends keyof CupRound>(r: CupRound, key: K, v: CupRound[K]) { return () => (r[key] = v); }
  protected entryWriter<K extends keyof CupEntry>(e: CupEntry, key: K, v: CupEntry[K]) { return () => (e[key] = v); }
  protected slotWriter<K extends keyof CupSlot>(s: CupSlot, key: K, v: CupSlot[K]) { return () => (s[key] = v); }

  protected choice(list: { key: string; label: string; description: string }[], key: string) {
    return list.find(c => c.key === key);
  }

  // rounds

  protected addRound() {
    const rounds = this.cup().rounds;
    let n = rounds.length + 1;
    while (rounds.some(r => r.id === `r${n}`)) n++;
    const last = rounds[rounds.length - 1];
    const round: CupRound = { id: `r${n}`, name: `Round ${n}`, date: last?.date ?? '', legs: 1, ifLevel: 'extra_time', venue: 'home', draw: 'open' };
    // a new round goes before the final, which stays last
    this.edit(() => rounds.splice(Math.max(0, rounds.length - 1), 0, round));
  }

  protected moveRound(i: number, step: number) {
    const rounds = this.cup().rounds;
    const j = i + step;
    if (j < 0 || j >= rounds.length) return;
    this.edit(() => ([rounds[i], rounds[j]] = [rounds[j], rounds[i]]));
  }

  protected removeRound(i: number) {
    const c = this.cup();
    const gone = c.rounds[i].id;
    this.edit(() => {
      c.rounds.splice(i, 1);
      c.entries = c.entries.filter(e => e.round !== gone);
    });
  }

  protected setLegs(r: CupRound, legs: number) {
    this.edit(() => {
      r.legs = legs;
      if (legs === 2 && r.ifLevel === 'replay') r.ifLevel = 'extra_time';
      if (legs === 1) r.secondDate = null;
    });
  }

  protected renameRoundId(r: CupRound, id: string) {
    const old = r.id;
    this.edit(() => {
      r.id = id;
      for (const e of this.cup().entries) if (e.round === old) e.round = id;
    });
  }

  // entries

  protected addEntry() {
    const c = this.cup();
    const first = this.leftOut()[0]?.id ?? this.leagueChoices()[0]?.id ?? '';
    this.edit(() => c.entries.push({ round: c.rounds[0]?.id ?? '', league: first, selection: 'all' }));
  }

  protected moveEntry(i: number, step: number) {
    const entries = this.cup().entries;
    const j = i + step;
    if (j < 0 || j >= entries.length) return;
    this.edit(() => ([entries[i], entries[j]] = [entries[j], entries[i]]));
  }

  protected removeEntry(i: number) {
    this.edit(() => this.cup().entries.splice(i, 1));
  }

  protected setLeague(e: CupEntry, league: string) {
    this.edit(() => {
      e.league = league;
      if (league === '') {
        e.selection = 'all';
        e.count = null;
        e.clubs = e.clubs ?? [];
      } else {
        delete e.clubs;
      }
    });
  }

  protected clubsText(e: CupEntry) { return (e.clubs ?? []).join('\n'); }

  protected setClubs(e: CupEntry, text: string) {
    this.edit(() => (e.clubs = text.split('\n').map(x => x.trim()).filter(x => x.length > 0)));
  }

  /** Where the data has a named club: its league, or a note that it lacks it. */
  protected whereIs(name: string) {
    const known = this.namedClubs();
    if (!(name in known)) return 'checked when saved';
    return known[name] ?? 'not in the data: skipped';
  }

  protected setSelection(e: CupEntry, selection: string) {
    this.edit(() => {
      e.selection = selection;
      e.count = selection === 'all' ? null : e.count ?? 2;
    });
  }

  // super cup places

  protected slot(i: number): CupSlot {
    const c = this.cup();
    while (c.participants.length < 2) c.participants.push({ kind: 'league_place', league: this.structure().leagues[0]?.id ?? null, place: 1 });
    return c.participants[i];
  }

  protected setSlotKind(slot: CupSlot, kind: 'league_place' | 'cup_winner') {
    this.edit(() => {
      slot.kind = kind;
      if (kind === 'league_place') {
        slot.cup = null;
        slot.league ??= this.structure().leagues[0]?.id ?? null;
        slot.place ??= 1;
      } else {
        slot.league = null;
        slot.place = null;
        slot.cup ??= this.otherCups()[0]?.id ?? null;
      }
    });
  }

  protected setFallback(on: boolean) {
    this.edit(() => (this.cup().fallback = on ? { kind: 'league_place', league: this.structure().leagues[0]?.id ?? null, place: 2 } : null));
  }

  protected num(v: string | number, min: number) {
    const n = Number(v);
    return Number.isFinite(n) ? Math.max(min, Math.round(n)) : min;
  }

  // notes

  protected addNote() {
    const note = this.newNote.trim();
    if (!note) return;
    this.newNote = '';
    this.edit(() => this.cup().verify.push(note));
  }

  protected removeNote(i: number) {
    this.edit(() => this.cup().verify.splice(i, 1));
  }
}
