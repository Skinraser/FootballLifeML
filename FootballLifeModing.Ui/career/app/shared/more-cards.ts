import { Component, computed, effect, inject, input, output, signal, untracked } from '@angular/core';
import { NgTemplateOutlet } from '@angular/common';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { Notify } from '@ui/core/notify';
import { Crest } from '@ui/shared/crest';
import { CareerApi } from '../core/career-api';
import { CareerState } from '../core/career-state';
import { money, shortDay } from '../core/format';
import { CardClub, CardMood, ConversationView, JobOffer, Message, MessageCard } from '../core/models';
import { Conversation } from './conversation';
import { CARD_STYLES } from './card-styles';
import { confirm } from './dialogs';

type Of<K extends MessageCard['card']> = Extract<MessageCard, { card: K }>;

/** The kinds of card this component draws; message-card.ts draws the rest. */
export const MORE_CARDS: string[] = [
  'award', 'awards', 'job', 'dressing', 'move', 'people', 'objectives', 'season', 'movement', 'press', 'talk', 'pledge', 'scout', 'staff', 'prize', 'reputation', 'manager', 'crowd', 'windfall',
];

const ordinal = (n: number) => {
  const s = ['th', 'st', 'nd', 'rd'], v = n % 100;
  return n + (s[(v - 20) % 10] || s[v] || s[0]);
};

/** What each stage of a job is called on its card. */
const JOB_STAGES: Record<Of<'job'>['stage'], [string, string]> = {
  approach: ['Wants to talk', 'info'], offered: ['Job offered', 'win'], refused: ['Turned down', 'bad'], withdrawn: ['Offer withdrawn', 'bad'],
  filled: ['Job filled', 'draw'], appointed: ['New job', 'win'], resigned: ['Resigned', 'warn'], sacked: ['Sacked', 'bad'], 'not-renewed': ['Not renewed', 'warn'],
  blocked: ['Held to contract', 'warn'], expired: ['Contract ended', 'info'], 'contract-offer': ['New contract offered', 'win'],
  'contract-better': ['Offer improved', 'win'], 'contract-withdrawn': ['Offer withdrawn', 'bad'], 'contract-wait': ['Wait for the summer', 'warn'],
  'contract-run': ['Not renewing', 'bad'], 'contract-remind': ['Waiting on you', 'warn'], 'contract-relegation': ['Clause triggered', 'bad'],
};

/** What each stage of a move is called on its card. */
const MOVE_STAGES: Record<Of<'move'>['stage'], [string, string]> = {
  signed: ['Signed', 'win'], sold: ['Sold', 'info'], released: ['Released', 'warn'], loanIn: ['Loan in', 'win'], loanOut: ['Loan out', 'info'],
  recalled: ['Recalled', 'info'], loanRefused: ['Loan refused', 'bad'], rejected: ['Bid rejected', 'bad'], countered: ['Counter-offer', 'warn'],
  talksOff: ['Talks off', 'bad'], declined: ['Turned you down', 'bad'], lost: ['Signed elsewhere', 'bad'], renewWants: ['Wants more', 'warn'],
  renewed: ['New contract', 'win'], promoted: ['First contract', 'win'], youthReleased: ['Released', 'warn'],
};

const DRESSING_STAGES: Record<Of<'dressing'>['stage'], [string, string]> = {
  unhappy: ['Unhappy', 'bad'], asked: ['Asked to leave', 'bad'], granted: ['Free to leave', 'info'], staying: ['Told he stays', 'warn'],
  promised: ['Your word', 'purple'], kept: ['Word kept', 'win'], broken: ['Word broken', 'bad'],
};

/** The one figure a message row shows for the cards this component draws. */
export function moreChipOf(d: MessageCard): { lead: string; strong: string; tail?: string; down?: boolean } | null {
  switch (d.card) {
    case 'award': return d.player ? { lead: d.award, strong: d.player.name, tail: d.rating.toFixed(2) }
      : d.world?.length ? { lead: 'Around the world', strong: `${d.world.length}`, tail: d.world.length === 1 ? 'league' : 'leagues' } : null;
    case 'awards': return d.items[0] ? { lead: d.items[0].award, strong: d.items[0].player?.name ?? '' }
      : d.title ? { lead: 'Team of the week', strong: `${d.yours ?? 0}`, tail: 'of yours' } : null;
    case 'job': return d.until && (d.stage === 'approach' || d.stage === 'offered')
      ? { lead: 'Answer by', strong: shortDay(d.until) } : { lead: '', strong: JOB_STAGES[d.stage][0] };
    case 'dressing': return d.players.length > 1
      ? { lead: '', strong: `${d.players.length} players`, tail: DRESSING_STAGES[d.stage][0].toLowerCase() }
      : { lead: DRESSING_STAGES[d.stage][0], strong: `${d.players[0]?.morale ?? ''}`, tail: 'morale' };
    case 'move': return d.fee > 0 ? { lead: MOVE_STAGES[d.stage][0], strong: money(d.fee) }
      : d.wage > 0 ? { lead: MOVE_STAGES[d.stage][0], strong: money(d.wage), tail: 'a week' } : { lead: '', strong: MOVE_STAGES[d.stage][0] };
    case 'people': {
      if (d.tone === 'dev') {
        const up = d.players.filter(p => (p.change ?? 0) > 0).length, down = d.players.length - up;
        return { lead: 'Improved', strong: `${up}`, tail: down ? `${down} declined` : undefined };
      }
      return { lead: '', strong: `${d.players.length}`, tail: d.players.length === 1 ? 'player' : 'players' };
    }
    case 'objectives': return { lead: '', strong: `${d.items.length}`, tail: d.items.length === 1 ? 'objective' : 'objectives' };
    case 'season': return { lead: 'Finished', strong: ordinal(d.place), tail: `${d.points} pts` };
    case 'movement': return d.yours
      ? { lead: d.yours.up ? 'Up to' : 'Down to', strong: d.yours.to, down: !d.yours.up }
      : { lead: '', strong: `${d.countries.reduce((n, c) => n + c.moves.length, 0)}`, tail: 'clubs moved' };
    case 'press': return d.answered ? { lead: 'You said', strong: d.answered } : null;
    case 'talk': return d.said ? { lead: 'You said', strong: d.said.length > 34 ? d.said.slice(0, 32) + '…' : d.said }
      : { lead: d.from, strong: 'Your answer?' };
    case 'pledge': return { lead: d.to === 'fans' ? 'The supporters' : 'The board', strong: d.kept ? 'Word kept' : 'Word broken', down: !d.kept };
    case 'scout': return d.competition
      ? { lead: '', strong: `${d.found}`, tail: 'players watched' }
      : { lead: d.players[0]?.player?.name ?? '', strong: d.players[0]?.reads ?? '' };
    case 'staff': return { lead: d.role, strong: `${d.quality}` };
    case 'prize': return { lead: '', strong: money(d.amount), tail: `${ordinal(d.place)} place` };
    case 'crowd': return { lead: d.up ? 'Warmer' : d.down ? 'Cooler' : 'Mood', strong: d.mood, tail: d.crowds.length ? `${d.crowds.length} home` : undefined, down: d.down };
    case 'windfall': return { lead: 'To transfers', strong: money(d.transfers), tail: d.weekly ? `+${money(d.weekly)}/wk wages` : undefined };
    case 'reputation': return { lead: 'Reputation', strong: `${d.to}`, tail: d.to === d.from ? 'holds' : `${d.to > d.from ? '+' : ''}${d.to - d.from}`, down: d.to < d.from };
    case 'manager': return { lead: '', strong: d.why };
    default: return null;
  }
}

