import { Component, computed, effect, inject, input, output, signal, untracked } from '@angular/core';
import { NgTemplateOutlet } from '@angular/common';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { Router } from '@angular/router';
import { Notify } from '@ui/core/notify';
import { Crest } from '@ui/shared/crest';
import { CareerApi } from '../core/career-api';
import { CareerState } from '../core/career-state';
import { money, shortDay } from '../core/format';
import { CardClub, LoanRequest, Message, MessageCard, OfferView, PlayerCard, SentOffer } from '../core/models';
import { confirm } from './dialogs';
import { inParts } from './deal-terms';
import { haggleBid } from './price-talks';
import { PlayerActions } from './player-actions';
import { openSentOffer } from './sent-offer';
import { CARD_STYLES } from './card-styles';
import { MoreCards, MORE_CARDS, moreChipOf } from './more-cards';
import { NewsCards, NEWS_CARDS, newsChipOf } from './news-cards';

type Of<K extends MessageCard['card']> = Extract<MessageCard, { card: K }>;

/** The one figure a message row in the list shows beside its subject, or null for none. */
export function chipOf(m: Message): { lead: string; strong: string; tail?: string; down?: boolean } | null {
  const d = m.data;
  if (!d) return null;
  switch (d.card) {
    case 'bid': return { lead: '', strong: money(d.fee), tail: `of ${money(d.value)} value` };
    case 'loan': return { lead: 'Pay', strong: `${d.wageShare}%`, tail: 'of his wages' };
    case 'match': return d.best ? { lead: 'Best player', strong: `${d.best.name} ${d.best.rating.toFixed(1)}` } : null;
    case 'history': return d.items[0] ? { lead: '', strong: d.items[0].text.length > 40 ? d.items[0].text.slice(0, 38) + '…' : d.items[0].text } : null;
    case 'confidence': return { lead: 'Confidence', strong: `${d.confidence}`, tail: d.mood };
    case 'medical': {
      const ban = d.players.find(p => p.banned > 0);
      if (ban && d.players.length === 1) return { lead: 'Misses', strong: ban.banned === 1 ? 'next match' : `${ban.banned} matches` };
      if (d.players.every(p => p.fit)) return { lead: 'Fit again', strong: d.players.length === 1 ? d.players[0].player?.name ?? '1 player' : `${d.players.length} players` };
      return { lead: d.players.length > 1 ? 'Longest out' : 'Out', strong: `${Math.max(...d.players.map(p => p.days))} days` };
    }
    case 'finance': return { lead: 'Balance', strong: money(d.balance) };
    case 'circling': return { lead: 'Watched by', strong: d.clubs.length === 1 ? d.clubs[0].club.name : `${d.clubs.length} clubs`, tail: '' };
    case 'bids': { const on = d.clubs.filter(k => !k.gone); return on.length ? { lead: 'Best bid', strong: money(on[0].fee), tail: on.length === 1 ? on[0].club.name : `of ${on.length}` } : null; }
    case 'leaving': return { lead: 'Leaves for', strong: d.club.name, tail: 'on a free' };
    case 'clause': return { lead: 'Clause', strong: money(d.fee), tail: d.buyer.name };
    case 'suitor': return { lead: 'Leaves for', strong: d.suitor.name, tail: 'on a free' };
    case 'intake': return d.boys.length ? { lead: 'Best', strong: d.boys[0].name, tail: `could be ${d.boys[0].low}–${d.boys[0].high}` } : null;
    case 'draw': return { lead: d.yoursAtHome ? 'Home to' : 'Away at', strong: d.yoursAtHome ? d.away.name : d.home.name, tail: shortDay(d.date) };
    case 'results': return { lead: '', strong: `${d.items.length}`, tail: d.items.length === 1 ? 'result worth a look' : 'results worth a look' };
    case 'deals': return { lead: '', strong: `${d.deals.length}`, tail: d.deals.length === 1 ? 'signing' : 'signings' };
    case 'refusals': return { lead: '', strong: `${d.players.length}`, tail: 'turning down new deals' };
    case 'sponsor': return { lead: '', strong: `${d.slots.length} slot${d.slots.length === 1 ? '' : 's'}`, tail: `sign by ${shortDay(d.closes)}` };
    default: return moreChipOf(d) ?? newsChipOf(d);
  }
}

/** What a sponsor's shape is called on its card (Sponsorship.Kinds). */
const SHAPES: Record<string, [string, string]> = {
  flat: ['Safe', 'The same every season, whatever happens.'],
  bonus: ['Bets on you', 'Less up front, a good deal more for winning things.'],
  short: ['One year', 'Nearly all of it now, and back at the table next summer.'],
};

/**
 * A message as a card: the figures it is about (MessageView.Data) drawn for what they are — a
 * bid as the two clubs and the money, a result as its scoreboard, an injury as the days until he
 * is back — with the text under it. A message without figures is the text alone, as before.
 */
