import { Component, OnDestroy, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { Api } from '../../core/api';
import { AdditionStatusName, AdditionsPlan, AdditionsRow, PlannedClub, PlannedLeague, PlannedPlayer } from '../../core/models';
import { Notify } from '../../core/notify';
import { Page, PageActions } from '../../core/page';
import { ratingClass } from '../../shared/data-list';

type Pickable = { status: AdditionStatusName; existingId?: number | null };

const STATUS_TEXT: Record<AdditionStatusName, string> = {
  pending: 'To review', added: 'Added', moved: 'Moved here', rejected: 'Rejected', exists: 'In the database', invalid: 'Can\'t add',
};

/**
 * Clubs and players found on the web for the countries' top leagues (docs/additions.md). Pick
 * clubs (with their squads) and players, then add or reject them; nothing reaches the database
 * before that. Adding takes a snapshot first.
 */
@Component({
  selector: 'app-additions',
  imports: [FormsModule, MatButtonModule, MatFormFieldModule, MatInputModule, MatSelectModule],
  templateUrl: './additions.html',
  styleUrl: './additions.scss',
})
export class AdditionsPage implements OnInit, OnDestroy {
  private readonly api = inject(Api);
  private readonly notify = inject(Notify);
  private readonly page = inject(Page);

  protected readonly rows = signal<AdditionsRow[]>([]);
  protected readonly plan = signal<AdditionsPlan | null>(null);
  protected readonly country = signal<number | null>(null);
  protected readonly selected = signal<ReadonlySet<string>>(new Set());
  protected readonly expanded = signal<ReadonlySet<string>>(new Set());
  protected readonly busy = signal(false);
  protected search = '';
  protected show: 'open' | 'all' = 'open';
  protected readonly searchText = signal('');
  protected readonly showSignal = signal<'open' | 'all'>('open');

  protected readonly shownRows = computed(() => {
    const text = this.searchText().toLowerCase();
    return this.rows()
      .filter(r => !text || (r.name ?? r.file).toLowerCase().includes(text))
      .filter(r => this.showSignal() === 'all' || r.error || this.pendingOf(r) > 0);
  });

  /** The keys that can be added now (pending) or taken back (rejected), among the selected. */
  protected readonly selectedPending = computed(() => this.keysWhere(i => i.status === 'pending'));
  protected readonly selectedMoves = computed(() => this.keysWhere(i => this.movable(i)));
  protected readonly selectedRejected = computed(() => this.keysWhere(i => i.status === 'rejected'));

  protected readonly totals = computed(() => {
    let clubs = 0, players = 0;
    for (const r of this.rows()) { clubs += r.clubs?.pending ?? 0; players += r.players?.pending ?? 0; }
    return { clubs, players };
  });

  private readonly actions: PageActions = {
    hints: 'A Pick · X Add picked · Y Search',
    save: () => this.accept(),
    tab: () => false,
  };

  async ngOnInit() {
    this.page.set(this.actions);
    await this.refresh();
    const first = this.shownRows().find(r => r.country != null);
    if (first) await this.choose(first);
  }

  ngOnDestroy() {
    this.page.clear(this.actions);
  }

  private async refresh() {
    await this.notify.guard(async () => this.rows.set(await this.api.additions()));
  }

  protected refilter() {
    this.searchText.set(this.search);
    this.showSignal.set(this.show);
  }

  protected async choose(r: AdditionsRow) {
    if (r.country == null) return;
    this.country.set(r.country);
    this.selected.set(new Set());
    this.expanded.set(new Set());
    this.plan.set(null);
    await this.notify.guard(async () => this.plan.set(await this.api.additionsPlan(r.country!)));
  }

  protected pendingOf(r: AdditionsRow) {
    return (r.clubs?.pending ?? 0) + (r.players?.pending ?? 0);
  }

  protected rowChip(r: AdditionsRow) {
    if (r.error) return { text: 'Unreadable', cls: 'bad' };
    if (r.leagueProblems) return { text: `${r.leagueProblems} league problem${r.leagueProblems > 1 ? 's' : ''}`, cls: 'bad' };
    const clubs = r.clubs?.pending ?? 0, players = r.players?.pending ?? 0;
    if (clubs + players > 0) return { text: [clubs ? `${clubs} clubs` : '', players ? `${players} players` : ''].filter(s => s).join(' · '), cls: 'warn' };
    const any = Object.values(r.clubs ?? {}).length + Object.values(r.players ?? {}).length;
    return any ? { text: 'Reviewed', cls: 'good' } : { text: 'Nothing missing', cls: '' };
  }

  protected statusText(s: AdditionStatusName) {
    return STATUS_TEXT[s];
  }

  protected statusLabel(i: Pickable) {
    return this.movable(i) ? 'Can move here' : STATUS_TEXT[i.status];
  }

  protected statusClass(s: AdditionStatusName) {
    return s === 'pending' ? 'warn' : s === 'added' || s === 'moved' ? 'good' : s === 'invalid' ? 'bad' : '';
  }

  /** A player the database has at another club (or free), who can be moved to this one. */
  protected movable(i: Pickable) {
    return i.status === 'exists' && i.existingId != null;
  }

  protected ratingClass(v: number) {
    return ratingClass(v);
  }

  protected pickable(i: Pickable) {
    return i.status === 'pending' || i.status === 'rejected' || this.movable(i);
  }

  protected isSelected(key: string) {
    return this.selected().has(key);
  }

  protected toggle(i: Pickable & { key: string }) {
    if (!this.pickable(i)) return;
    const next = new Set(this.selected());
    if (next.has(i.key)) next.delete(i.key); else next.add(i.key);
    this.selected.set(next);
  }

  protected toggleExpanded(key: string) {
    const next = new Set(this.expanded());
    if (next.has(key)) next.delete(key); else next.add(key);
    this.expanded.set(next);
  }

  protected countIn(players: PlannedPlayer[], status: AdditionStatusName) {
    return players.filter(p => p.status === status).length;
  }

  protected leaguePending(l: PlannedLeague) {
    return l.clubs.filter(c => c.status === 'pending').length + l.squads.reduce((n, s) => n + this.countIn(s.players, 'pending'), 0);
  }

  /** Picks everything still to review in a league, or in the whole country. */
  protected pickAll(league?: PlannedLeague) {
    const leagues = league ? [league] : this.plan()?.leagues ?? [];
    const next = new Set(this.selected());
    for (const l of leagues) {
      for (const c of [...l.clubs, ...(l.moves ?? [])]) if (c.status === 'pending') next.add(c.key);
      for (const s of l.squads) for (const p of s.players) if (p.status === 'pending') next.add(p.key);
    }
    this.selected.set(next);
  }

  protected movableCount(c: PlannedClub) {
    return c.players.filter(p => this.movable(p)).length;
  }

  /** Picks the club's players the database has elsewhere, to move them to it. */
  protected pickMoves(c: PlannedClub) {
    const next = new Set(this.selected());
    for (const p of c.players) if (this.movable(p)) next.add(p.key);
    this.selected.set(next);
  }

  protected clearPicks() {
    this.selected.set(new Set());
  }

  protected host(url: string) {
    try { return new URL(url).hostname.replace(/^www\./, ''); } catch { return url; }
  }

  protected clubPlayersLabel(c: PlannedClub) {
    const exists = this.countIn(c.players, 'exists'), invalid = this.countIn(c.players, 'invalid');
    return `${c.players.length} players` + (exists ? ` · ${exists} already in the database` : '') + (invalid ? ` · ${invalid} can't add` : '');
  }

  protected async accept() {
    const country = this.country(), keys = [...this.selectedPending(), ...this.selectedMoves()];
    if (country == null || !keys.length || this.busy()) return;
    this.busy.set(true);
    await this.notify.guard(async () => {
      const r = await this.api.applyAdditions(country, keys);
      this.plan.set(r.plan);
      this.selected.set(new Set());
      const skipped = keys.length - this.keysDone(keys);
      this.notify.info(`Added ${r.clubs} clubs and ${r.players} players, moved ${r.moved} clubs and players (snapshot taken first)`
        + (skipped ? ` · ${skipped} not done: a player moves only to a club that's in the database` : ''));
      await this.refresh();
    });
    this.busy.set(false);
  }

  protected async reject() {
    const country = this.country(), keys = this.selectedPending();
    if (country == null || !keys.length || this.busy()) return;
    this.busy.set(true);
    await this.notify.guard(async () => {
      const r = await this.api.rejectAdditions(country, keys);
      this.plan.set(r.plan);
      this.selected.set(new Set());
      this.notify.info(`Rejected ${r.count}`);
      await this.refresh();
    });
    this.busy.set(false);
  }

  protected async unreject() {
    const country = this.country(), keys = this.selectedRejected();
    if (country == null || !keys.length || this.busy()) return;
    this.busy.set(true);
    await this.notify.guard(async () => {
      const r = await this.api.unrejectAdditions(country, keys);
      this.plan.set(r.plan);
      this.selected.set(new Set());
      this.notify.info(`${r.count} back to review`);
      await this.refresh();
    });
    this.busy.set(false);
  }

  private items() {
    const all: (Pickable & { key: string })[] = [];
    for (const l of this.plan()?.leagues ?? []) {
      for (const c of l.clubs) { all.push(c); all.push(...c.players); }
      all.push(...(l.moves ?? []));
      for (const s of l.squads) all.push(...s.players);
    }
    return all;
  }

  private keysWhere(test: (i: Pickable) => boolean) {
    const picked = this.selected();
    return this.items().filter(i => picked.has(i.key) && test(i)).map(i => i.key);
  }

  /** How many of these keys are now added or moved. */
  private keysDone(keys: string[]) {
    const done = new Set(this.items().filter(i => i.status === 'added' || i.status === 'moved').map(i => i.key));
    return keys.filter(k => done.has(k)).length;
  }
}
