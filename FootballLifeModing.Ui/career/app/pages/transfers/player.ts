import { Component, computed, inject, input, signal } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { ratingClass } from '@ui/shared/data-list';
import { day, status } from '../../core/format';
import { Finances, PlayerCard, TransferFit } from '../../core/models';
import { PlayerCardView } from '../../shared/player-card';
import { firstValue, openCareerDialog } from '../../shared/dialogs';
import { OfferData, OfferDialog } from '../../shared/offer-dialog';
import { PlayerActions } from '../../shared/player-actions';
import { TransferStep, TxBar, TX_STYLES, joinWord } from './common';

/**
 * One player on a screen of his own, where the card used to have a third of one. Four tabs on LT /
 * RT: what he would be for you, his abilities, what he costs and his contract, and what your
 * scouts know. X makes an offer from any of them, Y puts him on the shortlist. One of your own
 * players gets his card as it is, with everything you can do with him.
 */
@Component({
  selector: 'fl-transfers-player',
  imports: [PlayerCardView, TxBar],
  template: `
    <div class="tx">
      <fl-tx-bar [crumbs]="['Transfers', card()?.name ?? 'Player']" />
      @if (card(); as p) {
        @if (p.yours) {
          <div class="card own"><fl-player-card [playerId]="p.id" [version]="version()" (changed)="reload()" /></div>
        } @else {
          <div class="top">
            <!-- a man no scout has watched has no number at all, only his value (Scouting.Unseen) -->
            <span class="rating huge" [class]="p.levelRead === '?' ? 'rating huge unseen' : rating(p.reckon || p.level)">{{ p.levelRead === '?' ? '?' : p.reckon || p.level }}</span>
            <div class="who">
              <h2>{{ p.name }}</h2>
              <p>{{ p.position }} · {{ p.age }} · {{ p.nation ?? 'No nationality' }} · {{ p.club ?? 'Free agent' }}{{ p.agreed ? ' · ' + joins(p) : p.contract ? ' · contract to ' + p.contract.ends : '' }}</p>
              @if (p.unavailable) { <p class="out">{{ p.unavailable }}</p> }
            </div>
            <div class="read"><span class="k">Level, as your scouts read it</span><b>{{ p.levelRead === '?' ? 'Not scouted' : p.levelRead || p.reckon }}</b></div>
          </div>

          <div class="acts">
            @if (p.agreed) {
              <button type="button" class="big-btn primary" data-first disabled><kbd>X</kbd>Deal agreed</button>
            } @else {
              @if (p.summer) {
                <button type="button" class="big-btn primary" data-first (click)="offer('free')"><kbd>X</kbd>Agree terms for the summer</button>
                <button type="button" class="big-btn" data-buy [disabled]="!!p.unavailable" (click)="offer('sign')">Buy him now</button>
              } @else {
                <button type="button" class="big-btn primary" data-first [disabled]="!!p.unavailable" (click)="offer('sign')"><kbd>X</kbd>Make an offer</button>
              }
            }
            <button type="button" class="big-btn" (click)="secondary()"><kbd>Y</kbd>{{ p.shortlisted ? '★ On your shortlist' : 'Shortlist' }}</button>
            @if (p.clubId && !p.agreed) { <button type="button" class="big-btn" data-loan (click)="offer('loan')">Loan him</button> }
            @if (p.known < 92) { <button type="button" class="big-btn" (click)="scout()">Send a scout</button> }
            <button type="button" class="big-btn" (click)="history(p)">History</button>
            <span class="sp"></span>
            @if (neighbours(); as n) {
              <button type="button" class="big-btn" [disabled]="n.prev === null" (click)="step(n.prev)">‹ Previous</button>
              <button type="button" class="big-btn" [disabled]="n.next === null" (click)="step(n.next)">Next ›</button>
            }
          </div>

          @if (p.agreed; as a) {
            <div class="verdict info agreed"><span class="pill info">agreed</span>
              <span>{{ a.in ? 'Joins you' : 'Joins ' + a.toClub }} on <b>{{ day(a.movesOn) }}</b>, when {{ a.kind === 'free' ? 'his contract ends' : 'the window opens' }}. Agreed {{ day(a.agreedOn) }}:
                {{ a.kind === 'loan' ? 'on loan, ' + (a.wageShare ?? 0) + '% of his wages' : a.kind === 'free' ? 'no fee' : money(a.fee) + (a.in ? ', held from your budget' : '') }}{{ a.kind !== 'loan' && a.wage ? '; ' + money(a.wage) + ' a week for ' + a.years + ' season' + (a.years === 1 ? '' : 's') : '' }}.
                Until then he plays for {{ a.fromClub }}.</span></div>
          }

          @if (!p.agreed && p.summer; as s) {
            <div class="verdict info agreed"><span class="pill info">last six months</span>
              <span>His contract ends on <b>{{ day(s.ends) }}</b>. You can agree terms with him now, without asking {{ p.club }}, and he joins you for free on {{ day(s.joins) }}.</span></div>
          }

          <div class="tabs" role="tablist">
            <span class="pad">LT</span>
            @for (t of tabs; track t; let i = $index) {
              <button type="button" role="tab" [class.on]="tab() === i" (click)="selectTab(i)">{{ t }}</button>
            }
            <span class="pad">RT</span>
          </div>

          @switch (tab()) {
            @case (0) {
              <div class="two">
                <div class="card">
                  @if (fit(); as f) {
                    <div class="verdict">{{ f.fit }}</div>
                    @if (f.against && f.compare.length) {
                      <h3>Against {{ f.against }}, yours</h3>
                      @for (c of f.compare; track c.label) {
                        <div class="vs">
                          <span>{{ c.label }}</span>
                          <span class="vbar"><i [style.width.%]="c.his"></i><u [style.left.%]="c.ours"></u></span>
                          <span class="n" [class.up]="c.his > c.ours" [class.dn]="c.his < c.ours">{{ c.his }} / {{ c.ours }}</span>
                        </div>
                      }
                      <p class="muted small">Gold is him, the white mark yours.{{ p.known < 92 ? ' He is ' + p.word + ': his numbers are a guess.' : '' }}</p>
                    }
                  } @else { <p class="muted">Reading him…</p> }
                </div>
                <div class="card">
                  @if (p.agreed; as a) {
                  <h3>What was agreed</h3>
                  <div class="lines">
                    @if (a.kind !== 'loan') {
                      <div><span>Fee to {{ a.fromClub }}</span><b class="gold">{{ a.kind === 'free' ? 'none' : money(a.fee) }}</b></div>
                      <div><span>His wage</span><b>{{ money(a.wage) }} /wk</b></div>
                      <div><span>Seasons</span><b>{{ a.years }}</b></div>
                    } @else {
                      <div><span>On loan, you pay</span><b class="gold">{{ a.wageShare ?? 0 }}% of his wages</b></div>
                      @if (a.optionFee !== null) { <div><span>{{ a.obligation ? 'Must buy for' : 'Option to buy' }}</span><b>{{ money(a.optionFee) }}</b></div> }
                    }
                    <div><span>Moves</span><b>{{ day(a.movesOn) }}</b></div>
                    @if (a.in && a.fee) { <div><span>Held from your budget</span><b>{{ money(a.fee) }}</b></div> }
                  </div>
                  } @else {
                  <h3>What it would take</h3>
                  <div class="lines">
                    @if (p.summer) { <div><span>In the summer</span><b class="gold">no fee</b></div> }
                    <div><span>{{ p.summer ? 'Now, ' + p.club + ' would want' : p.clubId ? 'Fee his club would want' : 'Fee' }}</span><b class="gold">{{ p.clubId ? money(fit()?.fee ?? p.asking ?? p.value) : 'None, a free agent' }}</b></div>
                    <div><span>Wage he would ask</span><b>{{ money(fit()?.wage ?? p.terms?.wage ?? p.wage) }} /wk</b></div>
                    @if (purse() && !p.summer) { <div><span>Left of your budget after</span><b [class.bad]="after() < 0">{{ money(after()) }}</b></div> }
                    @if (fit(); as f) {
                      <div><span>Wages</span><b class="soft">{{ f.wageNote }}</b></div>
                      <div><span>Would he come?</span><b><span class="join" [attr.data-join]="f.join">{{ joinWord(f.join) }}</span></b></div>
                      @if (f.joinWhy) { <div><span>Why</span><b class="soft">he {{ f.joinWhy }}</b></div> }
                      @if (p.summer; as s) { <div><span>{{ p.club }}</span><b class="soft">{{ s.ownClub }}</b></div> }
                      @if (f.personality) { <div><span>Staff say he is</span><b class="soft">{{ f.personality }}</b></div> }
                    }
                  </div>
                  }
                </div>
              </div>
            }
            @case (1) {
              <div class="two">
                <div class="card">
                  <h3>Abilities</h3>
                  <div class="abilities">
                    @for (a of p.abilities; track a.label) {
                      <div><span>{{ a.label }}</span><span class="rating" [class]="a.value ? rating(a.value) : 'rating unseen'">{{ a.value || '?' }}</span></div>
                    }
                  </div>
                </div>
                <div class="card">
                  <h3>Positions</h3>
                  <div class="chips">
                    @for (x of p.positions; track x.label) {
                      <span class="chip" [class.good]="x.value === 2 || x.label === p.position" [class.warn]="x.value === 1 && x.label !== p.position">{{ x.label }}</span>
                    }
                  </div>
                  <h3>Skills</h3>
                  <div class="chips">
                    @for (s of p.skills; track s) { <span class="chip">{{ s }}</span> } @empty { <span class="muted">None to speak of.</span> }
                  </div>
                  <div class="lines">
                    <div><span>Height</span><b>{{ p.height }} cm</b></div>
                    <div><span>Stronger foot</span><b>{{ p.foot }}</b></div>
                  </div>
                </div>
              </div>
            }
            @case (2) {
              <div class="two">
                <div class="card">
                  <h3>Cost</h3>
                  <div class="lines">
                    <div><span>Worth, as you see him</span><b>{{ money(p.valueRead || p.value) }}</b></div>
                    <div><span>His club would want</span><b class="gold">{{ p.clubId ? money(p.asking ?? p.value) : 'No fee' }}</b></div>
                    <div><span>Earns now</span><b>{{ p.clubId ? money(p.wage) + ' /wk' : 'Nothing' }}</b></div>
                    @if (p.terms; as t) {
                      <div><span>Would ask of you</span><b>{{ money(t.wage) }} /wk</b></div>
                      <div><span>Would join as</span><b>a {{ status(t.status) }} player</b></div>
                      <div><span>Longest deal he would sign</span><b>{{ t.maxYears }} season{{ t.maxYears === 1 ? '' : 's' }}</b></div>
                    }
                  </div>
                </div>
                <div class="card">
                  <h3>Contract and season</h3>
                  <div class="lines">
                    @if (p.contract; as k) {
                      <div><span>Contract until</span><b>{{ k.ends }}</b></div>
                      <div><span>Role at his club</span><b>{{ status(k.status) }}</b></div>
                      @if (k.releaseClause) { <div><span>Release clause</span><b>{{ money(k.releaseClause) }}</b></div> }
                    } @else { <div><span>Contract</span><b>none: a free agent</b></div> }
                    <div><span>Games · rating</span><b>{{ p.apps }} · {{ p.rating?.toFixed(2) ?? '–' }}</b></div>
                    <div><span>Goals · assists</span><b>{{ p.goals }} · {{ p.assists }}</b></div>
                    <div><span>Fitness · form</span><b>{{ p.fitness }}% · {{ p.form.toFixed(1) }}</b></div>
                  </div>
                </div>
              </div>
            }
            @case (3) {
              <div class="two">
                <div class="card">
                  <h3>What your scouts know</h3>
                  <div class="known"><i [style.width.%]="p.known"></i></div>
                  <div class="lines">
                    <div><span>How well you know him</span><b>{{ p.word }}</b></div>
                    <div><span>Level</span><b>{{ p.levelRead === '?' ? 'Not scouted' : p.levelRead || p.reckon }}</b></div>
                    @if (p.potential) { <div><span>Could become</span><b>{{ p.potential }}</b></div> }
                  </div>
                  @if (p.known < 92) {
                    <p class="muted">Every number on these tabs is read through what you know. Send a scout and the ranges narrow.</p>
                    <button type="button" class="big-btn" (click)="scout()">Send a scout</button>
                  } @else { <p class="muted">You know him well: these are his real numbers.</p> }
                </div>
              </div>
            }
          }
        }
      }
    </div>
  `,
  styles: [TX_STYLES, `
    .own { flex: 1; overflow: auto; }
    .verdict.agreed { display: flex; align-items: center; gap: 12px; background: var(--info-soft); color: #8cc4ff; }
    .verdict.agreed b { color: var(--text); }
    .pill { padding: 3px 10px; border-radius: 999px; font: 700 11px var(--body-font); letter-spacing: .06em; text-transform: uppercase; }
    .pill.info { background: var(--info-soft); color: var(--info); }
    .top { display: flex; align-items: center; gap: 18px; }
    .rating.huge { min-width: 72px; height: 72px; font-size: 36px; border-radius: 16px; }
    .who h2 { margin: 0; font: 800 38px/1 var(--heading); }
    .who p { margin: 5px 0 0; color: var(--muted); font-size: 15px; }
    .who .out { color: var(--danger); }
    .read { margin-left: auto; text-align: right; display: flex; flex-direction: column; }
    .read b { font: 800 44px/1 var(--heading); color: var(--info); }
    .acts { display: flex; gap: 10px; flex-wrap: wrap; align-items: center; }
    .acts .big-btn { height: 50px; font-size: 16px; display: inline-flex; align-items: center; gap: 9px; }
    .acts kbd { font: 800 11px var(--body-font); width: 22px; height: 22px; border-radius: 50%; display: inline-grid; place-items: center; background: rgba(0, 0, 0, .25); }
    .sp { flex: 1; }
    .tabs { display: flex; gap: 6px; align-items: center; }
    .tabs button { padding: 9px 20px; border-radius: 999px; border: 1px solid transparent; background: none; color: var(--faint); font: 600 15px var(--body-font); cursor: pointer; }
    .tabs button.on { background: var(--fill); color: var(--text); border-color: var(--line-strong); }
    .tabs .pad { padding: 3px 7px; border-radius: 6px; background: var(--panel-3); font: 700 11px var(--body-font); color: var(--muted); }
    .two { flex: 1; min-height: 0; display: grid; grid-template-columns: 1.1fr 1fr; gap: 16px; }
    .two > .card { overflow: auto; }
    .vs { display: grid; grid-template-columns: 120px 1fr 80px; align-items: center; gap: 12px; font-size: 14px; }
    .vs .vbar { height: 8px; border-radius: 4px; background: rgba(255, 255, 255, .08); position: relative; }
    .vs .vbar i { position: absolute; inset: 0 auto 0 0; border-radius: 4px; background: var(--accent); }
    .vs .vbar u { position: absolute; top: -4px; width: 3px; height: 16px; border-radius: 2px; background: #fff; }
    .vs .n { text-align: right; font: 700 15px var(--heading); }
    .vs .n.up { color: var(--good); } .vs .n.dn { color: var(--danger); }
    .small { font-size: 12.5px; margin: 0; }
    .gold { color: var(--accent); }
    .bad { color: var(--danger); }
    .soft { font: 500 13.5px var(--body-font) !important; color: var(--muted); max-width: 60%; }
    .abilities { display: grid; grid-template-columns: 1fr 1fr; gap: 6px 26px; }
    .abilities div { display: flex; justify-content: space-between; align-items: center; font-size: 15px; padding: 3px 0; }
    .chips { display: flex; flex-wrap: wrap; gap: 6px; }
    .known { height: 10px; border-radius: 5px; background: rgba(255, 255, 255, .08); overflow: hidden; }
    .known i { display: block; height: 100%; background: var(--info); }
  `],
})
export class TransfersPlayerPage extends TransferStep {
  readonly id = input<string>();
  protected override readonly tabs = ['For us', 'Abilities', 'Cost and contract', 'Scouting'];
  protected override readonly hints = 'X Make an offer · Y Shortlist · LT / RT Tabs · B Back';
  protected override readonly hasSecondary = true;
  protected readonly joinWord = joinWord;
  protected readonly status = status;
  protected readonly day = day;
  /** "joins Brentford on 1 January": a deal agreed out of a window, waiting for the next one. */
  protected joins(p: PlayerCard) {
    const a = p.agreed!;
    return `joins ${a.in ? 'you' : a.toClub} on ${day(a.movesOn)}`;
  }
  protected readonly rating = (v: number) => 'rating ' + ratingClass(v);
  protected readonly card = signal<PlayerCard | null>(null);
  protected readonly fit = signal<TransferFit | null>(null);
  protected readonly purse = signal<Finances | null>(null);
  protected readonly version = signal(0);
  private readonly dialog = inject(MatDialog);
  private shown: number | null = null;

