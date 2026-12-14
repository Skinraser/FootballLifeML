import { CdkDragDrop, DragDropModule, moveItemInArray } from '@angular/cdk/drag-drop';
import { DecimalPipe } from '@angular/common';
import { Component, computed, input, model, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatTabsModule } from '@angular/material/tabs';
import { CountryData, CountryStructure, GroupEntry, LeagueStructure, PhaseJoin, Playoff, SeasonPhases, SeasonStage, StageGroup, StructureCatalog, LeagueGroupPreview, PlayoffStagePreview } from '../../core/models';
import { FateTable, fatesOf, placeRun } from './fates';
import { levelsOf, niceDate, playoffSpan, stageSpans } from './season-rows';
import { Timeline, TimelineRow, TimelineSpan } from './timeline';
import { LeagueMovement, matchesPerClub, movementOf, places, PlayoffTie, setMovement, sizedByPlaces, targetsOf, teamsIn } from './rules';
import { PlayoffEditor } from './playoff-editor';
import { Relation, relationIcon, relationsOf, shapeOf } from './relations';

/**
 * One league of a structure, edited through controls: counts for the places that move
 * (positions are worked out), targets picked by name from the levels next to it, tiebreakers
 * from the catalog, dates from date fields. Edits go straight into the league and `changed`
 * fires, so the page re-checks the country.
 */
@Component({
  selector: 'app-league-editor',
  imports: [FormsModule, DragDropModule, MatTabsModule, MatFormFieldModule, MatInputModule, MatSelectModule, MatCheckboxModule, MatButtonModule, PlayoffEditor, Timeline, DecimalPipe],
  templateUrl: './league-editor.html',
  styleUrls: ['./ui.scss', './league-editor.scss'],
})
export class LeagueEditor {
  readonly league = input.required<LeagueStructure>();
  readonly structure = input.required<CountryStructure>();
  readonly sources = input.required<CountryData['sources']>();
  readonly catalog = input.required<StructureCatalog>();
  /** What every league's season will be played as, worked out from the file by the server. */
  readonly leaguePreviews = input<CountryData['leaguePreviews']>({});
  /** The rounds every league's play-offs are played in, and what becomes of each side. */
  readonly playoffPreviews = input<CountryData['playoffPreviews']>({});
  /** How many problems the country's check found in this league. */
  readonly problems = input(0);
  /** Bumped by the page after every change, so derived values are worked out again. */
  readonly version = input(0);
  readonly tab = model(0);
  readonly changed = output<void>();
  /** Another league or cup to open, from a link on this page. */
  readonly open = output<string>();
  readonly remove = output<void>();

  protected readonly nice = niceDate;
  protected readonly Math = Math;
  protected readonly placeRun = placeRun;
  protected readonly icons: Record<string, string> = { up: '▲', down: '▼', playoff: '⇅', joins: '⇄', next: '→', stays: '' };

  /** This league's season as the server will play it, stage by stage. */
  protected readonly preview = computed(() => (this.version(), this.leaguePreviews()[this.league().id] ?? []));
  protected readonly playoffPreview = computed(() => (this.version(), this.playoffPreviews()[this.league().id] ?? []));
  protected readonly levelCount = computed(() => (this.version(), levelsOf(this.structure()).length));
  protected readonly shape = computed(() => (this.version(), shapeOf(this.league()).join(', ')));
  protected readonly totalMatches = computed(() => {
    this.version();
    const p = this.preview();
    const l = this.league();
    return p.length ? p.reduce((n, r) => n + r.matches, 0) : (l.clubs * (l.clubs - 1) / 2) * l.rounds;
  });

  /** Every table its clubs play, and what each place of it leads to. */
  protected readonly fates = computed<FateTable[]>(() => (this.version(), fatesOf(this.structure(), this.league().id)));
  /** The tables that decide something: a place goes up, down, into a play-off or another league's group. */
  protected readonly deciding = computed(() => this.fates().filter(t => t.rows.some(r => r.kind !== 'stays' && r.kind !== 'next')));

  protected nameOf(id: string | null | undefined) {
    return this.structure().leagues.find(l => l.id === id)?.name ?? this.structure().cups.find(c => c.id === id)?.name ?? id ?? '?';
  }

