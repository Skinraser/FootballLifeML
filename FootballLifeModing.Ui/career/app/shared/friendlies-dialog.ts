import { Component, ElementRef, computed, inject, signal } from '@angular/core';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { Crest } from '@ui/shared/crest';
import { Notify } from '@ui/core/notify';
import { CareerApi } from '../core/career-api';
import { money } from '../core/format';
import { FriendliesView, FriendlyDate, FriendlyOffer } from '../core/models';
import { PadDialog } from './pad-dialog';

const GIVES: Record<string, { label: string; tone: string }> = {
  fans: { label: 'Fans', tone: 'g' }, youth: { label: 'Youth', tone: 'p' }, money: { label: 'Money', tone: 'o' }, test: { label: 'Test', tone: 'b' },
};
const REGION_DOTS: Record<string, string> = { country: 'var(--info)', continent: 'var(--purple)', world: 'var(--accent)' };

/**
 * The pre-season's one popup (docs/pre-season.md). Down the left, the free dates before the
 * season, each with the assistant's pick on it; on the right, the clubs that asked for the date
 * in focus, by part of the world, and why the one in focus asked. ▲ ▼ moves through the dates,
 * ▶ (or A) goes into who asked, A puts a club on the date, B comes back to the dates. X sends the
 * six into Fixtures, Y puts the assistant's six back; B on the dates leaves it for later.
 */
