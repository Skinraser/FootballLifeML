import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { Router, RouterLink } from '@angular/router';
import { Notify } from '@ui/core/notify';
import { Crest } from '@ui/shared/crest';
import { CareerApi } from '../core/career-api';
import { CareerState } from '../core/career-state';
import { day } from '../core/format';
import { SaveInfo } from '../core/models';

/**
 * The saved careers. A save is a database of its own — a copy of the world taken when the career
 * began — so several careers run side by side without touching each other, and deleting one
 * cannot hurt the rest or the world itself. The one played most recently gets the big card.
 */
@Component({
  selector: 'fl-saves',
  imports: [Crest, FormsModule, MatButtonModule, RouterLink],
  template: `
    <div class="saves-screen">
      <header class="top">
        <span class="logo">FL</span>
        <div><div class="h">Career companion</div><div class="muted">for Football Life 2026</div></div>
        <span class="spacer"></span>
        <button class="ghost" routerLink="/link">FL26 link</button>
      </header>

      <main class="body">
        <div class="col">
          <!-- the one you played last -->
          @if (latest(); as s) {
            <section class="panel hero">
              <fl-crest kind="clubs" [id]="null" [name]="s.club ?? s.name" style="--crest-size: 112px" />
              <div class="who">
                <div class="k gold">{{ s.open ? 'Carry on' : 'Continue career' }}</div>
                <h1 class="h big">{{ s.club ?? s.name }}</h1>
                <div class="muted line">{{ heroLine(s) }}</div>
              </div>
              <div class="acts">
                @if (s.open) {
                  <button class="primary" routerLink="/">Continue</button>
                } @else {
                  <button class="primary" (click)="open(s)" [disabled]="busy()">Load</button>
                }
                <span class="muted small">Saved {{ when(s.played) }} · {{ s.megabytes }} MB</span>
              </div>
            </section>
          } @else if (!loading()) {
            <section class="panel hero empty">
              <div class="who"><h1 class="h big">No careers yet</h1>
                <div class="muted line">Start one and it is kept as a save of its own — its own copy of the world.</div></div>
              <div class="acts"><button class="primary" routerLink="/new">Start a career</button></div>
            </section>
          }

          <!-- all of them -->
          <section class="all">
            <div class="head-row"><span class="k">All saves</span>
              <span class="muted">{{ saves().length }} {{ saves().length === 1 ? 'save' : 'saves' }}</span>
              <span class="spacer"></span>
              <button class="ghost gold" routerLink="/new">+ New career</button>
            </div>
            <div class="grid">
              @for (s of saves(); track s.file) {
                <button class="sv" [class.on]="chosen()?.file === s.file" [attr.aria-pressed]="chosen()?.file === s.file"
                        (click)="picked.set(s.file)">
                  <div class="sv-top">
                    <span class="k tiny">{{ s.name }}</span>
                    <span class="tag" [class.open]="s.open">{{ s.open ? 'OPEN' : s.manager ? 'CAREER' : 'WORLD' }}</span>
                  </div>
                  <fl-crest kind="clubs" [id]="null" [name]="s.club ?? s.name" style="--crest-size: 60px" />
                  <div class="sv-who">
                    <div class="h">{{ s.club ?? s.name }}</div>
                    <div class="muted">{{ s.manager ?? 'no career in it' }}</div>
                  </div>
                  <div class="two">
                    <div class="box"><span class="k tiny">Season</span><b class="n">{{ s.season ? seasonLabel(s.season) : '—' }}</b></div>
                    <div class="box"><span class="k tiny">In game</span><b class="n small">{{ s.date ? shortDay(s.date) : '—' }}</b></div>
                  </div>
                  <div class="muted when">Saved {{ when(s.played) }}</div>
                </button>
              } @empty {
                @if (!loading()) { <p class="empty-state">No saved careers yet.</p> }
              }
            </div>
          </section>
        </div>

        <!-- what is in the save you picked -->
        <section class="panel detail">
          @if (chosen(); as s) {
            <div class="k">Save details · {{ s.name }}</div>
            <div class="who-row">
              <fl-crest kind="clubs" [id]="null" [name]="s.club ?? s.name" style="--crest-size: 60px" />
              <div><div class="h big2">{{ s.club ?? s.name }}</div>
                <div class="muted">Manager: {{ s.manager ?? 'nobody — the world as it came' }}</div></div>
            </div>
            <div class="three">
              <div class="box"><span class="k tiny">Season</span><b class="n">{{ s.season ? seasonLabel(s.season) : '—' }}</b></div>
              <div class="box"><span class="k tiny">In-game date</span><b class="n small">{{ s.date ? shortDay(s.date) : '—' }}</b></div>
              <div class="box"><span class="k tiny">On disk</span><b class="n">{{ s.megabytes }}<i>MB</i></b></div>
            </div>
            <div class="box line-box">
              <span class="dot" [class.on]="s.open"></span>
              <span>{{ s.open ? 'This save is open: the career screens are reading it.' : 'Not open. Loading it closes whichever save is open now.' }}</span>
            </div>

            @if (renaming() === s.file) {
              <div class="rename">
                <input class="search" [ngModel]="newName()" (ngModelChange)="newName.set($event)"
                       (keyup.enter)="rename(s)" (keyup.escape)="renaming.set(null)" aria-label="New name" />
                <button class="ghost" (click)="rename(s)">Save</button>
                <button class="ghost" (click)="renaming.set(null)">Cancel</button>
              </div>
            }

            @if (ending() === s.file) {
              <div class="box warn">End the career of {{ s.manager }}? This save is closed for good. The world keeps the
                transfers you made, and a snapshot of the database is taken first. Other saves are not affected.
                <div class="warn-acts">
                  <button class="ghost danger" (click)="end()" [disabled]="busy()">End it</button>
                  <button class="ghost" (click)="ending.set(null)">Keep playing</button>
                </div>
              </div>
            }

            @if (confirming() === s.file) {
              <div class="box warn">Delete “{{ s.name }}”? The career in it goes with it, and it cannot be undone.
                <div class="warn-acts">
                  <button class="ghost danger" (click)="reallyRemove(s.file)">Delete it</button>
                  <button class="ghost" (click)="confirming.set(null)">Keep it</button>
                </div>
              </div>
            }

            <div class="acts-col">
              @if (s.open) {
                <button class="primary" routerLink="/">Continue this career</button>
              } @else {
                <button class="primary" (click)="open(s)" [disabled]="busy()">Load save</button>
              }
              <div class="row-acts">
                <button class="ghost" (click)="startRename(s)" [disabled]="busy()">Rename</button>
                <button class="ghost danger" (click)="remove(s)" [disabled]="busy() || s.open">Delete</button>
              </div>
              @if (s.open && s.manager) {
                <button class="ghost danger" (click)="ending.set(s.file)" [disabled]="busy()">End this career…</button>
              }
            </div>
          } @else {
            <p class="empty-state">Pick a save to see what is in it.</p>
          }
        </section>
      </main>
    </div>
  `,
  styles: `
    .saves-screen { display: flex; flex-direction: column; height: 100%; min-height: 0;
      background: radial-gradient(1200px 700px at 25% 20%, rgba(196, 140, 98, .12), transparent 65%),
                  radial-gradient(900px 600px at 100% 100%, rgba(139, 124, 255, .07), transparent 70%); }
    .k { font: 600 11px var(--body-font); letter-spacing: .16em; text-transform: uppercase; color: var(--muted); }
    .k.tiny { font-size: 9px; } .k.gold { color: var(--accent); }
    .h { font: 700 24px/1 var(--heading); margin: 0; }
    .h.big { font-size: 52px; } .h.big2 { font-size: 28px; }
    .muted { color: var(--muted); font-size: 12px; }
    .spacer { flex: 1; }
    .box { padding: 10px 12px; border-radius: 12px; background: rgba(255, 255, 255, .03); border: 1px solid var(--line); }
    .box b { display: block; font: 700 20px var(--heading); margin-top: 3px; }
    .box b.small { font-size: 14px; }
    .box b i { font-style: normal; font-size: 11px; color: var(--faint); margin-left: 3px; }

    .top { flex: none; display: flex; align-items: center; gap: 16px; padding: 18px 32px; }
    .logo { width: 44px; height: 44px; border-radius: 13px; display: grid; place-items: center;
      background: linear-gradient(160deg, #FFCD63, #EFA42A); color: #1A1205; font: 700 17px var(--heading); }
    .ghost { font: 600 12px var(--body-font); padding: 9px 14px; border-radius: 12px; border: 1px solid var(--line);
      background: rgba(255, 255, 255, .04); color: var(--text); cursor: pointer; }
    .ghost.gold { color: var(--accent); border-color: var(--accent-line); }
    .ghost.danger { color: var(--danger); border-color: var(--danger-soft); }
    .ghost:disabled { opacity: .4; cursor: default; }
    .primary { font: 700 15px var(--body-font); padding: 14px 26px; border: 0; border-radius: 12px; cursor: pointer;
      background: linear-gradient(180deg, #FFCD63, #EFA42A); color: #1A1205; }
    .primary:disabled { opacity: .5; cursor: default; }

    .body { flex: 1; min-height: 0; display: grid; grid-template-columns: minmax(0, 1fr) 460px; gap: 22px;
      padding: 4px 32px 28px; }
    .col { display: flex; flex-direction: column; gap: 22px; min-height: 0; }
    .hero { flex: none; flex-direction: row; align-items: center; gap: 30px; padding: 28px 32px;
      background: linear-gradient(100deg, rgba(91, 58, 41, .6), var(--card-face) 55%); border-color: rgba(196, 140, 98, .3); }
    .hero .who { flex: 1; min-width: 0; }
    .hero .h.big { margin-top: 10px; }
    .hero .line { margin-top: 10px; font-size: 14px; color: #D8C6B2; }
    .hero .acts { display: flex; flex-direction: column; gap: 10px; align-items: center; }
    .small { font-size: 12px; }

    .all { flex: 1; min-height: 0; display: flex; flex-direction: column; }
    .head-row { display: flex; align-items: center; gap: 14px; padding-bottom: 14px; }
    .grid { flex: 1; min-height: 0; overflow-y: auto; display: grid; gap: 16px; align-content: start;
      grid-template-columns: repeat(auto-fill, minmax(230px, 1fr)); }
    .sv { display: flex; flex-direction: column; gap: 12px; padding: 18px; border-radius: 16px; cursor: pointer;
      text-align: left; font: inherit; color: var(--text); background: var(--card-face); border: 1px solid var(--line);
      box-shadow: var(--card-shadow); }
    .sv.on { border-color: var(--accent-line); box-shadow: 0 0 0 3px rgba(245, 184, 61, .14), var(--card-shadow); }
    .sv-top { display: flex; justify-content: space-between; align-items: center; gap: 8px; }
    .sv-top .k { white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .tag { font: 700 9px var(--body-font); letter-spacing: .1em; padding: 3px 8px; border-radius: 6px;
      background: rgba(255, 255, 255, .07); color: var(--muted); }
    .tag.open { background: var(--accent-soft); color: var(--accent); }
    .sv-who .h { font-size: 22px; }
    .sv-who .muted { margin-top: 5px; }
    .two { display: grid; grid-template-columns: 1fr 1fr; gap: 8px; margin-top: auto; }
    .when { font-size: 11px; }

    .detail { min-height: 0; gap: 14px; overflow-y: auto; }
    .who-row { display: flex; align-items: center; gap: 16px; }
    .three { display: grid; grid-template-columns: repeat(3, 1fr); gap: 10px; }
    .line-box { display: flex; align-items: center; gap: 12px; font-size: 12px; color: var(--muted); }
    .line-box .dot { width: 8px; height: 8px; border-radius: 50%; background: var(--line-strong); flex: none; }
    .line-box .dot.on { background: #3DD9C1; box-shadow: 0 0 8px #3DD9C1; }
    .box.warn { border-color: var(--danger-soft); color: var(--text); font-size: 13px; }
    .warn-acts { display: flex; gap: 10px; margin-top: 10px; }
    .rename { display: flex; gap: 8px; }
    .rename .search { flex: 1; }
    .acts-col { margin-top: auto; display: flex; flex-direction: column; gap: 10px; }
    .row-acts { display: grid; grid-template-columns: 1fr 1fr; gap: 10px; }

    @media (max-width: 1400px) { .body { grid-template-columns: minmax(0, 1fr) 380px; } }
  `,
})
export class SavesPage implements OnInit {
  private readonly api = inject(CareerApi);
  private readonly state = inject(CareerState);
  private readonly notify = inject(Notify);
  protected readonly router = inject(Router);
  protected readonly day = day;