@Component({
  selector: 'fl-message-card',
  imports: [Crest, MatButtonModule, MoreCards, NewsCards, NgTemplateOutlet],
  template: `
    @let m = message();
    @if (bid(); as b) {
      <div class="duel">
        <div class="side">
          <fl-crest kind="clubs" [id]="b.buyer.id" [name]="b.buyer.name" style="--crest-size: 46px" />
          <div><b class="h">{{ b.buyer.name }}</b><small>Buying · {{ where(b.buyer) }}</small></div>
        </div>
        <svg class="arrow" width="56" height="16" viewBox="0 0 56 16" fill="none" stroke="currentColor" stroke-width="1.6" aria-hidden="true"><path d="M54 8H2M8 2 2 8l6 6"></path></svg>
        <div class="side right">
          <div><b class="h">{{ club() }}</b><small>You</small></div>
          <fl-crest kind="clubs" [id]="clubId()" [name]="club()" style="--crest-size: 46px" />
        </div>
      </div>
      @if (b.player; as p) { <ng-container [ngTemplateOutlet]="person" [ngTemplateOutletContext]="{ p }" /> }
      <div class="mc-tiles three">
        <div class="mc-tile blue"><small>{{ b.stage === 'raised' ? 'Raised to' : b.stage === 'withdrawn' ? 'Withdrawn at' : 'Their offer' }}</small><b class="h">{{ money(b.fee) }}</b></div>
        <div class="mc-tile"><small>{{ b.asking ? 'You are asking' : 'His value' }}</small><b class="h">{{ money(b.asking ?? b.value) }}</b></div>
        <div class="mc-tile"><small>Answer by</small><b class="h">{{ short(b.by) }}</b>
          @if (liveOffer()) { <small class="warn">{{ daysLeft(b.by) <= 0 ? 'today' : daysLeft(b.by) === 1 ? '1 day left' : daysLeft(b.by) + ' days left' }}</small> }
          @else { <small>Closed</small> }</div>
      </div>
      <div class="meter">
        <div class="meter-head"><span>Offer against {{ b.asking ? 'your price' : 'his value' }}</span><b>{{ pct(b.fee, b.asking ?? b.value) }}%</b></div>
        <div class="track"><i [style.width.%]="min(100, pct(b.fee, b.asking ?? b.value))" style="background: var(--info)"></i><em></em></div>
      </div>
    }

    @if (loan(); as l) {
      <div class="duel">
        <div class="side">
          <fl-crest kind="clubs" [id]="clubId()" [name]="club()" style="--crest-size: 46px" />
          <div><b class="h">{{ club() }}</b><small>You · lending</small></div>
        </div>
        <svg class="arrow" width="56" height="16" viewBox="0 0 56 16" fill="none" stroke="currentColor" stroke-width="1.6" aria-hidden="true"><path d="M2 8h52M48 2l6 6-6 6"></path></svg>
        <div class="side right">
          <div><b class="h">{{ l.club.name }}</b><small>{{ where(l.club) }}</small></div>
          <fl-crest kind="clubs" [id]="l.club.id" [name]="l.club.name" style="--crest-size: 46px" />
        </div>
      </div>
      @if (l.player; as p) { <ng-container [ngTemplateOutlet]="person" [ngTemplateOutletContext]="{ p }" /> }
      <div class="mc-tiles three">
        <div class="mc-tile"><small>Until</small><b class="h">End of season</b></div>
        <div class="mc-tile"><small>His wages</small><b class="h">{{ money(l.wage) }}<small> a week</small></b></div>
        <div class="mc-tile good"><small>{{ l.stage === 'improved' ? 'Now they pay' : 'They pay of his wages' }}</small><b class="h">{{ l.wageShare }}%</b>
          <div class="track thin"><i [style.width.%]="l.wageShare" style="background: var(--good)"></i></div></div>
      </div>
      @if (l.stage === 'withdrawn' || l.stage === 'expired') {
        <div class="mc-note bad"><span>{{ l.club.name }} have {{ l.stage === 'expired' ? 'stopped waiting' : 'withdrawn the request' }} and taken somebody else.</span></div>
      } @else {
        <div class="mc-note"><span>Answer by <b>{{ short(l.by) }}</b>, or they look elsewhere.</span></div>
      }
    }

    @if (match(); as x) {
      @if (x.competition) { <small class="caps">{{ x.competition }}{{ x.stage ? ' · ' + x.stage : '' }}</small> }
      <div class="board">
        <div class="mc-score">
          <div class="side"><fl-crest kind="clubs" [id]="x.home.id" [name]="x.home.name" style="--crest-size: 48px" /><b class="h">{{ x.home.name }}</b></div>
          <div class="result">
            <div class="h big">{{ x.homeGoals }}<span>–</span>{{ x.awayGoals }}</div>
            @if (x.homePens || x.awayPens) { <small>{{ x.homePens }}–{{ x.awayPens }} on penalties</small> }
            <span class="pill" [class]="'pill ' + outcome(x)">{{ outcome(x) === 'win' ? 'Win' : outcome(x) === 'draw' ? 'Draw' : 'Defeat' }}</span>
          </div>
          <div class="side right"><b class="h">{{ x.away.name }}</b><fl-crest kind="clubs" [id]="x.away.id" [name]="x.away.name" style="--crest-size: 48px" /></div>
        </div>
        @if (x.goals.length) {
          <div class="goals">
            <div>@for (g of homeGoals(x); track $index) { <span><b class="h">{{ g.minute }}'</b>{{ g.scorer ?? 'Own goal' }}@if (g.assist) {<em> · {{ g.assist }}</em>}</span> }</div>
            <div class="right">@for (g of awayGoals(x); track $index) { <span>@if (g.assist) {<em>{{ g.assist }} · </em>}{{ g.scorer ?? 'Own goal' }}<b class="h">{{ g.minute }}'</b></span> }</div>
          </div>
        }
      </div>
      @if (x.stats; as s) {
        <div class="stats">
          @for (row of statRows(s); track row.label) {
            <div class="stat">
              <b class="h">{{ row.h }}</b>
              <div class="track rtl"><i [style.width.%]="row.hp" [style.background]="x.yoursAtHome ? 'var(--accent)' : 'var(--draw)'"></i></div>
              <span>{{ row.label }}</span>
              <div class="track"><i [style.width.%]="100 - row.hp" [style.background]="x.yoursAtHome ? 'var(--draw)' : 'var(--accent)'"></i></div>
              <b class="h r">{{ row.a }}</b>
            </div>
          }
        </div>
      }
      @if (x.history?.length) {
        <div class="history">@for (n of x.history; track $index) { <span [class.bad]="!n.good"><i></i>{{ n.text }}</span> }</div>
      }
      <div class="mc-tiles two">
        @if (x.best; as p) {
          <div class="mc-tile gold mc-row">
            <span class="face h">{{ initials(p.name) }}</span>
            <div class="grow"><small>Player of the match</small><b class="h sm">{{ p.name }}</b>
              <small>{{ p.pos }}@if (p.goals) { · {{ p.goals }} goal{{ p.goals > 1 ? 's' : '' }}}@if (p.assists) { · {{ p.assists }} assist{{ p.assists > 1 ? 's' : '' }}}</small></div>
            <span class="rating h">{{ p.rating.toFixed(1) }}</span>
          </div>
        }
        <ng-container [ngTemplateOutlet]="confidenceTile" [ngTemplateOutletContext]="{ now: x.confidence, was: x.confidenceWas, mood: x.mood }" />
      </div>
    }

    @if (patience(); as x) {
      <div class="panel-in">
        <div class="mc-row end">
          <div class="grow"><small>Board confidence</small>
            <div class="mc-row base"><b class="h huge">{{ x.confidence }}</b>
              @if (confidenceTrail().length > 1) { <span class="down">▼ {{ confidenceTrail()[0].value - x.confidence }} over {{ confidenceTrail().length }} matches</span> }</div></div>
          <span class="pill warn">{{ x.mood }}</span>
        </div>
        @if (confidenceTrail().length > 1) {
          <svg class="trend" viewBox="0 0 600 140" preserveAspectRatio="none" role="img" [attr.aria-label]="'Board confidence after each match, ending at ' + x.confidence">
            <rect x="0" [attr.y]="y(x.warningBelow)" width="600" [attr.height]="140 - y(x.warningBelow)" fill="var(--danger-soft)"></rect>
            <polyline [attr.points]="trendPoints()" fill="none" stroke="var(--purple)" stroke-width="3" stroke-linejoin="round" stroke-linecap="round" vector-effect="non-scaling-stroke"></polyline>
          </svg>
          <div class="letters">@for (p of confidenceTrail(); track $index) { <span [class]="p.result">{{ p.result }}</span> }</div>
        }
      </div>
    }

    @if (medical(); as x) {
      <div class="list">
        @for (row of x.players; track $index) {
          <div class="panel-in">
            @if (row.player; as p) {
              <div class="mc-row">
                <span class="face h">{{ initials(p.name) }}</span>
                <div class="grow"><b class="h sm">{{ p.name }}</b><small>{{ p.pos }} · {{ p.age }} · Level {{ p.level }}</small></div>
                @if (row.fit) { <span class="pill win">Fit</span> } @else {
                <span class="pill" [class.bad]="row.days >= 21 || row.banned > 1" [class.warn]="row.days < 21 && row.banned <= 1">
                  {{ row.banned ? 'Banned' : row.days >= 21 ? 'Serious' : 'Minor' }}</span> }
              </div>
            }
            @if (row.fit) {
              <p class="line">Back in training and available to pick.</p>
            } @else if (row.banned) {
              <p class="line">Misses the next {{ row.banned === 1 ? 'match' : row.banned + ' matches' }}.</p>
            } @else {
              <div class="meter-head"><span>{{ row.what }}</span>@if (row.until) {<span>Back about <b>{{ short(row.until) }}</b></span>}</div>
              <div class="track"><i [style.width.%]="min(100, row.days / 60 * 100)" [style.background]="row.days >= 21 ? 'var(--danger)' : 'var(--warning)'"></i></div>
              <small>Out about {{ row.days }} day{{ row.days === 1 ? '' : 's' }}</small>
            }
          </div>
        }
      </div>
    }

    @if (finance(); as f) {
      <div class="mc-tiles split">
        <div class="panel-in">
          <small>Balance</small>
          <div class="mc-row base"><b class="h huge">{{ money(f.balance) }}</b>
            @if (balanceChange() !== null) { <span [class.down]="balanceChange()! < 0" [class.up]="balanceChange()! >= 0">{{ balanceChange()! < 0 ? '▼' : '▲' }} {{ money(abs(balanceChange()!)) }}</span> }</div>
          @if (balances().length > 1) {
            <div class="bars">
              @for (b of balances(); track $index; let last = $last) {
                <div class="bar-col"><small class="h">{{ money(b.balance) }}</small><i [style.height.%]="b.height" [class.now]="last"></i><small>{{ b.month.slice(0, 3) }}</small></div>
              }
            </div>
          }
        </div>
        <div class="list">
          <div class="mc-tile"><small>Transfer budget</small><b class="h">{{ money(f.transferBudget) }}</b></div>
          <div class="mc-tile">
            <div class="meter-head"><span>Wages a week</span><span>{{ pct(f.wages, f.wageBudget) }}% of budget</span></div>
            <b class="h">{{ money(f.wages) }} <small>of {{ money(f.wageBudget) }}</small></b>
            <div class="track thin"><i [style.width.%]="min(100, pct(f.wages, f.wageBudget))" [style.background]="f.wages > f.wageBudget ? 'var(--danger)' : 'var(--accent)'"></i></div>
          </div>
        </div>
      </div>
      <div class="panel-in">
        <small class="caps">This season so far</small>
        <div class="flow">
          <span>Taken</span><div class="track"><i [style.width.%]="share(f.taken, f)" style="background: var(--good)"></i></div><b class="h">{{ money(f.taken) }}</b>
          <span>Spent</span><div class="track"><i [style.width.%]="share(f.spent, f)" style="background: var(--danger)"></i></div><b class="h">{{ money(f.spent) }}</b>
        </div>
        <div class="mc-row between net"><span>Net</span><b class="h" [class.down]="f.taken < f.spent" [class.up]="f.taken >= f.spent">{{ f.taken < f.spent ? '−' : '+' }}{{ money(abs(f.taken - f.spent)) }}</b></div>
      </div>
    }

    @if (circling(); as s) {
      @if (s.player; as p) { <ng-container [ngTemplateOutlet]="person" [ngTemplateOutletContext]="{ p, tag: s.months + (s.months === 1 ? ' month left' : ' months left') }" /> }
      <div class="panel-in">
        <small class="caps">Clubs that could take him</small>
        @for (x of s.clubs; track x.club.id) {
          <div class="mc-row watching"><fl-crest kind="clubs" [id]="x.club.id" [name]="x.club.name" style="--crest-size: 36px" />
            <div class="grow"><b class="h">{{ x.club.name }}</b><small>{{ x.league }}</small></div><span>{{ x.starts ? 'he would start there' : 'he would be in the rotation' }}</span></div>
        }
      </div>
      <div class="panel-in"><small class="caps">What he says</small><span>{{ s.says }}</span></div>
      <div class="mc-tiles two">
        <div class="mc-tile good"><small>Sell him now</small><b class="h">≈ {{ money(s.now) }}</b><small>With {{ s.months }} month{{ s.months === 1 ? '' : 's' }} left on his contract</small></div>
        <div class="mc-tile bad"><small>Do nothing</small><b class="h">€0</b><small>He can leave for free on {{ long(s.ends) }}</small></div>
      </div>
    }

    @if (bids(); as s) {
      @if (s.player; as p) { <ng-container [ngTemplateOutlet]="person" [ngTemplateOutletContext]="{ p, tag: s.leaked ? 'In the papers since ' + short(s.leaked) : 'Their answers' }" /> }
      <div class="panel-in">
        <small class="caps">{{ s.stage === 'leak' ? 'Since you leaked it' : 'Since you told them' }}</small>
        @for (k of s.clubs; track k.club.id) {
          <div class="mc-row watching"><fl-crest kind="clubs" [id]="k.club.id" [name]="k.club.name" style="--crest-size: 36px" />
            <div class="grow"><b class="h">{{ k.club.name }}</b><small>{{ k.league }} · {{ k.gone ? (s.stage === 'leak' ? 'withdrew their bid' : 'stopped') : k.fresh ? 'new bid' : k.was ? 'raised their bid, from ' + money(k.was) : 'no change' }}</small></div>
            <span>{{ money(k.fee) }}</span></div>
        }
      </div>
      @if (s.stage === 'leak') {
        <div class="mc-tiles three">
          <div class="mc-tile"><small>He is worth</small><b class="h">{{ money(s.value) }}</b><small>as a fee today</small></div>
          <div class="mc-tile" [class.bad]="s.mind === 'hurt'"><small>{{ s.player?.name }}</small><b class="h">{{ s.mind === 'hurt' ? 'Hurt' : s.mind === 'tempted' ? 'Tempted' : 'Calm' }}</b>
            <small>{{ s.mind === 'hurt' ? 'he didn’t like being offered around' : s.mind === 'tempted' ? 'he would like a bigger club' : 'it hasn’t troubled him' }}</small></div>
          <div class="mc-tile" [class.bad]="s.fans === 'angry'"><small>The supporters</small><b class="h">{{ s.fans === 'angry' ? 'Unhappy' : 'Calm' }}</b>
            <small>{{ s.fans === 'angry' ? 'a favourite of theirs is being offered around' : 'he isn’t one of their favourites' }}</small></div>
        </div>
      }
    }

    @if (leaving(); as s) {
      @if (s.player; as p) { <ng-container [ngTemplateOutlet]="person" [ngTemplateOutletContext]="{ p, tag: 'Leaves ' + short(s.ends) }" /> }
      <div class="panel-in">
        <small class="caps">What he has agreed</small>
        <div class="mc-row watching"><fl-crest kind="clubs" [id]="s.club.id" [name]="s.club.name" style="--crest-size: 36px" />
          <div class="grow"><b class="h">{{ s.club.name }}</b><small>{{ s.league }}</small></div>
          <span>{{ money(s.wage) }} a week, {{ s.years }} season{{ s.years === 1 ? '' : 's' }} from {{ long(s.joins) }}</span></div>
      </div>
      <div class="panel-in"><small class="caps">Why</small><span>{{ s.why }}</span></div>
      <div class="mc-tiles two">
        <div class="mc-tile good"><small>{{ s.open ? 'Sell him now' : 'Sell him before then' }}</small><b class="h">≈ {{ money(s.now) }}</b><small>{{ s.open ? 'Only while the window is open' : 'Only if a window opens first' }}</small></div>
        <div class="mc-tile bad"><small>Keep him</small><b class="h">€0</b><small>He plays for you until {{ long(s.ends) }}</small></div>
      </div>
    }

    @if (clausePaid(); as x) {
      <div class="duel">
        <div class="side">
          <fl-crest kind="clubs" [id]="x.buyer.id" [name]="x.buyer.name" style="--crest-size: 46px" />
          <div><b class="h">{{ x.buyer.name }}</b><small>Buying · {{ where(x.buyer) }}</small></div>
        </div>
        <svg class="arrow" width="56" height="16" viewBox="0 0 56 16" fill="none" stroke="currentColor" stroke-width="1.6" aria-hidden="true"><path d="M54 8H2M8 2 2 8l6 6"></path></svg>
        <div class="side right">
          <div><b class="h">{{ x.seller.name }}</b><small>You</small></div>
          <fl-crest kind="clubs" [id]="x.seller.id" [name]="x.seller.name" style="--crest-size: 46px" />
        </div>
      </div>
      @if (x.player; as p) { <ng-container [ngTemplateOutlet]="person" [ngTemplateOutletContext]="{ p }" /> }
      <div class="mc-tiles three">
        <div class="mc-tile blue"><small>They pay the clause</small><b class="h">{{ money(x.fee) }}</b><small>all of it now</small></div>
        <div class="mc-tile"><small>His value</small><b class="h">{{ money(x.value) }}</b></div>
        <div class="mc-tile"><small>He answers</small><b class="h">{{ short(x.due) }}</b><small>{{ x.due === m.date ? 'today' : 'tomorrow' }}</small></div>
      </div>
      <div class="panel-in"><small class="caps">It is up to him</small><span>{{ x.says }}</span></div>
    }

    @if (suitor(); as s) {
      @if (s.player; as p) { <ng-container [ngTemplateOutlet]="person" [ngTemplateOutletContext]="{ p, tag: 'Won’t renew' }" /> }
      <div class="panel-in">
        <small class="caps">Where this goes</small>
        <div class="steps">
          <div><i style="background: var(--info)"></i><b>{{ short(m.date) }}</b><span>Refuses a new deal</span></div>
          <div><i style="background: var(--danger)"></i><b>{{ withYear(s.ends) }}</b><span>Joins {{ s.suitor.name }} on a free</span></div>
        </div>
      </div>
      <div class="mc-tiles two">
        <div class="mc-tile good"><small>Sell him first</small><b class="h">≈ {{ money(s.value) }}</b><small>What he is worth</small></div>
        <div class="mc-tile bad"><small>Keep him to the end</small><b class="h">€0</b><small>He plays for you, then leaves</small></div>
      </div>
    }

    @if (intake(); as x) {
      <div class="legend"><span><i class="now"></i>Now</span><span><i class="pot"></i>Could become</span><span>Scale {{ scaleLo(x) }}–{{ scaleHi(x) }}</span></div>
      <div class="list">
        @for (b of x.boys; track b.id) {
          <div class="boy">
            <span class="pos h">{{ b.pos }}</span><b class="h sm">{{ b.name }}</b><small>{{ b.age }}</small>
            <div class="scale">
              <i class="pot" [style.left.%]="onScale(b.low, x)" [style.width.%]="onScale(b.high, x) - onScale(b.low, x)"></i>
              <i class="now" [style.left.%]="onScale(b.level, x)"></i>
            </div>
            <b class="h r">{{ b.level }} <span class="up">→{{ b.high }}</span></b>
          </div>
        }
      </div>
    }

    @if (draw(); as x) {
      <div class="ticket">
        <small class="caps gold">{{ x.round }} · {{ x.legs === 2 ? 'two legs' : 'one match' }}</small>
        <div class="mc-score">
          <div class="side col"><fl-crest kind="clubs" [id]="x.home.id" [name]="x.home.name" style="--crest-size: 64px" /><b class="h">{{ x.home.name }}</b><small>Home</small></div>
          <div class="h big faint">v</div>
          <div class="side col"><fl-crest kind="clubs" [id]="x.away.id" [name]="x.away.name" style="--crest-size: 64px" /><b class="h">{{ x.away.name }}</b><small>Away</small></div>
        </div>
        <div class="dashes"><b>{{ x.legs === 2 ? 'First leg ' : '' }}{{ long(x.date) }}</b><span>{{ x.yoursAtHome ? 'At home' : 'Away' }}</span><span>{{ x.cup }}</span></div>
      </div>
    }

    @if (results(); as x) {
      <div class="grid2">
        @for (r of x.items; track r.fixtureId) {
          <div class="panel-in result-card">
            <div class="mc-row small"><span class="pill" [class]="'pill ' + tone(r.label)">{{ r.label }}</span><span class="faint">{{ r.country ? r.country + ' · ' : '' }}{{ r.competition }}</span></div>
            <div class="mini">
              <span class="crest-line"><fl-crest kind="clubs" [id]="r.home.id" [name]="r.home.name" style="--crest-size: 20px" /><b class="h sm">{{ r.home.name }}</b></span>
              <span class="h n">{{ r.homeGoals }}–{{ r.awayGoals }}</span>
              <span class="crest-line right"><b class="h sm">{{ r.away.name }}</b><fl-crest kind="clubs" [id]="r.away.id" [name]="r.away.name" style="--crest-size: 20px" /></span>
            </div>
            @if (r.haul; as h) {
              <div class="haul"><span class="face h small-face">{{ initials(h.name) }}</span><span class="grow"><b>{{ h.name }}</b>
                {{ h.goals >= 3 ? 'scored ' + h.goals : 'set up ' + h.assists }}</span><span class="dots">{{ dots(h.goals >= 3 ? h.goals : h.assists) }}</span></div>
            } @else {
              <p class="line">{{ comment(r.text) }}</p>
            }
          </div>
        }
      </div>
    }

    @if (deals(); as x) {
      <div class="list">
        @for (t of x.deals; track $index) {
          <div class="panel-in deal">
            <div class="grow">
              <div class="mc-row"><b class="h sm">{{ t.player?.name }}</b>@if (t.player) {<small>{{ t.player.pos }} · {{ t.player.age }}</small>}
                @if (t.yourLeague) { <span class="pill warn">Your league</span> }</div>
              <div class="route">
                @if (t.from; as f) { <fl-crest kind="clubs" [id]="f.id" [name]="f.name" style="--crest-size: 20px" />{{ f.name }} } @else { <span>Free agent</span> }
                <svg width="22" height="10" viewBox="0 0 22 10" fill="none" stroke="currentColor" stroke-width="1.6" aria-hidden="true"><path d="M1 5h19M16 1l4 4-4 4"></path></svg>
                <fl-crest kind="clubs" [id]="t.to.id" [name]="t.to.name" style="--crest-size: 20px" /><b>{{ t.to.name }}</b>
              </div>
            </div>
            <span class="fee h">{{ t.fee ? money(t.fee) : 'Free' }}</span>
          </div>
        }
      </div>
    }

    @if (refusals(); as x) {
      <div class="list">
        @for (r of x.players; track $index) {
          <div class="mc-tile mc-row">
            <span class="face h">{{ initials(r.player?.name ?? '?') }}</span>
            <div class="grow"><b class="h sm">{{ r.player?.name }}</b><small><fl-crest kind="clubs" [id]="r.club.id" [name]="r.club.name" style="--crest-size: 14px" /> {{ r.club.name }}@if (r.player) { · Level {{ r.player.level }}}</small></div>
            <span class="pill purple">{{ capital(r.reason) }}</span>
          </div>
        }
      </div>
    }

    @if (sponsor(); as x) {
      <div class="mc-note bad"><span>An empty slot pays nothing. Sign by <b>{{ long(x.closes) }}</b> or these offers go.</span></div>
      @for (s of x.slots; track s.slot; let first = $first) {
        <div class="panel-in" [class.gold-line]="first">
          <div class="mc-row between"><b class="h sm">{{ s.name }}</b><small class="down">Empty</small></div>
          <div class="grid3">
            @for (o of s.offers; track o.sponsor) {
              <div class="mc-tile offer">
                <small class="caps" [class]="'caps ' + o.kind">{{ shape(o.kind)[0] }}</small>
                <b class="h sm">{{ o.sponsor }}</b><small>{{ o.trade }}</small>
                <b class="h">{{ money(o.annual) }}<small> a season</small></b>
                <small>{{ o.years }} season{{ o.years === 1 ? '' : 's' }}@if (o.bonusPc) { · up to +{{ o.bonusPc }}% for winning}</small>
              </div>
            }
          </div>
        </div>
      }
    }

    @if (more()) { <fl-more-cards [message]="m" (answered)="answered.emit()" /> }
    @if (news()) { <fl-news-cards [message]="m" /> }

    @if (history(); as x) {
      <div class="history big">@for (n of x.items; track $index) { <span [class.bad]="!n.good"><i></i>{{ n.text }}</span> }</div>
    }

    @if (showText()) { <p class="text">{{ m.body }}</p> }

    @if (actions(); as a) {
      <div class="mc-actions">
        @if (a === 'circling') {
          <button matButton="outlined" (click)="settle('sell')">Put him up for sale</button>
          <button matButton="filled" (click)="settle('renew')">Offer a new contract</button>
        }
        @if (a === 'leaving') { <button matButton="filled" (click)="settle('sell')">Put him up for sale</button> }
        @if (a === 'bid') {
          <button matButton="outlined" class="danger" (click)="rejectBid()">Reject</button>
          <button matButton="outlined" (click)="askMore()">Ask for more</button>
          <button matButton="filled" (click)="acceptBid()">Accept {{ money(liveOffer()!.fee) }}</button>
        } @else if (a === 'loan') {
          <button matButton="outlined" class="danger" (click)="answerLoan(false)">Keep him</button>
          <button matButton="filled" (click)="answerLoan(true)">Let him go on loan</button>
        } @else if (a === 'sent') {
          <button matButton="filled" (click)="replyTo()">Reply</button>
        }
      </div>
    }

    <ng-template #person let-p="p" let-tag="tag">
      <div class="panel-in mc-row person">
        <span class="face h big-face">{{ initials(p.name) }}</span>
        <div class="grow"><b class="h">{{ p.name }}</b><small>{{ p.pos }} · {{ p.age }}{{ p.nation ? ' · ' + p.nation : '' }}</small></div>
        @if (tag) { <span class="pill bad">{{ tag }}</span> }
        <div class="level"><b class="h">{{ p.level }}</b><small>Level</small></div>
      </div>
    </ng-template>

    <ng-template #confidenceTile let-now="now" let-was="was" let-mood="mood">
      <div class="mc-tile purple-line">
        <div class="meter-head"><span>Board confidence</span><span>{{ mood }}</span></div>
        <div class="mc-row base"><b class="h">{{ now }}</b>
          @if (now !== was) { <small [class.up]="now > was" [class.down]="now < was">{{ now > was ? '▲' : '▼' }} {{ abs(now - was) }}</small> }</div>
        <div class="track thin"><i [style.width.%]="now" style="background: var(--purple)"></i></div>
      </div>
    </ng-template>
  `,
  styles: CARD_STYLES,
})
export class MessageCardView {
  private readonly api = inject(CareerApi);
  private readonly state = inject(CareerState);
  private readonly notify = inject(Notify);
  private readonly dialog = inject(MatDialog);
  private readonly router = inject(Router);

