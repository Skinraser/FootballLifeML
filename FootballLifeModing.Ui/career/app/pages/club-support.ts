import { DecimalPipe } from '@angular/common';
import { Component, computed, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { money } from '../core/format';
import { ClubView, ConversationsView, FansView } from '../core/models';
import { BetweenJobs } from '../shared/between-jobs';
import { CareerPage } from '../shared/career-page';
import { ClubHero } from '../shared/club-hero';
import { Conversation } from '../shared/conversation';

/** The people around the club: what stands behind the team, who comes through the gate, and who wants a word. */
@Component({
  selector: 'fl-club-support',
  imports: [BetweenJobs, Conversation, DecimalPipe, FormsModule, MatButtonModule, ClubHero],
  template: `
    <div class="screen no-tabs board-screen">
      @if (state.info()?.managing === false) {
        <fl-between-jobs what="A club's supporters" />
      } @else if (club(); as c) {
        <div class="scroll-all">
          <fl-club-hero [club]="c" />

          <div class="club-row">
            <!-- the ground and the staff behind it -->
            <section class="panel">
              <span class="label">The club behind the team</span>
              <div class="facilities">
                @for (f of facilities(); track f.key) {
                  <div class="facility">
                    <span class="what">{{ f.key }}<small>{{ f.sub }}</small></span>
                    <span class="pips" [attr.aria-label]="f.key + ': ' + f.level + ' of 5'">
                      @for (p of [1, 2, 3, 4, 5]; track p) { <i [class.on]="p <= f.level" [style.background]="p <= f.level ? f.colour : null"></i> }
                    </span>
                  </div>
                }
              </div>
            </section>

            <section class="panel supporters">
              <span class="label">Supporters</span>
              @if (fans(); as f) {
                <div class="fan-row">
                  <div class="dial" role="img" [attr.aria-label]="'Fan confidence ' + f.confidence + ' of 100'"
                       [style.background]="'conic-gradient(#8B7CFF 0 ' + f.confidence + '%, rgba(255,255,255,.07) ' + f.confidence + '%)'">
                    <span class="n">{{ f.confidence.toFixed(0) }}</span>
                  </div>
                  <div class="fan-lines">
                    <div class="rev-row plain"><span class="muted">Mood</span><b>{{ f.mood }}</b></div>
                    <div class="rev-row plain"><span class="muted">Gate</span><b>{{ f.last ? (f.last | number) : '—' }} of {{ f.capacity | number }}</b></div>
                    <div class="rev-row plain"><span class="muted">Ticket</span><b>{{ money(f.ticket) }}</b></div>
                    @if (f.rival) { <div class="rev-row plain"><span class="muted">They want to beat</span><b>{{ f.rival }}</b></div> }
                  </div>
                </div>
                @if (f.wants.length) {
                  <div class="quote">“{{ f.wants[0].text }}” <span class="muted">· {{ f.wants[0].detail }}</span></div>
                }
              } @else {
                <p class="empty-state">Nobody is counting heads yet.</p>
              }
            </section>
          </div>

          <!-- the people who pay to be there (docs/fans.md): the one ground in the world that
               has anybody in it, because it is the one somebody looks at -->
          @if (fans(); as f) {
            <section class="panel">
              <div class="panel-head">
                <h2 class="title">The supporters <span class="sub">{{ f.mood }}</span></h2>
                <span class="spacer"></span>
                @if (f.city) { <span class="chip">{{ f.city }}</span> }
                @if (f.rival) { <span class="chip">Rivals: {{ f.rival }}</span> }
              </div>

              <div class="tiles">
                <div class="tile"><span>Confidence</span><b>{{ f.confidence.toFixed(0) }}</b><small>60 is settled</small></div>
                <div class="tile"><span>Last crowd</span><b>{{ crowd(f.last) }}</b><small>of {{ crowd(f.capacity) }}</small></div>
                <div class="tile"><span>Average</span><b>{{ crowd(f.average) }}</b><small>this season</small></div>
                <div class="tile"><span>Taken at the gate</span><b>{{ money(f.taken) }}</b><small>this season</small></div>
              </div>

              <div class="ticket">
                <label>Ticket
                  <input type="number" min="1" [(ngModel)]="price" [disabled]="busy()" />
                </label>
                <button matButton="filled" [disabled]="busy() || price === f.ticket" (click)="setPrice()">Set the price</button>
                <p class="note">
                  The going rate here is <b>{{ money(f.going) }}</b>. Charge over it and you take more a
                  head from fewer people — and they hold it against you far longer than a discount
                  buys you anything.
                </p>
              </div>

              @if (f.wants.length) {
                <!-- the board wants a league position and a set of books; they want the things
                     people actually shout about (docs/fans.md) -->
                <h3 class="section">What they are asking for</h3>
                <ul class="wants">
                  @for (w of f.wants; track w.text) {
                    <li [class.good]="w.done === true" [class.bad]="w.done === false">
                      <b>{{ w.text }}</b><span>{{ w.detail }}</span>
                    </li>
                  }
                </ul>
              }

              @if (f.gates.length) {
                <table class="plain">
                  <thead><tr><th>Date</th><th>Opponent</th><th class="num">Crowd</th><th class="num">Full</th><th class="num">Ticket</th><th class="num">Gate</th></tr></thead>
                  <tbody>
                    @for (g of f.gates; track g.fixtureId) {
                      <tr>
                        <td>{{ g.date }}</td>
                        <td>{{ g.opponent }}@if (g.derby) { <span class="chip warn">derby</span> }</td>
                        <td class="num">{{ crowd(g.crowd) }}</td>
                        <td class="num">{{ g.fill }}%</td>
                        <td class="num">{{ money(g.ticket) }}</td>
                        <td class="num">{{ money(g.gate) }}</td>
                      </tr>
                    }
                  </tbody>
                </table>
              } @else {
                <p class="note">Nobody has been through the turnstiles yet this season.</p>
              }
              <p class="note">
                Who comes depends on how it is going, who is visiting, what you are charging and
                whether it is the one match of the season they would not miss. Every other club in
                the world takes the same flat gate it always did — there is nobody there to count.
              </p>
            </section>
          }

          <!-- what the press, the board and your players ask you, and what you said (docs/conversations.md) -->
          @if (talks(); as t) {
            <div class="club-row">
              <section class="panel">
                <span class="label">Who wants a word</span>
                @for (c of t.open; track c.id) {
                  <fl-conversation [view]="c" (answered)="load()" />
                } @empty {
                  <p class="note">Nobody is waiting on you. The press, the board and your players come to you when the week gives them something to ask.</p>
                }
                @if (t.recent.length) {
                  <span class="label sub-label">Lately</span>
                  @for (c of t.recent; track c.id) {
                    <details class="past">
                      <summary><b>{{ c.from }}</b> · {{ c.question }}<span class="when">{{ c.date }}</span></summary>
                      <fl-conversation [view]="c" />
                    </details>
                  }
                }
              </section>
              <section class="panel">
                <span class="label">Your word</span>
                <p class="note">What you have said in public or to the board that has to come true. Each is judged on the day it falls due.</p>
                <ul class="wants">
                  @for (p of t.pledges; track p.id) {
                    <li [class.good]="p.status === 'kept'" [class.bad]="p.status === 'broken'">
                      <b>{{ p.to === 'fans' ? 'To the supporters' : 'To the board' }}: {{ p.detail }}</b>
                      <span>{{ pledgeState(p.status) }} · said {{ p.made }}{{ p.status === 'open' ? ' · due ' + p.due : '' }}</span>
                    </li>
                  } @empty { <li><span>You have not given anybody your word yet.</span></li> }
                </ul>
              </section>
            </div>
          }
        </div>
      }
    </div>
  `,
  styles: `
    .board-screen { min-height: 0; }
    .club-row { display: grid; grid-template-columns: minmax(0, 1fr) minmax(0, 1fr); gap: 18px; align-items: start; }
    .club-row > .panel { display: flex; flex-direction: column; gap: 12px; }
    .club-row .muted { color: var(--faint); font-size: 12px; }

    .facilities { display: flex; flex-direction: column; gap: 10px; }
    .facility { display: flex; justify-content: space-between; align-items: center; gap: 12px; }
    .facility .what { font-size: 13px; }
    .facility .what small { display: block; font-size: 11px; color: var(--faint); margin-top: 2px; }
    .facility .pips { display: flex; gap: 3px; flex: none; }
    .facility .pips i { width: 14px; height: 8px; border-radius: 2px; background: rgba(255, 255, 255, .08); }

    .fan-row { display: flex; gap: 18px; align-items: center; }
    .fan-row .dial { width: 96px; height: 96px; border-radius: 50%; display: grid; place-items: center; flex: none; }
    .fan-row .dial .n { width: 74px; height: 74px; border-radius: 50%; background: #111827; display: grid; place-items: center; font-size: 26px; }
    .fan-lines { flex: 1; display: flex; flex-direction: column; gap: 8px; }
    .rev-row { display: flex; align-items: center; gap: 8px; font-size: 12px; }
    .rev-row b { font-size: 14px; }
    .rev-row.plain { justify-content: space-between; }
    .quote { padding: 12px 14px; border-radius: 12px; background: rgba(255, 255, 255, .03); border: 1px solid var(--line);
      font-size: 13px; color: var(--muted); line-height: 1.45; }

    .wants { list-style: none; margin: 8px 0 0; padding: 0; display: flex; flex-direction: column; gap: 6px; }
    .wants li { padding: 8px 10px; border: 1px solid var(--line); border-left-width: 3px; border-radius: 8px;
      background: var(--inset); display: flex; flex-direction: column; gap: 2px; }
    .wants li.good { border-left-color: var(--good); }
    .wants li.bad { border-left-color: var(--danger); }
    .wants li span { font-size: 12.5px; color: var(--muted); }

    .sub-label { margin-top: 6px; }
    .past { border: 1px solid var(--line); border-radius: 10px; padding: 8px 12px; background: var(--inset); }
    .past summary { cursor: pointer; font-size: 13px; color: var(--muted); }
    .past summary .when { float: right; color: var(--faint); font-size: 12px; }
    .past[open] summary { margin-bottom: 10px; }

    @media (max-width: 1100px) { .club-row { grid-template-columns: minmax(0, 1fr); } }
  `,
})
export class ClubSupportPage extends CareerPage {
  protected override readonly hints = '';
  protected readonly club = signal<ClubView | null>(null);
  protected readonly fans = signal<FansView | null>(null);
  protected readonly talks = signal<ConversationsView | null>(null);
  protected readonly staff = signal<{ role: string; title: string; quality: number; have: number; room: number }[]>([]);
  protected readonly busy = signal(false);
  protected readonly money = money;
  /** A crowd reads with thousands separated, as money does. */
  protected readonly crowd = (n: number) => n.toLocaleString('en-GB');
  /** What you are about to charge, which starts at what you already charge. */
  protected price = 0;

  /**
   * What stands behind the team. The career has no stadium or training-ground levels, so what is
   * shown is what it does have: the staff you employ, at the quality they are, plus the ground
   * itself and the scouting network.
   */
  protected readonly facilities = computed(() => {
    const pips = (q: number) => Math.max(1, Math.min(5, Math.round(q / 20)));
    const colour = (level: number) => level >= 4 ? '#3DD9C1' : level === 3 ? '#F5B83D' : '#FFA27A';
    const rows = this.staff().map(r => {
      const level = pips(r.quality);
      return { key: r.title, sub: `${r.have} of ${r.have + r.room} · quality ${Math.round(r.quality)}`, level, colour: colour(level) };
    });
    const f = this.club()?.finances;
    if (f) {
      const level = pips(Math.min(100, (f.stadium / 60000) * 100));
      rows.push({ key: 'The ground', sub: `${f.stadium.toLocaleString('en-GB')} seats · ${money(f.ticket)} a ticket`, level, colour: colour(level) });
    }
    return rows.slice(0, 6);
  });

  protected async load() {
    const [club, fans, talks, staff] = await Promise.all([
      this.api.club(), this.api.fans(), this.api.conversations().catch(() => null), this.api.staff().catch(() => null),
    ]);
    // what stands behind the team: the staff you employ, for the facilities card
    this.staff.set((staff?.roles ?? []).map(r => ({ role: r.role, title: r.title, quality: r.quality, have: r.have, room: r.room })));
    this.club.set(club);
    this.talks.set(talks);
    this.fans.set(fans);
    if (fans) this.price = fans.ticket;
  }

  protected pledgeState(status: string) {
    return status === 'open' ? 'Still to come' : status === 'kept' ? 'Kept' : status === 'broken' ? 'Broken' : 'No longer yours to keep';
  }

  /** Sets what a ticket costs. They notice being gouged far more than being given a discount. */
  protected async setPrice() {
    this.busy.set(true);
    try {
      await this.notify.guard(async () => {
        const r = await this.api.setTicketPrice(Math.round(this.price));
        this.notify.info(r.message);
        await this.load();
      });
    } finally {
      this.busy.set(false);
    }
  }
}