/**
 * The second half of the inbox's cards: awards, jobs, the dressing room, your own transfers,
 * lists of players, the board's objectives and the season's end, promotion, the press, scouting,
 * staff, prize money and reputation. Drawn inside fl-message-card, which owns the text under it.
 * A job offer, a player asking to leave and a question from the press, the board or a player are
 * answered here while still open.
 */
@Component({
  selector: 'fl-more-cards',
  imports: [Conversation, Crest, MatButtonModule, NgTemplateOutlet],
  template: `
    @if (award(); as x) {
      @if (x.player; as p) {
        <div class="panel-in gold-line">
          <small class="caps gold-l">{{ x.award }} · {{ x.period }}</small>
          <ng-container [ngTemplateOutlet]="person" [ngTemplateOutletContext]="{ p, club: x.club }" />
        </div>
        <div class="mc-tiles four">
          <div class="mc-tile gold"><small>Average rating</small><b class="h">{{ x.rating.toFixed(2) }}</b></div>
          <div class="mc-tile"><small>Matches</small><b class="h">{{ x.apps }}</b></div>
          <div class="mc-tile"><small>Goals</small><b class="h">{{ x.goals }}</b></div>
          <div class="mc-tile"><small>Assists</small><b class="h">{{ x.assists }}</b></div>
        </div>
      }
      @if (x.weekPlaces) {
        <div class="mc-tile">
          <small>Your men in the month's teams of the week</small>
          <b class="h sm">{{ x.weekPlaces }} {{ x.weekPlaces === 1 ? 'place' : 'places' }}</b>
          <small>@for (w of x.weekWho ?? []; track w.name; let last = $last) { {{ w.name }} {{ w.times }}@if (!last) { · } }</small>
        </div>
      }
      @if (x.world?.length) {
        <div class="panel-in">
          <small class="caps">Players of the month around the world · {{ x.period }}</small>
          <table class="world">
            @for (w of x.world; track w.competitionId) {
              <tr>
                <td class="lg">{{ w.league }}<small>{{ w.country }}</small></td>
                <td><span class="crest-line"><fl-crest kind="clubs" [id]="w.club.id" [name]="w.club.name" style="--crest-size: 14px" />
                  <b>{{ w.player?.name }}</b></span><small>{{ w.player?.pos }} · {{ w.club.name }}</small></td>
                <td class="num"><b class="h">{{ w.rating.toFixed(2) }}</b></td>
                <td class="num">{{ w.apps }} apps · {{ w.goals }} g · {{ w.assists }} a</td>
              </tr>
            }
          </table>
        </div>
      }
    }

    @if (awards(); as x) {
      <div class="grid2">
        @for (a of x.items; track a.award; let first = $first) {
          <div class="mc-tile" [class.gold]="first">
            <small>{{ a.award }}</small>
            <div class="mc-row"><span class="face h">{{ initials(a.player?.name ?? '?') }}</span>
              <div class="grow"><b class="h sm">{{ a.player?.name }}</b>
                <small class="crest-line"><fl-crest kind="clubs" [id]="a.club.id" [name]="a.club.name" style="--crest-size: 14px" />{{ a.club.name }}</small></div>
              <b class="h val">{{ a.value }}</b></div>
          </div>
        }
      </div>
      @if (x.team.length) {
        <div class="pitch">
          <small class="caps">{{ x.title ?? 'Team of the season' }}</small>
          @for (line of teamLines(x); track line.line) {
            <div class="pitch-line">
              @for (p of line.players; track $index) {
                <div class="pitch-man"><span class="pos h">{{ p.position }}@if (p.rating) { · {{ p.rating.toFixed(1) }} }</span><b>{{ p.player?.name }}</b>
                  <small class="crest-line"><fl-crest kind="clubs" [id]="p.club.id" [name]="p.club.name" style="--crest-size: 12px" />{{ p.club.name }}</small></div>
              }
            </div>
          }
        </div>
      }
    }

    @if (job(); as x) {
      <div class="panel-in mc-row hero">
        <fl-crest kind="clubs" [id]="x.club.id" [name]="x.club.name" style="--crest-size: 64px" />
        <div class="grow"><b class="h">{{ x.club.name }}</b><small>{{ x.job === 'nation' ? 'National team' : where(x.club) }}</small></div>
        <span class="pill" [class]="'pill ' + jobStage(x)[1]">{{ jobStage(x)[0] }}</span>
      </div>
      @if (x.stage === 'approach' || x.stage === 'offered' || x.stage === 'refused') {
        <div class="panel-in">
          <div class="meter-head"><span>The job</span><span>{{ x.standing > x.yours + 5 ? 'A step up from any job you have held'
            : x.standing < x.yours - 10 ? 'A step down from jobs you have held' : 'About the level of jobs you have held' }}</span></div>
        </div>
      }
      @if (x.reason) { <div class="mc-note"><span>{{ capital(x.reason) }}.</span></div> }
      @if (x.why) { <div class="mc-note bad"><span>{{ capital(x.why) }}</span></div> }
      @if (x.until && (x.stage === 'approach' || x.stage === 'offered')) {
        <div class="mc-tiles two">
          <div class="mc-tile"><small>Answer by</small><b class="h">{{ short(x.until) }}</b>
            @if (liveJob()) { <small class="warn">{{ left(x.until) }}</small> } @else { <small>Closed</small> }</div>
          <div class="mc-tile"><small>The job</small><b class="h">{{ x.job === 'nation' ? 'Manager of the country' : 'First-team manager' }}</b></div>
        </div>
      }
      @if (x.stage.startsWith('contract-') && x.why) {
        <div class="mc-tiles two">
          <div class="mc-tile"><small>Your contract ends</small><b class="h">{{ x.why }}</b></div>
          <div class="mc-tile"><small>Answer on</small><b class="h">Jobs · Your career</b></div>
        </div>
      }
    }

    @if (dressing(); as x) {
      <div class="list">
        @for (row of x.players; track $index) {
          <div class="panel-in">
            <div class="mc-row">
              <span class="face h">{{ initials(row.player?.name ?? '?') }}</span>
              <div class="grow"><b class="h sm">{{ row.player?.name }}</b><small>{{ row.player?.pos }} · {{ row.player?.age }} · {{ capital(row.person) }}</small></div>
              <span class="pill" [class]="'pill ' + moodTone(row)">{{ capital(row.mood) }}</span>
            </div>
            <div class="mc-tiles two tight">
              <div>
                <div class="meter-head"><span>Morale</span><b>{{ row.morale }}</b></div>
                <div class="track mark"><i [style.width.%]="row.morale" [style.background]="row.morale < 30 ? 'var(--danger)' : row.morale < 44 ? 'var(--warning)' : 'var(--good)'"></i><em style="left: 30%"></em></div>
              </div>
              <div>
                <div class="meter-head"><span>Minutes played</span><span>he expects {{ round(row.expected * 100) }}%</span></div>
                <div class="track mark"><i [style.width.%]="min(100, row.share * 100)" [style.background]="row.share < row.expected * 0.8 ? 'var(--warning)' : 'var(--accent)'"></i><em [style.left.%]="row.expected * 100"></em></div>
              </div>
            </div>
          </div>
        }
      </div>
      @if (x.promise; as w) {
        <div class="panel-in purple-line">
          <div class="mc-row between"><small class="caps">Your word</small><span class="pill" [class]="'pill ' + dressingStage(x)[1]">{{ dressingStage(x)[0] }}</span></div>
          <b class="h sm">{{ w.kind === 'sell' ? 'He can go in the next window' : 'He will play as much as his standing expects' }}</b>
          <div class="steps">
            <div><i style="background: var(--purple)"></i><b>{{ short(w.made) }}</b><span>Promised</span></div>
            <div><i [style.background]="x.stage === 'broken' ? 'var(--danger)' : x.stage === 'kept' ? 'var(--win)' : 'var(--faint)'"></i><b>{{ short(w.due) }}</b><span>{{ x.stage === 'kept' ? 'Kept' : x.stage === 'broken' ? 'Broken' : 'Falls due' }}</span></div>
          </div>
        </div>
      } @else if (x.stage !== 'unhappy' && x.stage !== 'asked') {
        <div class="mc-note" [class.bad]="x.stage === 'staying'"><span>{{ dressingStage(x)[0] }}{{ x.stage === 'granted' ? ': the club will listen to offers for him.' : ': he has been told no, with no promise.' }}</span></div>
      }
    }

    @if (move(); as x) {
      <div class="duel">
        <div class="side">
          @if (x.from; as f) { <fl-crest kind="clubs" [id]="f.id" [name]="f.name" style="--crest-size: 46px" /><div><b class="h">{{ f.name }}</b><small>{{ where(f) }}</small></div> }
          @else { <span class="nobody h">{{ x.stage === 'promoted' ? 'U' : 'FA' }}</span><div><b class="h">{{ x.stage === 'promoted' ? 'Academy' : x.stage.startsWith('renew') ? 'His contract' : 'Free agent' }}</b></div> }
        </div>
        <svg class="arrow" width="56" height="16" viewBox="0 0 56 16" fill="none" stroke="currentColor" stroke-width="1.6" aria-hidden="true"><path d="M2 8h52M48 2l6 6-6 6"></path></svg>
        <div class="side right">
          @if (x.to; as t) { <div><b class="h">{{ t.name }}</b><small>{{ where(t) }}</small></div><fl-crest kind="clubs" [id]="t.id" [name]="t.name" style="--crest-size: 46px" /> }
          @else { <div><b class="h">Free agent</b><small>Leaves the club</small></div><span class="nobody h">FA</span> }
        </div>
      </div>
      @if (x.player; as p) { <ng-container [ngTemplateOutlet]="person" [ngTemplateOutletContext]="{ p, tag: moveStage(x)[0], tone: moveStage(x)[1] }" /> }
      @if (moveTiles(x).length) {
        <div class="mc-tiles three">
          @for (t of moveTiles(x); track t.label) {
            <div class="mc-tile" [class]="'mc-tile ' + t.tone"><small>{{ t.label }}</small><b class="h">{{ t.value }}@if (t.unit) {<small> {{ t.unit }}</small>}</b></div>
          }
        </div>
      }
    }

    @if (people(); as x) {
      <div class="list">
        @for (r of x.players; track $index) {
          <div class="mc-tile mc-row">
            <span class="face h">{{ initials(r.player.name) }}</span>
            <div class="grow"><b class="h sm">{{ r.player.name }}</b>
              <small class="crest-line">{{ r.player.pos }} · {{ r.player.age }}@if (r.player.level) { · Level {{ r.player.level }}}
                @if (r.club; as c) { · <fl-crest kind="clubs" [id]="c.id" [name]="c.name" style="--crest-size: 14px" />{{ c.name }} }</small></div>
            @if (r.change !== null) { <b class="h change" [class.up]="r.change > 0" [class.down]="r.change < 0">{{ r.change > 0 ? '+' : '' }}{{ r.change }}</b> }
            @if (r.note) { <span class="pill" [class]="'pill ' + peopleTone(x)">{{ capital(r.note) }}</span> }
          </div>
        }
      </div>
    }

    @if (objectives(); as x) {
      @if (x.was) { <div class="mc-note"><span>Was: <s>{{ x.was }}</s></span></div> }
      <div class="list">
        @for (o of x.items; track $index) {
          <div class="panel-in" [class.gold-line]="o.kind === 'league'">
            <small class="caps">{{ o.name }}</small>
            <b class="h sm">{{ o.text }}</b>
            @if (o.detail) { <p class="line">{{ o.detail }}</p> }
          </div>
        }
      </div>
      @if (x.transferBudget !== null) { <div class="mc-tiles two"><div class="mc-tile blue"><small>Transfer budget</small><b class="h">{{ money(x.transferBudget) }}</b></div></div> }
    }

    @if (season(); as x) {
      <div class="board">
        <div class="mc-row between wrap">
          <div><small class="caps">{{ x.group ?? 'Final position' }}</small>
            <div class="mc-row base"><b class="h huge">{{ ordinal(x.place) }}</b><span class="faint">of {{ x.of }}</span></div></div>
          @if (x.move; as mv) { <span class="pill" [class.win]="mv.up" [class.bad]="!mv.up">{{ mv.up ? 'Promoted to ' : 'Relegated to ' }}{{ mv.to }}</span> }
          @else { <span class="pill" [class.win]="x.place <= x.target" [class.bad]="x.place > x.target">{{ x.place <= x.target ? 'Target met' : 'Target missed' }}</span> }
        </div>
        <div class="record">
          <div><b class="h">{{ x.points }}</b><small>Points</small></div>
          <div><b class="h">{{ x.won }}–{{ x.drawn }}–{{ x.lost }}</b><small>Won–drawn–lost</small></div>
          <div><b class="h">{{ x.goalsFor }}:{{ x.goalsAgainst }}</b><small>Goals</small></div>
          <div><b class="h">{{ ordinal(x.target) }}</b><small>Board's target</small></div>
        </div>
      </div>
      <div class="mc-tiles two">
        <div class="mc-tile mc-row"><fl-crest kind="clubs" [id]="x.champion.id" [name]="x.champion.name" style="--crest-size: 36px" />
          <div class="grow"><small>Champions</small><b class="h sm">{{ x.champion.name }}</b></div><b class="h val">{{ x.championPoints }} pts</b></div>
        <div class="mc-tile purple-line">
          <div class="meter-head"><span>Board confidence</span>
            @if (x.confidence !== x.confidenceWas) { <span [class.up]="x.confidence > x.confidenceWas" [class.down]="x.confidence < x.confidenceWas">{{ x.confidence > x.confidenceWas ? '▲' : '▼' }} {{ abs(x.confidence - x.confidenceWas) }}</span> }</div>
          <b class="h">{{ x.confidence }}</b>
          <div class="track thin"><i [style.width.%]="x.confidence" style="background: var(--purple)"></i></div>
        </div>
      </div>
      @if (x.objectives.length) {
        <div class="list">
          @for (o of x.objectives; track $index) {
            <div class="mc-tile mc-row">
              <div class="grow"><small>{{ o.name }}</small><b class="sm-b">{{ o.text }}</b>@if (o.result) {<small>{{ o.result }}</small>}</div>
              <span class="pill" [class.win]="o.outcome === 'met'" [class.bad]="o.outcome === 'missed'">{{ o.outcome === 'met' ? 'Met' : o.outcome === 'missed' ? 'Missed' : o.outcome === 'superseded' ? 'Replaced' : 'Open' }}</span>
            </div>
          }
        </div>
      }
      @if (x.pledges?.length) {
        <div class="list">
          @for (w of x.pledges; track $index) {
            <div class="mc-tile mc-row">
              <div class="grow"><small>Your word · {{ w.to === 'fans' ? 'the supporters' : 'the board' }}</small><b class="sm-b">You said you would {{ w.detail }}.</b>
                @if (w.reactions.length) {<small>{{ w.reactions.join(' ') }}</small>}</div>
              <span class="pill" [class.win]="w.kept" [class.bad]="!w.kept">{{ w.kept ? 'Kept' : 'Broken' }}</span>
            </div>
          }
        </div>
      }
    }

    @if (movement(); as x) {
      @if (x.yours; as y) {
        <div class="panel-in mc-row hero" [class.up-line]="y.up" [class.down-line]="!y.up">
          <fl-crest kind="clubs" [id]="y.club.id" [name]="y.club.name" style="--crest-size: 64px" />
          <div class="grow"><small class="caps">{{ y.up ? 'Promoted' : 'Relegated' }}</small><b class="h">{{ y.club.name }}</b>
            <small>{{ y.from }} <span [class.up]="y.up" [class.down]="!y.up">{{ y.up ? '▲' : '▼' }}</span> {{ y.to }}</small></div>
        </div>
        @if (y.why) { <div class="mc-note"><span>{{ capital(y.why) }}.</span></div> }
      }
      @for (c of x.countries; track c.country) {
        <div class="panel-in">
          <small class="caps">{{ c.country || 'Promotion and relegation' }}</small>
          @for (mv of c.moves; track mv.club.id) {
            <div class="mc-row move-row">
              <span class="h arrow-tag" [class.up]="mv.up" [class.down]="!mv.up">{{ mv.up ? '▲' : '▼' }}</span>
              <fl-crest kind="clubs" [id]="mv.club.id" [name]="mv.club.name" style="--crest-size: 20px" />
              <b class="grow">{{ mv.club.name }}</b><small>{{ mv.from }} → {{ mv.to }}</small>
            </div>
          }
        </div>
      }
    }

    @if (press(); as x) {
      <div class="quote">
        <small class="caps">{{ x.about ? 'About ' + x.about : 'The press' }}</small>
        <p class="h">“{{ x.question ?? '…' }}”</p>
      </div>
      @if (x.answered) {
        <div class="panel-in"><small class="caps">You said</small><b class="h sm">{{ x.answered }}</b>
          @if (x.printed) { <small>{{ x.printed }}</small> }</div>
      } @else {
        <div class="mc-note"><span>This one has gone: the press stopped waiting for an answer.</span></div>
      }
    }

    <!-- a question from the press, the board or a player (docs/conversations.md) -->
    @if (talk(); as x) {
      @if (liveTalk(); as live) {
        <fl-conversation [view]="live" (answered)="talked($event)" />
      } @else {
        <div class="quote">
          <small class="caps">{{ x.from }}{{ x.about && x.who !== 'player' ? ' · ' + x.about : '' }}</small>
          <p class="h">“{{ x.question }}”</p>
        </div>
        @if (x.said) {
          <div class="panel-in">
            <small class="caps">You said</small><b class="h sm">“{{ x.said }}”</b>
            @if (x.printed && x.who === 'press') { <small>{{ x.printed }}</small> }
          </div>
          @if (x.reactions.length) { <ul class="reactions">@for (r of x.reactions; track $index) { <li>{{ r }}</li> }</ul> }
          @if (x.pledge) { <div class="mc-note"><span>You are held to it: <b>{{ x.pledge }}</b></span></div> }
        } @else if (talkGone()) {
          <div class="mc-note"><span>This one has gone: they stopped waiting for an answer.</span></div>
        }
      }
    }

    @if (pledge(); as x) {
      <div class="panel-in" [class.up-line]="x.kept" [class.down-line]="!x.kept">
        <small class="caps">{{ x.kept ? 'Word kept' : 'Word broken' }} · {{ x.to === 'fans' ? 'the supporters' : 'the board' }}</small>
        <b class="h sm">You said you would {{ x.detail }}.</b>
        @if (x.quote) { <small>Your words, {{ short(x.made) }}: “{{ x.quote }}”</small> }
      </div>
      @if (x.reactions.length) { <ul class="reactions">@for (r of x.reactions; track $index) { <li>{{ r }}</li> }</ul> }
    }

    @if (scout(); as x) {
      <div class="mc-row between"><small class="caps">{{ x.scout }}{{ x.competition ? ' · ' + x.competition : '' }}</small>
        @if (x.competition) { <small>{{ x.found }} player{{ x.found === 1 ? '' : 's' }} watched</small> }</div>
      @if (x.competition && !x.players.length) { <div class="mc-note"><span>Nobody you did not already know about.</span></div> }
      <div class="list">
        @for (r of x.players; track $index) {
          <div class="mc-tile mc-row">
            <span class="face h">{{ initials(r.player?.name ?? '?') }}</span>
            <div class="grow"><b class="h sm">{{ r.player?.name }}</b><small>{{ r.player?.pos }} · {{ r.player?.age }}{{ r.player?.nation ? ' · ' + r.player?.nation : '' }}</small></div>
            <span class="pill info">{{ capital(r.known) }}</span>
            <div class="level"><b class="h">{{ r.reads }}</b><small>Level</small></div>
          </div>
        }
      </div>
    }

    @if (staff(); as x) {
      <div class="panel-in mc-row person">
        <span class="face h big-face">{{ initials(x.name) }}</span>
        <div class="grow"><b class="h">{{ x.name }}</b><small>{{ x.role }}</small></div>
        <span class="pill" [class.win]="x.stage === 'joined'" [class.warn]="x.stage === 'left'">{{ x.stage === 'joined' ? 'Joins' : 'Leaves' }}</span>
        <div class="level"><b class="h">{{ x.quality }}</b><small>Quality</small></div>
      </div>
      <div class="mc-tiles two">
        <div class="mc-tile"><small>Wages</small><b class="h">{{ money(x.wage) }}<small> a week</small></b></div>
        @if (x.cost) { <div class="mc-tile bad"><small>Paying him off</small><b class="h">{{ money(x.cost) }}</b></div> }
      </div>
    }

    @if (managerMove(); as x) {
      <div class="panel-in mc-row person">
        <span class="face h big-face">{{ initials(x.name) }}</span>
        <div class="grow"><b class="h">{{ x.name }}</b><small>{{ [x.nation, x.age, x.stage === 'first' ? 'first job' : null].filter(present).join(' · ') }}</small></div>
        <span class="pill" [class.win]="x.stage === 'appointed' || x.stage === 'first'" [class.bad]="x.stage === 'sacked'">{{ MANAGER_STAGES[x.stage] }}</span>
        <fl-crest kind="clubs" [id]="x.club.id" [name]="x.club.name" style="--crest-size: 40px" />
      </div>
      <div class="mc-tiles two">
        <div class="mc-tile"><small>His style</small><b class="h">{{ x.style }} · {{ x.formation }}</b></div>
        <div class="mc-tile"><small>{{ x.stage === 'sacked' || x.stage === 'retired' ? 'Leaves' : 'Takes over' }}</small><b class="h">{{ x.club.name }}</b></div>
        @if (x.asPlayer) { <div class="mc-tile"><small>As a player</small><b class="h">{{ x.asPlayer }}</b></div> }
        @if (x.forYou) { <div class="mc-tile"><small>For you</small><b class="h">{{ x.forYou }}</b></div> }
      </div>
    }

    @if (prize(); as x) {
      <div class="mc-tiles two">
        <div class="mc-tile gold"><small>Prize money</small><b class="h">{{ money(x.amount) }}</b><small>{{ x.competition }} · {{ x.season }}</small></div>
        <div class="mc-tile"><small>Finished</small><b class="h">{{ ordinal(x.place) }}<small> of {{ x.of }}</small></b>
          <div class="track thin"><i [style.width.%]="(x.of - x.place + 1) / x.of * 100" style="background: var(--accent)"></i></div></div>
      </div>
    }

    @if (crowd(); as x) {
      <div class="mc-tiles three">
        <div class="mc-tile"><small>{{ x.month }}</small><b class="h">{{ x.mood }}</b><small>{{ x.up || x.down ? 'was ' + x.was : 'as it was' }}</small></div>
        @if (x.crowds.length) {
          <div class="mc-tile"><small>Home crowds</small><b class="h">{{ avgCrowd(x).toLocaleString('en-GB') }}</b><small>{{ x.crowds.length }} {{ x.crowds.length === 1 ? 'match' : 'matches' }}{{ x.soldOut ? ' · ' + x.soldOut + ' sold out' : '' }}</small></div>
          <div class="mc-tile" [class.gold]="x.taken >= x.planned"><small>The gate</small><b class="h">{{ money(x.taken) }}</b><small>the club planned on {{ money(x.planned) }}</small></div>
        }
      </div>
      @if (x.moves.length) {
        <div class="panel-in">
          <small class="caps">What moved them</small>
          @for (m of x.moves; track m.what) { <div class="mc-row small"><span [class.up]="m.up" [class.down]="!m.up">{{ m.up ? '▲' : '▼' }}</span><span>{{ m.what }}</span></div> }
        </div>
      }
      @if (x.wants.length || x.onHim.length) {
        <div class="panel-in">
          <small class="caps">What they want</small>
          @for (w of x.wants; track w.text) { <div class="mc-row small"><span [class.up]="w.done === true" [class.down]="w.done === false">{{ w.done === true ? '✓' : w.done === false ? '✗' : '·' }}</span><span>{{ w.text }}</span></div> }
          @if (x.onHim.length) { <div class="mc-row small"><span class="down">!</span><span>They are on {{ x.onHim.join(' and ') }}</span></div> }
        </div>
      }
    }

    @if (windfall(); as x) {
      <div class="mc-tiles three">
        <div class="mc-tile gold"><small>Beyond the plan</small><b class="h">{{ money(x.amount) }}</b><small>{{ x.month }}</small></div>
        <div class="mc-tile"><small>To transfers</small><b class="h">{{ money(x.transfers) }}</b>@if (x.weekly) { <small>and {{ money(x.weekly) }} a week for wages</small> }</div>
        <div class="mc-tile"><small>Kept in the bank</small><b class="h">{{ money(x.kept) }}</b></div>
      </div>
    }

    @if (reputation(); as x) {
      <div class="panel-in mc-row">
        <fl-crest kind="clubs" [id]="x.team.id" [name]="x.team.name" style="--crest-size: 46px" />
        <div class="grow"><small class="caps">{{ x.campaign }}</small><b class="h sm">{{ x.team.name }}</b></div>
        <div class="rep"><b class="h faint">{{ x.from }}</b><span [class.up]="x.to > x.from" [class.down]="x.to < x.from">{{ x.to > x.from ? '▲' : x.to < x.from ? '▼' : '=' }}</span><b class="h">{{ x.to }}</b></div>
      </div>
      <div class="panel-in">
        <div class="meter-head"><span>Your reputation</span><span>the campaign was worth about <b>{{ x.standing }}</b></span></div>
        <div class="track mark"><i [style.width.%]="x.to" style="background: var(--accent)"></i><em [style.left.%]="x.standing"></em></div>
      </div>
    }

    @if (actions(); as a) {
      <div class="mc-actions">
        @if (a === 'job') {
          <button matButton="outlined" class="danger" (click)="answerJob(false)">Turn them down</button>
          <button matButton="filled" (click)="answerJob(true)">Take the job</button>
        } @else if (a === 'request') {
          <button matButton="outlined" class="danger" (click)="answerRequest('no')">Tell him no</button>
          <button matButton="outlined" (click)="answerRequest('playing_time')">Promise him minutes</button>
          <button matButton="outlined" (click)="answerRequest('sell')">Promise a move</button>
          <button matButton="filled" (click)="answerRequest('go')">Let him go</button>
        }
      </div>
    }

    <ng-template #person let-p="p" let-tag="tag" let-tone="tone" let-club="club">
      <div class="panel-in mc-row person">
        <span class="face h big-face">{{ initials(p.name) }}</span>
        <div class="grow"><b class="h">{{ p.name }}</b>
          <small class="crest-line">{{ p.pos }} · {{ p.age }}{{ p.nation ? ' · ' + p.nation : '' }}
            @if (club) { · <fl-crest kind="clubs" [id]="club.id" [name]="club.name" style="--crest-size: 14px" />{{ club.name }} }</small></div>
        @if (tag) { <span class="pill" [class]="'pill ' + (tone ?? 'bad')">{{ tag }}</span> }
        @if (p.level) { <div class="level"><b class="h">{{ p.level }}</b><small>Level</small></div> }
      </div>
    </ng-template>
  `,
  styles: [CARD_STYLES, `
    :host { display: contents; }
    .mc-tiles.four { grid-template-columns: repeat(auto-fit, minmax(120px, 1fr)); }
    .mc-tiles.tight { gap: 16px; margin-top: 4px; }
    .caps.gold-l { color: var(--accent); }
    .val { font-size: 18px; white-space: nowrap; }
    .sm-b { display: block; font-size: 14px; }
    .hero b.h { font-size: 24px; }
    .wrap { flex-wrap: wrap; }
    .crest-line { display: inline-flex; align-items: center; gap: 5px; flex-wrap: wrap; }
    small.crest-line { display: flex; }
    .nobody { display: grid; place-items: center; width: 46px; height: 46px; border-radius: 12px; background: var(--fill); color: var(--faint); font-size: 14px; flex: none; }
    .versus { display: grid; grid-template-columns: 44px minmax(0, 1fr) 36px; gap: 8px 12px; align-items: center; font-size: 13px; color: var(--muted); }
    .versus b { text-align: right; font-size: 17px; }
    .track.mark { overflow: visible; }
    .track.mark em { position: absolute; top: -4px; width: 2px; height: 16px; margin-left: -1px; background: var(--text); }
    .change { font-size: 22px; min-width: 40px; text-align: right; }
    .pitch { display: flex; flex-direction: column; gap: 10px; padding: 16px 18px; border-radius: 14px;
      background: linear-gradient(180deg, rgba(43, 182, 115, .10), rgba(43, 182, 115, .04)); border: 1px solid rgba(43, 182, 115, .25); }
    .pitch-line { display: flex; justify-content: space-around; gap: 8px; }
    .pitch-man { flex: 1 1 0; min-width: 0; max-width: 170px; display: flex; flex-direction: column; align-items: center; gap: 3px; text-align: center; font-size: 13px; }
    .pitch-man small.crest-line { justify-content: center; }
    .pitch-man .pos { padding: 0 8px; font-size: 11px; }
    .world { width: 100%; border-collapse: collapse; margin-top: 6px; }
    .world td { padding: 6px 6px; border-top: 1px solid rgba(255, 255, 255, .05); font-size: 13px; color: var(--muted); vertical-align: top; }
    .world td small { display: block; font-size: 11px; color: var(--faint); }
    .world .lg { color: var(--text); width: 30%; }
    .world .num { text-align: right; white-space: nowrap; }
    .record { display: grid; grid-template-columns: repeat(auto-fit, minmax(110px, 1fr)); gap: 12px; margin-top: 16px; padding-top: 14px; border-top: 1px solid var(--row-line); }
    .record b { font-size: 24px; }
    .up-line { border-color: rgba(43, 182, 115, .45); background: rgba(43, 182, 115, .08); }
    .down-line { border-color: rgba(255, 92, 108, .45); background: var(--danger-soft); }
    .move-row { gap: 10px; padding: 6px 0; border-top: 1px solid var(--row-line); font-size: 14px; }
    .move-row small { white-space: nowrap; }
    .arrow-tag { width: 18px; text-align: center; }
    .quote { padding: 20px 22px; border-radius: 14px; background: var(--inset); border-left: 4px solid var(--accent); }
    .quote p { margin: 8px 0 0; font-size: 22px; line-height: 1.3; }
    .effects { display: flex; flex-wrap: wrap; gap: 14px; font-size: 13px; color: var(--faint); }
    .effects b { color: var(--text); margin-left: 4px; }
    .answer { display: flex; flex-direction: column; gap: 6px; align-items: flex-start; padding: 14px 16px; border-radius: 12px; cursor: pointer;
      background: var(--fill); border: 1px solid var(--line); color: var(--text); text-align: left; font: inherit; }
    .answer:hover { border-color: var(--accent-line); background: var(--accent-soft); }
    .rep { display: flex; align-items: baseline; gap: 10px; } .rep b { font-size: 30px; }
    s { color: var(--faint); }
    .reactions { margin: 0; padding-left: 18px; display: flex; flex-direction: column; gap: 4px; font-size: 13px; line-height: 1.45; }
  `],
})
export class MoreCards {
  private readonly api = inject(CareerApi);
  private readonly state = inject(CareerState);
  private readonly notify = inject(Notify);
  private readonly dialog = inject(MatDialog);

