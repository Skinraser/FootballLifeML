import { NgTemplateOutlet } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { Router } from '@angular/router';
import { day } from '../core/format';
import { Message } from '../core/models';
import { CareerPage } from '../shared/career-page';
import { PageHead } from '../shared/page-head';

const KINDS: Record<string, string> = {
  board: 'Board', match: 'Match', transfer: 'Transfer', finance: 'Finance', news: 'News', contract: 'Contract',
  development: 'Growth', offer: 'Bid', medical: 'Medical', award: 'Award',
};

/** Which chip a message is filed under, and which kinds each one gathers. */
const FOLDERS: { name: string; kinds: string[] | null }[] = [
  { name: 'All', kinds: null },
  { name: 'Board', kinds: ['board', 'finance'] },
  { name: 'Staff', kinds: ['medical', 'development', 'contract'] },
  { name: 'Clubs', kinds: ['offer', 'transfer'] },
  { name: 'Media', kinds: ['news', 'match', 'award'] },
];

/**
 * Messages from the board, the media, staff and other clubs. The one you are reading is shown
 * on paper, because that is what it is: something the club sent you, not a screen of its own.
 */
@Component({
  selector: 'fl-inbox',
  imports: [MatButtonModule, NgTemplateOutlet, PageHead],
  template: `
    <div class="screen inbox">
      <fl-page-head eyebrow="Career" heading="Inbox" tone="info"
                    text="Offers from other clubs, messages from the board, staff and the media. This is where you answer them.">
        <button matButton="outlined" (click)="readAll()" [disabled]="unread() === 0">✓ Mark all as read</button>
      </fl-page-head>

      <div class="filter-bar">
        <div class="segments plain">
          @for (f of folders; track f.name; let i = $index) {
            <button [class.on]="folder() === i" (click)="folder.set(i)">{{ f.name }}<small>{{ countIn(i) }}</small></button>
          }
        </div>
        <span class="spacer"></span>
        <input class="search" type="search" placeholder="Search messages…" [value]="query()"
               (input)="query.set($any($event.target).value)" aria-label="Search messages" />
      </div>

      <div class="split">
        <section class="panel list">
          <div class="scroller">
            @if (urgent().length) {
              <h3 class="section urgent">Urgent <i>{{ urgent().length }}</i></h3>
              @for (m of urgent(); track m.id) { <ng-container *ngTemplateOutlet="row; context: { $implicit: m }" /> }
            }
            @if (ordinary().length) {
              <h3 class="section">Messages <i class="plain">{{ ordinary().length }}</i></h3>
              @for (m of ordinary(); track m.id) { <ng-container *ngTemplateOutlet="row; context: { $implicit: m }" /> }
            }
            @if (shown().length === 0) { <p class="empty-state">No messages here.</p> }
          </div>

          <ng-template #row let-m>
            <button class="msg" [class.on]="m.id === selected()?.id" [class.unread]="!m.read" (click)="open(m)">
              <span class="who">{{ initials(m.subject) }}</span>
              <span class="body">
                <b>{{ m.subject }}</b>
                <small>{{ preview(m.body) }}</small>
              </span>
              <span class="when">
                @if (!m.read) { <i class="dot" [class.hot]="m.importance !== 'normal'"></i> }
                {{ shortDay(m.date) }}
              </span>
              <span class="go">›</span>
            </button>
          </ng-template>
        </section>

        <section class="panel scroll letter-panel">
          @if (selected(); as m) {
            <article class="paper">
              <header class="head">
                <span class="who">{{ initials(m.subject) }}</span>
                <div>
                  <span class="stamp">{{ kind(m.kind) }}</span>
                  <h2>{{ m.subject }}</h2>
                  <p class="muted">{{ day(m.date) }}</p>
                </div>
              </header>
              <hr />
              <p class="text">{{ m.body }}</p>
              @if (m.linkKind) {
                <div class="buttons">
                  <button class="go-btn" (click)="follow(m)">
                    {{ m.kind === 'offer' ? 'Answer the bid' : m.linkKind === 'job' ? 'Answer them' : m.linkKind === 'player' ? 'View player' : 'Open' }}
                  </button>
                </div>
              }
              <p class="from">The {{ kind(m.kind) === 'Board' ? 'Board' : 'Club' }}</p>
            </article>
          } @else {
            <p class="empty-state">Choose a message.</p>
          }
        </section>
      </div>
    </div>
  `,
  styles: `
    .inbox { grid-template-rows: auto auto 1fr; }
    .inbox .split { grid-template-columns: minmax(0, 1fr) minmax(420px, 1.15fr); }
    .spacer { flex: 1; }

    .list { padding: 10px 12px 12px; }
    .scroller { overflow: auto; min-height: 0; }
    .section { display: flex; align-items: center; gap: 8px; }
    .section i { font-style: normal; display: grid; place-items: center; min-width: 18px; height: 16px; padding: 0 5px;
      border-radius: 3px; background: var(--loss); color: #fff; font-size: 10px; }
    .section i.plain { background: var(--panel-3); color: var(--muted); }

    .msg { display: grid; grid-template-columns: 32px 1fr auto 10px; gap: 10px; align-items: center; width: 100%;
      padding: 8px; border: 0; border-bottom: 1px solid var(--line); background: none; color: var(--muted); text-align: left;
      font: inherit; cursor: pointer; }
    .msg:hover { background: var(--hover); }
    .msg.on { background: var(--panel-3); box-shadow: inset 3px 0 0 var(--accent); }
    .msg.unread { color: var(--text); }
    .msg .who { display: grid; place-items: center; width: 32px; height: 32px; border-radius: 50%; background: #24305f;
      font: 700 11px 'Barlow', sans-serif; color: var(--muted); }
    .msg b { display: block; font-size: 13px; font-weight: 600; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .msg small { display: block; font-size: 11.5px; color: var(--faint); overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .msg .when { display: flex; align-items: center; gap: 6px; font-size: 11.5px; color: var(--faint); white-space: nowrap; }
    .msg .dot { width: 7px; height: 7px; border-radius: 2px; background: var(--info); }
    .msg .dot.hot { background: var(--loss); }
    .msg .go { color: var(--faint); }

    .letter-panel { padding: 0; background: transparent; border: 0; }
    .paper { min-height: 100%; }
    .paper .head { display: flex; gap: 14px; align-items: flex-start; }
    .paper .who { display: grid; place-items: center; width: 54px; height: 54px; border-radius: 3px; background: #2b3a6e;
      color: #f0e5cf; font: 700 18px 'Barlow', sans-serif; flex: none; }
    .paper h2 { margin: 4px 0 2px; font: italic 700 30px/1 var(--heading); text-transform: uppercase; }
    .paper .muted { margin: 0; font-size: 12.5px; }
    .paper .text { white-space: pre-wrap; }
    .buttons { display: flex; gap: 9px; margin: 18px 0 10px; }
    .go-btn { height: 36px; padding: 0 20px; border: 0; border-radius: 4px; background: var(--accent); color: var(--accent-ink);
      font: italic 700 14px var(--heading); text-transform: uppercase; letter-spacing: .06em; cursor: pointer; }
    .go-btn:hover { background: var(--accent-2); }
  `,
})
export class InboxPage extends CareerPage {
  private readonly router = inject(Router);
  protected override readonly hints = 'A Open link · X Mark all read · Y Search';
  protected readonly messages = signal<Message[]>([]);
  protected readonly selected = signal<Message | null>(null);
  protected readonly folder = signal(0);
  protected readonly query = signal('');
  protected readonly folders = FOLDERS;
  protected readonly unread = computed(() => this.messages().filter(m => !m.read).length);
  protected readonly day = day;
  protected readonly kind = (k: string) => KINDS[k] ?? k;