  private readonly acts = inject(PlayerActions);

  readonly message = input.required<Message>();
  /** Every message, for the cards that draw a history: the balance month by month, confidence match by match. */
  readonly messages = input<Message[]>([]);
  /** Something was answered on the card. */
  readonly answered = output<void>();

  protected readonly money = money;
  protected readonly abs = Math.abs;
  protected readonly min = Math.min;
  protected readonly club = computed(() => this.state.info()?.club ?? '');
  protected readonly clubId = computed(() => this.state.info()?.clubId ?? null);

  private readonly data = computed(() => this.message().data ?? null);
  private pick<K extends MessageCard['card']>(k: K) { return computed(() => (this.data()?.card === k ? this.data() as Of<K> : null)); }
  protected readonly bid = this.pick('bid');
  protected readonly loan = this.pick('loan');
  protected readonly match = this.pick('match');
  protected readonly patience = this.pick('confidence');
  protected readonly medical = this.pick('medical');
  protected readonly finance = this.pick('finance');
  protected readonly suitor = this.pick('suitor');
  protected readonly circling = this.pick('circling');
  protected readonly leaving = this.pick('leaving');
  protected readonly bids = this.pick('bids');
  protected readonly clausePaid = this.pick('clause');
  protected readonly intake = this.pick('intake');
  protected readonly draw = this.pick('draw');
  protected readonly results = this.pick('results');
  protected readonly deals = this.pick('deals');
  protected readonly refusals = this.pick('refusals');
  protected readonly sponsor = this.pick('sponsor');

