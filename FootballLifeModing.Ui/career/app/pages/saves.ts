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
    <div class="saves stage">
      <div class="inner">
        <header class="head">
          <div>
            <span class="eyebrow">Career mode</span>
            <h1>Your careers</h1>
            <p>Each save is its own copy of the world — transfers, tables and history never mix.</p>
          </div>
          <span class="spacer"></span>
          <button class="big" routerLink="/new">+ New career</button>
        </header>

        @if (!loading() && !saves().length) {
          <p class="note">No saved careers yet. Start one and it is kept as a save of its own.</p>
        }

        <!-- the one you played last -->
        @if (latest(); as s) {
          <section class="hero">
            <div class="badge-side">
              <span class="last">Last played · {{ when(s.played) }}</span>
              <fl-crest kind="clubs" [id]="null" [name]="s.club ?? s.name" style="--crest-size: 92px" />
              <b>{{ s.club ?? s.name }}</b>
              <small>{{ s.manager ?? 'No career in it' }}</small>
            </div>
            <div class="facts-side">
              <div class="facts">
                <div style="--rule: var(--purple)"><span>Manager</span><b>{{ s.manager ?? '—' }}</b></div>
                <div style="--rule: var(--info)"><span>In-game date</span><b>{{ s.date ? day(s.date) : '—' }}</b></div>
                <div style="--rule: var(--loss)"><span>Save</span><b>{{ s.name }}</b></div>
                <div style="--rule: var(--good)"><span>Season</span><b>{{ s.season ?? '—' }}</b></div>
              </div>
              <p class="line">Next up: <b>{{ s.club ?? 'nothing' }}</b> · {{ s.megabytes }} MB on disk{{ s.open ? ' · open now' : '' }}</p>
              <div class="actions">
                @if (s.open) {
                  <button class="big" routerLink="/">Continue ›</button>
                } @else {
                  <button class="big" (click)="open(s)" [disabled]="busy()">Load ›</button>
                }
                <button class="ghost" (click)="startRename(s)" [disabled]="busy()">Rename</button>
                <button class="ghost danger" (click)="remove(s)" [disabled]="busy() || s.open">Delete</button>
              </div>
              @if (renaming() === s.file) {
                <div class="rename">
                  <input class="search" [ngModel]="newName()" (ngModelChange)="newName.set($event)"
                         (keyup.enter)="rename(s)" (keyup.escape)="renaming.set(null)" aria-label="New name" />
                  <button class="ghost" (click)="rename(s)">Save</button>
                  <button class="ghost" (click)="renaming.set(null)">Cancel</button>
                </div>
              }
            </div>
          </section>
        }

        <!-- the rest -->
        @if (rest().length) {
          <div class="others">
            @for (s of rest(); track s.file) {
              <section class="card" [class.open]="s.open">
                <header>
                  <fl-crest kind="clubs" [id]="null" [name]="s.club ?? s.name" style="--crest-size: 34px" />
                  <div><b>{{ s.club ?? s.name }}</b><small>{{ s.manager ?? 'no career in it' }}</small></div>
                </header>
                <dl>
                  <dt>In-game date</dt><dd>{{ s.date ? day(s.date) : '—' }}</dd>
                  <dt>Save</dt><dd>{{ s.name }}</dd>
                  <dt>Last played</dt><dd>{{ when(s.played) }}</dd>
                  <dt>On disk</dt><dd>{{ s.megabytes }} MB</dd>
                </dl>
                @if (renaming() === s.file) {
                  <div class="rename">
                    <input class="search" [ngModel]="newName()" (ngModelChange)="newName.set($event)"
                           (keyup.enter)="rename(s)" (keyup.escape)="renaming.set(null)" aria-label="New name" />
                    <button class="ghost" (click)="rename(s)">Save</button>
                  </div>
                }
                <footer>
                  @if (s.open) { <span class="chip good">open</span> } @else {
                    <button class="ghost" (click)="open(s)" [disabled]="busy()">Load</button>
                  }
                  <button class="ghost" (click)="startRename(s)" [disabled]="busy()">Rename</button>
                  <span class="spacer"></span>
                  <button class="ghost danger" (click)="remove(s)" [disabled]="busy() || s.open">Delete</button>
                </footer>
              </section>
            }
          </div>
        }

        @if (confirming(); as f) {
          <p class="note warn">Delete “{{ f }}”? This cannot be undone.
            <button class="big danger-btn" (click)="reallyRemove(f)">Delete it</button>
            <button class="ghost" (click)="confirming.set(null)">Keep it</button>
          </p>
        }
      </div>
    </div>
  `,
  styles: `
    .saves { height: 100%; overflow: auto; padding: 26px 30px 36px; }
    .inner { max-width: 1280px; margin: 0 auto; display: flex; flex-direction: column; gap: 18px; }
    .spacer { flex: 1; }

    .head { display: flex; align-items: flex-start; gap: 18px; padding-left: 16px; border-left: 4px solid var(--accent); }
    .head .eyebrow { font: 600 10px 'Barlow', sans-serif; text-transform: uppercase; letter-spacing: .14em; color: var(--accent); }
    .head h1 { margin: 2px 0 0; font: italic 700 54px/.95 var(--heading); text-transform: uppercase; }
    .head p { margin: 9px 0 0; color: var(--muted); font-size: 14px; }

    .big { height: 42px; padding: 0 22px; border: 0; border-radius: 6px; background: var(--accent); color: var(--accent-ink);
      font: italic 700 16px var(--heading); text-transform: uppercase; letter-spacing: .05em; cursor: pointer; }
    .big:hover:not(:disabled) { background: var(--accent-2); }
    .big:disabled { opacity: .5; cursor: default; }
    .big.danger-btn { background: var(--loss); color: #fff; }
    .ghost { height: 36px; padding: 0 16px; border: 1px solid var(--line-strong); border-radius: 6px; background: transparent;
      color: var(--text); font: 600 12px 'Barlow', sans-serif; text-transform: uppercase; letter-spacing: .05em; cursor: pointer; }
    .ghost:hover:not(:disabled) { border-color: var(--accent-line); color: var(--accent); }
    .ghost:disabled { opacity: .4; cursor: default; }
    .ghost.danger { color: var(--loss); }
    .ghost.danger:hover:not(:disabled) { border-color: var(--loss); }

    .hero { display: grid; grid-template-columns: minmax(280px, 1fr) minmax(0, 2fr); border: 1px solid var(--line);
      border-radius: var(--radius); overflow: hidden; }
    .badge-side { display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 10px; padding: 26px;
      background: linear-gradient(140deg, #4a3016, #2a1a10); position: relative; }
    .badge-side .last { position: absolute; top: 14px; left: 14px; padding: 4px 10px; border-radius: 4px; background: var(--accent);
      color: var(--accent-ink); font: 700 10px 'Barlow', sans-serif; text-transform: uppercase; letter-spacing: .1em; }
    .badge-side b { font: italic 700 32px/1 var(--heading); text-transform: uppercase; text-align: center; color: #f3e9d8; }
    .badge-side small { color: #c9b89a; font-size: 12.5px; }

    .facts-side { padding: 18px 20px; background: var(--panel); display: flex; flex-direction: column; gap: 12px; }
    .facts { display: grid; grid-template-columns: repeat(auto-fit, minmax(150px, 1fr)); gap: 9px; }
    .facts > div { position: relative; padding: 9px 13px; border: 1px solid var(--line); border-radius: 7px; background: rgba(0, 0, 0, .18); overflow: hidden; }
    .facts > div::before { content: ''; position: absolute; inset: 0 0 auto; height: 2px; background: var(--rule, var(--accent)); }
    .facts span { display: block; font: 600 9px 'Barlow', sans-serif; text-transform: uppercase; letter-spacing: .12em; color: var(--faint); }
    .facts b { display: block; margin-top: 2px; font: italic 700 19px var(--heading); text-transform: uppercase;
      white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .line { margin: 0; padding: 9px 13px; border-radius: 6px; background: var(--panel-2); font-size: 12.5px; color: var(--muted); }
    .line b { color: var(--text); }
    .actions { display: flex; gap: 9px; align-items: center; }
    .rename { display: flex; gap: 7px; align-items: center; }

    .others { display: grid; grid-template-columns: repeat(auto-fill, minmax(300px, 1fr)); gap: 14px; }
    .card { display: flex; flex-direction: column; gap: 10px; padding: 14px 16px 12px; border: 1px solid var(--line);
      border-radius: var(--radius); background: var(--panel); position: relative; overflow: hidden; }
    .card::before { content: ''; position: absolute; inset: 0 0 auto; height: 3px; background: var(--info); }
    .card.open::before { background: var(--accent); }
    .card header { display: flex; align-items: center; gap: 11px; }
    .card header b { display: block; font: italic 700 19px var(--heading); text-transform: uppercase; }
    .card header small { display: block; font-size: 11.5px; color: var(--muted); }
    .card dl { display: grid; grid-template-columns: auto 1fr; gap: 5px 14px; margin: 0; font-size: 12.5px; }
    .card dt { color: var(--muted); }
    .card dd { margin: 0; text-align: right; font-weight: 600; }
    .card footer { display: flex; gap: 7px; align-items: center; margin-top: auto; padding-top: 4px; }

    .note.warn { display: flex; gap: 10px; align-items: center; border-color: var(--loss); color: var(--text); }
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

  /** The API lists them most recently played first, so the first is the one to carry on with. */
  protected readonly latest = computed(() => this.saves()[0] ?? null);
  protected readonly rest = computed(() => this.saves().slice(1));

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
}
