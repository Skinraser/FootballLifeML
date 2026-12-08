import { Component, ElementRef, inject } from '@angular/core';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { Crest } from '@ui/shared/crest';
import { day, money } from '../core/format';
import { LoanRequest, SquadRow } from '../core/models';
import { PadDialog } from './pad-dialog';
import { padFocus } from './pad-list';
import { POPUP_STYLES } from './squad-dialogs';

// The loans' small decisions as popups over the Loans screen (docs/mockups, Transfers on a pad).

const CHOICE_STYLES = `
  .three { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 12px; }
  .ch { height: 74px; border-radius: 14px; border: 1px solid var(--line-strong); background: var(--fill); color: var(--text); cursor: pointer;
    display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 2px; font: 800 19px var(--heading); }
  .ch small { font: 500 12px var(--body-font); color: var(--faint); }
  .ch.ok { background: var(--good-soft); border-color: rgba(61, 217, 193, .5); color: var(--good); }
  .ch.no { color: var(--danger); }
  .ch:focus, .ch:hover { outline: 3px solid var(--accent); outline-offset: 2px; }
  .head { display: flex; align-items: center; gap: 14px; }
  .head fl-crest { --crest-size: 48px; }
  .head .sub { margin-left: auto; }
  .buttons { align-items: center; }
  .buttons .muted { margin-right: auto; color: var(--faint); font-size: 13px; }
`;

/** Moves between a row of choices with ◀ ▶. */
function side(host: HTMLElement, e: KeyboardEvent) {
  if (e.key !== 'ArrowLeft' && e.key !== 'ArrowRight') return;
  const all = Array.from(host.querySelectorAll<HTMLElement>('[data-ch]'));
  const i = all.indexOf(e.target as HTMLElement);
  const next = all[Math.max(0, Math.min(all.length - 1, i + (e.key === 'ArrowRight' ? 1 : -1)))];
  e.preventDefault();
  next?.focus();
}

export type LoanAnswer = 'yes' | 'more' | 'no' | undefined;

/** A club asking for one of yours on loan: what they would pay, and let him go, ask for more or turn it down. */
@Component({
  selector: 'fl-loan-request-dialog',
  imports: [MatDialogModule, Crest],
  template: `
    <div class="pop">
      <div class="head">
        <fl-crest kind="clubs" [id]="r.clubId" [name]="r.club" />
        <div><span class="k">{{ r.club }}{{ r.where ? ' (' + r.where + ')' : '' }} want, on loan</span><h2>{{ r.player }}</h2></div>
        <span class="sub">{{ r.position }} · {{ r.age }} · level {{ r.level }}</span>
      </div>
      <div class="facts">
        <div><small>They pay</small><b class="good">{{ r.wageShare }}% · {{ money(theirs) }}</b></div>
        <div><small>You keep paying</small><b>{{ money(r.wage - theirs) }}<span class="per">/wk</span></b></div>
        <div><small>Answer by</small><b class="gold">{{ day(r.expires) }}</b></div>
      </div>
      <p class="sub">To the end of the season. {{ r.offered ? 'You had said he could go.' : 'You had not offered him.' }}</p>
      <div class="three">
        <button class="ch ok" type="button" data-ch="yes" (keydown)="side($event)" (click)="ref.close('yes')">Let him go<small>he leaves today</small></button>
        <button class="ch" type="button" data-ch="more" (keydown)="side($event)" (click)="ref.close('more')">Ask for more…<small>a bigger share of his wages</small></button>
        <button class="ch no" type="button" data-ch="no" (keydown)="side($event)" (click)="ref.close('no')">Turn it down<small>he stays</small></button>
      </div>
      <div class="buttons"><span class="muted">◀ ▶ choose · A answer</span><button class="btn" type="button" (click)="ref.close()"><kbd>B</kbd>Decide later</button></div>
    </div>
  `,
  styles: POPUP_STYLES + CHOICE_STYLES + `.per { font: 500 12px var(--body-font); color: var(--faint); margin-left: 2px; }`,
})
export class LoanRequestDialog extends PadDialog {
  protected readonly r = inject<LoanRequest>(MAT_DIALOG_DATA);
  protected readonly ref = inject(MatDialogRef<LoanRequestDialog, LoanAnswer>);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly money = money;
  protected readonly day = day;
  protected readonly theirs = Math.round(this.r.wage * this.r.wageShare / 100);

  constructor() {
    super();
    padFocus('[data-ch="yes"]', { root: this.host.nativeElement, take: true });
  }

  protected side(e: KeyboardEvent) { side(this.host.nativeElement, e); }
  protected padHints() { return '◀ ▶ Choose · A Answer · B Decide later'; }
  protected main() {}
}

export type LetGoAnswer = 'can-go' | 'agree' | 'keep' | undefined;

export interface LetGoData { player: SquadRow; offered: boolean }

/** One of yours to go out on loan: tell the clubs he can go, or agree a loan now with a club of your choosing. */
@Component({
  selector: 'fl-let-go-dialog',
  imports: [MatDialogModule],
  template: `
    <div class="pop">
      <div><span class="k">Let someone go on loan</span><h2>{{ d.player.name }}</h2>
        <p class="sub">{{ d.player.position }} · {{ d.player.age }} · level {{ d.player.level }} · {{ d.player.apps }} games this season · {{ money(d.player.wage) }} a week</p></div>
      <div class="acts">
        @if (d.offered) {
          <button class="act" type="button" data-ch="keep" (click)="ref.close('keep')"><b>Keep him after all</b><small>You had told the clubs he can go. They stop asking.</small></button>
        } @else {
          <button class="act" type="button" data-ch="can-go" (click)="ref.close('can-go')"><b>Tell the clubs he can go</b><small>Clubs that want a player of his kind ask you. Each request comes to the inbox.</small></button>
        }
        <button class="act" type="button" data-ch="agree" (click)="ref.close('agree')"><b>Agree a loan now</b><small>Pick a club that would take him, then how much of his wages they pay.</small></button>
      </div>
      <div class="buttons"><span class="muted">▲ ▼ choose · A take it</span><button class="btn" type="button" (click)="ref.close()"><kbd>B</kbd>Cancel</button></div>
    </div>
  `,
  styles: POPUP_STYLES + CHOICE_STYLES + `
    .acts { display: flex; flex-direction: column; gap: 10px; }
    .act { display: flex; flex-direction: column; gap: 3px; padding: 15px 18px; border-radius: 14px; background: var(--inset); border: 1px solid var(--line);
      color: var(--text); font: inherit; text-align: left; cursor: pointer; }
    .act b { font: 700 20px var(--heading); }
    .act small { color: var(--faint); font-size: 13px; }
    .act:focus, .act:hover { outline: none; border-color: var(--accent); background: rgba(245, 184, 61, .1); }
  `,
})
export class LetGoDialog extends PadDialog {
  protected readonly d = inject<LetGoData>(MAT_DIALOG_DATA);
  protected readonly ref = inject(MatDialogRef<LetGoDialog, LetGoAnswer>);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly money = money;

  constructor() {
    super();
    padFocus('[data-ch]', { root: this.host.nativeElement, take: true });
  }

  protected padHints() { return '▲ ▼ Choose · A Take it · B Cancel'; }
  protected main() {}
}
