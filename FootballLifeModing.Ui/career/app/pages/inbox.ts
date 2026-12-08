import { Component, computed, inject, signal } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { MatButtonModule } from '@angular/material/button';
import { Router } from '@angular/router';
import { day, money } from '../core/format';
import { followLabel, followMessage } from '../core/message-link';
import { Message, OfferView, SquadRow } from '../core/models';
import { CareerPage } from '../shared/career-page';
import { MessageCardView, chipOf } from '../shared/message-card';
import { PageHead } from '../shared/page-head';
import { firstValue, openCareerDialog } from '../shared/dialogs';
import { BidAnswer, BidData, BidDialog } from '../shared/inbox-dialogs';
import { NegotiationDialog, TalkData } from '../shared/negotiation-dialog';
import { listKey, padFocus } from '../shared/pad-list';

const KINDS: Record<string, string> = {
  board: 'Board', match: 'Match', transfer: 'Transfer', finance: 'Finance', news: 'News', contract: 'Contract',
  development: 'Growth', offer: 'Bid', medical: 'Medical', award: 'Award', sponsor: 'Sponsor',
};

/** Which chip a message is filed under, and which kinds each one gathers. */
const FOLDERS: { name: string; kinds: string[] | null; colour: string }[] = [
  { name: 'All messages', kinds: null, colour: '#E8ECF4' },
  { name: 'Board', kinds: ['board', 'finance', 'sponsor'], colour: '#8B7CFF' },
  { name: 'Staff', kinds: ['medical', 'development', 'contract'], colour: '#3DD9C1' },
  { name: 'Clubs', kinds: ['offer', 'transfer'], colour: '#5AA9FF' },
  { name: 'Media', kinds: ['news', 'match', 'award'], colour: '#F5B83D' },
];

/** The tint a kind of message carries, as the canvas tints its tags. */
const TINTS: Record<string, [string, string]> = {
  board: ['rgba(139,124,255,.16)', '#B3A8FF'],
  finance: ['rgba(139,124,255,.16)', '#B3A8FF'],
  sponsor: ['rgba(139,124,255,.16)', '#B3A8FF'],
  transfer: ['rgba(90,169,255,.16)', '#8CC4FF'],
  offer: ['rgba(90,169,255,.16)', '#8CC4FF'],
  medical: ['rgba(255,107,122,.16)', '#FF8C97'],
  development: ['rgba(61,217,193,.16)', '#6FE6D3'],
  contract: ['rgba(61,217,193,.16)', '#6FE6D3'],
  award: ['rgba(245,184,61,.16)', '#F5B83D'],
  news: ['rgba(245,184,61,.16)', '#F5B83D'],
  match: ['rgba(255,162,122,.16)', '#FFA27A'],
};

/**
 * Messages from the board, the media, staff and other clubs. Three columns, as the design canvas
 * draws them: what they are filed under, the messages themselves, and the one you are reading.
 */
