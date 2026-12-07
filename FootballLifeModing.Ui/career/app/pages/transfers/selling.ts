import { Component, computed, signal } from '@angular/core';
import { Listed, SquadRow } from '../../core/models';
import { POSITION_ORDER, Stepper, TransferStep, TxBar, TX_STYLES, stepFor } from './common';

/**
 * Selling: your squad is the list, by position, with whoever is up for sale marked. A on a player
 * opens his price beside the list, stepped like an offer's fee, with what a club would ask marked
 * on the bar; A again lists him. X takes a listed player off.
 */
@Component({
  selector: 'fl-transfers-selling',
  imports: [Stepper, TxBar],
  template: `
    <div class="tx">
      <fl-tx-bar [crumbs]="['Transfers', 'Selling']" />
      <div class="sell">
        <div class="squad" data-squad>
          @for (g of groups(); track g.line) {
            <span class="k">{{ g.line }}</span>
            @for (p of g.players; track p.id; let first = $first) {
              <button type="button" class="pl" [class.on]="pick()?.id === p.id" [attr.data-player]="p.id" (click)="choose(p)">
                <span class="pos">{{ p.position }}</span>
                <b>{{ p.name }}</b>
                <span class="muted">{{ p.age }} · {{ p.level }} · {{ money(p.value) }}</span>
                @if (listed(p.id); as l) {
                  <span class="listed" [class.bid]="l.interest">listed {{ money(l.asking) }}{{ l.interest ? ' · a bid is in' : '' }}</span>
                }
              </button>
            }
          }
        </div>
        <section class="card price">
          @if (pick(); as p) {
            <span class="k">{{ p.position }} · {{ p.age }} · level {{ p.level }} · {{ money(p.wage) }} a week</span>
            <fl-stepper class="dial" [big]="true" [nullable]="false" [label]="p.name + ': what do you want for him?'" data-price
                        [min]="0" [max]="1e9" [step]="step()" [bigStep]="step() * 5" [format]="fmt" [(value)]="asking" (keydown.enter)="list(p)" />
            <div class="scale"><div class="zones"></div><u [style.left.%]="mark()"></u></div>
            <div class="legend"><span>clubs will queue</span><span>a club would ask {{ money(reference()) }}</span><span>steep</span></div>
            <div class="btns">
              <button type="button" class="big-btn primary" (click)="list(p)">{{ listed(p.id) ? 'Change the price' : 'Put him up for sale' }}</button>
              @if (listed(p.id)) { <button type="button" class="big-btn" (click)="unlist(p)">Take him off</button> }
              <button type="button" class="big-btn" (click)="profile(p)">His profile</button>
            </div>
          } @else {
            <p class="empty">Pick one of your players to name a price. A listed player is asked about far more often than one who is not,
              and the clubs that want a player of his kind come to you.</p>
          }
        </section>
      </div>
    </div>
  `,
  styles: [TX_STYLES, `
    .sell { flex: 1; min-height: 0; display: grid; grid-template-columns: minmax(0, 1fr) minmax(0, 1fr); gap: 18px; }
    .squad { min-height: 0; overflow: auto; display: flex; flex-direction: column; gap: 6px; padding: 2px; }
    .squad .k { margin-top: 8px; }
    .pl { display: flex; align-items: center; gap: 12px; min-height: 50px; padding: 0 16px; border-radius: 12px; text-align: left; flex: none;
      background: linear-gradient(180deg, var(--panel), var(--panel-2)); border: 1px solid var(--line); color: var(--text); cursor: pointer; font-size: 15px; }
    .pl b { flex: 1; font-weight: 600; }
    .pl.on { border-color: var(--accent-line); background: var(--accent-soft); }
    .listed { color: var(--info); font-size: 12.5px; font-weight: 600; }
    .listed.bid { color: var(--good); }
    .price { align-items: center; justify-content: center; }
    .dial { width: 100%; }
    .scale { position: relative; width: 80%; height: 10px; }
    .zones { position: absolute; inset: 0; border-radius: 5px; opacity: .85;
      background: linear-gradient(90deg, var(--good) 0 50%, var(--accent) 50% 68%, var(--danger) 68%); }
    .scale u { position: absolute; top: -6px; width: 4px; height: 22px; border-radius: 2px; background: #fff; transform: translateX(-2px); transition: left .15s; }
    .legend { width: 80%; display: flex; justify-content: space-between; color: var(--faint); font-size: 12.5px; }
    .btns { display: flex; gap: 10px; flex-wrap: wrap; justify-content: center; margin-top: 8px; }
  `],
})
export class TransfersSellingPage extends TransferStep {
  protected override readonly hints = 'A Name a price · X Take off the list · Y His profile · B Back';
  protected override readonly hasSecondary = true;
  protected readonly squad = signal<SquadRow[]>([]);
  protected readonly selling = signal<Listed[]>([]);
  protected readonly pick = signal<SquadRow | null>(null);
  protected readonly asking = signal<number | null>(0);
  protected readonly fmt = (v: number) => this.money(v);
  private first = true;