  /** The cards that say all the text says, and more, leave the text off; the rest keep it under the card. */
  protected readonly showText = computed(() => {
    const k = this.data()?.card;
    if (!k) return true;
    const d = this.data()!;
    if (d.card === 'move') return ['rejected', 'countered', 'talksOff', 'declined', 'loanRefused', 'renewWants', 'renewClause', 'lost', 'agreed', 'wants', 'lapsed', 'loanWants'].includes(d.stage);
    if (d.card === 'dressing') return d.stage === 'unhappy' || d.stage === 'asked';
    return ['bid', 'loan', 'suitor', 'confidence', 'sponsor', 'season', 'reputation'].includes(k);
  });

  /** A night worth remembering: runs, debuts, records (docs/history.md). */
  protected readonly history = this.pick('history');

  /** The kinds drawn by the second card component (more-cards.ts). */
  protected readonly more = computed(() => MORE_CARDS.includes(this.data()?.card ?? ''));
  protected readonly news = computed(() => NEWS_CARDS.includes(this.data()?.card ?? ''));

  /** The bid or the request as it stands now, so the card offers an answer only while one is still wanted. */
  protected readonly liveOffer = signal<OfferView | null>(null);
  private readonly liveRequest = signal<LoanRequest | null>(null);
  /** An answer to an offer of yours that is still waiting on you. */
  private readonly liveSent = signal<SentOffer | null>(null);
  protected readonly actions = computed(() => this.liveOffer() ? 'bid' : this.liveRequest() ? 'loan' : this.liveSent() ? 'sent' : this.liveMan() ? (this.leaving() ? 'leaving' : 'circling') : null);
  /** The man bigger clubs are watching, while his contract is still the one the card is about. */
  private readonly liveMan = signal<PlayerCard | null>(null);