  /** The season month by month: each group it plays, the groups of other leagues it plays in, and its play-offs. */
  protected readonly timeline = computed<TimelineRow[]>(() => {
    this.version();
    const l = this.league();
    const rows: TimelineRow[] = [];
    const sorted = [...this.preview()].sort((a, b) => a.stage - b.stage);
    const spans = stageSpans(l, sorted, 'group');
    if (sorted.length)
      spans.forEach((sp, i) => {
        const p = sorted[i];
        rows.push({ label: sp.text, sub: p ? `${p.clubs} clubs · ${p.perClub} matches each` : undefined, spans: [sp] });
      });
    else rows.push(...spans.map(sp => ({ label: 'The season', sub: `${l.clubs} clubs`, spans: [sp] })));

    for (const t of this.fates().filter(t => t.foreign)) {
      const k = this.structure().leagues.find(x => x.id === t.league);
      if (!k) continue;
      const theirs = stageSpans(k, [...(this.leaguePreviews()[k.id] ?? [])].sort((a, b) => a.stage - b.stage), 'group')
        .filter(sp => sp.text === t.name).map(sp => ({ ...sp, kind: 'elsewhere' as const, text: `${t.name} · ${k.name}` }));
      if (theirs.length) rows.push({ label: t.name, sub: `Played in ${k.name}`, spans: theirs });
    }

    const po: TimelineSpan[] = [...playoffSpan(this.playoffPreview(), 'Its play-off')];
    for (const b of this.playoffBoards().filter(b => !b.mine))
      po.push(...playoffSpan(b.rounds, `${b.ownerName} play-off`));
    if (po.length) rows.push({ label: 'Play-offs', spans: po });
    return rows;
  });

  /** The other leagues tied to this one, top level first, with every way they are tied. */
  protected readonly tiedTo = computed(() => {
    this.version();
    const id = this.league().id;
    const by = new Map<string, Relation[]>();
    for (const r of relationsOf(this.structure()).filter(r => r.leagues.includes(id)))
      for (const x of r.leagues.filter(x => x !== id && this.structure().leagues.some(l => l.id === x)))
        by.set(x, [...(by.get(x) ?? []), r]);
    return [...by.entries()]
      .map(([lid, rels]) => ({ league: this.structure().leagues.find(l => l.id === lid)!, rels }))
      .sort((a, b) => a.league.level - b.league.level);
  });

  /**
   * The play-offs its clubs play, round by round: its own, and those another league writes that
   * take its clubs or put one of its places at stake.
   */
  protected readonly playoffBoards = computed(() => {
    this.version();
    const l = this.league();
    const group = (rows: PlayoffStagePreview[]) => {
      const by = new Map<string, PlayoffStagePreview[]>();
      for (const r of rows) by.set(r.playoff, [...(by.get(r.playoff) ?? []), r]);
      return [...by.entries()];
    };
    const boards = group(this.playoffPreview()).map(([name, rounds]) => ({ name, owner: l.id, ownerName: l.name, mine: true, rounds }));
    const owners = new Set(relationsOf(this.structure())
      .filter(r => r.kind === 'playoff' && r.owner !== l.id && r.leagues.includes(l.id)).map(r => r.owner));
    for (const owner of owners) {
      const k = this.structure().leagues.find(x => x.id === owner);
      for (const [name, rounds] of group(this.playoffPreviews()[owner] ?? []))
        if (rounds.some(r => [r.from, r.winners, r.losers].some(t => t?.includes(l.name))))
          boards.push({ name, owner, ownerName: k?.name ?? owner, mine: false, rounds });
    }
    return boards;
  });

  // the season format's picture: stages as columns of group cards, one chosen to edit

  protected readonly chosen = signal<{ stage: number; group: number }>({ stage: 0, group: 0 });

  protected readonly stageCols = computed(() => {
    this.version();
    const ph = this.phases();
    if (ph?.kind !== 'stages') return [];
    const prev = this.preview();
    const nums = [...new Set(prev.map(p => p.stage))].sort((a, b) => a - b);
    return ph.stages.map((st, i) => {
      const rows = prev.filter(p => p.stage === nums[i]);
      return {
        st, i,
        groups: st.groups.map((g, gi) => ({ g, gi, p: (rows.find(r => r.group === g.name) ?? rows[gi] ?? null) as LeagueGroupPreview | null })),
      };
    });
  });

