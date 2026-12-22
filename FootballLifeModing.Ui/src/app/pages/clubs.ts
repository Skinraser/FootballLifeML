import { Component, effect, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatButtonModule } from '@angular/material/button';
import { MatSelectModule } from '@angular/material/select';
import { ClubItem, PlayerItem } from '../core/models';
import { Column, DataList } from '../shared/data-list';
import { EntityPage } from '../shared/entity-page';
import { RecordEditor } from '../shared/record-editor';

@Component({
  selector: 'app-clubs',
  imports: [FormsModule, MatFormFieldModule, MatInputModule, MatSelectModule, MatButtonModule, DataList, RecordEditor],
  template: `
    <section class="panel">
      <div class="filters">
        <mat-form-field subscriptSizing="dynamic"><mat-label>Search clubs (Y)</mat-label>
          <input matInput data-search [(ngModel)]="text" (ngModelChange)="search()" /></mat-form-field>
        <mat-form-field subscriptSizing="dynamic"><mat-label>Nation</mat-label>
          <mat-select [(ngModel)]="nationId" (ngModelChange)="search()">
            <mat-option [value]="null">All nations</mat-option>
            @for (n of nations(); track n.id) { <mat-option [value]="n.id">{{ n.name }}</mat-option> }
          </mat-select></mat-form-field>
        <mat-form-field subscriptSizing="dynamic"><mat-label>Show</mat-label>
          <mat-select [(ngModel)]="show" (ngModelChange)="search()">
            <mat-option value="all">All clubs</mat-option>
            <mat-option value="madeUp">With made-up players</mat-option>
            <mat-option value="noCrest">Without a crest</mat-option>
            <mat-option value="noKit">Without a game kit</mat-option>
          </mat-select></mat-form-field>
        <button matButton (click)="assignKits()" [disabled]="assigning()"
                title="Gives every club the folder of the game's kit library that is named like it; kits already chosen are kept">Assign kits</button>
        <button matButton (click)="extractKits()" [disabled]="assigning()"
                title="Copies the game's kit library (Mod Studio's Megapack) into the world data, so kits can be assigned without the game; only new or changed files are copied">Extract kits</button>
        <span class="count">{{ count() }}</span>
      </div>
      <app-data-list [items]="items()" [columns]="columns" [idOf]="idOf" [selectedId]="selectedId()" (select)="select($event)" (open)="edit()" />
    </section>
    <div class="side even">
      <section class="panel editor-panel"><app-record-editor entity="club" [recordId]="selectedId()" (saved)="refresh()" /></section>
      <section class="panel">
        <div class="panel-head"><h2 class="title">Squad<span class="sub">A opens a player · move one by changing his Club</span></h2></div>
        <app-data-list [items]="squad()" [columns]="squadColumns" [idOf]="playerId" [selectedId]="selectedPlayer()"
                       emptyText="Choose a club." (select)="selectedPlayer.set($event.id)" (open)="openRecord('/players', $event.id)" />
      </section>
    </div>
  `,
  styleUrl: './entity-pages.scss',
})
export class ClubsPage extends EntityPage<ClubItem> {
  protected override readonly limit = 2000;
  protected readonly squad = signal<PlayerItem[]>([]);
  protected readonly selectedPlayer = signal<number | null>(null);
  protected readonly playerId = (p: PlayerItem) => p.id;
  /** One dropdown for the ways to narrow the list, so the filter row stays on one line. */
  protected show: 'all' | 'madeUp' | 'noCrest' | 'noKit' = 'all';
  protected readonly assigning = signal(false);

  protected readonly columns: Column<ClubItem>[] = [
    { label: 'Club', value: c => c.name, kind: 'strong' },
    { label: 'Nation', value: c => c.nation, width: '120px', kind: 'muted' },
    { label: 'League', value: c => c.league, kind: 'muted' },
    { label: 'Game kit', value: c => c.kit ?? '', width: '200px', kind: 'muted' },
    { label: 'Players', value: c => c.players, width: '70px', align: 'end' },
    { label: 'Made up', value: c => c.madeUp || '', width: '70px', align: 'end' },
  ];
  protected readonly squadColumns: Column<PlayerItem>[] = [
    { label: 'Player', value: p => p.madeUp ? `${p.name} (made up)` : p.name, kind: 'strong' },
    { label: 'Pos', value: p => p.position, width: '50px' },
    { label: 'Age', value: p => p.age, width: '40px', align: 'end' },
    { label: 'Lvl', value: p => p.level, width: '44px', align: 'center', kind: 'rating' },
    { label: 'Nation', value: p => p.nation, width: '120px', kind: 'muted' },
  ];

  constructor() {
    super();
    this.loadNations();
    effect(() => {
      const id = this.selectedId();
      if (id !== null) this.api.players({ clubId: id, limit: 500 }).then(s => this.squad.set(s));
    });
  }

  protected itemId(c: ClubItem) { return c.id; }

  /** Gives each club the library folder named like it; what is left is for hand work (the club's "Game kit" field). */
  protected async assignKits() {
    this.assigning.set(true);
    try {
      const r = await this.api.assignKits();
      this.notify.info(`Kits: ${r.assigned} assigned, ${r.kept} kept, ${r.unmatched} not in the ${r.folders}-folder library, ${r.ambiguous} unclear`);
      await this.refresh();
    } catch (e) {
      this.notify.error(e);
    } finally {
      this.assigning.set(false);
    }
  }
  /** Copies the game's kit library into the world data; the copy is what "Assign kits" reads when the game isn't on this machine. */
  protected async extractKits() {
    this.assigning.set(true);
    try {
      const r = await this.api.extractKits();
      const mb = (r.bytesCopied / 1048576).toFixed(1);
      this.notify.info(`Kit library: ${r.folders} kit folders, ${r.filesCopied} files copied (${mb} MB), ${r.filesUnchanged} already there`);
    } catch (e) {
      this.notify.error(e);
    } finally {
      this.assigning.set(false);
    }
  }
  protected async query() {
    // these narrow the whole world, so look through every club, not just the first page;
    // the crests are asked for again each time, so one put on by hand drops off the list
    const narrowed = this.show !== 'all';
    const [rows, have] = await Promise.all([
      this.api.clubs({ text: this.text, nationId: this.nationId, limit: narrowed ? 100000 : this.limit }),
      this.show === 'noCrest' ? this.api.badgesHave('clubs') : Promise.resolve([] as number[]),
    ]);
    if (this.show === 'madeUp') return rows.filter(c => c.madeUp > 0);
    if (this.show === 'noKit') return rows.filter(c => !c.kit);
    if (this.show === 'noCrest') {
      const withCrest = new Set(have);
      return rows.filter(c => !withCrest.has(c.id));
    }
    return rows;
  }
}