@Component({
  selector: 'fl-friendlies-dialog',
  imports: [MatDialogModule, Crest],
  template: `
    @let v = view();
    <div class="pop" (keydown)="keys($event)">
      <header class="head">
        <div>
          <small class="k">New season · pre-season</small>
          <h2>Pre-season friendlies</h2>
        </div>
        <p class="lede">First match <b>{{ day(v.firstMatch) }}</b>. {{ v.asked }} clubs have asked. Room for {{ v.room }}.</p>
      </header>

      <div class="body">
        <section class="panel">
          <div class="ph"><h3><i class="dot gold"></i>Your {{ v.room }}</h3><span>the assistant's pick · ▲ ▼ dates</span></div>
          <div class="days">
            @for (d of v.dates; track d.date; let i = $index) {
              @let p = pickedOf(d);
              <button type="button" class="day" [attr.data-day]="i" [class.cur]="i === dateIndex()" [class.free]="!p"
                      (focus)="atDate(i)" (click)="intoOffers(i)">
                <span class="when">{{ day(d.date) }}</span>
                @if (p) {
                  <fl-crest kind="clubs" [id]="p.clubId" [name]="p.club" style="--crest-size: 24px" />
                  <span class="club"><b>{{ p.club }}</b><small>{{ p.league }} · {{ p.home ? 'home' : 'away' }}</small></span>
                  <span class="g">@for (g of p.gives; track g) { <span class="tag" [class]="'tag ' + tone(g)">{{ label(g) }}</span> }</span>
                  <b class="m">{{ money(p.money) }}</b>
                } @else {
                  <span class="ring"></span>
                  <span class="club"><b class="dim">Free · a training day</b></span>
                  <span class="g"></span>
                  <b class="m dim">—</b>
                }
                <span class="n">{{ d.offers.length || 'no' }} offer{{ d.offers.length === 1 ? '' : 's' }} ▸</span>
              </button>
            }
          </div>
          <div class="total">
            <span>{{ v.picked }} of {{ v.room }}</span><i></i>
            <span>Into the budget</span><b class="up">{{ money(v.money) }}</b><i></i>
            <span>Home</span><b>{{ v.home }}</b><span>Away</span><b>{{ v.away }}</b>
          </div>
        </section>

        <div class="col">
          <section class="panel">
            <div class="ph"><h3><i class="dot info"></i>{{ day(current().date) }} · who asked</h3><span>A picks · B back</span></div>
            <div class="regions">
              @for (r of v.regions; track r.id) {
                @let list = offersIn(r.id);
                <div class="rbox" [class.continent]="r.id === 'continent'">
                  <div class="rh"><i [style.background]="dot(r.id)"></i><b>{{ r.name }}</b><span>{{ list.length }}</span></div>
                  <div class="list">
                  @for (o of list; track o.id) {
                    <button type="button" class="off" [attr.data-off]="o.id" [class.on]="o.picked" (focus)="focusedOffer.set(o.id)"
                            (click)="pick(o)">
                      <i class="radio" [class.on]="o.picked"></i>
                      <fl-crest kind="clubs" [id]="o.clubId" [name]="o.club" style="--crest-size: 22px" />
                      <span class="t"><b>{{ o.club }}</b><small>{{ o.league }} · {{ o.home ? 'at yours' : o.country }}</small></span>
                      <b class="m">{{ money(o.money) }}</b>
                    </button>
                  } @empty { <div class="none">No club asked for this date</div> }
                  </div>
                </div>
              }
              <button type="button" class="off keep" data-off="0" [class.on]="!pickedOf(current())" (focus)="focusedOffer.set(0)"
                      (click)="pick(null)">
                <i class="radio" [class.on]="!pickedOf(current())"></i>
                <span class="t"><b>Keep the date free</b><small>a training day instead</small></span>
              </button>
            </div>
          </section>

          <section class="panel why">
            @if (shown(); as o) {
              <div class="ph"><h3><fl-crest kind="clubs" [id]="o.clubId" [name]="o.club" style="--crest-size: 22px" />{{ o.club }}</h3>
                <span>{{ o.league }} · {{ o.country }}</span></div>
              <div class="why-box"><small>Why they asked</small>{{ o.reason }}</div>
              <div class="facts">
                <span>Where</span><b>{{ o.home ? 'At your ground' : 'At theirs, ' + o.country }}</b>
                <span>Money</span><b class="up">{{ money(o.money) }}</b>
              </div>
              <div class="g">@for (g of o.gives; track g) { <span [class]="'tag ' + tone(g)">{{ label(g) }}</span> }
                @if (o.suggested) { <span class="tag">The assistant's pick</span> }</div>
            } @else {
              <div class="ph"><h3>A free date</h3></div>
              <p class="sub">Nobody plays; the squad trains. A rest between two trips is worth having.</p>
            }
          </section>
        </div>
      </div>

      <div class="buttons">
        <span class="muted">{{ inOffers() ? '▲ ▼ clubs · A pick · ◀ B back to the dates' : '▲ ▼ dates · ▶ A who asked · B later' }}</span>
        <button class="btn" type="button" (click)="reset()"><kbd>Y</kbd>Assistant's {{ v.room }}</button>
        <button class="btn primary" type="button" (click)="main()"><kbd>X</kbd>Done, into Fixtures</button>
      </div>
    </div>
  `,
  styles: `
    :host { display: block; }
    .pop { padding: 22px 26px 18px; display: flex; flex-direction: column; gap: 14px; max-height: 88vh; box-sizing: border-box; }
    .k { font: 600 10.5px var(--body-font); letter-spacing: .14em; text-transform: uppercase; color: var(--accent); }
    .head { display: flex; align-items: flex-end; gap: 22px; }
    h2 { margin: 4px 0 0; font: 800 30px/1.05 var(--heading); color: var(--text); }
    .lede { margin: 0 0 3px; color: var(--muted); font-size: 14px; } .lede b { color: var(--text); }
    .body { display: grid; grid-template-columns: minmax(0, 1fr) 560px; gap: 14px; min-height: 0; }
    .col { display: flex; flex-direction: column; gap: 14px; min-width: 0; }
    .panel { background: var(--inset); border: 1px solid var(--line); border-radius: 14px; padding: 12px 14px; min-width: 0; }
    .ph { display: flex; align-items: center; justify-content: space-between; gap: 10px; margin-bottom: 8px; }
    .ph h3 { margin: 0; display: flex; align-items: center; gap: 8px; font: 700 17px var(--heading); color: var(--text); }
    .ph > span { font: 600 10.5px var(--body-font); letter-spacing: .1em; text-transform: uppercase; color: var(--faint); }
    .dot { width: 8px; height: 8px; border-radius: 50%; display: inline-block; }
    .dot.gold { background: var(--accent); } .dot.info { background: var(--info); }
    .days { display: flex; flex-direction: column; }
    .day { display: grid; grid-template-columns: 84px 24px minmax(0, 1fr) auto 64px 70px; gap: 10px; align-items: center; height: 44px; padding: 0 10px;
      border: 1px solid transparent; border-bottom-color: var(--line); border-radius: 10px; background: none; color: var(--text); text-align: left; cursor: pointer; font: inherit; }
    .day .when { font: 700 14px var(--heading); color: var(--muted); }
    .day .club { min-width: 0; } .day .club b { display: block; font: 700 15px var(--heading); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .day .club small { display: block; font-size: 11.5px; color: var(--faint); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .day .m { text-align: right; font: 700 15px var(--heading); color: var(--good); } .dim { color: var(--faint) !important; }
    .day .n { font-size: 11.5px; color: var(--faint); text-align: right; }
    .ring { width: 22px; height: 22px; border-radius: 50%; border: 1.5px dashed var(--line-strong); }
    .day.free { opacity: .82; }
    .day.cur { background: rgba(245, 184, 61, .05); box-shadow: inset 3px 0 0 var(--accent); }
    .day:focus, .day:hover { outline: none; border-color: var(--accent); background: rgba(245, 184, 61, .09); }
    .g { display: flex; gap: 4px; flex-wrap: wrap; align-items: center; }
    .tag { padding: 2px 8px; border-radius: 999px; font: 700 10.5px var(--body-font); background: var(--fill); color: var(--muted); }
    .tag.g { background: var(--good-soft, rgba(61, 217, 193, .14)); color: var(--good); }
    .tag.p { background: rgba(139, 124, 255, .16); color: var(--purple); }
    .tag.o { background: rgba(245, 184, 61, .16); color: var(--accent); }
    .tag.b { background: rgba(90, 169, 255, .16); color: var(--info); }
    .total { display: flex; align-items: center; gap: 10px; margin-top: 10px; padding: 10px 12px; border-radius: 10px; background: var(--fill);
      font-size: 13px; color: var(--muted); }
    .total b { font: 700 16px var(--heading); color: var(--text); } .total b.up, .up { color: var(--good); }
    .total i { width: 1px; height: 18px; background: var(--line); }
    .regions { display: grid; grid-template-columns: 1fr 1fr; gap: 8px; }
    .rbox { border: 1px solid var(--line); border-radius: 12px; padding: 6px; min-height: 78px; }
    /* your country and the rest of the world side by side; your continent under them, with the room of two */
    .rbox.continent { grid-column: 1 / -1; }
    .rbox.continent .list { display: grid; grid-auto-flow: column; grid-template-rows: repeat(3, auto); grid-auto-columns: 1fr; gap: 0 8px; }
    .rh { display: flex; align-items: center; gap: 8px; padding: 2px 6px 6px; font-size: 12px; }
    .rh i { width: 8px; height: 8px; border-radius: 50%; } .rh b { font: 700 13px var(--heading); color: var(--text); flex: 1; } .rh span { color: var(--faint); }
    .off { width: 100%; display: grid; grid-template-columns: 16px 22px minmax(0, 1fr) auto; gap: 8px; align-items: center; padding: 6px 8px;
      border-radius: 9px; border: 1px solid transparent; background: none; color: var(--text); text-align: left; cursor: pointer; font: inherit; }
    .off .t { min-width: 0; } .off .t b { display: block; font: 700 14px var(--heading); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .off .t small { display: block; font-size: 11px; color: var(--faint); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .off .m { font: 700 14px var(--heading); color: var(--good); }
    .off.on { background: rgba(245, 184, 61, .06); }
    .off:focus, .off:hover { outline: none; border-color: var(--accent); background: rgba(245, 184, 61, .11); }
    .off.keep { grid-column: 1 / -1; grid-template-columns: 16px minmax(0, 1fr); border: 1px dashed var(--line); }
    .radio { width: 14px; height: 14px; border-radius: 50%; border: 2px solid var(--line-strong); box-sizing: border-box; }
    .radio.on { border-color: var(--accent); background: radial-gradient(var(--accent) 45%, transparent 50%); }
    .none { font-size: 12px; color: var(--faint); padding: 8px; }
    .why { flex: 1; display: flex; flex-direction: column; gap: 10px; }
    .why .ph { margin-bottom: 0; }
    .why-box { padding: 10px 12px; border-radius: 10px; background: var(--fill); border-left: 3px solid var(--accent); color: var(--text); font-size: 14px; line-height: 1.4; }
    .why-box small { display: block; font: 700 10px var(--body-font); letter-spacing: .12em; text-transform: uppercase; color: var(--accent); margin-bottom: 3px; }
    .facts { display: grid; grid-template-columns: auto 1fr; gap: 4px 14px; font-size: 13px; color: var(--muted); }
    .facts b { text-align: right; font: 700 14px var(--heading); color: var(--text); } .facts b.up { color: var(--good); }
    .sub { margin: 0; color: var(--muted); font-size: 14px; }
    .buttons { display: flex; gap: 10px; align-items: center; justify-content: flex-end; padding-top: 12px; border-top: 1px solid var(--line); }
    .buttons .muted { margin-right: auto; color: var(--faint); font-size: 13px; }
    .btn { height: 48px; padding: 0 20px; border-radius: 13px; border: 1px solid var(--line-strong); background: var(--fill); color: var(--text);
      font: 700 16px var(--heading); cursor: pointer; display: inline-flex; align-items: center; gap: 10px; }
    .btn.primary { background: var(--accent); color: var(--accent-ink); border-color: var(--accent); }
    .btn kbd { font: 800 12px var(--body-font); width: 22px; height: 22px; border-radius: 50%; display: inline-grid; place-items: center; background: rgba(0, 0, 0, .25); }
  `,
})
export class FriendliesDialog extends PadDialog {
  private readonly api = inject(CareerApi);
  private readonly notify = inject(Notify);
  private readonly ref = inject(MatDialogRef<FriendliesDialog, boolean>);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly money = money;