  readonly message = input.required<Message>();
  readonly answered = output<void>();

  protected readonly money = money;
  protected readonly abs = Math.abs;
  protected readonly min = Math.min;
  protected readonly round = Math.round;
  protected readonly ordinal = ordinal;

  private readonly data = computed(() => this.message().data ?? null);
  private pick<K extends MessageCard['card']>(k: K) { return computed(() => (this.data()?.card === k ? this.data() as Of<K> : null)); }
  protected readonly award = this.pick('award');
  protected readonly awards = this.pick('awards');
  protected readonly job = this.pick('job');
  protected readonly dressing = this.pick('dressing');
  protected readonly move = this.pick('move');
  protected readonly people = this.pick('people');
  protected readonly objectives = this.pick('objectives');
  protected readonly season = this.pick('season');
  protected readonly movement = this.pick('movement');
  protected readonly press = this.pick('press');
  protected readonly talk = this.pick('talk');
  protected readonly pledge = this.pick('pledge');
  protected readonly scout = this.pick('scout');
  protected readonly staff = this.pick('staff');
  protected readonly managerMove = this.pick('manager');
  protected readonly MANAGER_STAGES: Record<string, string> = { appointed: 'Appointed', first: 'First job', sacked: 'Sacked', retired: 'Retires' };
  protected readonly present = (x: unknown) => x !== null && x !== undefined && x !== '';
  protected readonly prize = this.pick('prize');
  protected readonly crowd = this.pick('crowd');
  protected readonly windfall = this.pick('windfall');
  protected avgCrowd(x: Of<'crowd'>) { return x.crowds.length ? Math.round(x.crowds.reduce((a, g) => a + g.crowd, 0) / x.crowds.length) : 0; }
  protected readonly reputation = this.pick('reputation');