@Component({
  selector: 'fl-inbox',
  imports: [MatButtonModule, PageHead, MessageCardView],
  template: `
    <div class="screen inbox">
      <fl-page-head eyebrow="Career" heading="Inbox" tone="info"
                    text="Offers from other clubs, messages from the board, staff and the media. This is where you answer them.">
        <input class="search" type="search" placeholder="Search messages…" [value]="query()"
               (input)="query.set($any($event.target).value)" aria-label="Search messages" />
        <button matButton="outlined" (click)="readAll()" [disabled]="unread() === 0">Mark all as read</button>
      </fl-page-head>

      <div class="columns">
        <section class="panel folders">
          @for (f of folders; track f.name; let i = $index) {
            <button class="folder" [class.on]="folder() === i" [attr.aria-pressed]="folder() === i" (click)="selectTab(i)">
              <i [style.background]="f.colour"></i>
              <span>{{ f.name }}</span>
              <b class="n">{{ countIn(i) }}</b>
            </button>
          }
          <div class="before">
            <span class="label">Before you advance</span>
            <p><b>{{ unread() }} unread</b>{{ unread() === 1 ? ' message is' : ' messages are' }} waiting. The career stops for the ones that need an answer.</p>
          </div>
        </section>

        <section class="panel list">
          <div class="panel-head">
            <h2 class="title">{{ folders[folder()].name }}</h2>
            <span class="spacer"></span>
            <span class="count">{{ shown().length }} messages</span>
          </div>
          <div class="scroller" data-pad-list>
            @for (m of shown(); track m.id) {
              <button class="msg" [class.on]="m.id === selected()?.id" [class.unread]="!m.read" data-pad-row [attr.data-msg]="m.id"
                      (keydown)="listKey($event)" (focus)="open(m)" (click)="act(m)">
                <i class="unread-bar"></i>
                <span class="who" [style.background]="tint(m.kind)" [style.color]="ink(m.kind)">{{ initials(m.subject) }}</span>
                <span class="body">
                  <span class="line">
                    <small class="from">{{ kind(m.kind) }}</small>
                    <small class="tag" [style.background]="tint(m.kind)" [style.color]="ink(m.kind)">{{ kind(m.kind) }}</small>
                  </span>
                  <b>{{ m.subject }}</b>
                  @if (chip(m); as c) {
                    <small class="chip">@if (c.lead) {<span>{{ c.lead }}</span>}<b>{{ c.strong }}</b>@if (c.tail) {<span>{{ c.tail }}</span>}</small>
                  } @else {
                    <small class="prev">{{ preview(m.body) }}</small>
                  }
                </span>
                <span class="when">
                  {{ shortDay(m.date) }}
                  @if (m.importance !== 'normal' && !m.read) { <em>Action</em> }
                </span>
              </button>
            }
            @if (shown().length === 0) { <p class="empty-state">No messages here.</p> }
          </div>
        </section>

        <section class="panel scroll letter">
          @if (selected(); as m) {
            <header class="head">
              <span class="who" [style.background]="tint(m.kind)" [style.color]="ink(m.kind)">{{ initials(m.subject) }}</span>
              <div>
                <span class="from">{{ kind(m.kind) }} · {{ info()?.club }}</span>
                <h2>{{ m.subject }}</h2>
              </div>
              <span class="when">{{ day(m.date) }}</span>
            </header>
            <hr />
            <fl-message-card [message]="m" [messages]="messages()" (answered)="load()" />
            @if (actLabel(m); as go) {
              <div class="answer">
                <span class="label">What you can do</span>
                <div class="actions">
                  <button matButton="filled" (click)="act(m)"><kbd>A</kbd>{{ go }}</button>
                </div>
              </div>
            }
          } @else {
            <p class="empty-state">Choose a message.</p>
          }
        </section>
      </div>
    </div>
  `,
  styles: `
    .inbox { grid-template-rows: auto 1fr; }
    .inbox .search { margin-right: 4px; }
    .columns { display: grid; grid-template-columns: 260px minmax(0, 1fr) minmax(420px, 1.1fr); gap: 16px; min-height: 0; }
    .columns > .panel { min-height: 0; display: flex; flex-direction: column; }

    .folders { padding: 14px 12px; gap: 4px; }
    .folder { display: flex; align-items: center; gap: 12px; width: 100%; padding: 10px 12px; border: 0; border-radius: 10px;
      background: none; color: var(--muted); font: 500 14px var(--body-font); text-align: left; cursor: pointer; }
    .folder i { width: 10px; height: 10px; border-radius: 3px; flex: none; }
    .folder span { flex: 1; }
    .folder b { font-size: 13px; padding: 1px 8px; border-radius: 7px; background: rgba(255, 255, 255, .06); color: var(--faint); }
    .folder:hover { background: rgba(255, 255, 255, .04); color: var(--text); }
    .folder.on { background: rgba(255, 255, 255, .07); color: var(--text); }
    .before { margin-top: auto; padding: 12px 14px; border-radius: var(--radius); background: rgba(255, 255, 255, .03);
      border: 1px solid var(--line); }
    .before p { margin: 8px 0 0; font-size: 13px; line-height: 1.45; color: var(--muted); }
    .before b { color: var(--pink); }

    .list { padding: 14px 12px 12px; }
    .list .count { font-size: 12px; color: var(--faint); }
    .scroller { overflow: auto; min-height: 0; display: flex; flex-direction: column; gap: 4px; }

    .msg { display: grid; grid-template-columns: 4px 40px minmax(0, 1fr) auto; gap: 12px; align-items: start; width: 100%;
      padding: 12px 14px; border: 1px solid transparent; border-radius: 12px; background: none; color: var(--text);
      text-align: left; font: inherit; cursor: pointer; }
    .msg:hover { background: rgba(255, 255, 255, .04); }
    .msg:focus { outline: none; border-color: var(--accent) !important; background: rgba(245, 184, 61, .1); }
    .actions kbd { font: 800 10px var(--body-font); width: 20px; height: 20px; border-radius: 50%; display: inline-grid; place-items: center;
      background: #3DDC84; color: #06230f; margin-right: 8px; }
    .msg.on { background: rgba(245, 184, 61, .07); border-color: var(--accent-line); }
    .msg .unread-bar { align-self: stretch; border-radius: 2px; background: transparent; }
    .msg.unread .unread-bar { background: var(--accent); }
    .msg .who { display: grid; place-items: center; width: 40px; height: 40px; border-radius: 12px;
      font: 700 14px var(--heading); }
    .msg .line { display: flex; gap: 8px; align-items: center; }
    .msg .from { font-size: 12px; color: #9aa4b6; }
    .msg .tag { font-size: 9px; font-weight: 700; letter-spacing: .1em; padding: 2px 6px; border-radius: 5px;
      text-transform: uppercase; }
    .msg b { display: block; font-weight: 500; font-size: 14px; margin-top: 4px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .msg.unread b { font-weight: 700; }
    .msg .prev { display: block; font-size: 12px; color: var(--faint); margin-top: 3px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .msg .chip { display: inline-flex; align-items: center; gap: 6px; max-width: 100%; margin-top: 6px; padding: 3px 8px; border-radius: 7px;
      background: rgba(255, 255, 255, .05); font-size: 12px; color: var(--muted); white-space: nowrap; overflow: hidden; }
    .msg .chip b { display: inline; margin: 0; font: 700 14px var(--heading); color: var(--text); overflow: hidden; text-overflow: ellipsis; }
    .msg .when { text-align: right; font-size: 11px; color: var(--faint); white-space: nowrap; }
    .msg .when em { display: block; margin-top: 8px; font-style: normal; font-size: 10px; font-weight: 700; color: var(--pink); }

    .letter { padding: 26px 30px; }
    .letter .head { display: flex; align-items: center; gap: 14px; }
    .letter .who { display: grid; place-items: center; width: 54px; height: 54px; border-radius: 15px; flex: none;
      font: 700 18px var(--heading); }
    .letter .head > div { flex: 1; min-width: 0; }
    .letter .from { font-size: 13px; color: #9aa4b6; }
    .letter h2 { margin-top: 6px; font-size: 30px; }
    .letter .head .when { font-size: 12px; color: var(--faint); }
    .letter hr { border: 0; border-top: 1px solid var(--line); margin: 20px 0; }

    .letter .answer { margin-top: auto; padding-top: 18px; }
    .letter .answer .actions { justify-content: flex-end; }
  `,
})
export class InboxPage extends CareerPage {
  private readonly router = inject(Router);
  private readonly dialog = inject(MatDialog);
  protected override readonly hints = 'A Answer · Y Mark all read · X Continue · View Search · LT / RT Folder';
  protected override readonly tabs = FOLDERS.map(f => f.name);
  protected override readonly hasSecondary = true;
  protected override readonly hasThird = true;
  protected readonly listKey = listKey;
  /** The bids on the table and your squad, so a bid can be answered right here. */
  private readonly offers = signal<OfferView[]>([]);
  private readonly squad = signal<SquadRow[]>([]);
  protected readonly messages = signal<Message[]>([]);
  protected readonly selected = signal<Message | null>(null);
  protected readonly folder = this.tab;
  protected readonly query = signal('');
  protected readonly folders = FOLDERS;
  protected readonly unread = computed(() => this.messages().filter(m => !m.read).length);
  protected readonly day = day;
  protected readonly kind = (k: string) => KINDS[k] ?? k;
  protected readonly info = this.state.info;
  protected readonly tint = (k: string) => (TINTS[k] ?? ['rgba(255,255,255,.06)', '#9AA4B6'])[0];
  protected readonly ink = (k: string) => (TINTS[k] ?? ['rgba(255,255,255,.06)', '#9AA4B6'])[1];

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

