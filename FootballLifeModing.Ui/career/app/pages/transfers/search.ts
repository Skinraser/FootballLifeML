import { Component, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { SearchQuery } from '../../core/models';
import { NEW_QUERY, TransferStep, TxBar, TX_STYLES, needQuery } from './common';

interface Start { title: string; text: string; meta: string; query: SearchQuery; need?: string; refine?: boolean; count?: number | null }

/**
 * The first question of a search: who are you looking for? A gap in your squad fills the filters
 * in for you, a saved search brings its own back, and "build your own" starts from nothing and goes
 * to the filters. Every way in says how many it finds before you take it.
 */
@Component({
  selector: 'fl-transfers-search',
  imports: [FormsModule, TxBar],
  template: `
    <div class="tx">
      <fl-tx-bar [crumbs]="['Transfers', 'Search']" />
      <div class="tx-body">
        <div class="ask">
          <h2>Who are you looking for?</h2>
          <label class="name">
            <input data-search type="search" placeholder="Or type a name and press Enter" [(ngModel)]="text" (keydown.enter)="byName()" />
          </label>
        </div>
        @if (needs().length) {
          <span class="k">Gaps in your squad</span>
          <div class="starts">
            @for (s of needs(); track $index; let i = $index) {
              <button type="button" class="start need" [attr.data-first]="i === 0 ? '' : null" (click)="take(s)">
                <b><span class="pos">{{ s.need }}</span> {{ s.title }}</b>
                <p>{{ s.text }}</p>
                <span class="meta">{{ s.meta }}<em>{{ shown(s.count) }}</em></span>
              </button>
            }
          </div>
        }
        <span class="k">{{ needs().length ? 'Or' : 'Start from' }}</span>
        <div class="starts">
          @for (s of others(); track $index; let i = $index) {
            <button type="button" class="start" [attr.data-first]="!needs().length && i === 0 ? '' : null" (click)="take(s)">
              <b>{{ s.title }}</b>
              <p>{{ s.text }}</p>
              <span class="meta">{{ s.meta }}<em>{{ shown(s.count) }}</em></span>
            </button>
          }
        </div>
      </div>
    </div>
  `,
  styles: [TX_STYLES, `
    .tx-body { overflow: auto; }
    .ask { display: flex; align-items: center; gap: 24px; flex-wrap: wrap; }
    .ask h2 { margin: 0; font: 800 34px/1 var(--heading); }
    .name { margin-left: auto; }
    .name input { width: 340px; height: 44px; padding: 0 14px; border-radius: 12px; border: 1px solid var(--line-strong); background: var(--inset);
      color: var(--text); font: 500 14px var(--body-font); }
    .name input:focus { outline: none; border-color: var(--accent-line); }
    .starts { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 14px; }
    .start { text-align: left; display: flex; flex-direction: column; gap: 6px; min-height: 124px; padding: 16px 20px; border-radius: 16px;
      background: linear-gradient(180deg, var(--panel), var(--panel-2)); border: 1px solid var(--line); color: var(--text); cursor: pointer; }
    .start:hover { border-color: var(--accent-line); }
    .start.need { border-color: color-mix(in srgb, var(--accent) 32%, transparent); }
    .start b { font: 700 21px/1.15 var(--heading); display: flex; align-items: center; gap: 8px; }
    .start p { margin: 0; color: var(--muted); font-size: 13.5px; }
    .meta { margin-top: auto; display: flex; gap: 8px; color: var(--faint); font-size: 12.5px; }
    .meta em { margin-left: auto; font-style: normal; font-weight: 700; color: var(--purple); white-space: nowrap; }
  `],
})
export class TransfersSearchPage extends TransferStep {
  protected override readonly hints = 'A Start here · Y Search by name · B Back';
  protected override readonly hasSecondary = true;
  protected readonly needs = signal<Start[]>([]);
  protected readonly others = signal<Start[]>([]);
  protected text = '';

  protected async load() {
    await this.flow.loadLists();
    const needs: Start[] = this.flow.needs().map(n => ({
      title: n.title, text: n.detail, need: n.position, query: needQuery(n),
      meta: [n.position, n.kind === 'age' ? 'up to 29' : '', 'would come', 'affordable'].filter(Boolean).join(' · '),
    }));
    const others: Start[] = [
      { title: 'Build your own search', text: 'Position, age, money, where he plays: one question at a time.', meta: 'Nothing set yet', query: NEW_QUERY, refine: true },
      ...this.flow.saved().map(s => ({ title: `“${s.name}”`, text: 'Your saved search', meta: 'Its filters as you left them', query: s.query })),
      { title: 'Free agents', text: 'No fee to agree: only his wages.', meta: 'Out of contract', query: { availability: 'free' } },
      { title: 'Up for sale', text: 'Players their clubs have listed: they will sell.', meta: 'Listed', query: { availability: 'listed' } },
      { title: 'Up for loan', text: 'Players their clubs would lend: a share of his wages and no fee.', meta: 'Loan', query: { availability: 'loan' } },
      { title: 'Contracts running out', text: 'Six months or less left: cheap now, free in the summer.', meta: 'Contract ≤ 6 months', query: { availability: 'expiring' } },
    ];
    this.needs.set(needs);
    this.others.set(others);
    this.focus('[data-first]');
    // the counts come after the cards, so the screen is there at once
    const all = [...needs, ...others];
    const counts = await Promise.all(all.map(s => this.flow.count({ ...NEW_QUERY, ...s.query }).catch(() => null)));
    all.forEach((s, i) => s.count = counts[i]);
    this.needs.set([...needs]);
    this.others.set([...others]);
  }

  protected shown(n: number | null | undefined) {
    if (n === undefined) return '…';
    if (n === null) return '';
    return `${n >= 5000 ? '5,000+' : n.toLocaleString('en-GB')} players`;
  }

  protected take(s: Start) {
    this.flow.start(s.refine ? 'Your search' : s.title.replace(/[“”]/g, ''), s.query);
    void this.router.navigateByUrl(s.refine ? '/transfers/refine' : '/transfers/results');
  }

  protected byName() {
    const t = this.text.trim();
    if (!t) return;
    this.flow.start(`“${t}”`, { text: t });
    void this.router.navigateByUrl('/transfers/results');
  }

  protected override secondary() {
    document.querySelector<HTMLElement>('.tx [data-search]')?.focus();
  }
}