  /** The offer, the request or the question as it stands now: answered on the card only while still open. */
  protected readonly liveJob = signal<JobOffer | null>(null);
  private readonly liveRequest = signal<number | null>(null);
  protected readonly liveTalk = signal<ConversationView | null>(null);
  /** The question was looked up and is no longer open: answered somewhere else, or lapsed. */
  protected readonly talkGone = signal(false);
  protected readonly actions = computed(() => this.liveJob() ? 'job' : this.liveRequest() ? 'request' : null);

  constructor() {
    effect(() => {
      const d = this.data();
      this.state.version();
      untracked(() => void this.loadLive(d));
    });
  }

  private async loadLive(d: MessageCard | null) {
    this.liveJob.set(null);
    this.liveRequest.set(null);
    this.liveTalk.set(null);
    this.talkGone.set(false);
    if (d?.card === 'job' && d.offerId && (d.stage === 'approach' || d.stage === 'offered')) {
      const jobs = await this.api.jobs().catch(() => null);
      if (this.data() === d) this.liveJob.set(jobs?.talking.find(o => o.id === d.offerId && o.kind === 'approach') ?? null);
    } else if (d?.card === 'dressing' && d.stage === 'asked' && d.players[0]?.player) {
      const id = d.players[0].player.id;
      const room = await this.api.dressingRoom().catch(() => null);
      if (this.data() === d) this.liveRequest.set(room?.players.some(p => p.id === id && p.asked) ? id : null);
    } else if (d?.card === 'talk' && !d.said) {
      const t = await this.api.conversation(d.talkId).catch(() => null);
      if (this.data() !== d) return;
      // open: answered here; answered elsewhere: what came of it; lapsed: said so
      if (t && (t.choices.length || t.said)) this.liveTalk.set(t);
      else this.talkGone.set(true);
    }
  }