  constructor() {
    effect(() => {
      const d = this.data();
      this.state.version();
      untracked(() => void this.loadLive(d));
    });
  }

  private async loadLive(d: MessageCard | null) {
    this.liveOffer.set(null);
    this.liveRequest.set(null);
    this.liveSent.set(null);
    this.liveMan.set(null);
    if (d?.card === 'bid') {
      const offers = await this.api.offers().catch(() => []);
      if (this.data() === d) this.liveOffer.set(offers.find(o => o.id === d.offerId) ?? null);
    } else if (d?.card === 'loan') {
      const asking = await this.api.loanAsking().catch(() => null);
      if (this.data() === d) this.liveRequest.set(asking?.requests.find(r => r.id === d.requestId) ?? null);
    } else if ((d?.card === 'circling' || d?.card === 'leaving') && this.message().linkId) {
      const p = await this.api.player(this.message().linkId!).catch(() => null);
      if (this.data() === d) this.liveMan.set(p?.yours && p.contract?.ends === d.ends ? p : null);
    } else if (d?.card === 'move' && d.sentId && this.message().linkId) {
      const sent = await this.api.sentFor(this.message().linkId!).catch(() => null);
      if (this.data() === d) this.liveSent.set(sent?.id === d.sentId && sent.status === 'answered' ? sent : null);
    }
  }