  protected readonly chosenCol = computed(() => {
    const cols = this.stageCols();
    const c = this.chosen();
    const col = cols[c.stage] ?? cols[0];
    if (!col) return null;
    const g = col.groups[c.group] ?? col.groups[0];
    return g ? { col, g } : null;
  });

  /** "Twice (home and away)", for any number of meetings. */
  protected meets(n: number) { return this.rounds[n - 1] ?? `${n} times`; }

  protected choose(stage: number, group: number) { this.chosen.set({ stage, group }); }

  /** Groups of other leagues that take this league's clubs, edited there. */
  protected readonly elsewhere = computed(() => this.fates().filter(t => t.foreign));

  // clubs

  protected readonly chosenSources = computed(() => this.sourceOptions().filter(s => s.checked));
  protected readonly otherSources = computed(() => this.sourceOptions().filter(s => !s.checked));

  /** The rating colour band a club's strength falls in. */
  protected band(n: number) {
    return 'r' + Math.min(90, Math.max(40, Math.floor(n / 10) * 10));
  }

  protected readonly rounds = ['Once', 'Twice (home and away)', 'Three times', 'Four times'];
  protected readonly places = places;
  protected newNote = '';
  protected tiebreakerToAdd: string | null = null;

  protected readonly movement = computed<LeagueMovement | null>(() => {
    this.version();
    return movementOf(this.league(), this.catalog());
  });
  protected readonly upTargets = computed(() => (this.version(), targetsOf(this.structure(), this.league(), true)));
  protected readonly downTargets = computed(() => (this.version(), targetsOf(this.structure(), this.league(), false)));
  protected readonly isTop = computed(() => (this.version(), this.league().level === 1));
  protected readonly matches = computed(() => {
    this.version();
    const [min, max] = matchesPerClub(this.league());
    return min === max ? `${min}` : `${min}–${max}`;
  });
  protected readonly phases = computed(() => (this.version(), this.league().phases ?? null));
  protected readonly tiebreakers = computed(() => (this.version(), this.league().tiebreakers.map(k => this.catalog().tiebreakers.find(t => t.key === k) ?? { key: k, label: k, description: 'Not a rule the career knows' })));
  protected readonly availableTiebreakers = computed(() => (this.version(), this.catalog().tiebreakers.filter(t => !this.league().tiebreakers.includes(t.key))));
  protected readonly sourceOptions = computed(() => {
    this.version();
    const l = this.league();
    return this.sources().map(s => ({
      ...s,
      checked: l.source.includes(s.name),
      usedBy: this.structure().leagues.find(x => x !== l && x.source.includes(s.name))?.name ?? null,
    }));
  });
  protected readonly sourceClubs = computed(() => this.sourceOptions().filter(s => s.checked).reduce((n, s) => n + s.clubs, 0));

  /**
   * Everything else that ties this league to another, which the up/down fields can't hold: rows
   * read off one group's table, a play-off another league plays against one of its places, groups
   * two divisions play together, play-offs written out round by round.
   */
  protected readonly alsoRelations = computed<Relation[]>(() => {
    this.version();
    const id = this.league().id;
    return relationsOf(this.structure()).filter(r => r.leagues.includes(id) && !(r.owner === id && r.plain));
  });
  protected readonly relationIcon = relationIcon;

  protected readonly summary = computed(() => {
    const m = this.movement();
    const l = this.league();
    if (!m) return "Set by hand in the file, in a way this screen can't show. Reset to set it here.";
    const name = (id: string | null) => this.structure().leagues.find(x => x.id === id)?.name ?? (id ? 'the league each club played in last' : '?');
    const parts: string[] = [];
    if (m.up > 0) parts.push(`${places(1, m.up)} go up to ${name(m.upTo)}`);
    let next = m.up + 1;
    for (const t of m.playoffs) {
      const teams = teamsIn(t, this.catalog());
      parts.push(`${places(next, next + teams - 1)} play off for one more place` + (t.against ? `, with ${name(t.against.league)}'s ${t.against.place}th` : ''));
      next += teams;
    }
    if (m.bottom) parts.push('nobody goes down (bottom of the pyramid)');
    else if (m.down > 0) parts.push(`${places(l.clubs - m.down + 1, l.clubs)} go down to ${name(m.downTo)}`);
    if (parts.length) return parts.join('; ') + '.';
    return this.alsoRelations().length ? 'Nobody moves by the final table alone; see what each place leads to.' : 'Nobody moves.';
  });

