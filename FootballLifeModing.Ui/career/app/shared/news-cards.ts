import { Component, computed, inject, input } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { Router } from '@angular/router';
import { Crest } from '@ui/shared/crest';
import { money, shortDay } from '../core/format';
import { Message, MessageCard } from '../core/models';
import { CARD_STYLES } from './card-styles';
import { openCareerDialog } from './dialogs';
import { DiaryData, DiaryDialog } from './diary-dialog';
import { PaperData, PaperDialog } from './paper-dialog';
import { WorldAwardsData, WorldAwardsDialog } from './world-awards-dialog';

type Of<K extends MessageCard['card']> = Extract<MessageCard, { card: K }>;

/** The cards of the news and its stories (docs/news-and-stories.md); message-card.ts and more-cards.ts draw the rest. */
export const NEWS_CARDS: string[] = ['edition', 'breaking', 'saga', 'diary', 'ballon', 'signing'];

const cut = (s: string, n = 40) => (s.length > n ? s.slice(0, n - 2) + '…' : s);

/** The one figure a message row shows for these cards. */
export function newsChipOf(d: MessageCard): { lead: string; strong: string; tail?: string; down?: boolean } | null {
  switch (d.card) {
    case 'edition': return { lead: d.kind === 'midweek' ? 'Midweek' : 'The paper', strong: cut(d.lead) };
    case 'breaking': return { lead: 'Breaking', strong: cut(d.headline), down: true };
    case 'saga': return { lead: 'Saga', strong: d.stateText, down: d.state === 'hot' };
    case 'diary': return { lead: 'Diary', strong: d.line ?? d.label };
    case 'ballon': return { lead: d.stage === 'named' ? 'Named' : 'Shortlist', strong: d.yours ? `${d.yours} of yours` : 'Ballon d\'Or' };
    case 'signing': return { lead: 'The supporters', strong: d.mood, down: d.mood === 'Doubtful' };
    default: return null;
  }
}

const POPUP = { width: 'min(1340px, 95vw)', maxWidth: '95vw', maxHeight: '92vh', panelClass: ['career-dialog', 'stop-card'] };

/**
 * The paper's cards in the inbox and the alerts: an edition (opens the paper), breaking news, a
 * saga kept up to date in place, a month of the diary, the Ballon d'Or, and what the supporters
 * made of a signing. Drawn inside fl-message-card, which owns the text under it.
 */
