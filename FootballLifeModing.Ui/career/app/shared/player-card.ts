import { Component, effect, inject, input, output, signal, untracked } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { Router } from '@angular/router';
import { Notify } from '@ui/core/notify';
import { ratingClass } from '@ui/shared/data-list';
import { CareerApi } from '../core/career-api';
import { CareerState } from '../core/career-state';
import { day, money, status, reason } from '../core/format';
import { PlayerCard } from '../core/models';
import { confirm, firstValue, openCareerDialog } from './dialogs';
import { OfferData, OfferDialog } from './offer-dialog';
import { loanOut, renewContract } from './price-talks';

/** Which deal the card's buttons open. */
type TalkKind = 'sign' | 'loan-in' | 'renew' | 'loan-out';
import { TeamLink } from './team-link';

/**
 * One player: who he is, his abilities, positions and skills, his worth, and what you can do:
 * shortlist him and make an offer, or let him go if he's yours.
 */
@Component({
  selector: 'fl-player-card',
  imports: [MatButtonModule, TeamLink],
  template: `
    @if (card(); as p) {
      <div class="head">
        <!-- your guess, never the truth: the record carries his real level because the engine
             reads it, and a badge that drew it would hand you the one thing scouting hides -->
        <!-- and a man no scout has watched has no number at all: '?' (Scouting.Unseen) -->
        <span class="rating big" [class]="p.levelRead === '?' ? 'rating big unseen' : rating(p.reckon || p.level)">{{ p.levelRead === '?' ? '?' : p.reckon || p.level }}</span>
        <div>
          <h2 class="title">{{ p.name }}</h2>
          <div class="muted">{{ p.position }} · {{ p.age }} years · {{ p.nation ?? 'No nationality' }} · {{ p.height }} cm · {{ p.foot }} foot</div>
          <div class="muted">@if (p.retired) { Retired } @else if (p.club) { <span [flTeam]="p.clubId">{{ p.club }}</span> } @else { Free agent }</div>
        </div>
      </div>
      @if (p.unavailable) { <p class="note out">{{ reason(p.unavailable) }}</p> }
      @if (p.agreed; as a) {
        <p class="note agreed">Agreed {{ day(a.agreedOn) }}: joins {{ a.toClub }} on {{ day(a.movesOn) }}{{ a.kind === 'loan' ? ', on loan' : a.kind === 'free' ? ', for free' : a.fee ? ' for ' + money(a.fee) : '' }}. {{ a.kind === 'free' && p.yours ? 'He won’t sign a new contract, but you can still sell him before then.' : 'Nothing more can be agreed for him.' }}</p>
      }
      <!-- what you know of him, which is the first thing to say about a man you have never
           watched: everything under it is read through this (docs/scouting.md) -->
      @if (p.levelRead === '?') {
        <p class="note guess">
          No scout of yours has watched him, so his level is unknown: his value is all you have to
          go on. Send a scout from <b>Scouting</b> to get a reading.
        </p>
      } @else if (p.known < 92) {
        <p class="note guess">
          <b>{{ p.levelRead }}</b> is a guess — he is {{ p.word }}. Send a scout from
          <b>Scouting</b> and it narrows.
        </p>
      }
      <div class="tiles">
        <div class="tile"><span>Level</span><b>{{ p.levelRead || p.reckon || p.level }}</b></div>
        <div class="tile"><span>Value</span><b>{{ money(p.valueRead || p.value) }}</b></div>
        <!-- what he earns where he is now; what he would ask from you is the line under the buttons -->
        @if (p.yours) {
          <div class="tile"><span>Wage / week</span><b>{{ money(p.wage) }}</b></div>
        } @else if (p.clubId) {
          <div class="tile"><span>Earns at his club</span><b>{{ money(p.wage) }}<small> /wk</small></b></div>
        } @else {
          <div class="tile"><span>Earns</span><b>Nothing</b></div>
        }
        <div class="tile"><span>Apps · rating</span><b>{{ p.apps }} · {{ p.rating?.toFixed(2) ?? '–' }}</b></div>
        <div class="tile"><span>Goals / assists</span><b>{{ p.goals }} / {{ p.assists }}</b></div>
        <div class="tile"><span>Fitness · form</span><b>{{ p.fitness }}% · {{ p.form.toFixed(1) }}</b></div>
        @if (p.potential) {
          <div class="tile good"><span>Potential</span><b>{{ p.potential }}</b>
            @if (p.levelChange) { <small>{{ p.levelChange > 0 ? '+' : '' }}{{ p.levelChange }} this season</small> }</div>
        }
      </div>

      @if (p.contract; as k) {
        <dl class="kv contract">
          <dt>Contract</dt><dd>until {{ k.ends }} · {{ status(k.status) }}</dd>
          @if (k.releaseClause) { <dt>Release clause</dt><dd>{{ money(k.releaseClause) }}</dd> }
        </dl>
      }

      @if (p.retired) {
        <p class="note">He has retired.</p>
      } @else {
        <!-- the deals are talked over in their own popups (offer-dialog, price-talks), which keep
             the numbers, the answers and the buttons that act on them in one place; the card is what
             he is, not a form -->
        <div class="actions">
          @if (!p.yours) {
            <button matButton="filled" [disabled]="!!p.unavailable || !!p.agreed" (click)="talk('sign')">{{ p.agreed ? 'Deal agreed' : 'Make an offer' }}</button>
            <button matButton="tonal" (click)="shortlist(!p.shortlisted)">{{ p.shortlisted ? 'Unshortlist' : 'Shortlist' }}</button>
            @if (p.known < 92) { <button matButton (click)="scout(p.id)">Scout him</button> }
            @if (p.clubId && !p.agreed) { <button matButton (click)="talk('loan-in')">Loan him</button> }
          } @else {
            @if (p.terms && !p.agreed) { <button matButton="filled" (click)="talk('renew')">Extend contract</button> }
            @if (listedAt(); as asking) {
              <button matButton="tonal" (click)="sell()">For sale at {{ money(asking) }} · change</button>
              <button matButton (click)="unlist()">Take off the list</button>
            } @else {
              <button matButton="tonal" (click)="sell()">Put up for sale</button>
            }
            @if (!p.agreed) {
              <button matButton="tonal" (click)="talk('loan-out')">Loan out</button>
              <button matButton class="danger-button" (click)="release()">Release</button>
            }
          }
        </div>
        <p class="muted small">{{ hint(p) }}</p>
      }

      <h3 class="section">Abilities</h3>
      <div class="abilities">
        @for (a of p.abilities; track a.label) {
          <div class="ability"><span>{{ a.label }}</span><span class="rating" [class]="a.value ? rating(a.value) : 'rating unseen'">{{ a.value || '?' }}</span></div>
        }
      </div>
      <h3 class="section">Positions</h3>
      <div class="positions">
        @for (x of p.positions; track x.label) {
          <span class="chip" [class.good]="x.value === 2 || x.label === p.position" [class.warn]="x.value === 1 && x.label !== p.position">{{ x.label }}</span>
        }
      </div>
      @if (p.skills.length) {
        <h3 class="section">Skills</h3>
        <div class="positions">@for (s of p.skills; track s) { <span class="chip">{{ s }}</span> }</div>
      }
    } @else {
      <p class="empty-state">Choose a player.</p>
    }
  `,
  styles: `
    :host { display: block; }
    .head { display: flex; gap: 14px; align-items: center; margin-bottom: 14px; }
    .rating.big { min-width: 54px; height: 54px; font-size: 28px; border-radius: 12px; }
    .actions { display: flex; flex-wrap: wrap; gap: 8px; margin-top: 16px; }
    .contract { margin-top: 12px; }
    .out { color: var(--danger); margin: 0 0 12px; }
    .agreed { margin: 0 0 12px; padding: 9px 12px; border-radius: 12px; background: var(--info-soft); color: #8cc4ff; font-weight: 600; font-size: 13px; }
    .small { font-size: 12px; }
    .section { font: 700 14px var(--heading); text-transform: uppercase; letter-spacing: .05em; color: var(--muted); margin: 18px 0 8px; }
    .abilities { display: grid; grid-template-columns: 1fr 1fr; gap: 4px 18px; }
    .ability { display: flex; justify-content: space-between; align-items: center; font-size: 13px; padding: 2px 0; }
    .positions { display: flex; flex-wrap: wrap; gap: 6px; }
  `,
})
export class PlayerCardView {
  protected readonly reason = reason;
  protected readonly day = day;
  private readonly router = inject(Router);