  // ---- the bid and the loan, answered on the card ----

  protected async acceptBid() {
    const o = this.liveOffer();
    if (!o) return;
    const yes = await confirm(this.dialog, {
      title: `Sell ${o.player} to ${o.buyer}?`,
      text: `${o.buyer} pay ${money(o.fee)} for him${inParts(o.fee, o.terms, this.state.info()?.date) ? ` (${inParts(o.fee, o.terms, this.state.info()?.date)})` : ''}, against a value of ${money(o.value)}. He leaves your squad today `
        + 'and the fee goes into your transfer budget.',
      confirm: `Accept ${money(o.fee)}`, cancel: 'Think about it',
    });
    if (!yes) return;
    await this.notify.guard(async () => {
      this.notify.info((await this.api.acceptOffer(o.id)).message);
      this.answered.emit();
      await this.state.changed();
    });
  }

  protected async askMore() {
    const o = this.liveOffer();
    if (!o) return;
    await this.notify.guard(async () => {
      if (await haggleBid(this.dialog, this.api, this.state, o)) { this.answered.emit(); await this.state.changed(); }
    });
  }

  /** What to do about the clubs watching him: a new contract, or up for sale. */
  protected async settle(what: 'renew' | 'sell') {
    const p = this.liveMan();
    if (!p) return;
    if (await this.acts.run(what, p, []) !== 'none') { this.answered.emit(); await this.state.changed(); }
    await this.loadLive(this.data());
  }

