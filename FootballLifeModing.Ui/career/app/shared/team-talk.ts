import { Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { Notify } from '@ui/core/notify';
import { CareerApi } from '../core/career-api';
import { CareerState } from '../core/career-state';
import { TalkOption, TalkOptionsView, TalkReaction } from '../core/models';

/** The three ways a man can take it, in the order the result reads. */
const TOOK = [
  { key: 'lifted', title: 'Lifted' },
  { key: 'stung', title: 'Stung' },
  { key: 'unmoved', title: 'Unmoved' },
] as const;

/**
 * What you say to them before kick-off (docs/dressing-room.md). It reaches the pitch through
 * morale, which the duels already read, so a talk that lands is felt the way good form is.
 *
 * A talk is given once and cannot be taken back, so each thing you could say is shown with what
 * it would do to this room, this week — choosing one blind was a guess, not a decision. Once it
 * is said, who took it how is grouped rather than listed, because the shape of the answer is the
 * part worth reading.
 */
@Component({
  selector: 'fl-team-talk',
  imports: [MatButtonModule],
  host: { '[class.wide]': 'wide()' },
  template: `
    @if (!wide()) { <h3 class="section">Before kick-off</h3> }
    @if (view(); as v) {
      @if (wide()) {
        <div class="pop-head">
          <h2>A word before kick-off</h2>
          <span class="ctx">{{ v.opponent }} · {{ v.home ? 'at home' : 'away' }} · <span [class.warn]="v.underdog">{{ v.underdog ? 'the weaker side today' : 'they are favourites' }}</span></span>
          @if (v.form) { <span class="form big">@for (r of v.form.split(''); track $index) { <i [class]="r">{{ r }}</i> }</span> }
        </div>
        <p class="intro">To the eleven and the bench, the {{ v.inTheRoom }} who are in the room. It is said once. What each one would do to this room is read off the side below.</p>
      } @else {
      <p class="room">
        <b>{{ v.opponent }}</b>
        <span>{{ v.home ? 'at home' : 'away' }}</span>
        <span [class.warn]="v.underdog">{{ v.underdog ? 'the weaker side today' : 'favourites' }}</span>
        @if (v.form) { <span class="form">@for (r of v.form.split(''); track $index) { <i [class]="r">{{ r }}</i> }</span> }
        <span class="who">{{ v.inTheRoom }} in the room</span>
      </p>
      }

      @if (v.said; as said) {
        <p class="note">You have spoken to them: <b>{{ said.title }}</b>.</p>
        @if (said.reactions.length > 0) {
          <div class="groups">
            @for (g of groups(); track g.key) {
              @if (g.players.length > 0) {
                <section class="group" [class]="g.key">
                  <h4>{{ g.title }}<span class="count">{{ g.players.length }}</span></h4>
                  @for (r of g.players; track r.playerId) {
                    <div class="one"><b>{{ r.player }}</b><i>{{ r.person }}</i></div>
                  }
                </section>
              }
            }
          </div>
        }
      } @else {
        @if (!wide()) {
        <p class="note">
          A word to the eleven and the bench — the men who are actually there. It is worth a point
          or two of mood either way, and which way depends on the man and on the week. What each of
          them would do to this room is read off the side below; it is said once, so it is worth
          reading first.
        </p>
        }
        <div class="tones">
          @for (o of v.options; track o.tone) {
            <button class="tone" [class.on]="o.tone === focused()" [disabled]="busy()" (click)="say(o)" (keydown)="side($event)" (focus)="focused.set(o.tone)">
              <b>{{ o.title }}</b>
              <span class="what">{{ o.what }}</span>
              <span class="split">
                <i class="lifted" [class.none]="!o.lifted">▲ {{ o.lifted }}{{ wide() ? ' lifted' : '' }}</i>
                <i class="stung" [class.none]="!o.stung">▼ {{ o.stung }}{{ wide() ? ' stung' : '' }}</i>
                <i class="unmoved">· {{ o.unmoved }} unmoved</i>
              </span>
            </button>
          }
        </div>
        @if (wide() && reading(); as o) {
          <div class="read">
            <span class="k">How this one lands, as your assistant reads it</span>
            <p>{{ o.read }}</p>
          </div>
        }
      }
    }
  `,
  styles: `
    .room { display: flex; flex-wrap: wrap; align-items: baseline; gap: 10px; margin: 6px 0 2px; font-size: 12.5px; color: var(--muted); }
    .room b { color: var(--text); font-size: 13.5px; }
    .room .warn { color: var(--loss); }
    .room .form { display: inline-flex; gap: 3px; }
    .room .form i { font-style: normal; font-size: 10.5px; font-weight: 700; width: 15px; text-align: center;
      border-radius: 3px; background: var(--inset); }
    .room .form i.W { color: var(--win); }
    .room .form i.L { color: var(--loss); }
    .room .who { margin-left: auto; font-size: 11.5px; color: var(--faint); }

    /* a card a thing you could say: what it is, when it works, and what it would do here */
    .tones { display: grid; grid-template-columns: repeat(auto-fill, minmax(230px, 1fr)); gap: 8px; padding: 6px 0 2px; }
    .tone { display: flex; flex-direction: column; gap: 4px; padding: 9px 11px; border-radius: 8px; text-align: left;
      cursor: pointer; font: inherit; color: inherit; background: var(--panel-2, rgba(255, 255, 255, 0.04));
      border: 1px solid rgba(255, 255, 255, 0.08); }
    .tone:hover:not(:disabled) { border-color: var(--accent); }
    .tone:disabled { opacity: .5; cursor: default; }
    .tone b { font-size: 13px; }
    .tone .what { font-size: 11px; color: var(--faint); line-height: 1.35; }
    .tone .split { display: flex; flex-wrap: wrap; gap: 8px; font-size: 11.5px; font-variant-numeric: tabular-nums; }
    .tone .split i { font-style: normal; }
    .tone .split .lifted { color: var(--win); }
    .tone .split .stung { color: var(--loss); }
    .tone .split .unmoved { color: var(--faint); }
    .tone .split .none { opacity: .35; }

    /* and once it is said, the shape of the answer */
    /* in the match-day popup: the five side by side, big enough to read from the sofa */
    :host(.wide) { display: flex; flex-direction: column; gap: 14px; }
    .pop-head { display: flex; align-items: baseline; gap: 14px; }
    .pop-head h2 { margin: 0; font: 800 30px/1.1 var(--heading); color: var(--text); }
    .pop-head .ctx { color: var(--faint); font-size: 14px; }
    .pop-head .ctx .warn { color: var(--loss); }
    .form.big { margin-left: auto; display: inline-flex; gap: 4px; }
    .form.big i { font-style: normal; display: inline-grid; place-items: center; width: 22px; height: 22px; border-radius: 5px;
      font: 800 11px var(--heading); color: #0b1220; background: #8a94a8; }
    .form.big i.W { background: var(--good); } .form.big i.L { background: var(--danger); }
    .intro { margin: 0; color: var(--faint); font-size: 14px; }
    .read { display: flex; flex-direction: column; gap: 6px; padding: 14px 16px; border-radius: 14px; background: rgba(0, 0, 0, .2); border: 1px solid var(--line); }
    .read .k { font: 600 10.5px var(--body-font); letter-spacing: .14em; text-transform: uppercase; color: var(--faint); }
    .read p { margin: 0; font-size: 14px; color: var(--muted); line-height: 1.45; }
    :host(.wide) .room { font-size: 14px; }
    :host(.wide) .room b { font-size: 16px; }
    :host(.wide) .tones { grid-template-columns: repeat(5, minmax(0, 1fr)); gap: 10px; padding: 0; }
    :host(.wide) .tone { padding: 14px; border-radius: 14px; min-height: 190px; gap: 8px; background: rgba(0, 0, 0, .22); border-color: var(--line); }
    :host(.wide) .tone b { font: 800 19px/1.15 var(--heading); }
    :host(.wide) .tone .what { font-size: 12.5px; line-height: 1.45; }
    :host(.wide) .tone .split { margin-top: auto; gap: 10px; font: 700 13px var(--heading); }
    :host(.wide) .tone:focus-visible, :host(.wide) .tone:focus, :host(.wide) .tone.on { outline: none; border-color: var(--accent);
      background: rgba(245, 184, 61, .09); box-shadow: 0 0 0 1px var(--accent) inset; }
    :host(.wide) .note { font-size: 13.5px; }

    .groups { display: grid; grid-template-columns: repeat(auto-fill, minmax(190px, 1fr)); gap: 12px; padding: 4px 0 2px; }
    .group h4 { margin: 0 0 5px; font-size: 11px; text-transform: uppercase; letter-spacing: .07em; opacity: .75;
      display: flex; align-items: center; gap: 7px; }
    .group h4 .count { margin-left: auto; font-variant-numeric: tabular-nums; letter-spacing: 0; }
    .group.lifted h4 { color: var(--win); }
    .group.stung h4 { color: var(--loss); }
    .group .one { display: flex; align-items: baseline; gap: 7px; padding: 2px 0; font-size: 12.5px; }
    .group .one i { font-style: normal; font-size: 10.5px; opacity: .55; }
  `,
})
export class TeamTalk {
  private readonly api = inject(CareerApi);
  private readonly notify = inject(Notify);
  private readonly state = inject(CareerState);

  /** The match it is about; changing it loads the room for that one. */
  readonly fixtureId = input.required<number>();
  /** Laid out for the match-day popup: the talks in one row of big cards. */
  readonly wide = input(false);

  protected readonly view = signal<TalkOptionsView | null>(null);
  /** The talk the focus is on, whose read shows under the five. */
  protected readonly focused = signal<string | null>(null);
  protected readonly reading = computed(() => {
    const options = this.view()?.options ?? [];
    return options.find(o => o.tone === this.focused()) ?? options[0] ?? null;
  });
  /** Whether it has been said: the popup's buttons then only close it. */
  readonly said = computed(() => !!this.view()?.said);

  /** The popup's Say it: the talk the focus is on. */
  sayFocused() {
    const o = this.reading();
    if (o && !this.said()) void this.say(o);
  }
  protected readonly busy = signal(false);

  /** Who took it how, in the order the result reads; the unmoved come last. */
  protected readonly groups = computed(() => {
    const said = this.view()?.said;
    const all: TalkReaction[] = said?.reactions ?? [];
    return TOOK.map(g => ({ ...g, players: all.filter(r => r.took === g.key) }));
  });

  constructor() {
    effect(() => {
      const id = this.fixtureId();
      // the career moving on can change the room — a result, an injury — so it is read again
      this.state.version();
      untracked(() => void this.load(id));
    });
  }

  private async load(fixtureId: number) {
    // who took it how is worked out as the talk is given and never written down, so a reload of
    // the same match would throw away the only part worth reading. It is kept until it changes.
    const have = this.view();
    if (have?.fixtureId === fixtureId && (have.said?.reactions.length ?? 0) > 0) return;
    await this.notify.guard(async () => this.view.set(await this.api.talkOptions(fixtureId)));
  }

  /** ◀ ▶ from one talk to the next, keyboard and pad alike. */
  protected side(e: KeyboardEvent) {
    if (e.key !== 'ArrowLeft' && e.key !== 'ArrowRight') return;
    const here = e.currentTarget as HTMLElement;
    const all = Array.from(here.parentElement?.querySelectorAll<HTMLElement>('.tone') ?? []);
    const next = all[all.indexOf(here) + (e.key === 'ArrowRight' ? 1 : -1)];
    e.preventDefault();
    next?.focus();
  }

  protected async say(option: TalkOption) {
    if (this.busy()) return;
    this.busy.set(true);
    try {
      await this.notify.guard(async () => {
        const said = await this.api.teamTalk(this.fixtureId(), option.tone);
        this.view.update(v => (v ? { ...v, said } : v));
        // their mood is what it changed, and the squad screens read that
        await this.state.changed();
      });
    } finally {
      this.busy.set(false);
    }
  }
}