  /** Takes you to the scouting screen with him already picked, which is where you send somebody. */
  protected scout(playerId: number) {
    void this.router.navigate(['/scouting'], { queryParams: { player: playerId } });
  }

  private readonly api = inject(CareerApi);
  private readonly notify = inject(Notify);
  private readonly dialog = inject(MatDialog);
  private readonly state = inject(CareerState);

  readonly playerId = input<number | null>(null);
  /** Bumped by the page to load the card again. */
  readonly version = input(0);
  /** He joined, left, or was shortlisted. */
  readonly changed = output<void>();

  protected readonly card = signal<PlayerCard | null>(null);
  /** What you are asking for him, when he is one of yours up for sale (docs/selling.md). */
  protected readonly listedAt = signal<number | null>(null);
  protected readonly money = money;
  protected readonly rating = (v: number) => 'rating ' + ratingClass(v);
  protected readonly status = status;

  constructor() {
    effect(() => {
      const id = this.playerId();
      this.version();
      untracked(() => void this.load(id));
    });
  }

  private async load(id: number | null) {
    if (id === null) {
      this.card.set(null);
      return;
    }
    await this.notify.guard(async () => {
      const card = await this.api.player(id);
      this.card.set(card);
      this.listedAt.set(card.yours
        ? (await this.api.selling().catch(() => null))?.listed.find(l => l.playerId === id)?.asking ?? null
        : null);
    });
  }