  protected edit(write: (l: LeagueStructure) => void) {
    write(this.league());
    this.changed.emit();
  }

  // ---- continental play-offs (docs/continental-places.md) ----

  /** The league's play-offs for a continental place. */
  protected readonly continentalPlayoffs = computed(() => (this.version(), this.league().playoffs.filter(p => p.for === 'continental')));

  /** The groups of this league's season, as tables a play-off can take its places from. */
  protected readonly groupNames = computed(() => {
    this.version();
    const ph = this.league().phases;
    return [...(ph?.groups ?? []).map(g => g.name), ...(ph?.stages ?? []).flatMap(st => st.groups.map(g => g.name))].filter(n => !!n);
  });

  protected addContinentalPlayoff() {
    this.edit(l => l.playoffs.push({
      for: 'continental', id: `${l.id}-continental${l.playoffs.filter(p => p.for === 'continental').length + 1}`,
      best: 2, takes: 'last', to: '', places: [], format: 'knockout', seeding: 'seeded', final: null, join: [],
    }));
  }

  protected setPo<K extends keyof Playoff>(po: Playoff, key: K, value: Playoff[K]) {
    this.edit(() => {
      if (value === null || value === undefined) delete po[key];
      else po[key] = value;
    });
  }

  /** Who plays it: the best clubs not yet in, or fixed places. */
  protected setPoField(po: Playoff, how: 'best' | 'places') {
    this.edit(() => {
      if (how === 'best') { po.best = Math.max(2, po.best ?? 2); po.places = []; }
      else { delete po.best; po.places = po.places?.length ? po.places : [5, 6]; }
    });
  }

  protected setPoPlaces(po: Playoff, at: 0 | 1, v: string | number) {
    this.edit(() => {
      const n = Math.max(1, +v || 1);
      const places = [po.places[0] ?? n, po.places[1] ?? po.places[0] ?? n];
      places[at] = n;
      po.places = places;
    });
  }

  protected removePo(po: Playoff) {
    this.edit(l => (l.playoffs = l.playoffs.filter(p => p !== po)));
  }

  protected joinText(po: Playoff) {
    return (po.join ?? []).map(j => `${j.group ?? j.league ?? 'the table'} ${j.places.join('–')}`).join(', ');
  }

  protected setName(v: string) { this.edit(l => (l.name = v)); }
  protected setRegion(v: string | null) { this.edit(l => (l.region = v || null)); }

  /** The regions the country is split into, which only a league of such a level names. */
  protected readonly regions = computed(() => (this.version(), this.structure().regions ?? []));
  protected setLevel(v: string | number) { this.resize(l => (l.level = this.num(v, 1))); }
  protected setClubs(v: string | number) { this.resize(l => (l.clubs = this.num(v, 2))); }
  protected setRounds(v: number) { this.edit(l => (l.rounds = v)); }
  protected setFirst(v: string) { this.edit(l => (l.dates.first = v)); }
  protected setLast(v: string) { this.edit(l => (l.dates.last = v)); }
  protected setPoints(kind: 'win' | 'draw' | 'loss', v: string | number) { this.edit(l => (l.points[kind] = this.num(v, 0))); }
  protected removeNote(i: number) { this.edit(l => l.verify.splice(i, 1)); }

  /** Sets one part of the movement; positions are rewritten from the counts. */
  protected move(patch: Partial<LeagueMovement>) {
    const current: LeagueMovement = this.movement()
      ?? { up: 0, upTo: null, playoffs: [], relegationPlayoffs: [], staged: [], down: 0, downTo: null, bottom: false };
    const next: LeagueMovement = { ...current, ...patch };
    if (next.up > 0 || next.playoffs.length > 0) next.upTo ??= this.upTargets()[0]?.id ?? null;
    // a tie to stay up needs somewhere to send its loser, as a direct drop does
    if (next.down > 0 || next.relegationPlayoffs.length > 0) next.downTo ??= this.downTargets()[0]?.id ?? null;
    setMovement(this.league(), next, this.catalog());
    this.changed.emit();
  }

