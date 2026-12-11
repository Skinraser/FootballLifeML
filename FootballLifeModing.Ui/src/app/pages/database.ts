import { DecimalPipe } from '@angular/common';
import { Component, OnDestroy, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { Router } from '@angular/router';
import { RECORD_PAGES } from '../app.routes';
import { Api } from '../core/api';
import { DatabaseInfo, ImportIssue, ImportState, PublishState } from '../core/models';
import { Notify } from '../core/notify';
import { Page, PageActions } from '../core/page';
import { Updates } from '../core/updates';
import { Column, DataList } from '../shared/data-list';

const ISSUE_LABELS: Record<string, string> = {
  club_small_squad: 'Clubs with fewer than 16 players',
  club_no_league: 'Clubs without a league',
  club_duplicate_name: 'Clubs whose name appears twice in a country',
  nation_unnamed: 'Countries without a name',
  player_age_mismatch: "Players whose age doesn't match their birth date",
  player_no_nationality: 'Players without a nationality',
  player_bad_value: "Values outside the game's range (clamped)",
  player_unknown_club: "Players at a club the source doesn't have",
};

/** The database: what's in it, importing NewLife, nation names, snapshots, and what the import found odd. */
@Component({
  selector: 'app-database',
  imports: [DecimalPipe, FormsModule, MatButtonModule, MatFormFieldModule, MatInputModule, MatProgressBarModule, DataList],
  templateUrl: './database.html',
  styleUrl: './database.scss',
})
export class DatabasePage implements OnInit, OnDestroy {
  private readonly api = inject(Api);
  private readonly notify = inject(Notify);
  private readonly page = inject(Page);
  private readonly router = inject(Router);

  protected readonly info = signal<DatabaseInfo | null>(null);
  protected readonly importState = signal<ImportState | null>(null);
  protected readonly issues = signal<ImportIssue[]>([]);
  protected readonly kind = signal<string | null>(null);
  protected readonly selectedIssue = signal<number | null>(null);
  protected folder = '';
  protected countryBin = '';
  protected nationsFile = '';
  protected otherDatabase = '';
  protected publishNotes = '';
  protected publishToken = '';
  protected readonly publishState = signal<PublishState | null>(null);
  /** The world's own updates on this copy: a device takes published worlds, the checkout publishes them. */
  protected readonly world = inject(Updates).world;
  private publishPoll?: ReturnType<typeof setInterval>;

  protected readonly kinds = computed(() => (this.info()?.issueKinds ?? []).map(k => ({ ...k, label: ISSUE_LABELS[k.kind] ?? k.kind })));
  protected readonly issueColumns: Column<ImportIssue>[] = [
    { label: 'Record', value: i => i.entity, width: '90px' },
    { label: '#', value: i => i.entityId, width: '80px' },
    { label: 'What', value: i => i.message },
  ];
  protected readonly issueId = (i: ImportIssue) => i.id;

  private readonly actions: PageActions = { hints: 'A Choose · Y Search' };
  private poll?: ReturnType<typeof setInterval>;

  async ngOnInit() {
    this.page.set(this.actions);
    await this.refresh();
    const d = this.info()?.defaults;
    this.folder = d?.newLife ?? '';
    this.nationsFile = d?.nationsFile ?? '';
    const state = await this.api.importState();
    if (state.running) this.watchImport();
    const publishing = await this.api.publishState();
    this.publishState.set(publishing);
    if (publishing.running) this.watchPublish();
  }

  ngOnDestroy() {
    this.page.clear(this.actions);
    clearInterval(this.poll);
    clearInterval(this.publishPoll);
  }

  private async refresh() {
    await this.notify.guard(async () => this.info.set(await this.api.database()));
  }

  protected async showKind(kind: string) {
    this.kind.set(kind);
    await this.notify.guard(async () => this.issues.set(await this.api.issues(kind)));
  }

  protected openIssue(i: ImportIssue) {
    if (i.entityId !== null) this.router.navigate([RECORD_PAGES[i.entity]], { queryParams: { id: i.entityId } });
  }

  protected async startImport() {
    if (await this.notify.guard(() => this.api.startImport(this.folder, this.countryBin || null))) this.watchImport();
  }

  private watchImport() {
    clearInterval(this.poll);
    this.poll = setInterval(async () => {
      const s = await this.api.importState();
      this.importState.set(s);
      if (s.running) return;
      clearInterval(this.poll);
      if (s.error) this.notify.error(new Error(s.error));
      else if (s.result) this.notify.info(`Imported ${s.result.players.toLocaleString()} players in ${s.result.took.split('.')[0]}`);
      await this.refresh();
    }, 700);
  }

  protected async snapshot() {
    await this.notify.guard(async () => this.notify.info(`Snapshot saved: ${(await this.api.snapshot()).file}`));
  }

  protected async publish() {
    if (await this.notify.guard(() => this.api.publishWorld(this.publishNotes.trim() || null, this.publishToken.trim() || null))) {
      this.publishToken = '';
      this.watchPublish();
    }
  }

  private watchPublish() {
    clearInterval(this.publishPoll);
    this.publishPoll = setInterval(async () => {
      const s = await this.api.publishState();
      this.publishState.set(s);
      if (s.running) return;
      clearInterval(this.publishPoll);
      if (s.error) this.notify.error(new Error(s.error));
      else if (s.version) {
        this.notify.info(`World ${s.version} published`);
        this.publishNotes = '';
      }
    }, 1000);
  }

  protected async applyNations() {
    await this.notify.guard(async () => {
      const r = await this.api.applyNations(this.nationsFile || null);
      this.notify.info(`${r.changed} nation${r.changed === 1 ? '' : 's'} renamed`);
      await this.refresh();
    });
  }

  protected readonly reserveResult = signal<{ linked: number; unmatched: number } | null>(null);

  protected async linkReserves() {
    await this.notify.guard(async () => {
      const r = await this.api.linkReserves();
      this.reserveResult.set({ linked: r.linked.length, unmatched: r.unmatched.length });
      this.notify.info(`${r.linked.length} reserve side${r.linked.length === 1 ? '' : 's'} linked`);
    });
  }

  protected async open(create: boolean) {
    if (!this.otherDatabase) return;
    if (await this.notify.guard(() => this.api.openDatabase(this.otherDatabase, create))) {
      this.notify.info(`Opened ${this.otherDatabase}`);
      await this.refresh();
    }
  }
}