  protected readonly view = signal(inject<FriendliesView>(MAT_DIALOG_DATA));
  protected readonly dateIndex = signal(0);
  protected readonly current = computed<FriendlyDate>(() => this.view().dates[Math.min(this.dateIndex(), this.view().dates.length - 1)]);
  /** The offer with the focus: an id, 0 for "keep it free", null when the focus is on the dates. */
  protected readonly focusedOffer = signal<number | null>(null);
  protected readonly inOffers = computed(() => this.focusedOffer() !== null);
  /** What the lower panel tells about: the club in focus, else the one on the date. */
  protected readonly shown = computed<FriendlyOffer | null>(() => {
    const f = this.focusedOffer();
    if (f === 0) return null;
    return this.current().offers.find(o => o.id === f) ?? this.pickedOf(this.current());
  });

  protected override second? = () => void this.reset();
  protected padHints() { return this.inOffers() ? 'A Pick · B Back to the dates · X Done · Y Assistant\'s six' : 'A Who asked · X Done · Y Assistant\'s six · B Later'; }
  protected main() { void this.confirm(); }

  protected pickedOf(d: FriendlyDate) { return d.offers.find(o => o.picked) ?? null; }
  protected offersIn(region: string) { return this.current().offers.filter(o => o.region === region); }
  protected dot(region: string) { return REGION_DOTS[region] ?? 'var(--faint)'; }
  protected label(g: string) { return GIVES[g]?.label ?? g; }
  protected tone(g: string) { return GIVES[g]?.tone ?? ''; }
  protected day(iso: string) {
    const d = new Date(iso + 'T12:00:00');
    return d.toLocaleDateString('en-GB', { weekday: 'short', day: 'numeric', month: 'short' });
  }