  protected readonly groups = computed(() => {
    const order = (pos: string) => { const i = POSITION_ORDER.indexOf(pos); return i < 0 ? 99 : i; };
    const lines = new Map<string, SquadRow[]>();
    for (const p of [...this.squad()].sort((a, b) => order(a.position) - order(b.position) || b.level - a.level)) {
      const line = lineName(p.line);
      lines.set(line, [...(lines.get(line) ?? []), p]);
    }
    return [...lines].map(([line, players]) => ({ line, players }));
  });

  /** What a club would ask for him: the engine's figure once he is listed, his value until then. */
  protected readonly reference = computed(() => {
    const p = this.pick();
    return p ? this.listed(p.id)?.suggested ?? p.value : 0;
  });
  protected readonly step = computed(() => stepFor(this.reference() || 100_000));
  /** The gold band starts at what a club would ask, the red at 35% over it (steep). */
  protected readonly mark = computed(() => {
    const ref = this.reference();
    if (!ref) return 0;
    return Math.max(0, Math.min(100, (this.asking() ?? 0) / ref / 2 * 100));
  });

  protected listed(id: number) { return this.selling().find(l => l.playerId === id) ?? null; }

  protected async load() {
    const [squad, selling] = await Promise.all([this.api.squad().catch(() => []), this.api.selling()]);
    this.squad.set(squad);
    this.selling.set(selling.listed);
    const p = this.pick();
    if (p) this.pick.set(squad.find(x => x.id === p.id) ?? null);
    if (this.first) {
      this.first = false;
      setTimeout(() => document.querySelector<HTMLElement>('.tx [data-squad] button')?.focus(), 40);
    }
  }

  protected choose(p: SquadRow) {
    this.pick.set(p);
    const l = this.listed(p.id);
    this.asking.set(l?.asking ?? l?.suggested ?? p.value);
    setTimeout(() => document.querySelector<HTMLElement>('.tx [data-price] button')?.focus(), 30);
  }

  /** B on the price goes back to the player in the list. */
  protected override backInside(): boolean {
    const p = this.pick();
    if (!p || !document.querySelector('.tx .price')?.contains(document.activeElement)) return false;
    document.querySelector<HTMLElement>(`.tx [data-player="${p.id}"]`)?.focus();
    return true;
  }

  protected async list(p: SquadRow) {
    await this.notify.guard(async () => {
      const r = await this.api.listForTransfer(p.id, Math.round(this.asking() ?? 0) || undefined);
      this.notify.info(r.message);
      await this.load();
      document.querySelector<HTMLElement>(`.tx [data-player="${p.id}"]`)?.focus();
    });
  }

  protected async unlist(p: SquadRow) {
    await this.notify.guard(async () => {
      const r = await this.api.unlist(p.id);
      this.notify.info(r.message);
      await this.load();
    });
  }

  /** The player the pad is on, in the list or on the price. */
  private current(): SquadRow | null {
    const id = Number((document.activeElement as HTMLElement | null)?.getAttribute('data-player'));
    return this.squad().find(p => p.id === id) ?? this.pick();
  }

  protected override primary() {
    const p = this.current();
    if (p && this.listed(p.id)) void this.unlist(p);
  }

  protected override secondary() {
    const p = this.current();
    if (p) this.profile(p);
  }

  protected profile(p: SquadRow) { void this.router.navigate(['/transfers/player', p.id]); }
}

function lineName(line: string) {
  return ({ GK: 'Goalkeepers', DF: 'Defenders', MF: 'Midfielders', FW: 'Forwards' } as Record<string, string>)[line] ?? line;
}
