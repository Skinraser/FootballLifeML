import { Component, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { money, ordinal } from '../core/format';
import { ClubView, ConversationsView, ConversationView, FacilitiesView, FacilityView, FansView, SquadRow, StaffRoleView } from '../core/models';
import { MatDialog } from '@angular/material/dialog';
import { openCareerDialog, firstValue } from '../shared/dialogs';
import { FacilityData, FacilityDialog } from '../shared/facility-dialog';
import { BetweenJobs } from '../shared/between-jobs';
import { CareerPage } from '../shared/career-page';
import { confidenceColour } from '../shared/club-hero';
import { Conversation } from '../shared/conversation';
import { listKey, padFocus } from '../shared/pad-list';
import { Stepper } from '../shared/stepper';
import { TabBar } from '../shared/tab-bar';

/** One row of the crowd's list: the ticket, a player they care about, or something they want. */
type CrowdRow =
  | { id: string; kind: 'ticket' }
  | { id: string; kind: 'favourite'; playerId: number; name: string; why: string }
  | { id: string; kind: 'onhim'; playerId: number; name: string; since: string; form: number; line: number }
  | { id: string; kind: 'want'; text: string; detail: string; done: boolean | null };

/** The supporters' colour, as the screen has always drawn their dial. */
const FANS = '#8B7CFF';
const FANS_TEXT = '#B3A8FF';

/**
 * The people around the club (docs/fans.md), laid out as the Board page is: where they stand and
 * what moved it on the left, the one list that takes the focus in the middle, and the row you are
 * on in full on the right, so A has little to open. LT / RT: the crowd, who wants a word, and the
 * club behind the team. The ticket is stepped with ◀ ▶, never typed.
 */
@Component({
  selector: 'fl-club-support',
  imports: [BetweenJobs, Conversation, Stepper, TabBar],
  template: `
    <div class="screen no-tabs board-screen">
      @if (state.info()?.managing === false) {
        <fl-between-jobs what="A club's supporters" />
      } @else if (club(); as c) {
        <div class="tabsrow">
          <fl-tab-bar [tabs]="tabs" [selected]="tab()" (pick)="selectTab($event)" />
          <span class="season">{{ c.name }}{{ fans()?.city ? ' · ' + fans()!.city : '' }} · {{ c.finances.stadium.toLocaleString('en-GB') }} seats</span>
        </div>

        @switch (tab()) {
          @case (0) {
            @if (fans(); as f) {
              <div class="bd">
                <!-- left: how they feel, the season as a line, and what moved it -->
                <section class="pn conf-card" [class.walking]="walking()" tabindex="-1" data-season (keydown)="seasonKey($event)">
                  <span class="k">Supporters</span>
                  <div class="conf">
                    <div class="ring" [style.background]="ringFill(f.confidence)">
                      <div><b [style.color]="FANS_TEXT">{{ f.confidence.toFixed(0) }}</b><small>of 100</small></div>
                    </div>
                    <div class="mood"><b>{{ upper(f.mood) }}</b><small>{{ moodLine() }}</small></div>
                  </div>
                  @if (line(); as l) {
                    <span class="k">The season · mood, and every home crowd</span>
                    <svg class="season-line" viewBox="0 0 360 118" preserveAspectRatio="none">
                      @for (g of l.gates; track $index) { <rect class="gate" [attr.x]="g.x - 6" [attr.y]="118 - g.h" width="12" [attr.height]="g.h" rx="2" /> }
                      <line x1="0" [attr.y1]="l.warn" x2="360" [attr.y2]="l.warn" class="warn" />
                      <polyline [attr.points]="l.points" fill="none" [attr.stroke]="FANS" stroke-width="2.5" />
                      @if (walking() && l.at; as a) {
                        <line class="week" [attr.x1]="a.x" y1="0" [attr.x2]="a.x" y2="118" />
                        <circle class="pt" [attr.cx]="a.x" [attr.cy]="a.y" r="6" />
                      }
                    </svg>
                  }
                  <span class="k">What moved it this season</span>
                  <div class="moves">
                    @for (m of moves(); track $index) {
                      <div class="mv">
                        <em [class.up]="m.up === true" [class.dn]="m.up === false">{{ m.value }}</em>
                        <div><b>{{ m.what }}</b><small>{{ m.why }}</small></div>
                        <span class="d">{{ shortDate(m.date) }}</span>
                      </div>
                    } @empty {
                      <p class="quiet">Nothing has moved them yet this season. Every result does, and so does what you charge.</p>
                    }
                  </div>
                </section>

                <!-- middle: the one list that takes the focus -->
                <section class="mid">
                  <div class="hdr"><span class="k">The ticket, the players they care about, what they want</span></div>
                  <div class="asks" data-pad-list>
                    @for (r of rows(); track r.id) {
                      <button type="button" class="ob" data-pad-row [attr.data-row]="r.id" [class.on]="r.id === shown().id"
                              (focus)="focus(r.id)" (keydown)="rowKey($event)" (click)="pickRow(r.id)">
                        @switch (r.kind) {
                          @case ('ticket') {
                            <span class="pri" style="background: var(--accent)"></span>
                            <div><b>Ticket · {{ money(f.ticket) }}</b><small>the going rate here is {{ money(f.going) }}</small></div>
                            <span class="st" [style.color]="ticketRead(f).colour">{{ ticketRead(f).label }}</span>
                          }
                          @case ('favourite') {
                            <span class="pri" [style.background]="FANS"></span>
                            <div><b>{{ r.name }}</b><small>{{ playerLine(r.playerId) }}{{ r.why }}</small></div>
                            <span class="st" [style.color]="FANS_TEXT">Favourite</span>
                          }
                          @case ('onhim') {
                            <span class="pri" style="background: var(--danger)"></span>
                            <div><b>{{ r.name }}</b><small>{{ playerLine(r.playerId) }}{{ r.form.toFixed(1) }} over his last games, his line {{ r.line.toFixed(1) }}</small></div>
                            <span class="st" style="color: var(--danger)">On him</span>
                          }
                          @case ('want') {
                            <span class="pri" style="background: var(--info)"></span>
                            <div><b>{{ r.text }}</b><small>{{ r.detail }}</small></div>
                            <span class="st" [style.color]="r.done === true ? 'var(--good)' : r.done === false ? 'var(--danger)' : 'var(--info)'">
                              {{ r.done === true ? 'Done' : r.done === false ? 'Missed' : 'Open' }}</span>
                          }
                        }
                      </button>
                    }
                  </div>
                </section>

                <!-- right: what the focus is on, in full -->
                <section class="pn detail">
                  @if (walking() && point(); as p) {
                    <div class="tag"><span class="pill info">{{ causeName(p.cause) }}</span><span class="k">{{ longDate(p.date) }}</span></div>
                    <h4>Mood {{ p.confidence.toFixed(0) }} after it</h4>
                    @if (p.detail) { <p class="said">{{ p.detail }}</p> }
                    @if (gateOn(p.date); as g) {
                      <div class="facts">
                        <div><small>Crowd</small><b>{{ crowd(g.crowd) }}</b></div>
                        <div><small>Full</small><b>{{ g.fill }}%</b></div>
                        <div><small>Gate</small><b>{{ money(g.gate) }}</b></div>
                      </div>
                    }
                    <p class="note">The line is their mood after each day that moved it; the bars are every home crowd, as full as it was.
                      ◀ ▶ walk the season; ▲ ▼ go back to the list.</p>
                  } @else if (shown(); as r) {
                    @switch (r.kind) {
                      @case ('ticket') {
                        <div class="tag"><span class="pill hot">Ticket</span><span class="k">Every home match</span></div>
                        @if (pricing()) {
                          <div class="price" (keydown)="priceKey($event)">
                            <fl-stepper label="A ticket, every home match" [big]="true" [nullable]="false" [values]="ladder()"
                                        [format]="money" [(value)]="price" />
                          </div>
                          <table class="plain">
                            <thead><tr><th>Price</th><th class="num">Full</th><th class="num">Crowd</th><th class="num">Gate</th></tr></thead>
                            <tbody>
                              @for (p of near(); track p.ticket) {
                                <tr [class.yours]="p.ticket === price()"><td>{{ money(p.ticket) }}</td><td class="num">{{ fill(p.crowd) }}%</td>
                                  <td class="num">{{ crowd(p.crowd) }}</td><td class="num">{{ money(p.gate) }}</td></tr>
                              }
                            </tbody>
                          </table>
                          @if (priceRead(); as read) { <div class="box"><span class="rule" [class.bad]="price()! > f.going" [class.good]="price()! <= f.going"></span><div><b>{{ assistant() }}</b><small>{{ read }}</small></div></div> }
                          <p class="note">An ordinary home match at today's mood. A sets it from the next home match; B keeps {{ money(f.ticket) }}.</p>
                        } @else {
                          <h4>{{ money(f.ticket) }} a match</h4>
                          <p class="said">The going rate here is {{ money(f.going) }}. Charge over it and you take more a head from fewer people,
                            and they hold it against you far longer than a discount buys you anything.</p>
                          <div class="facts">
                            <div><small>Last crowd</small><b>{{ f.last ? crowd(f.last) : '—' }}</b></div>
                            <div><small>Average</small><b>{{ f.average ? crowd(f.average) : '—' }}</b></div>
                            <div><small>At the gate</small><b style="color: var(--good)">{{ money(f.taken) }}</b></div>
                          </div>
                          @if (f.gates.length) {
                            <table class="plain">
                              <thead><tr><th>Date</th><th>Opponent</th><th class="num">Crowd</th><th class="num">Full</th><th class="num">Ticket</th><th class="num">Gate</th></tr></thead>
                              <tbody>
                                @for (g of f.gates; track g.fixtureId) {
                                  <tr><td>{{ shortDate(g.date) }}</td><td>{{ g.opponent }}@if (g.derby) { <span class="chip warn">derby</span> }</td>
                                    <td class="num">{{ crowd(g.crowd) }}</td><td class="num">{{ g.fill }}%</td><td class="num">{{ money(g.ticket) }}</td><td class="num">{{ money(g.gate) }}</td></tr>
                                }
                              </tbody>
                            </table>
                          } @else {
                            <p class="quiet">Nobody has been through the turnstiles yet this season.</p>
                          }
                          <p class="note">Who comes depends on how it is going, who is visiting, what you charge and whether it is the one
                            match of the season they would not miss.</p>
                          <button type="button" class="go" (click)="startPricing()"><kbd>A</kbd>Change the price</button>
                        }
                      }
                      @case ('favourite') {
                        @let p = player(r.playerId);
                        <div class="tag"><span class="pill fan">Favourite</span><span class="k">{{ p ? p.position + ' · ' + p.age : '' }}</span></div>
                        <h4>{{ r.name }}</h4>
                        <p class="said">{{ upper(r.why) }}.</p>
                        @if (p) {
                          <div class="facts">
                            <div><small>Games this season</small><b>{{ p.apps }}</b></div>
                            <div><small>Worth</small><b>{{ money(p.value) }}</b></div>
                            <div><small>Contract</small><b>{{ p.contractEnds ? year(p.contractEnds) : '—' }}</b></div>
                          </div>
                        }
                        <div class="box"><span class="rule good"></span><div><b>While he plays</b><small>The home crowd is behind him, and he plays a little better for it.</small></div></div>
                        <div class="box"><span class="rule bad"></span><div><b>If he goes</b><small>Sold for less than he is worth, they will not let it go for weeks. At his age, for a big fee, or because he asked to leave, they take it far better. A bid for him carries your assistant's read in Transfers.</small></div></div>
                        <p class="note">Up to three favourites, read from seasons at the club, the academy, how good they are and how much they play.</p>
                        <button type="button" class="go" (click)="secondary()"><kbd>Y</kbd>His profile</button>
                      }
                      @case ('onhim') {
                        @let p = player(r.playerId);
                        <div class="tag"><span class="pill bad">On him</span><span class="k">since {{ longDate(r.since) }}</span></div>
                        <h4>{{ r.name }}</h4>
                        <p class="said">His last games for the club have been below the rest of his line, and the crowd has noticed.</p>
                        <div class="facts">
                          <div><small>His form</small><b style="color: var(--danger)">{{ r.form.toFixed(1) }}</b></div>
                          <div><small>His line</small><b>{{ r.line.toFixed(1) }}</b></div>
                          <div><small>Games this season</small><b>{{ p?.apps ?? '—' }}</b></div>
                        </div>
                        <div class="box"><span class="rule bad"></span><div><b>What it does</b><small>At home they get on his back, and it costs his morale every time he plays there. It costs you nothing with them: picking him is your call.</small></div></div>
                        <div class="box"><span class="rule good"></span><div><b>How it ends</b><small>A few good games and they come round; you will hear when they do.</small></div></div>
                        <button type="button" class="go" (click)="secondary()"><kbd>Y</kbd>His profile</button>
                      }
                      @case ('want') {
                        <div class="tag"><span class="pill info">They want</span><span class="k">Season {{ c.board.seasonLabel }}</span></div>
                        <h4>{{ r.text }}</h4>
                        <p class="said">{{ r.detail }}</p>
                        <p class="note">The board wants a league position and a set of books; the supporters want the things people actually shout about.</p>
                      }
                    }
                  }
                </section>
              </div>
            } @else {
              <p class="quiet">Nobody is counting heads yet.</p>
            }
          }

          @case (1) {
            @if (talks(); as t) {
              <div class="bd">
                <section class="pn">
                  <span class="k">Your word</span>
                  <p class="note">What you have said in public or to the board that has to come true. Each is judged on the day it falls due.</p>
                  <ul class="wants">
                    @for (p of t.pledges; track p.id) {
                      <li [class.good]="p.status === 'kept'" [class.bad]="p.status === 'broken'">
                        <b>{{ p.to === 'fans' ? 'To the supporters' : 'To the board' }}: {{ p.detail }}</b>
                        <span>{{ pledgeState(p.status) }} · said {{ shortDate(p.made) }}{{ p.status === 'open' ? ' · due ' + shortDate(p.due) : '' }}</span>
                      </li>
                    } @empty { <li><span>You have not given anybody your word yet.</span></li> }
                  </ul>
                  <span class="k">When nobody answers</span>
                  <p class="note">They stop waiting. A player you never got back to holds it against you; the press mostly lets it go.</p>
                </section>

                <section class="mid">
                  <div class="hdr"><span class="k">Who wants a word</span><span class="spacer"></span><span class="muted">the press, the board, your players</span></div>
                  <div class="asks" data-pad-list>
                    @for (v of talkRows(); track v.id) {
                      <button type="button" class="ob" data-pad-row [attr.data-talk]="v.id" [class.on]="v.id === talk().id"
                              (focus)="talkId.set(v.id)" (keydown)="talkKey($event)" (click)="talkId.set(v.id)">
                        <span class="pri" [style.background]="v.choices.length ? 'var(--accent)' : 'rgba(255, 255, 255, .18)'"></span>
                        <div><b>{{ v.from }}{{ v.about && v.who !== 'player' ? ' · ' + v.about : '' }}</b><small>“{{ v.question }}”</small></div>
                        <span class="st" [style.color]="v.choices.length ? 'var(--accent)' : 'var(--faint)'">{{ v.choices.length ? 'Waiting' : shortDate(v.date) }}</span>
                      </button>
                    } @empty {
                      <p class="quiet">Nobody is waiting on you. The press, the board and your players come to you when the week gives them something to ask.</p>
                    }
                  </div>
                </section>

                <section class="pn detail talk" (keydown)="answerKey($event)">
                  @if (talk(); as v) {
                    <div class="tag">
                      <span class="pill" [class.hot]="v.choices.length > 0" [class.mute]="!v.choices.length">{{ v.choices.length ? 'Waiting' : v.lapsed ? 'Unanswered' : 'Answered' }}</span>
                      <span class="k">{{ whoName(v) }} · {{ longDate(v.date) }}</span>
                    </div>
                    <fl-conversation [view]="v" (answered)="load()" />
                    @if (v.choices.length) { <p class="note">▶ goes into the answers, ▲ ▼ picks one, A says it, ◀ goes back.</p> }
                  } @else {
                    <p class="quiet">Nothing to answer.</p>
                  }
                </section>
              </div>
            }
          }

          @case (2) {
            <div class="bd">
              <section class="pn">
                <span class="k">The club</span>
                <div class="facts">
                  <div><small>Board</small><b [style.color]="confidenceColour(c.board.confidence)">{{ c.board.confidence }}%</b></div>
                  <div><small>League</small><b style="color: var(--accent)">{{ c.board.position ? ordinal(c.board.position) : '—' }}</b></div>
                  <div><small>Squad</small><b style="color: #8CC4FF">{{ money(c.finances.squadValue) }}</b></div>
                </div>
                <div class="facts">
                  <div><small>Ground</small><b [style.color]="FANS_TEXT">{{ c.finances.stadium.toLocaleString('en-GB') }}</b></div>
                  <div><small>Players</small><b style="color: #6FE6D3">{{ c.squad }}</b></div>
                  <div><small>Average crowd</small><b>{{ fans()?.average ? crowd(fans()!.average) : '—' }}</b></div>
                </div>
                <p class="note">What stands behind the team: the staff you employ, at the quality they are, the training ground and medical,
                  and the ground itself. A on a facility or the ground to put money into it.</p>
              </section>

              <section class="mid">
                <div class="hdr"><span class="k">The club behind the team</span><span class="spacer"></span><span class="muted">staff and the ground</span></div>
                <div class="asks" data-pad-list>
                  @for (f of facilities(); track f.key) {
                    <button type="button" class="ob" data-pad-row [attr.data-fac]="f.key" [class.on]="f.key === facility().key"
                            (focus)="facKey.set(f.key)" (keydown)="facilityKey($event)" (click)="facKey.set(f.key); openFacility(f)">
                      <span class="pri" [style.background]="f.colour"></span>
                      <div><b>{{ f.key }}</b><small>{{ f.sub }}</small></div>
                      <span class="pips" [attr.aria-label]="f.key + ': ' + f.level + ' of 5'">
                        @for (p of [1, 2, 3, 4, 5]; track p) { <i [style.background]="p <= f.level ? f.colour : null"></i> }
                      </span>
                    </button>
                  }
                </div>
              </section>

              <section class="pn detail">
                @if (facility(); as f) {
                  <div class="tag"><span class="pill" [style.background]="f.colour" style="color: #0b1220">{{ f.level }} of 5</span>
                    <span class="k">{{ f.role ? 'Staff' : f.facility ? 'Facility' : 'The ground' }}</span></div>
                  <h4>{{ f.key }}</h4>
                  @if (f.role; as r) {
                    <p class="said">{{ r.have }} of the {{ r.have + r.room }} the club has room for, at quality {{ r.quality.toFixed(0) }}.</p>
                    <div class="facts">
                      <div><small>Employed</small><b>{{ r.have }}</b></div>
                      <div><small>Room for</small><b>{{ r.have + r.room }}</b></div>
                      <div><small>Quality</small><b [style.color]="f.colour">{{ r.quality.toFixed(0) }}</b></div>
                    </div>
                    <div class="box"><span class="rule good"></span><div><b>What they do</b><small>{{ r.what }}</small></div></div>
                    @if (r.have === 0) {
                      <div class="box"><span class="rule bad"></span><div><b>Nobody does it</b><small>The job is empty. Hiring is done in Staff.</small></div></div>
                    } @else if (r.quality < r.standard) {
                      <div class="box"><span class="rule bad"></span><div><b>Below the standard</b><small>A club of your standing keeps about {{ r.standard.toFixed(0) }} here.</small></div></div>
                    }
                    <button type="button" class="go" (click)="secondary()"><kbd>Y</kbd>Open Staff</button>
                  } @else if (f.facility; as x) {
                    <p class="said">{{ x.what }}.</p>
                    <div class="facts">
                      <div><small>Rating</small><b [style.color]="f.colour">{{ x.rating }}</b></div>
                      <div><small>A club your size</small><b>{{ x.standing }}</b></div>
                      <div><small>Each summer</small><b>{{ money(x.spend) }}</b></div>
                    </div>
                    <button type="button" class="go" (click)="openFacility(f)"><kbd>A</kbd>Put money in</button>
                  } @else {
                    <p class="said">{{ (facs()?.seats ?? c.finances.stadium).toLocaleString('en-GB') }} seats at {{ money(c.finances.ticket) }} a ticket.</p>
                    @if (facs()?.works; as w) {
                      <p class="note">Works on {{ w.seats.toLocaleString('en-GB') }} new seats, open {{ longDate(w.opens) }}.</p>
                    } @else {
                      <p class="note">The ground grows with the club. Building on it is worth money only on the days it fills: full {{ facs()?.soldOut ?? 0 }} of the last {{ facs()?.of ?? 0 }} at home.</p>
                    }
                    <button type="button" class="go" (click)="openFacility(f)"><kbd>A</kbd>Ask to build</button>
                  }
                }
              </section>
            </div>
          }
        }
      }
    </div>
  `,
  styles: `
    .board-screen { min-height: 0; height: 100%; display: flex; flex-direction: column; gap: 14px; }
    .tabsrow { display: flex; align-items: center; gap: 12px; }
    .tabsrow .season { margin-left: auto; font-size: 13px; color: var(--faint); }
    .spacer { flex: 1; }
    .k { font: 600 10.5px var(--body-font); letter-spacing: .14em; text-transform: uppercase; color: var(--faint); }
    .quiet { color: var(--faint); font-size: 13px; font-style: italic; margin: 4px 0; }
    .note { margin: 0; font-size: 12.5px; color: var(--faint); line-height: 1.5; }

    .bd { display: grid; grid-template-columns: clamp(340px, 24vw, 420px) minmax(0, 1fr) minmax(0, 1fr); gap: 16px; flex: 1; min-height: 0; }
    .pn { background: var(--panel); border: 1px solid var(--line); border-radius: 18px; padding: 16px 18px;
      display: flex; flex-direction: column; gap: 12px; min-height: 0; overflow: auto; }
    .pn:focus { outline: none; }
    .pn.walking { border-color: var(--accent); box-shadow: 0 0 0 1px var(--accent) inset; }

    .conf { display: flex; align-items: center; gap: 18px; }
    .ring { width: 118px; height: 118px; border-radius: 50%; flex: none; display: grid; place-items: center; }
    .ring > div { width: 96px; height: 96px; border-radius: 50%; background: #121a2c; display: grid; place-items: center; align-content: center; text-align: center; }
    .ring b { font: 800 34px/1 var(--heading); }
    .ring small { display: block; font-size: 10px; letter-spacing: .12em; color: var(--faint); text-transform: uppercase; margin-top: 2px; }
    .mood b { display: block; font: 800 22px var(--heading); }
    .mood small { color: var(--muted); font-size: 13px; line-height: 1.45; }
    .season-line { width: 100%; height: 118px; flex: none; border-bottom: 1px solid var(--line); }
    .season-line .warn { stroke: rgba(255, 92, 108, .35); stroke-dasharray: 4 4; }
    .season-line .gate { fill: rgba(139, 124, 255, .28); }
    .season-line .week { stroke: var(--accent); stroke-width: 2; }
    .season-line .pt { fill: var(--accent); stroke: #121a2c; stroke-width: 3; }
    .moves { display: flex; flex-direction: column; }
    .mv { display: grid; grid-template-columns: 40px minmax(0, 1fr) auto; gap: 10px; align-items: center; padding: 7px 2px;
      border-bottom: 1px solid var(--line); font-size: 13px; }
    .mv:last-child { border-bottom: 0; }
    .mv em { font: 800 15px var(--heading); font-style: normal; text-align: right; color: var(--faint); }
    .mv em.up { color: var(--good); } .mv em.dn { color: var(--danger); }
    .mv b { display: block; font: 700 14.5px var(--heading); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .mv small { display: block; color: var(--faint); font-size: 12px; }
    .mv .d { color: var(--faint); font-size: 12px; white-space: nowrap; }

    .mid { display: flex; flex-direction: column; gap: 10px; min-height: 0; }
    .hdr { display: flex; align-items: center; gap: 10px; }
    .hdr .muted { font-size: 12.5px; color: var(--faint); }
    .asks { display: flex; flex-direction: column; gap: 10px; overflow: auto; min-height: 0; padding: 2px; }
    .ob { display: grid; grid-template-columns: auto minmax(0, 1fr) auto; gap: 12px; align-items: center; padding: 12px 14px;
      border-radius: 14px; background: rgba(0, 0, 0, .22); border: 1px solid var(--line); color: inherit; font: inherit; text-align: left; cursor: pointer; }
    .ob b { display: block; font: 700 17px var(--heading); }
    .ob small { display: block; color: var(--faint); font-size: 12.5px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .ob .st { font: 700 13px var(--heading); text-align: right; white-space: nowrap; }
    .ob.on { border-color: rgba(245, 184, 61, .45); }
    .ob:focus { outline: none; border-color: var(--accent); background: rgba(245, 184, 61, .1); box-shadow: 0 0 0 1px var(--accent) inset; }
    .pri { width: 8px; height: 38px; border-radius: 4px; }
    .pips { display: flex; gap: 3px; flex: none; }
    .pips i { width: 14px; height: 8px; border-radius: 2px; background: rgba(255, 255, 255, .08); }

    .detail { gap: 14px; }
    .detail .tag { display: flex; align-items: center; gap: 10px; }
    .pill { font: 700 11px var(--body-font); letter-spacing: .06em; padding: 3px 10px; border-radius: 999px; text-transform: uppercase; }
    .pill.hot { background: var(--accent); color: var(--accent-ink); }
    .pill.info { background: rgba(90, 169, 255, .16); color: var(--info); }
    .pill.mute { background: rgba(255, 255, 255, .08); color: var(--muted); }
    .pill.bad { background: var(--danger-soft); color: var(--danger); }
    .pill.fan { background: var(--purple-soft); color: #B3A8FF; }
    .detail h4 { margin: 0; font: 800 30px/1.1 var(--heading); }
    .said { margin: 0; font-size: 14px; line-height: 1.5; color: var(--muted); }
    .facts { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 10px; }
    .facts div { padding: 10px 12px; border-radius: 12px; background: rgba(0, 0, 0, .25); border: 1px solid var(--line); min-width: 0; }
    .facts small { display: block; color: var(--faint); font-size: 11px; letter-spacing: .08em; text-transform: uppercase; }
    .facts b { display: block; font: 800 22px/1.2 var(--heading); margin-top: 2px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .box { display: flex; gap: 12px; padding: 12px 14px; border-radius: 12px; background: rgba(0, 0, 0, .25); border: 1px solid var(--line); }
    .box .rule { width: 4px; border-radius: 2px; flex: none; background: var(--line-strong); }
    .box .rule.good { background: var(--good); } .box .rule.bad { background: var(--danger); }
    .box b { display: block; font: 600 11px var(--body-font); color: var(--faint); letter-spacing: .06em; text-transform: uppercase; }
    .box small { display: block; margin-top: 3px; font-size: 14px; color: var(--muted); line-height: 1.45; }
    .detail .note { margin-top: auto; }
    kbd { min-width: 20px; height: 20px; padding: 0 4px; box-sizing: border-box; border-radius: 50%; display: inline-grid; place-items: center;
      font: 800 10px var(--heading); background: var(--accent); color: var(--accent-ink); }
    .go { align-self: flex-start; display: inline-flex; align-items: center; gap: 8px; padding: 8px 14px; border-radius: 12px;
      background: var(--fill); border: 1px solid var(--line-strong); color: var(--text); font: 600 13px var(--body-font); cursor: pointer; }
    .go:hover { border-color: var(--accent-line); }
    .detail .go { margin-top: auto; }
    .detail .note + .go { margin-top: 0; }
    .talk ::ng-deep .choice:focus { outline: none; border-color: var(--accent); background: var(--accent-soft); box-shadow: 0 0 0 1px var(--accent) inset; }

    .wants { list-style: none; margin: 0; padding: 0; display: flex; flex-direction: column; gap: 6px; }
    .wants li { padding: 8px 10px; border: 1px solid var(--line); border-left-width: 3px; border-radius: 8px;
      background: var(--inset); display: flex; flex-direction: column; gap: 2px; }
    .wants li.good { border-left-color: var(--good); }
    .wants li.bad { border-left-color: var(--danger); }
    .wants li span { font-size: 12.5px; color: var(--muted); }

    @media (max-width: 1200px) { .bd { grid-template-columns: minmax(0, 1fr); } }
  `,
})
export class ClubSupportPage extends CareerPage {
  protected override readonly tabs = ['The crowd', 'Who wants a word', 'The club behind the team'];
  protected override readonly hints = '▲ ▼ The list · ◀ ▶ The season · A Ticket price · Y His profile or Staff';
  private readonly router = inject(Router);
  protected readonly money = money;
  protected readonly ordinal = ordinal;
  protected readonly confidenceColour = confidenceColour;
  protected readonly listKey = listKey;
  protected readonly FANS = FANS;
  protected readonly FANS_TEXT = FANS_TEXT;

  protected readonly club = signal<ClubView | null>(null);
  protected readonly fans = signal<FansView | null>(null);
  protected readonly talks = signal<ConversationsView | null>(null);
  protected readonly staff = signal<StaffRoleView[]>([]);
  /** The training ground, medical and the ground (CareerGame.Facilities). */
  protected readonly facs = signal<FacilitiesView | null>(null);
  private readonly dialog = inject(MatDialog);
  protected readonly squad = signal<SquadRow[]>([]);
  protected readonly busy = signal(false);

  /** The row of the crowd's list you are on, the conversation, the facility. */
  protected readonly rowId = signal<string | null>(null);
  protected readonly talkId = signal<number | null>(null);
  protected readonly facKey = signal<string | null>(null);
  /** Walking the season line with ◀ ▶: which of its points. */
  protected readonly walking = signal(false);
  protected readonly at = signal(0);
  /** Stepping the ticket: what it would be. */
  protected readonly pricing = signal(false);
  protected readonly price = signal<number | null>(null);

  protected readonly crowd = (n: number) => n.toLocaleString('en-GB');
  protected upper(s: string) { return s ? s[0].toUpperCase() + s.slice(1) : s; }

  // ---------------------------------------------------------------- the crowd

  protected readonly rows = computed<CrowdRow[]>(() => {
    const f = this.fans();
    if (!f) return [];
    return [
      { id: 'ticket', kind: 'ticket' },
      ...(f.favourites ?? []).map(p => ({ id: 'fav' + p.playerId, kind: 'favourite' as const, playerId: p.playerId, name: p.name, why: p.why })),
      ...(f.onHim ?? []).map(p => ({ id: 'on' + p.playerId, kind: 'onhim' as const, playerId: p.playerId, name: p.name, since: p.since, form: p.form, line: p.line })),
      ...f.wants.map((w, i) => ({ id: 'want' + i, kind: 'want' as const, text: w.text, detail: w.detail, done: w.done })),
    ];
  });
  protected readonly shown = computed(() => this.rows().find(r => r.id === this.rowId()) ?? this.rows()[0] ?? null);

  /** The season's moves, oldest first, as the line is drawn. */
  private readonly history = computed(() => this.fans()?.history ?? []);

  /** Newest first, as the list reads; the weekly drift is in the line but not worth a row. */
  protected readonly moves = computed(() => {
    const h = this.history();
    return h.map((m, i) => ({ m, before: i > 0 ? h[i - 1].confidence : null }))
      .filter(x => x.m.cause !== 'week')
      .reverse()
      .map(({ m, before }) => ({
        date: m.date,
        value: m.confidence.toFixed(0),
        up: before === null || Math.round(m.confidence) === Math.round(before) ? null : m.confidence > before,
        what: m.detail ?? this.causeName(m.cause),
        why: this.moveWhy(m.cause, m.date),
      }));
  });

  protected readonly line = computed(() => {
    const h = this.history();
    const f = this.fans();
    if (!f || h.length < 2) return null;
    const t = (d: string) => new Date(d + 'T12:00:00').getTime();
    const from = t(h[0].date);
    const to = Math.max(t(h[h.length - 1].date), from + 1);
    const x = (d: string) => 6 + ((t(d) - from) / (to - from)) * 348;
    const y = (v: number) => 6 + 70 - ((Math.max(40, v) - 40) / 60) * 70;
    const points = h.map(m => `${x(m.date).toFixed(1)},${y(m.confidence).toFixed(1)}`).join(' ');
    const gates = f.gates.filter(g => t(g.date) >= from).map(g => ({ x: x(g.date), h: g.fill * 0.36 }));
    const p = h[Math.min(this.at(), h.length - 1)];
    return { points, gates, warn: y(35).toFixed(1), at: p ? { x: x(p.date), y: y(p.confidence) } : null };
  });
  protected readonly point = computed(() => this.history()[this.at()] ?? null);

  protected readonly moodLine = computed(() => {
    const f = this.fans();
    const h = this.history();
    if (!f) return '';
    const first = h[0];
    const since = first ? new Date(first.date + 'T12:00:00').toLocaleDateString('en-GB', { month: 'long' }) : null;
    const moved = first ? Math.round(f.confidence - first.confidence) : 0;
    const trend = !since ? '' : moved > 0 ? `Up ${moved} since ${since}. ` : moved < 0 ? `Down ${-moved} since ${since}. ` : `Where it was in ${since}. `;
    const last = f.gates[0];
    const gate = last ? `${this.crowd(last.crowd)} came to ${last.opponent}; the ground holds ${this.crowd(f.capacity)}.` : `The ground holds ${this.crowd(f.capacity)}.`;
    return trend + gate;
  });

  protected ticketRead(f: FansView) {
    return f.ticket > f.going ? { label: 'Over the rate', colour: 'var(--danger)' }
      : f.ticket < f.going ? { label: 'Under the rate', colour: 'var(--good)' }
      : { label: 'At the rate', colour: 'var(--muted)' };
  }

  protected readonly ladder = computed(() => (this.fans()?.prices ?? []).map(p => p.ticket));
  /** The two prices either side of the one you are on. */
  protected readonly near = computed(() => {
    const ps = this.fans()?.prices ?? [];
    const i = Math.max(0, ps.findIndex(p => p.ticket === this.price()));
    const from = Math.max(0, Math.min(ps.length - 5, i - 2));
    return ps.slice(from, from + 5);
  });
  protected readonly priceRead = computed(() => (this.fans()?.prices ?? []).find(p => p.ticket === this.price())?.read ?? null);
  protected readonly assistant = computed(() => this.talks()?.open[0]?.assistant ?? this.talks()?.recent[0]?.assistant ?? 'Your assistant');
  protected fill(crowd: number) {
    const cap = this.fans()?.capacity ?? 0;
    return cap ? Math.round((crowd / cap) * 100) : 0;
  }

  protected player(id: number) { return this.squad().find(p => p.id === id) ?? null; }
  protected playerLine(id: number) {
    const p = this.player(id);
    return p ? `${p.position}, ${p.age} · ` : '';
  }
  protected gateOn(date: string) { return this.fans()?.gates.find(g => g.date === date) ?? null; }

  protected causeName(cause: string) {
    return cause === 'match' ? 'A result' : cause === 'week' ? 'The week' : cause === 'price' ? 'The ticket'
      : cause === 'departure' ? 'A departure' : cause === 'signing' ? 'A signing' : cause === 'word' ? 'Something you said' : 'The mood';
  }
  /** Under a result, who was there to see it; under anything else, what kind of thing moved them. */
  private moveWhy(cause: string, date: string) {
    const g = cause === 'match' ? this.gateOn(date) : null;
    if (g) return `${this.crowd(g.crowd)} there, ${g.fill}% full`;
    return cause === 'match' ? '' : cause === 'price' ? 'what you charge' : cause === 'departure' ? 'one of theirs left'
      : cause === 'signing' ? 'a new man in' : cause === 'word' ? 'what you said in public' : '';
  }

  protected focus(id: string) {
    this.rowId.set(id);
    this.walking.set(false);
    if (id !== 'ticket') this.pricing.set(false);
  }

  /** A click only picks the row: it is shown in full beside the list, and nothing opens. */
  protected pickRow(id: string) {
    this.focus(id);
  }

  protected rowKey(e: KeyboardEvent) {
    if (listKey(e)) return;
    // A on the ticket changes it, in place; on anything else A does nothing (Y opens a player)
    if (e.key === 'Enter' || e.key === ' ') {
      e.preventDefault();
      if (this.shown()?.kind === 'ticket') this.startPricing();
      return;
    }
    if (e.key === 'ArrowLeft' || e.key === 'ArrowRight') {
      if (this.history().length < 2) return;
      e.preventDefault();
      this.walking.set(true);
      this.at.set(this.history().length - 1);
      (document.querySelector('.board-screen [data-season]') as HTMLElement | null)?.focus();
    }
  }

  protected seasonKey(e: KeyboardEvent) {
    const n = this.history().length;
    if (e.key === 'ArrowLeft' || e.key === 'ArrowRight') {
      e.preventDefault();
      this.at.set(Math.max(0, Math.min(n - 1, this.at() + (e.key === 'ArrowLeft' ? -1 : 1))));
    } else if (e.key === 'ArrowUp' || e.key === 'ArrowDown' || e.key === 'Escape') {
      e.preventDefault();
      e.stopPropagation();
      this.walking.set(false);
      padFocus(`.board-screen [data-row="${this.shown()?.id ?? 'ticket'}"]`, { take: true });
    }
  }

  protected startPricing() {
    const f = this.fans();
    if (!f) return;
    this.price.set(f.ticket);
    this.pricing.set(true);
    requestAnimationFrame(() => padFocus('.board-screen .price .stepper', { take: true }));
  }

  protected priceKey(e: KeyboardEvent) {
    if (e.key === 'Enter') { e.preventDefault(); void this.setPrice(); }
    else if (e.key === 'Escape') { e.preventDefault(); e.stopPropagation(); this.stopPricing(); }
    else if (e.key === 'ArrowUp' || e.key === 'ArrowDown') { e.preventDefault(); e.stopPropagation(); }
  }

  private stopPricing() {
    this.pricing.set(false);
    padFocus('.board-screen [data-row="ticket"]', { take: true });
  }

  /** Sets what a ticket costs. They notice being gouged far more than being given a discount. */
  protected async setPrice() {
    const p = this.price();
    const f = this.fans();
    if (p === null || !f || this.busy()) return;
    if (p === f.ticket) { this.stopPricing(); return; }
    this.busy.set(true);
    try {
      await this.notify.guard(async () => {
        const r = await this.api.setTicketPrice(Math.round(p));
        this.notify.info(r.message);
        await this.load();
      });
    } finally {
      this.busy.set(false);
      this.stopPricing();
    }
  }

  // ---------------------------------------------------------------- who wants a word

  protected readonly talkRows = computed<ConversationView[]>(() => {
    const t = this.talks();
    return t ? [...t.open, ...t.recent] : [];
  });
  protected readonly talk = computed(() => this.talkRows().find(v => v.id === this.talkId()) ?? this.talkRows()[0] ?? null);

  protected whoName(v: ConversationView) {
    return v.who === 'press' ? 'The press' : v.who === 'board' ? 'The board' : 'A player';
  }

  protected talkKey(e: KeyboardEvent) {
    if (listKey(e)) return;
    if (e.key === 'ArrowRight' && this.talk()?.choices.length) {
      e.preventDefault();
      padFocus('.board-screen .talk .choice', { take: true });
    }
  }

  protected answerKey(e: KeyboardEvent) {
    const here = e.target as HTMLElement;
    if (!here.classList.contains('choice')) return;
    const all = Array.from(document.querySelectorAll<HTMLElement>('.board-screen .talk .choice'));
    const i = all.indexOf(here);
    if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
      e.preventDefault();
      e.stopPropagation();
      all[Math.max(0, Math.min(all.length - 1, i + (e.key === 'ArrowDown' ? 1 : -1)))]?.focus();
    } else if (e.key === 'ArrowLeft' || e.key === 'Escape') {
      e.preventDefault();
      e.stopPropagation();
      padFocus(`.board-screen [data-talk="${this.talk()?.id}"]`, { take: true });
    }
  }

  protected pledgeState(status: string) {
    return status === 'open' ? 'Still to come' : status === 'kept' ? 'Kept' : status === 'broken' ? 'Broken' : 'No longer yours to keep';
  }

  // ---------------------------------------------------------------- the club behind the team

  /**
   * What stands behind the team. The career has no stadium or training-ground levels, so what is
   * shown is what it does have: the staff you employ, at the quality they are, and the ground.
   */
  protected readonly facilities = computed(() => {
    const pips = (q: number) => Math.max(1, Math.min(5, Math.round(q / 20)));
    const colour = (level: number) => level >= 4 ? '#3DD9C1' : level === 3 ? '#F5B83D' : '#FFA27A';
    const rows: { key: string; sub: string; level: number; colour: string; role: StaffRoleView | null; facility?: FacilityView; kind?: string }[] = this.staff().map(r => {
      const level = pips(r.quality);
      return { key: r.title, sub: `${r.have} of ${r.have + r.room} · quality ${Math.round(r.quality)}`, level, colour: colour(level), role: r };
    });
    for (const x of this.facs()?.facilities ?? []) {
      const level = pips(x.rating);
      const vs = x.rating - x.standing;
      rows.push({ key: x.name, sub: `rating ${x.rating} · ${vs === 0 ? 'as a club your size' : (vs > 0 ? '+' : '') + vs + ' on a club your size'}`,
        level, colour: colour(level), role: null, facility: x, kind: x.kind });
    }
    const f = this.club()?.finances;
    if (f) {
      const level = pips(Math.min(100, (f.stadium / 60000) * 100));
      const seats = this.facs()?.seats ?? f.stadium;
      rows.push({ key: 'The ground', sub: `${seats.toLocaleString('en-GB')} seats · ${money(f.ticket)} a ticket`, level, colour: colour(level), role: null, kind: 'ground' });
    }
    return rows;
  });
  protected readonly facility = computed(() => this.facilities().find(f => f.key === this.facKey()) ?? this.facilities()[0] ?? null);

  protected facilityKey(e: KeyboardEvent) {
    if (e.key === 'Enter') { const f = this.facility(); if (f && !f.role) { e.preventDefault(); void this.openFacility(f); return; } }
    listKey(e);
  }

  /** The training ground, medical or the ground: its popup, and the screen read again if anything changed. */
  protected async openFacility(f: { role: StaffRoleView | null; kind?: string }) {
    const view = this.facs();
    if (f.role || !f.kind || !view) return;
    const ref = openCareerDialog(this.dialog, FacilityDialog, { view, kind: f.kind } satisfies FacilityData);
    if (await firstValue(ref.afterClosed())) await this.notify.guard(() => this.load());
  }
  /**
   * Y: the page behind the row you are on — the player's profile, or Staff. A row itself only
   * shows itself in full beside the list; leaving the screen is always this separate button.
   */
  protected override readonly hasSecondary = true;
  protected override secondary() {
    if (this.tab() === 0) {
      const r = this.shown();
      if (r && (r.kind === 'favourite' || r.kind === 'onhim')) void this.router.navigate(['/squad/player', r.playerId]);
    } else if (this.tab() === 2 && this.facility()?.role) {
      void this.router.navigate(['/staff']);
    }
  }

  // ---------------------------------------------------------------- the screen

  protected override selectTab(i: number) {
    this.tab.set(i);
    this.walking.set(false);
    this.pricing.set(false);
    const first = i === 0 ? '[data-row]' : i === 1 ? '[data-talk]' : '[data-fac]';
    requestAnimationFrame(() => padFocus(`.board-screen ${first}`, { take: true }));
  }

  protected async load() {
    const [club, fans, talks, staff, squad] = await Promise.all([
      this.api.club(), this.api.fans(), this.api.conversations().catch(() => null), this.api.staff().catch(() => null),
      this.api.squad().catch(() => [] as SquadRow[]),
    ]);
    this.facs.set(await this.api.facilities().catch(() => null));
    this.staff.set(staff?.roles ?? []);
    this.club.set(club);
    this.talks.set(talks);
    this.fans.set(fans);
    this.squad.set(squad);
    padFocus('.board-screen [data-row], .board-screen [data-talk], .board-screen [data-fac]');
  }

  protected shortDate(iso: string) {
    return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { day: 'numeric', month: 'short' });
  }
  protected longDate(iso: string) {
    return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { day: 'numeric', month: 'long', year: 'numeric' });
  }
  protected year(iso: string) {
    return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { month: 'short', year: 'numeric' });
  }
  protected ringFill(v: number) {
    return `conic-gradient(${FANS} 0 ${v}%, rgba(255,255,255,.08) ${v}% 100%)`;
  }
}