  // play-offs: a league can carry several ties (Romania's 13th and 14th each meet a Liga II club)

  protected addTie() {
    const m = this.movement();
    const format = this.catalog().playoffFormats[3]?.key ?? this.catalog().playoffFormats[0].key;
    this.move({ playoffs: [...(m?.playoffs ?? []), { format, to: null, final: null, against: null }] });
  }

  protected removeTie(i: number) {
    this.move({ playoffs: (this.movement()?.playoffs ?? []).filter((_, j) => j !== i) });
  }

  protected setTie(i: number, patch: Partial<PlayoffTie>) {
    this.move({ playoffs: (this.movement()?.playoffs ?? []).map((t, j) => (j === i ? { ...t, ...patch } : t)) });
  }

  // the ties a league holds to keep a place of its own: the loser of each goes down

  protected addDropTie() {
    const m = this.movement();
    const format = this.catalog().playoffFormats[3]?.key ?? this.catalog().playoffFormats[0].key;
    this.move({ relegationPlayoffs: [...(m?.relegationPlayoffs ?? []), { format, to: null, final: null, against: null }] });
  }

  protected removeDropTie(i: number) {
    this.move({ relegationPlayoffs: (this.movement()?.relegationPlayoffs ?? []).filter((_, j) => j !== i) });
  }

  protected setDropTie(i: number, patch: Partial<PlayoffTie>) {
    this.move({ relegationPlayoffs: (this.movement()?.relegationPlayoffs ?? []).map((t, j) => (j === i ? { ...t, ...patch } : t)) });
  }

  /** Which play-off's rounds are open, and the round inside it. */
  protected readonly openPlayoff = signal(0);
  protected readonly openRound = signal(0);

  /** The play-offs whose rounds are written out, which the tabs below edit. */
  protected readonly staged = computed(() => (this.version(), this.league().playoffs.filter(p => (p.stages?.length ?? 0) > 0)));

  /** Turns a play-off into rounds that can be edited one by one, keeping what it already plays. */
  protected writeOutRounds(index: number) {
    this.edit(l => {
      const po = l.playoffs[index];
      if ((po.stages?.length ?? 0) > 0) return;
      const teams = Math.max(2, (po.places?.[1] ?? 0) - (po.places?.[0] ?? 0) + 1
        + (po.join ?? []).reduce((n, j) => n + (j.places[1] - j.places[0] + 1), 0));
      const rounds = Math.max(1, Math.ceil(Math.log2(teams)));
      po.seeding ??= 'seeded';
      // numbered forwards, in the order they are played: the first round is Round 1
      const idAt = (k: number) => `po-r${k + 1}`;
      po.stages = Array.from({ length: rounds }, (_, k) => {
        const last = k === rounds - 1;
        return {
          id: idAt(k),
          name: `Round ${k + 1}`,
          legs: 1,
          date: last ? (po.final ?? null) : null,
          from: k === 0
            ? [{ league: po.in ?? null, group: po.group ?? null, places: po.places ?? [], stage: null, of: null },
               ...(po.join ?? []).map(j => ({ league: j.league ?? null, group: j.group ?? null, places: j.places, stage: null, of: null }))]
            // each round takes the one before it, by that round's own id
            : [{ league: null, group: null, places: [], stage: idAt(k - 1), of: 'winners' }],
          winnersTo: last && po.for !== 'relegation' ? (po.to || null) : null,
          losersTo: last && po.for === 'relegation' ? (po.to || null) : null,
        };
      });
    });
  }

  protected addStagedPlayoff() {
    this.edit(l => {
      // it starts with Round 1, ready to be filled: a bracket is built forwards, each round
      // taking the clubs the one before it sends on
      l.playoffs.push({
        for: 'promotion', to: '', places: [], format: 'knockout', seeding: 'seeded',
        stages: [{
          id: 'po-r1', name: 'Round 1', legs: 1, date: null,
          from: [{ league: null, group: null, places: [1, 2], stage: null, of: null }],
          winnersTo: null, losersTo: null,
        }],
      });
    });
    this.openPlayoff.set(this.staged().length - 1);
  }