  protected readonly shown = computed(() => {
    const kinds = FOLDERS[this.folder()].kinds;
    const q = this.query().trim().toLowerCase();
    let list = this.messages();
    if (kinds) list = list.filter(m => kinds.includes(m.kind));
    if (q) list = list.filter(m => m.subject.toLowerCase().includes(q) || m.body.toLowerCase().includes(q));
    return list;
  });

  /** Anything the career stopped for sits above the rest: it is waiting on an answer. */
  protected readonly urgent = computed(() => this.shown().filter(m => m.importance !== 'normal' && !m.read));
  protected readonly ordinary = computed(() => {
    const hot = new Set(this.urgent().map(m => m.id));
    return this.shown().filter(m => !hot.has(m.id));
  });

  protected countIn(i: number): number {
    const kinds = FOLDERS[i].kinds;
    return kinds ? this.messages().filter(m => kinds.includes(m.kind)).length : this.messages().length;
  }

  protected initials(subject: string): string {
    const words = subject.replace(/[^\p{L}\p{N} ]/gu, ' ').split(' ').filter(w => w.length > 1);
    return (words.length > 1 ? words[0][0] + words[1][0] : (words[0] ?? '?').slice(0, 2)).toUpperCase();
  }

  protected preview(body: string): string {
    const line = body.split('\n')[0];
    return line.length > 92 ? line.slice(0, 92) + '…' : line;
  }

  protected shortDay(iso: string): string {
    return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { weekday: 'short', day: 'numeric', month: 'short' });
  }

  protected async load() {
    const list = await this.api.inbox();
    this.messages.set(list);
    if (!this.selected() && list.length) void this.open(list[0]);
  }

  protected async open(m: Message) {
    this.selected.set(m);
    if (m.read) return;
    await this.api.read(m.id);
    this.messages.update(list => list.map(x => (x.id === m.id ? { ...x, read: true } : x)));
    await this.state.refresh();
  }

  protected follow(m: Message) {
    if (m.kind === 'offer') this.router.navigate(['/transfers'], { queryParams: { tab: 'offers', player: m.linkId } });
    else if (m.linkKind === 'player' && m.linkId) this.router.navigate(['/transfers'], { queryParams: { player: m.linkId } });
    else if (m.linkKind === 'job') this.router.navigateByUrl('/jobs');
    else if (m.kind === 'match') this.router.navigateByUrl('/fixtures');
  }

  protected async readAll() {
    await this.api.readAll();
    await this.state.changed();
  }

  protected override primary() {
    void this.readAll();
  }
}