  /** Their answer, in the popup the offer was made in. */
  protected async replyTo() {
    const s = this.liveSent();
    if (!s) return;
    await this.notify.guard(async () => {
      await openSentOffer(this.dialog, this.api, this.state, s.playerId);
      this.answered.emit();
      await this.loadLive(this.data());
    });
  }

  protected async rejectBid() {
    const o = this.liveOffer();
    if (!o) return;
    const yes = await confirm(this.dialog, {
      title: `Reject the bid for ${o.player}?`,
      text: `${o.buyer} are offering ${money(o.fee)}. Turning it down ends these talks; they may come back with more, `
        + 'or they may not come back at all.',
      confirm: 'Reject the bid', cancel: 'Keep it open', danger: true,
    });
    if (!yes) return;
    await this.notify.guard(async () => {
      await this.api.rejectOffer(o.id);
      this.notify.info(`Bid from ${o.buyer} rejected`);
      this.answered.emit();
      await this.state.changed();
    });
  }

  protected async answerLoan(yes: boolean) {
    const r = this.liveRequest();
    if (!r) return;
    await this.notify.guard(async () => {
      const done = yes ? await this.api.acceptLoanRequest(r.id) : await this.api.declineLoanRequest(r.id);
      this.notify.info(done.text);
      this.answered.emit();
      await this.state.changed();
    });
  }

  // ---- histories drawn from the other messages ----