  /** Whether this tie's format leaves its width to the tie, so the screen must ask for it. */
  protected sized(t: PlayoffTie) {
    return sizedByPlaces(t.format, this.catalog());
  }

  protected setTieTeams(i: number, v: string | number, drop = false) {
    const teams = Math.max(2, this.num(v, 2));
    if (drop) this.setDropTie(i, { teams });
    else this.setTie(i, { teams });
  }

  protected formatOf(t: PlayoffTie) {
    return this.catalog().playoffFormats.find(f => f.key === t.format) ?? null;
  }

  /** Whether a club of the league above joins this tie, and the place it finished in. */
  protected setAgainst(i: number, on: boolean) {
    const above = this.upTargets().find(t => !t.isGroup);
    const league = this.structure().leagues.find(l => l.id === above?.id);
    if (!on || !league) return this.setTie(i, { against: null });
    // the lowest place that isn't already relegated, then one higher for each tie that took one
    const taken = (this.movement()?.playoffs ?? []).filter((t, j) => j !== i && t.against?.league === league.id).length;
    const safe = Math.max(1, league.clubs - (movementOf(league, this.catalog())?.down ?? 0) - taken);
    this.setTie(i, { against: { league: league.id, place: safe } });
  }

  protected setAgainstPlace(i: number, v: string | number) {
    const a = this.movement()?.playoffs[i]?.against;
    if (a) this.setTie(i, { against: { ...a, place: this.num(v, 1) } });
  }

  // the season's phases

  protected setPhaseKind(kind: string) {
    this.edit(l => {
      if (kind === 'split') {
        const top = Math.max(2, Math.round(l.clubs / 2));
        l.phases = { kind: 'split', carry: 'full', table: 'aggregate', tournaments: [], stages: [],
                     groups: [{ name: 'Championship round', places: [1, top], rounds: 1, join: [] },
                              { name: 'Relegation round', places: [top + 1, l.clubs], rounds: 1, join: [] }] };
      } else if (kind === 'tournaments') {
        l.phases = { kind: 'tournaments', carry: 'full', table: 'aggregate', groups: [], stages: [],
                     tournaments: [{ name: 'Apertura', rounds: 1, dates: { first: l.dates.first, last: '' } },
                                   { name: 'Clausura', rounds: 1, dates: { first: '', last: l.dates.last } }] };
      } else if (kind === 'stages') {
        l.phases = { kind: 'stages', carry: 'full', table: 'aggregate', groups: [], tournaments: [],
                     stages: [{ name: 'First stage', carry: 'none', dates: { first: l.dates.first, last: '' },
                                groups: [{ name: '', rounds: Math.max(1, l.rounds), from: [] }] },
                              { name: 'Second stage', carry: 'none', dates: { first: '', last: l.dates.last },
                                groups: [{ name: 'Championship group', rounds: 1,
                                           from: [{ league: null, group: null, places: [1, Math.max(2, Math.round(l.clubs / 2))] }] }] }] };
      } else l.phases = null;
    });
  }

  protected setPhase(patch: Partial<SeasonPhases>) {
    this.edit(l => (l.phases = { ...l.phases!, ...patch }));
  }

  /** Moves the line between this group of a split and the next, keeping the places in one unbroken order. */
  protected setGroupEnd(i: number, v: string | number) {
    const groups = this.phases()!.groups;
    const clubs = this.league().clubs;
    const least = groups[i].places[0] + 1;                   // this group keeps at least 2 clubs
    const most = Math.max(least, clubs - 2 * (groups.length - 1 - i));  // so does every group after it
    const places = groups.map(g => [...g.places]);
    places[i][1] = Math.min(most, Math.max(least, this.num(v, 2)));
    const ordered = this.ordered(places, clubs);
    this.setPhase({ groups: groups.map((g, j) => ({ ...g, places: ordered[j] })) });
  }

  protected setGroup(i: number, patch: Partial<{ name: string; rounds: number; join: PhaseJoin[]; among: boolean; carry: string | null }>) {
    this.setPhase({ groups: this.phases()!.groups.map((g, j) => (j === i ? { ...g, ...patch } : g)) });
  }

  // the clubs another league sends into a group of a split

