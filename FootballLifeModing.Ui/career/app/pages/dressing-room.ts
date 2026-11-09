import { Component, computed, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { Column, DataList } from '@ui/shared/data-list';
import { day } from '../core/format';
import { DressingRoomPlayer, PromiseView } from '../core/models';
import { BetweenJobs } from '../shared/between-jobs';
import { CareerPage } from '../shared/career-page';
import { TabBar } from '../shared/tab-bar';

/** A row of the lists: DataList keys its rows by a number. */
type Row<T> = T & { key: number };

/**
 * What your players feel about being here, and what you have told them
 * (FootballLifeModing.Engine/CareerGame.Dressing.cs, docs/dressing-room.md).
 *
 * The unhappiest come first, because they are the ones that need something doing about them. The
 * share column is the point of the screen: a key player on a quarter of the minutes is a problem
 * that has not happened yet.
 */
@Component({
  selector: 'fl-dressing-room',
  imports: [BetweenJobs, DataList, MatButtonModule, TabBar],
  template: `
    <div class="screen">
      <fl-tab-bar [tabs]="tabs" [selected]="tab()" (pick)="selectTab($event)" />
      @if (state.info()?.managing === false) {
        <fl-between-jobs what="A dressing room" />
      } @else {
      <section class="panel">
        <div class="panel-head">
          <h2 class="title">
            {{ tab() === 0 ? 'The room' : 'Your word' }}
            <span class="sub">{{ tab() === 0 ? mood() : promises().length + ' given' }}</span>
          </h2>
          <span class="spacer"></span>
          @if (tab() === 0 && unhappy().length > 0) {
            <span class="chip warn">{{ unhappy().length }} unhappy</span>
          }
        </div>

        @if (tab() === 0) {
          <app-data-list [items]="players()" [columns]="columns" [idOf]="idOf" [selectedId]="picked()"
                         [flagged]="isUnhappy" (select)="picked.set($event.key)" />
          <p class="note">
            Morale is 0 to 100 and 65 is settled, which changes nothing on the pitch. Below 30 a
            player says so, and asks to leave. What the staff make of him is all you ever see of
            his personality.
          </p>
        } @else {
          <app-data-list [items]="promiseRows()" [columns]="promiseColumns" [idOf]="idOf"
                         emptyText="You have promised nobody anything." />
          <p class="note">
            A promise is judged on the day it falls due, whatever has happened since. Keeping one is
            worth more to him than refusing him ever cost; breaking one costs far more again.
          </p>
        }
      </section>
      }
    </div>
  `,
  styles: `
    .spacer { flex: 1; }
    .chip.warn { color: var(--loss); }
    .note { padding: 10px 12px 0; font-size: 12px; opacity: .65; }
  `,
})
export class DressingRoomPage extends CareerPage {
  protected override readonly tabs = ['The room', 'Your word'];
  protected override readonly hints = 'A Open';

  protected readonly all = signal<Row<DressingRoomPlayer>[]>([]);
  protected readonly promises = signal<PromiseView[]>([]);
  protected readonly mood = signal('');
  protected readonly picked = signal<number | null>(null);

  protected readonly players = computed(() => this.all());
  protected readonly unhappy = computed(() => this.all().filter(p => p.unhappy));
  protected readonly promiseRows = computed(() => this.promises().map((p, key) => ({ ...p, key })));

  protected readonly idOf = (r: { key: number }) => r.key;
  protected readonly isUnhappy = (p: Row<DressingRoomPlayer>) => p.unhappy;

  /** 0.42 → "42%", and the share his standing expects beside it. */
  private static pc(v: number) {
    return `${Math.round(v * 100)}%`;
  }

  protected readonly columns: Column<Row<DressingRoomPlayer>>[] = [
    { label: 'Pos', value: p => p.position, width: '56px', kind: 'muted' },
    { label: 'Player', value: p => p.name, width: '2.4fr', kind: 'strong' },
    { label: 'Age', value: p => p.age, width: '52px', align: 'end', kind: 'muted' },
    { label: 'Lvl', value: p => p.level, width: '52px', align: 'end' },
    { label: 'Standing', value: p => p.status, width: '1fr', kind: 'muted' },
    { label: 'Mood', value: p => p.mood, width: '1.1fr', kind: 'badge' },
    { label: 'Morale', value: p => p.morale, width: '72px', align: 'end', kind: 'rating' },
    // the column the screen exists for: what he has played against what he expects to
    { label: 'Minutes', value: p => DressingRoomPage.pc(p.share), width: '84px', align: 'end' },
    { label: 'Expects', value: p => DressingRoomPage.pc(p.expected), width: '84px', align: 'end', kind: 'muted' },
    { label: 'The staff say', value: p => p.person, width: '1.6fr', kind: 'muted' },
  ];

  protected readonly promiseColumns: Column<Row<PromiseView>>[] = [
    { label: 'Player', value: p => p.player, width: '2fr', kind: 'strong' },
    { label: 'You said', value: p => p.detail, width: '3fr' },
    { label: 'Made', value: p => day(p.made), width: '1.4fr', kind: 'muted' },
    { label: 'Due', value: p => day(p.due), width: '1.4fr' },
    { label: 'Status', value: p => p.status, width: '1fr', kind: 'badge' },
  ];

  protected async load() {
    const [room, promises] = await Promise.all([this.api.dressingRoom(), this.api.promises()]);
    this.all.set((room?.players ?? []).map((p, key) => ({ ...p, key })));
    this.mood.set(room ? `${room.players.length} players · the room is ${room.mood}` : '');
    this.promises.set(promises);
  }
}