  protected readonly saves = signal<SaveInfo[]>([]);
  protected readonly loading = signal(true);
  protected readonly busy = signal(false);
  protected readonly renaming = signal<string | null>(null);
  protected readonly newName = signal('');
  protected readonly confirming = signal<string | null>(null);
  /** The open save whose career you are about to end: asked once more before it goes. */
  protected readonly ending = signal<string | null>(null);

  /** The API lists them most recently played first, so the first is the one to carry on with. */
  protected readonly latest = computed(() => this.saves()[0] ?? null);

  /** Which save the details card is reading: the one clicked, else the one played last. */
  protected readonly picked = signal<string | null>(null);
  protected readonly chosen = computed(() =>
    this.saves().find(s => s.file === this.picked()) ?? this.latest());

  /** 2026 is the 2026/27 season, as the rest of the career writes it. */
  protected seasonLabel(year: number) {
    return `${year}/${String((year + 1) % 100).padStart(2, '0')}`;
  }

  protected shortDay(iso: string) {
    return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { day: 'numeric', month: 'short', year: 'numeric' });
  }

  /** The line under the club on the big card: where the career has got to. */
  protected heroLine(s: SaveInfo): string {
    const said: string[] = [];
    if (s.manager) said.push(s.manager);
    if (s.season) said.push(`season ${this.seasonLabel(s.season)}`);
    if (s.date) said.push(this.shortDay(s.date));
    said.push(s.open ? 'open now' : 'not open');
    return said.join(' · ');
  }

  /** "3 days ago", "today 14:52": when you last touched it, said the way you would say it. */
  protected when(iso: string): string {
    const then = Date.parse(iso);
    if (Number.isNaN(then)) return iso;
    const days = Math.floor((Date.now() - then) / 86_400_000);
    if (days <= 0) return 'today ' + new Date(then).toLocaleTimeString('en-GB', { hour: '2-digit', minute: '2-digit' });
    if (days === 1) return 'yesterday';
    if (days < 14) return `${days} days ago`;
    if (days < 60) return `${Math.round(days / 7)} weeks ago`;
    return `${Math.round(days / 30)} months ago`;
  }

  async ngOnInit() {
    await this.load();
    this.loading.set(false);
  }

  private async load() {
    await this.notify.guard(async () => this.saves.set(await this.api.saves()));
  }

  protected async open(s: SaveInfo) {
    this.busy.set(true);
    if (await this.notify.guard(() => this.api.openSave(s.file))) {
      await this.state.changed();
      this.router.navigateByUrl('/');
    }
    this.busy.set(false);
  }

  protected startRename(s: SaveInfo) {
    this.renaming.set(s.file);
    this.newName.set(s.name);
  }

  protected async rename(s: SaveInfo) {
    const name = this.newName().trim();
    if (!name) return;
    this.busy.set(true);
    if (await this.notify.guard(() => this.api.renameSave(s.file, name))) await this.load();
    this.renaming.set(null);
    this.busy.set(false);
  }

  protected remove(s: SaveInfo) {
    this.confirming.set(s.file);
  }

  protected async reallyRemove(file: string) {
    this.busy.set(true);
    if (await this.notify.guard(() => this.api.deleteSave(file))) await this.load();
    this.confirming.set(null);
    this.busy.set(false);
  }

  /** Retire the manager of the open save: the career is closed for good and you start again. */
  protected async end() {
    this.busy.set(true);
    await this.notify.guard(async () => {
      const r = await this.api.end();
      this.notify.info(`Career ended. Snapshot: ${r.snapshot}`);
      await this.state.changed();
      this.router.navigateByUrl('/new');
    });
    this.ending.set(null);
    this.busy.set(false);
  }
}