  protected readonly after = computed(() => {
    const p = this.card(), m = this.purse();
    if (!p || !m) return 0;
    return m.transferBudget - (p.clubId ? (this.fit()?.fee ?? p.asking ?? p.value) : 0);
  });

  /** The players before and after him in the list he was opened from. */
  protected readonly neighbours = computed(() => {
    const list = this.flow.list();
    const at = list.indexOf(this.card()?.id ?? -1);
    if (at < 0 || list.length < 2) return null;
    return { prev: at > 0 ? list[at - 1] : null, next: at < list.length - 1 ? list[at + 1] : null };
  });

  protected async load() {
    const id = Number(this.id());
    if (!id) return;
    const first = this.shown !== id;
    this.shown = id;
    const [card, fit, home] = await Promise.all([
      this.api.player(id), this.api.transferFit(id).catch(() => null), this.api.home().catch(() => null),
    ]);
    this.card.set(card);
    this.fit.set(fit);
    this.purse.set(home?.finances ?? null);
    this.version.update(v => v + 1);
    if (first) this.focus('[data-first]');
  }

  protected reload() { void this.notify.guard(() => this.load()); }

  /** An offer or a loan, as a popup over him; a deal done goes back to Transfers. */
  protected async offer(kind: 'sign' | 'loan' | 'free') {
    const p = this.card();
    if (!p || p.yours || (kind === 'sign' && p.unavailable)) return;
    const ref = openCareerDialog<OfferDialog, OfferData, boolean>(this.dialog, OfferDialog,
      { card: p, kind, budget: this.purse()?.transferBudget ?? null }, { width: 'min(980px, 94vw)', maxHeight: '92vh', autoFocus: false });
    const agreed = await firstValue(ref.afterClosed());
    if (agreed) { void this.router.navigateByUrl('/transfers'); return; }
    this.reload();
    this.focus(kind === 'loan' ? '[data-loan]' : '[data-first]');
  }

  private readonly doing = inject(PlayerActions);

  protected history(p: PlayerCard) { void this.doing.history(p); }

  protected scout() {
    const p = this.card();
    if (p) void this.router.navigate(['/scouting'], { queryParams: { player: p.id } });
  }

  /** The next man in the list, in place of this one, so B still goes back to the list. */
  protected step(id: number | null) {
    if (id === null) return;
    this.flow.focused.set(id);
    void this.router.navigate(['/transfers/player', id], { replaceUrl: true }).then(() => this.reload());
  }

  protected override primary() { const p = this.card(); if (p && !p.agreed) this.offer(p.summer ? 'free' : 'sign'); }

  protected override secondary() {
    const p = this.card();
    if (!p || p.yours) return;
    void this.notify.guard(async () => {
      await this.api.setShortlisted(p.id, !p.shortlisted);
      this.card.set({ ...p, shortlisted: !p.shortlisted });
      this.notify.info(p.shortlisted ? `${p.name} is off your shortlist` : `${p.name} is on your shortlist`);
    });
  }
}