  /** Your club's balance at each month's report up to this one, the last six. */
  protected readonly balances = computed(() => {
    const m = this.message();
    const reports = this.messages()
      .filter(x => x.data?.card === 'finance' && (x.date < m.date || (x.date === m.date && x.id <= m.id)))
      .sort((a, b) => a.date.localeCompare(b.date) || a.id - b.id)
      .slice(-6)
      .map(x => x.data as Of<'finance'>);
    const top = Math.max(1, ...reports.map(r => Math.abs(r.balance)));
    return reports.map(r => ({ month: r.month, balance: r.balance, height: Math.max(2, Math.abs(r.balance) / top * 100) }));
  });

  protected readonly balanceChange = computed(() => {
    const b = this.balances();
    return b.length > 1 ? b[b.length - 1].balance - b[b.length - 2].balance : null;
  });

  /** Board confidence after each of your matches up to this message, the last ten, with the result of each. */
  protected readonly confidenceTrail = computed(() => {
    const m = this.message();
    return this.messages()
      .filter(x => x.data?.card === 'match' && x.date <= m.date)
      .sort((a, b) => a.date.localeCompare(b.date) || a.id - b.id)
      .slice(-10)
      .map(x => {
        const d = x.data as Of<'match'>;
        const o = this.outcome(d);
        return { value: d.confidence, result: o === 'win' ? 'W' : o === 'draw' ? 'D' : 'L' };
      });
  });

  protected y(v: number) {
    const t = this.confidenceTrail();
    const lo = Math.min(...t.map(p => p.value), this.patience()?.warningBelow ?? 40) - 5;
    const hi = Math.max(...t.map(p => p.value)) + 5;
    return 140 - (v - lo) / Math.max(1, hi - lo) * 140;
  }

  protected readonly trendPoints = computed(() => {
    const t = this.confidenceTrail();
    const step = t.length > 1 ? 580 / (t.length - 1) : 0;
    return t.map((p, i) => `${10 + i * step},${this.y(p.value)}`).join(' ');
  });

  // ---- small sums the templates need ----

  protected outcome(x: Of<'match'>): 'win' | 'draw' | 'loss' {
    const mine = x.yoursAtHome ? x.homeGoals : x.awayGoals;
    const theirs = x.yoursAtHome ? x.awayGoals : x.homeGoals;
    if (mine === theirs && x.homePens !== x.awayPens) return (x.yoursAtHome ? x.homePens > x.awayPens : x.awayPens > x.homePens) ? 'win' : 'loss';
    return mine > theirs ? 'win' : mine === theirs ? 'draw' : 'loss';
  }

  protected homeGoals(x: Of<'match'>) { return x.goals.filter(g => g.home); }
  protected awayGoals(x: Of<'match'>) { return x.goals.filter(g => !g.home); }

  protected statRows(s: NonNullable<Of<'match'>['stats']>) {
    const row = (label: string, h: number, a: number, fmt = (v: number) => `${v}`) =>
      ({ label, h: fmt(h), a: fmt(a), hp: h + a > 0 ? h / (h + a) * 100 : 50 });
    return [
      row('Possession', s.possession[0], s.possession[1], v => `${v}%`),
      row('Shots', s.shots[0], s.shots[1]),
      row('On target', s.onTarget[0], s.onTarget[1]),
      row('Expected goals', s.xg[0], s.xg[1], v => v.toFixed(2)),
      row('Corners', s.corners[0], s.corners[1]),
    ];
  }

  protected share(v: number, f: Of<'finance'>) { return Math.max(f.taken, f.spent) > 0 ? v / Math.max(f.taken, f.spent) * 100 : 0; }
  protected pct(a: number, b: number) { return b > 0 ? Math.round(a / b * 100) : 0; }

  protected scaleLo(x: Of<'intake'>) { return Math.floor((Math.min(...x.boys.map(b => b.level)) - 5) / 5) * 5; }
  protected scaleHi(x: Of<'intake'>) { return Math.ceil((Math.max(...x.boys.map(b => b.high)) + 5) / 5) * 5; }
  protected onScale(v: number, x: Of<'intake'>) {
    const lo = this.scaleLo(x), hi = this.scaleHi(x);
    return (v - lo) / Math.max(1, hi - lo) * 100;
  }

  protected where(c: CardClub) { return [c.league, c.country].filter(Boolean).join(', ') || 'Club'; }
  protected initials(name: string) {
    const w = name.split(/\s+/).filter(Boolean);
    return (w.length > 1 ? w[0][0] + w[w.length - 1][0] : (w[0] ?? '?').slice(0, 2)).toUpperCase();
  }
  protected short(iso: string) { return iso ? shortDay(iso) : ''; }
  protected long(iso: string) {
    return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { weekday: 'short', day: 'numeric', month: 'long' });
  }
  /** Days from the career's today to a deadline. */
  protected daysLeft(iso: string) {
    const today = this.state.info()?.date ?? this.message().date;
    return Math.round((new Date(iso + 'T12:00:00').getTime() - new Date(today + 'T12:00:00').getTime()) / 86_400_000);
  }
  protected withYear(iso: string) {
    return iso ? new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { day: 'numeric', month: 'short', year: 'numeric' }) : '';
  }
  protected capital(s: string) { return s ? s[0].toUpperCase() + s.slice(1) : s; }
  protected shape(kind: string) { return SHAPES[kind] ?? [kind, '']; }
  protected dots(n: number) { return '●'.repeat(Math.min(n, 8)); }
  protected tone(label: string) { return label === 'Upset' || label === 'Cup shock' ? 'bad' : label === 'Thrashing' ? 'info' : 'warn'; }

  /** A result's line without the scoreline the card already shows above it. */
  protected comment(text: string) {
    const i = text.indexOf('. ');
    return i > 0 && /\d+[–-]\d+/.test(text.slice(0, i)) ? text.slice(i + 2) : text;
  }
}