  protected atDate(i: number) {
    this.dateIndex.set(i);
    this.focusedOffer.set(null);
  }

  /** A on a date, or ▶: into who asked for it, at the club on it. */
  protected intoOffers(i: number) {
    this.dateIndex.set(i);
    // after the list has been drawn for the date
    setTimeout(() => {
      const offs = Array.from(this.host.nativeElement.querySelectorAll<HTMLElement>('[data-off]'));
      this.focusOffer(offs.find(o => o.classList.contains('on')) ?? offs[0]);
    }, 30);
  }

  /** The state moves with the focus here, not only on the focus event, which a window in the background holds back. */
  private focusDate(i: number) {
    const n = Math.max(0, Math.min(this.view().dates.length - 1, i));
    this.atDate(n);
    this.host.nativeElement.querySelector<HTMLElement>(`[data-day="${n}"]`)?.focus();
  }

  private focusOffer(el: HTMLElement | undefined) {
    if (!el) return;
    this.focusedOffer.set(Number(el.getAttribute('data-off')));
    el.focus();
  }

  /** The dates move with ▲ ▼ and hand over with ▶; B comes back from who asked, and from the dates leaves it for later. */
  protected keys(e: KeyboardEvent) {
    const onDay = (e.target as HTMLElement).closest('[data-day]');
    if (e.key === 'Escape') {
      e.preventDefault();
      e.stopPropagation();
      if (this.inOffers()) this.focusDate(this.dateIndex());
      else this.ref.close(false);
      return;
    }
    const onOffer = (e.target as HTMLElement).closest('[data-off]');
    if (onOffer) {
      // who asked, one after another; ◀ goes back to the dates
      const offs = Array.from(this.host.nativeElement.querySelectorAll<HTMLElement>('[data-off]'));
      const at = offs.indexOf(onOffer as HTMLElement);
      if (e.key === 'ArrowLeft') { e.preventDefault(); this.focusDate(this.dateIndex()); }
      else if (e.key === 'ArrowDown' || e.key === 'ArrowRight') { e.preventDefault(); this.focusOffer(offs[Math.min(offs.length - 1, at + 1)]); }
      else if (e.key === 'ArrowUp') { e.preventDefault(); this.focusOffer(offs[Math.max(0, at - 1)]); }
      return;
    }
    if (!onDay) return;
    if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
      e.preventDefault();
      this.focusDate(this.dateIndex() + (e.key === 'ArrowDown' ? 1 : -1));
    } else if (e.key === 'ArrowRight') {
      e.preventDefault();
      this.intoOffers(this.dateIndex());
    }
  }

  protected async pick(o: FriendlyOffer | null) {
    const date = this.current().date;
    await this.notify.guard(async () => {
      this.view.set(await this.api.pickFriendly(date, o?.id ?? null));
      this.focusDate(this.dateIndex());
      this.claim();
    });
  }

  protected async reset() {
    await this.notify.guard(async () => this.view.set(await this.api.resetFriendlies()));
  }

  private async confirm() {
    await this.notify.guard(async () => {
      const r = await this.api.confirmFriendlies();
      this.notify.info(r.message);
      this.ref.close(true);
    });
  }
}