  protected async answerJob(take: boolean) {
    const o = this.liveJob();
    if (!o) return;
    if (take) {
      const yes = await confirm(this.dialog, {
        title: `Take the ${o.club} job?`,
        text: o.job === 'nation'
          ? `You become manager of ${o.club} alongside your club job. Any other talks you are in end today.`
          : `You leave your club today and take over at ${o.club}. Any other talks you are in end today.`,
        confirm: 'Take the job', cancel: 'Think about it',
      });
      if (!yes) return;
    }
    await this.notify.guard(async () => {
      this.notify.info((take ? await this.api.acceptJob(o.id) : await this.api.declineJob(o.id)).message);
      this.answered.emit();
      await this.state.changed();
    });
  }

  protected async answerRequest(answer: 'go' | 'no' | 'playing_time' | 'sell') {
    const id = this.liveRequest();
    if (!id) return;
    await this.notify.guard(async () => {
      const done = answer === 'go' ? await this.api.grantRequest(id)
        : await this.api.refuseRequest(id, answer === 'no' ? undefined : answer);
      this.notify.info(done.message);
      this.answered.emit();
      await this.state.changed();
    });
  }

  protected talked(done: ConversationView) {
    this.liveTalk.set(done);
    this.answered.emit();
  }

  // ---- small sums the templates need ----