  protected countIn(i: number): number {
    const kinds = FOLDERS[i].kinds;
    return kinds ? this.messages().filter(m => kinds.includes(m.kind)).length : this.messages().length;
  }

  protected initials(subject: string): string {
    const words = subject.replace(/[^\p{L}\p{N} ]/gu, ' ').split(' ').filter(w => w.length > 1);
    return (words.length > 1 ? words[0][0] + words[1][0] : (words[0] ?? '?').slice(0, 2)).toUpperCase();
  }

  protected readonly chip = chipOf;

  protected preview(body: string): string {
    const line = body.split('\n')[0];
    return line.length > 92 ? line.slice(0, 92) + '…' : line;
  }

  protected shortDay(iso: string): string {
    return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { weekday: 'short', day: 'numeric', month: 'short' });
  }

  protected async load() {
    const [list, offers, squad] = await Promise.all([
      this.api.inbox(), this.api.offers().catch(() => []), this.api.squad().catch(() => []),
    ]);
    this.messages.set(list);
    this.offers.set(offers);
    this.squad.set(squad);
    if (!this.selected() && list.length) void this.open(list[0]);
    const at = this.selected()?.id ?? list[0]?.id;
    if (at !== undefined) padFocus(`.scroller [data-msg="${at}"]`);
  }

  protected async open(m: Message) {
    this.selected.set(m);
    if (m.read) return;
    await this.api.read(m.id);
    this.messages.update(list => list.map(x => (x.id === m.id ? { ...x, read: true } : x)));
    await this.state.refresh();
  }

  protected label(m: Message) {
    return followLabel(m);
  }

  /** The bid a message is about, while it is still open. */
  private bidOf(m: Message): OfferView | null {
    if (m.kind !== 'offer' || !m.linkId) return null;
    return this.offers().find(o => o.playerId === m.linkId) ?? null;
  }

  /** What A does here: a live bid is answered in a popup, anything else goes where it is dealt with. */
  protected actLabel(m: Message) {
    return this.bidOf(m) ? 'Answer the bid' : this.label(m);
  }

  protected act(m: Message) {
    const bid = this.bidOf(m);
    if (bid) void this.answer(m, bid);
    else if (this.label(m)) this.follow(m);
    else void this.open(m);
  }

  private async answer(m: Message, o: OfferView) {
    const him = this.squad().find(p => p.id === o.playerId) ?? null;
    const ref = openCareerDialog<BidDialog, BidData, BidAnswer>(this.dialog, BidDialog,
      { offer: o, him, gap: this.gap(him) }, { width: 'min(900px, 92vw)', autoFocus: false });
    const r = await firstValue(ref.afterClosed());
    await this.notify.guard(async () => {
      if (r === 'accept') {
        this.notify.info((await this.api.acceptOffer(o.id)).message);
        await this.state.changed();
      } else if (r === 'reject') {
        await this.api.rejectOffer(o.id);
        this.notify.info(`Bid from ${o.buyer} turned down at ${money(o.fee)}`);
        await this.state.changed();
      } else if (r === 'more') {
        const card = await this.api.player(o.playerId);
        const talk = openCareerDialog<NegotiationDialog, TalkData, boolean>(this.dialog, NegotiationDialog, {
          kind: 'sell', card, yourClub: this.state.info()?.club ?? null, offer: o,
        });
        if (await firstValue(talk.afterClosed())) await this.state.changed();
      }
    });
    padFocus([`.scroller [data-msg="${m.id}"]`, '.scroller [data-pad-row]'], { take: true });
  }

  /** What selling him would leave behind: the Bids screen's line. */
  private gap(h: SquadRow | null): string | null {
    if (!h) return null;
    const same = this.squad().filter(p => p.id !== h.id && p.position === h.position).sort((a, b) => b.level - a.level);
    if (!h.slot) return 'He is not in your XI.';
    return same.length ? `He starts for you. Selling him leaves ${h.position} to ${same[0].name} (${same[0].level}).`
      : `He starts for you, and nobody else plays ${h.position}.`;
  }

  /** LT / RT: the folders; the focus goes to the first message in the new one. */
  protected override selectTab(i: number) {
    super.selectTab(i);
    padFocus('.scroller [data-pad-row]', { take: true });
  }

  protected follow(m: Message) {
    followMessage(this.router, m);
  }

  protected async readAll() {
    await this.api.readAll();
    await this.state.changed();
  }

  /** X: on with the career, as Start does. */
  protected override primary() {
    void this.state.continue();
  }

  /** Y: everything read. */
  protected override secondary() {
    void this.readAll();
  }

  /** View: the search box, for the on-screen keyboard. */
  protected override third() {
    document.querySelector<HTMLInputElement>('.inbox input.search')?.focus();
  }
}