@Component({
  selector: 'fl-news-cards',
  imports: [Crest, MatButtonModule],
  template: `
    @if (edition(); as x) {
      <div class="panel-in gold-line">
        <small class="caps gold-l">The paper · {{ x.kind === 'midweek' ? 'midweek edition' : 'Monday edition' }}</small>
        <b class="h head">{{ x.lead }}</b>
        <small>{{ x.covers }}</small>
      </div>
      <div class="mc-row"><span class="grow"></span><button matButton="filled" type="button" (click)="paper(x.editionId)">Read the paper</button></div>
    }

    @if (breaking(); as x) {
      <div class="panel-in down-line">
        <span class="brk"><i></i>Breaking</span>
        <div class="mc-row">
          @if (x.club; as c) { <fl-crest kind="clubs" [id]="c.id" [name]="c.name" style="--crest-size: 56px" /> }
          <div class="grow"><b class="h head">{{ x.headline }}</b><p class="serif">{{ x.text }}</p></div>
        </div>
        @if (x.facts.length) {
          <div class="mc-tiles three">@for (f of x.facts; track f.label) { <div class="mc-tile"><small>{{ f.label }}</small><b class="h sm">{{ f.value }}</b></div> }</div>
        }
      </div>
      <div class="mc-row"><small>A story this big stops the day; it leads the next edition too.</small><span class="grow"></span>
        <button matButton="outlined" type="button" (click)="paper(null)">Read it in the paper</button></div>
    }

    @if (saga(); as x) {
      <div class="panel-in" [class.down-line]="x.state === 'hot'">
        <div class="mc-row between">
          <div><small class="caps">The {{ x.player?.name }} saga</small>
            <b class="h sm">{{ x.player?.name }}@if (x.player) { <small class="inl">{{ x.player.pos }} · {{ x.player.age }} · level {{ x.player.level }}</small> }</b></div>
          <span class="pill" [class.bad]="x.state === 'hot'" [class.info]="x.state === 'open'">{{ x.stateText }}</span>
        </div>
        <div class="steps">
          @for (s of x.steps; track $index) {
            <div class="step"><i></i><small>{{ short(s.date) }}</small><span>{{ s.text }}</span><em>{{ s.source }}</em></div>
          }
          @if (x.ending) { <div class="step end"><i></i><small>Over</small><span>{{ x.ending }}</span></div> }
        </div>
      </div>
      @if (x.read) { <div class="mc-note"><span>{{ x.read }}</span></div> }
      <div class="mc-row"><span class="grow"></span>
        <button matButton="outlined" type="button" (click)="player(x.playerId)">His profile</button>
        @if (x.bidId) { <button matButton="filled" type="button" (click)="bids()">Answer the bid</button> }
      </div>
    }

    @if (diary(); as x) {
      <div class="panel-in">
        <small class="caps">Your diary · {{ x.label }}</small>
        <b class="h sm">{{ x.line ?? 'A quiet month' }}</b>
      </div>
      <div class="mc-row"><span class="grow"></span><button matButton="filled" type="button" (click)="openDiary(x.month)">Open the diary</button></div>
    }

    @if (ballon(); as x) {
      <div class="panel-in gold-line">
        <small class="caps gold-l">Ballon d'Or · {{ x.stage === 'named' ? 'the winners are named' : 'the shortlist' }}</small>
        <b class="h sm">{{ x.yours ? x.yours + ' of your players on it' : 'None of yours on it this year' }}</b>
        <small>Keeper of the year and Manager of the year are named the same night.</small>
      </div>
      <div class="mc-row"><span class="grow"></span><button matButton="filled" type="button" (click)="awards(x.season)">See the awards</button></div>
    }

    @if (signing(); as x) {
      <div class="mc-tiles two">
        <div class="mc-tile">
          <small>Signed</small><b class="h sm">{{ x.player?.name }}</b>
          <small>{{ x.player?.pos }} · {{ x.player?.age }} · level {{ x.player?.level }}@if (x.from) { · from {{ x.from.name }} }</small>
        </div>
        <div class="mc-tile blue"><small>Fee</small><b class="h">{{ x.fee ? money(x.fee) : 'Free' }}</b></div>
      </div>
      <div class="panel-in" [class.up-line]="x.mood === 'Pleased'" [class.down-line]="x.mood === 'Doubtful'">
        <small class="caps">The supporters · {{ x.mood }}</small>
        <p class="serif">{{ x.read }}</p>
      </div>
    }
  `,
  styles: [CARD_STYLES, `
    .gold-line { border-color: var(--accent-line); } .gold-l { color: var(--accent); }
    .head { font-size: 24px; line-height: 1.15; }
    .serif { margin: 4px 0 0; font-family: var(--serif); font-size: 14px; line-height: 1.6; color: #c9d0dc; }
    .brk { display: inline-flex; align-self: flex-start; align-items: center; gap: 8px; font: 800 11px var(--body-font); letter-spacing: .14em;
      text-transform: uppercase; padding: 5px 12px; border-radius: 999px; background: var(--loss); color: #fff; }
    .brk i { width: 7px; height: 7px; border-radius: 50%; background: #fff; }
    .inl { display: inline; margin-left: 8px; }
    .steps { display: flex; flex-direction: column; gap: 2px; }
    .step { display: grid; grid-template-columns: 10px 70px minmax(0, 1fr) auto; gap: 10px; align-items: baseline; padding: 6px 0;
      border-top: 1px solid var(--row-line); font-size: 13px; }
    .step:first-child { border-top: 0; }
    .step i { width: 8px; height: 8px; border-radius: 50%; background: var(--accent); }
    .step.end i { background: var(--faint); }
    .step em { font: 700 10px var(--body-font); font-style: normal; letter-spacing: .08em; text-transform: uppercase; color: var(--muted); }
    .mc-note { padding: 10px 14px; border-radius: 10px; background: var(--fill); font-size: 13px; color: var(--text-2); }
  `],
})
export class NewsCards {
  private readonly dialog = inject(MatDialog);
  private readonly router = inject(Router);
  readonly message = input.required<Message>();
  protected readonly money = money;

  private readonly data = computed(() => this.message().data ?? null);
  private pick<K extends MessageCard['card']>(k: K) { return computed(() => (this.data()?.card === k ? this.data() as Of<K> : null)); }
  protected readonly edition = this.pick('edition');
  protected readonly breaking = this.pick('breaking');
  protected readonly saga = this.pick('saga');
  protected readonly diary = this.pick('diary');
  protected readonly ballon = this.pick('ballon');
  protected readonly signing = this.pick('signing');

  protected paper(editionId: number | null) {
    openCareerDialog<PaperDialog, PaperData, void>(this.dialog, PaperDialog, { editionId }, POPUP);
  }
  protected openDiary(month: string) {
    openCareerDialog<DiaryDialog, DiaryData, void>(this.dialog, DiaryDialog, { month }, { ...POPUP, width: 'min(1180px, 94vw)' });
  }
  protected awards(season: number) {
    openCareerDialog<WorldAwardsDialog, WorldAwardsData, void>(this.dialog, WorldAwardsDialog, { season }, POPUP);
  }
  protected player(id: number) { void this.router.navigate(['/transfers/player', id]); }
  protected bids() { void this.router.navigate(['/transfers/bids']); }
  protected short(iso: string) { return iso ? shortDay(iso) : ''; }
}