  protected jobStage(x: Of<'job'>) { return JOB_STAGES[x.stage]; }
  protected moveStage(x: Of<'move'>) { return MOVE_STAGES[x.stage]; }
  protected dressingStage(x: Of<'dressing'>) { return DRESSING_STAGES[x.stage]; }

  protected moveTiles(x: Of<'move'>) {
    const t: { label: string; value: string; unit?: string; tone: string }[] = [];
    if (x.fee > 0) t.push({ label: x.stage === 'rejected' || x.stage === 'countered' || x.stage === 'talksOff' ? 'You offered' : 'Fee', value: money(x.fee), tone: 'blue' });
    else if (x.stage === 'signed' && x.from) t.push({ label: 'Fee', value: 'Free', tone: 'blue' });
    if (x.asking) t.push({ label: x.stage === 'renewWants' ? 'He wants' : 'They want', value: money(x.asking), unit: x.stage === 'renewWants' ? 'a week' : undefined, tone: 'bad' });
    if (x.wage > 0) t.push({ label: x.stage === 'renewWants' ? 'You offered' : 'Wages', value: money(x.wage), unit: 'a week', tone: '' });
    if (x.wageShare !== null) t.push({ label: x.stage === 'loanIn' ? 'You pay of his wages' : 'They pay of his wages', value: `${x.wageShare}%`, tone: 'good' });
    if (x.until) t.push({ label: 'Until', value: this.withYear(x.until), tone: '' });
    if (x.cost > 0) t.push({ label: 'Paying him off', value: money(x.cost), tone: 'bad' });
    return t;
  }