  /** The other leagues of the country, which are the ones a group can take clubs from. */
  protected readonly otherLeagues = computed(() => {
    this.version();
    const mine = this.league().id;
    return this.structure().leagues.filter(l => l.id !== mine).map(l => ({ id: l.id, name: l.name }));
  });

  protected addJoin(i: number) {
    const other = this.otherLeagues()[0];
    if (!other) return;
    const group = this.phases()!.groups[i];
    this.setGroup(i, { join: [...(group.join ?? []), { league: other.id, places: [1, 2] }] });
  }

  protected removeJoin(i: number, j: number) {
    this.setGroup(i, { join: (this.phases()!.groups[i].join ?? []).filter((_, k) => k !== j) });
  }

  protected setJoin(i: number, j: number, patch: Partial<PhaseJoin>) {
    this.setGroup(i, { join: (this.phases()!.groups[i].join ?? []).map((x, k) => (k === j ? { ...x, ...patch } : x)) });
  }

  protected setJoinPlace(i: number, j: number, which: 0 | 1, v: string | number) {
    const join = this.phases()!.groups[i].join[j];
    const places = [...join.places];
    places[which] = Math.max(1, this.num(v, 1));
    if (places[1] < places[0]) places[1] = places[0];
    this.setJoin(i, j, { places });
  }

  /** How many clubs a group holds once the leagues that join it are counted in. */
  protected joinedSize(i: number) {
    const g = this.phases()!.groups[i];
    const own = g.places.length === 2 ? g.places[1] - g.places[0] + 1 : 0;
    return own + (g.join ?? []).reduce((n, j) => n + Math.max(0, j.places[1] - j.places[0] + 1), 0);
  }

  protected nameOfLeague(id: string | null) {
    return this.otherLeagues().find(l => l.id === id)?.name ?? id ?? 'this league';
  }

  // a season written out as stages

  protected setStage(i: number, patch: Partial<SeasonStage>) {
    this.setPhase({ stages: this.phases()!.stages.map((s, j) => (j === i ? { ...s, ...patch } : s)) });
  }

  protected setStageDate(i: number, which: 'first' | 'last', v: string) {
    this.setStage(i, { dates: { ...this.phases()!.stages[i].dates, [which]: v } });
  }

  protected addStage() {
    const stages = this.phases()!.stages;
    this.setPhase({ stages: [...stages, { name: `Stage ${stages.length + 1}`, carry: 'none',
                                          dates: { first: '', last: '' },
                                          groups: [{ name: '', rounds: 1, from: [] }] }] });
  }

  protected removeStage(i: number) {
    this.setPhase({ stages: this.phases()!.stages.filter((_, j) => j !== i) });
  }

  protected setStageGroup(i: number, g: number, patch: Partial<StageGroup>) {
    this.setStage(i, { groups: this.phases()!.stages[i].groups.map((x, j) => (j === g ? { ...x, ...patch } : x)) });
  }

  protected addStageGroup(i: number) {
    const groups = this.phases()!.stages[i].groups;
    this.setStage(i, { groups: [...groups, { name: `Group ${groups.length + 1}`, rounds: 1, from: [] }] });
  }

  protected removeStageGroup(i: number, g: number) {
    this.setStage(i, { groups: this.phases()!.stages[i].groups.filter((_, j) => j !== g) });
  }

  protected addFrom(i: number, g: number) {
    const from = this.phases()!.stages[i].groups[g].from;
    this.setStageGroup(i, g, { from: [...from, { league: null, group: null, places: [1, 2] }] });
  }

  protected removeFrom(i: number, g: number, f: number) {
    this.setStageGroup(i, g, { from: this.phases()!.stages[i].groups[g].from.filter((_, j) => j !== f) });
  }

  protected setFrom(i: number, g: number, f: number, patch: Partial<GroupEntry>) {
    this.setStageGroup(i, g, { from: this.phases()!.stages[i].groups[g].from.map((x, j) => (j === f ? { ...x, ...patch } : x)) });
  }

  protected setFromPlace(i: number, g: number, f: number, which: 0 | 1, v: string | number) {
    const places = [...this.phases()!.stages[i].groups[g].from[f].places];
    places[which] = Math.max(1, this.num(v, 1));
    if (places[1] < places[0]) places[1] = places[0];
    this.setFrom(i, g, f, { places });
  }

