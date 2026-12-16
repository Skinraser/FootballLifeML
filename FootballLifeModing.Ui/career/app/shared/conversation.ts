import { Component, inject, input, output, signal } from '@angular/core';
import { Notify } from '@ui/core/notify';
import { CareerApi } from '../core/career-api';
import { CareerState } from '../core/career-state';
import { ConversationView } from '../core/models';

/**
 * A question from the press, the board or one of your players, and what you can say back
 * (docs/conversations.md). There is no meter to read: each answer comes with your assistant's
 * opinion of it, in his words and only as far as he knows the people involved, and once it is said
 * you are told who took it how and what you are now held to.
 */
@Component({
  selector: 'fl-conversation',
  template: `
    @let c = view();
    <!-- a question quoting you back: your own words first (docs/news-and-stories.md) -->
    @if (c.quote) {
      <div class="yours"><small class="caps">You said{{ c.quoteMade ? ', ' + when(c.quoteMade) : '' }}</small><b>“{{ c.quote }}”</b></div>
    }
    <div class="quote">
      <small class="caps">{{ c.from }}{{ c.about && c.who !== 'player' ? ' · ' + c.about : '' }}</small>
      <p class="h">“{{ c.question }}”</p>
    </div>

    @if (c.choices.length) {
      <div class="choices">
        @for (ch of c.choices; track ch.key) {
          <button class="choice" type="button" [disabled]="busy()" (click)="say(ch.key)">
            <b>“{{ ch.text }}”</b>
            <span class="read"><i>{{ c.assistant ?? 'Your assistant' }}:</i> {{ ch.read }}</span>
          </button>
        }
      </div>
    } @else if (c.lapsed) {
      <p class="note">You never answered, and they stopped waiting.</p>
      @if (c.reactions.length) { <ul class="reactions">@for (r of c.reactions; track $index) { <li>{{ r }}</li> }</ul> }
    } @else if (c.said) {
      <div class="said">
        <small class="caps">You said</small>
        <b>“{{ c.said }}”</b>
        @if (c.printed && c.who === 'press') { <p class="printed">{{ c.printed }}</p> }
      </div>
      @if (c.reactions.length) { <ul class="reactions">@for (r of c.reactions; track $index) { <li>{{ r }}</li> }</ul> }
      @if (c.pledge) { <p class="pledge"><small class="caps">You are held to it</small>{{ c.pledge }}</p> }
    }
  `,
  styles: `
    :host { display: flex; flex-direction: column; gap: 12px; }
    .caps { display: block; font-size: 11px; font-weight: 700; letter-spacing: .12em; text-transform: uppercase; color: var(--faint); }
    .quote p { margin: 4px 0 0; font-family: var(--heading); font-weight: 700; font-size: 18px; line-height: 1.35; }
    .choices { display: flex; flex-direction: column; gap: 8px; }
    .choice { display: flex; flex-direction: column; gap: 6px; align-items: flex-start; padding: 12px 14px; border-radius: 12px;
      cursor: pointer; background: var(--fill); border: 1px solid var(--line); color: var(--text); text-align: left; font: inherit; }
    .choice:hover:not(:disabled) { border-color: var(--accent-line); background: var(--accent-soft); }
    .choice:disabled { opacity: .6; cursor: default; }
    .choice b { font-size: 14.5px; }
    .read { font-size: 12.5px; line-height: 1.45; color: var(--muted); }
    .read i { font-style: normal; font-weight: 600; color: var(--faint); }
    .said { display: flex; flex-direction: column; gap: 4px; }
    .printed { margin: 2px 0 0; font-style: italic; color: var(--muted); }
    .reactions { margin: 0; padding-left: 18px; display: flex; flex-direction: column; gap: 4px; font-size: 13px; line-height: 1.45; }
    .pledge { margin: 0; padding: 10px 12px; border-radius: 10px; background: var(--inset); border: 1px solid var(--line); font-size: 13px; }
    .note { margin: 0; color: var(--muted); font-size: 13px; }
    .yours { display: flex; flex-direction: column; gap: 4px; padding: 10px 14px; border-radius: 10px; background: var(--inset);
      border-left: 3px solid var(--accent); }
    .yours b { font-family: var(--serif); font-weight: 400; font-size: 15px; line-height: 1.45; }
  `,
})
export class Conversation {
  private readonly api = inject(CareerApi);
  private readonly state = inject(CareerState);
  private readonly notify = inject(Notify);

  readonly view = input.required<ConversationView>();
  readonly answered = output<ConversationView>();

  protected readonly busy = signal(false);

  protected async say(choice: string) {
    if (this.busy()) return;
    this.busy.set(true);
    try {
      await this.notify.guard(async () => {
        const done = await this.api.answer(this.view().id, choice);
        this.answered.emit(done);
        await this.state.changed();
      });
    } finally {
      this.busy.set(false);
    }
  }

  protected when(iso: string) {
    return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { day: 'numeric', month: 'long' });
  }
}