  /**
   * Puts him up for sale, or changes the price: blank takes what a club would ask for him,
   * the price that sells. The clubs that want a player of his kind then come to you.
   */
  protected async sell() {
    const p = this.card();
    if (!p) return;
    const now = this.listedAt();
    const asked = prompt(now !== null
      ? `What do you want for ${p.name}? He is up for sale at ${money(now)}.`
      : `What do you want for ${p.name}? Leave it blank for the price a club would ask.`,
      now !== null ? String(now) : '');
    if (asked === null) return;
    const value = asked.trim() === '' ? undefined : Number(asked.replace(/[^0-9]/g, ''));
    await this.notify.guard(async () => {
      const r = await this.api.listForTransfer(p.id, value);
      this.notify.info(r.message);
      await this.load(p.id);
      this.changed.emit();
    });
  }

  protected async unlist() {
    const p = this.card();
    if (!p) return;
    await this.notify.guard(async () => {
      const r = await this.api.unlist(p.id);
      this.notify.info(r.message);
      await this.load(p.id);
      this.changed.emit();
    });
  }

  /** The sentence under the buttons: what the talks would open on, in his terms. */
  protected hint(p: PlayerCard) {
    if (!p.yours) {
      const fee = p.clubId ? `His club would want about ${money(p.asking)}.` : 'A free agent: he joins for no fee.';
      return p.terms
        ? `${fee} He'd join as a ${status(p.terms.status)} player for ${money(p.terms.wage)} a week.`
        : fee;
    }
    if (!p.terms) return 'He is yours.';
    const k = p.contract ? `, which runs to ${p.contract.ends}` : '';
    return `He asks ${money(p.terms.wage)} a week, and will add up to ${p.terms.maxYears} `
      + `season${p.terms.maxYears === 1 ? '' : 's'} to the deal he has${k}.`;
  }

  /** Opens the talks over this player, and loads him again if anything was agreed. */
  protected async talk(kind: TalkKind) {
    const p = this.card();
    if (!p) return;
    const club = this.state.info()?.club ?? null;
    let done: boolean;
    if (kind === 'renew') done = await renewContract(this.dialog, p, club);
    else if (kind === 'loan-out') done = await loanOut(this.dialog, p, club);
    else {
      const budget = kind === 'sign' ? await this.api.home().then(h => h.finances?.transferBudget ?? null).catch(() => null) : null;
      done = !!(await firstValue(openCareerDialog<OfferDialog, OfferData, boolean>(this.dialog, OfferDialog,
        { card: p, kind: kind === 'sign' ? 'sign' : 'loan', budget }, { width: 'min(980px, 94vw)', maxHeight: '92vh', autoFocus: false }).afterClosed()));
    }
    if (done) {
      await this.load(p.id);
      await this.state.refresh();
      this.changed.emit();
    }
  }

  protected async shortlist(on: boolean) {
    const p = this.card();
    if (!p) return;
    await this.notify.guard(async () => {
      await this.api.setShortlisted(p.id, on);
      await this.load(p.id);
      this.changed.emit();
    });
  }

  protected async release() {
    const p = this.card();
    if (!p) return;
    const yes = await confirm(this.dialog, {
      title: `Release ${p.name}?`,
      text: `He leaves the club today and becomes a free agent. His wages of ${money(p.wage)} a week come off the bill, `
        + 'and you get no fee for him.',
      confirm: 'Release him', cancel: 'Keep him', danger: true,
    });
    if (!yes) return;
    await this.notify.guard(async () => {
      await this.api.release(p.id);
      this.notify.info(`${p.name} has left the club`);
      await this.load(p.id);
      this.changed.emit();
    });
  }
}