  /** How many clubs a stage's group holds, counting every run of places it takes. */
  protected stageGroupSize(i: number, g: number) {
    const group = this.phases()!.stages[i].groups[g];
    if (group.from.length === 0) return this.league().clubs;
    return group.from.reduce((n, f) => n + Math.max(0, f.places[1] - f.places[0] + 1), 0);
  }

  protected setTournament(i: number, patch: Partial<{ name: string; rounds: number; dates: { first: string; last: string } }>) {
    this.setPhase({ tournaments: this.phases()!.tournaments.map((t, j) => (j === i ? { ...t, ...patch } : t)) });
  }

  protected setTournamentDate(i: number, which: 'first' | 'last', v: string) {
    const t = this.phases()!.tournaments[i];
    this.setTournament(i, { dates: { ...t.dates, [which]: v } });
  }

  /** After the clubs or a group's end moved: the groups take every place again, in order. */
  private renumberGroups() {
    const ph = this.league().phases;
    if (ph?.kind !== 'split' || ph.groups.length === 0) return;
    const places = this.ordered(ph.groups.map(g => [...g.places]), this.league().clubs);
    ph.groups.forEach((g, i) => (g.places = places[i]));
  }

  /** The groups' places made to follow one another from 1st to the last club, each keeping at least 2. */
  private ordered(places: number[][], clubs: number) {
    let next = 1;
    for (let i = 0; i < places.length; i++) {
      const last = i === places.length - 1;
      const end = last ? clubs : Math.min(places[i][1], clubs - 2 * (places.length - 1 - i));
      places[i] = [next, Math.max(next + 1, end)];
      next = places[i][1] + 1;
    }
    return places;
  }

  protected resetMovement() {
    this.league().promotion = [];
    this.league().playoffs = [];
    this.league().relegation = [];
    this.changed.emit();
  }

  /** The size or level changed: places counted from the bottom, and the split's groups, are rewritten too. */
  protected resize(write: (l: LeagueStructure) => void) {
    const m = this.movement();
    write(this.league());
    if (m) setMovement(this.league(), m, this.catalog());
    this.renumberGroups();
    this.changed.emit();
  }

  // broadcasting (docs/economy.md)

  protected defaultTv() { return (1 / Math.pow(Math.min(8, Math.max(1, this.league().level)), 3)).toFixed(3); }
  protected setTvOfTop(v: string | number | null) {
    const n = v === null || v === '' ? NaN : Number(v);
    this.edit(l => (l.tvOfTop = Number.isFinite(n) && n > 0 ? Math.min(1, n) : null));
  }
  protected setParachute(v: string) {
    const shares = v.split(/[,;\s]+/).map(Number).filter(n => Number.isFinite(n) && n > 0).map(n => Math.min(1, n));
    this.edit(l => (l.parachute = shares.length ? shares : null));
  }

  protected num(v: string | number, min: number) {
    const n = Number(v);
    return Number.isFinite(n) ? Math.max(min, Math.round(n)) : min;
  }

  // tiebreakers

  protected dropTiebreaker(e: CdkDragDrop<unknown>) {
    this.edit(l => moveItemInArray(l.tiebreakers, e.previousIndex, e.currentIndex));
  }

  protected moveTiebreaker(i: number, step: number) {
    const j = i + step;
    if (j < 0 || j >= this.league().tiebreakers.length) return;
    this.edit(l => moveItemInArray(l.tiebreakers, i, j));
  }

  protected removeTiebreaker(i: number) {
    this.edit(l => l.tiebreakers.splice(i, 1));
  }

  protected addTiebreaker() {
    const key = this.tiebreakerToAdd;
    if (!key) return;
    this.tiebreakerToAdd = null;
    this.edit(l => l.tiebreakers.push(key));
  }

  protected preset(keys: string[]) {
    this.edit(l => (l.tiebreakers = [...keys]));
  }

  // clubs from the data

  protected toggleSource(name: string, on: boolean) {
    this.edit(l => {
      l.source = l.source.filter(s => s !== name);
      if (on) l.source.push(name);
    });
  }

  // notes

  protected addNote() {
    const note = this.newNote.trim();
    if (!note) return;
    this.newNote = '';
    this.edit(l => l.verify.push(note));
  }
}