  protected teamLines(x: Of<'awards'>) {
    return ['FWD', 'MID', 'DEF', 'GK']
      .map(line => ({ line, players: x.team.filter(p => p.line === line) }))
      .filter(l => l.players.length);
  }

  protected moodTone(r: CardMood) { return r.morale < 30 ? 'bad' : r.morale < 44 ? 'warn' : r.morale >= 72 ? 'win' : 'draw'; }
  protected peopleTone(x: Of<'people'>) { return x.tone === 'bad' ? 'bad' : x.tone === 'warn' ? 'warn' : x.tone === 'good' ? 'win' : 'draw'; }

  protected where(c: CardClub) { return [c.league, c.country].filter(Boolean).join(', ') || 'Club'; }
  protected initials(name: string) {
    const w = name.split(/\s+/).filter(Boolean);
    return (w.length > 1 ? w[0][0] + w[w.length - 1][0] : (w[0] ?? '?').slice(0, 2)).toUpperCase();
  }
  protected short(iso: string) { return iso ? shortDay(iso) : ''; }
  protected withYear(iso: string) {
    return iso ? new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { day: 'numeric', month: 'short', year: 'numeric' }) : '';
  }
  protected left(iso: string) {
    const today = this.state.info()?.date ?? this.message().date;
    const n = Math.round((new Date(iso + 'T12:00:00').getTime() - new Date(today + 'T12:00:00').getTime()) / 86_400_000);
    return n <= 0 ? 'today' : n === 1 ? '1 day left' : `${n} days left`;
  }
  protected capital(s: string) { return s ? s[0].toUpperCase() + s.slice(1) : s; }
}
