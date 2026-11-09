import { Component, computed, input, output } from '@angular/core';
import { CountryStructure, LeagueStructure } from '../../core/models';
import { Relation, relationIcon, relationsOf, shapeOf } from './relations';

/** Up first, then down, then what is played for, then the groups played together. */
const order = { up: 0, down: 1, playoff: 2, joins: 3 } as const;
const byKind = (a: Relation, b: Relation) => order[a.kind] - order[b.kind];

interface Band { level: number; leagues: { league: LeagueStructure; shape: string[]; problems: number }[]; links: Relation[]; inside: Relation[] }

/**
 * A country's pyramid as one picture: each level a band of league cards that say what their
 * season is, and between two levels every way clubs cross it, in words — who goes up, who comes
 * down, who plays off against whom, which clubs play a group of the other division — with how
 * many cross each way. A league opens in the editor from its card.
 */
@Component({
  selector: 'app-pyramid-view',
  template: `
    <div class="pyramid">
      <p class="intro">How {{ structure().name }}'s leagues are tied together. Read each band down the page: the league cards
        say what a season is, the links between them say how clubs cross from one level to the next.</p>
      @for (b of bands(); track b.level) {
        <div class="band">
          <div class="level"><b>{{ b.level }}</b><span>Level</span></div>
          <div class="cards">
            @for (c of b.leagues; track c.league.id) {
              <button class="card" [class.bad]="c.problems > 0" (click)="pick.emit(c.league.id)">
                <span class="name">{{ c.league.name }}</span>
                <span class="meta">{{ c.league.clubs }} clubs{{ c.league.bottom ? ' · bottom of the pyramid' : '' }}{{ c.problems ? ' · ' + c.problems + ' to fix' : '' }}</span>
                <span class="shape">@for (step of c.shape; track $index) { <i>{{ step }}</i> }</span>
              </button>
            }
          </div>
          @if (b.inside.length) {
            <div class="links inside">
              @for (r of b.inside; track $index) { <div class="link" [attr.data-kind]="r.kind"><b>{{ icon(r) }}</b><span>{{ r.text }}</span></div> }
            </div>
          }
        </div>
        @if (b.links.length || hasBelow(b.level)) {
          <div class="boundary">
            <div class="rail"><span class="arrow up">▲</span><span class="arrow down">▼</span></div>
            <div class="links">
              @for (r of b.links; track $index) { <div class="link" [attr.data-kind]="r.kind"><b>{{ icon(r) }}</b><span>{{ r.text }}</span></div> }
              @if (!b.links.length) { <div class="link none"><span>Nothing ties level {{ b.level }} to level {{ b.level + 1 }}: nobody goes up or down between them.</span></div> }
            </div>
            @if (balance(b.level); as bal) {
              <div class="balance" [class.off]="bal.up !== bal.down">
                <span class="up">▲ {{ bal.up }} up</span>
                <span class="down">▼ {{ bal.down }} down</span>
                <small>{{ bal.up === bal.down ? 'the leagues keep their sizes' : 'the sizes change' }}</small>
              </div>
            } @else if (b.links.length) {
              <div class="balance"><small>Decided where the two divisions play together, so it can't be counted ahead</small></div>
            }
          </div>
        }
      }
      <div class="key">
        <span data-kind="up"><b>▲</b> goes up</span><span data-kind="down"><b>▼</b> goes down</span>
        <span data-kind="playoff"><b>⇅</b> plays off for a place</span><span data-kind="joins"><b>⇄</b> plays a group of another league</span>
      </div>
    </div>
  `,
  styles: `
    :host { display: block; overflow: auto; min-height: 0; flex: 1; }
    .pyramid { display: flex; flex-direction: column; gap: 0; padding: 4px 4px 16px; }
    .intro { margin: 0 0 14px; color: var(--muted); font-size: 13px; line-height: 1.5; }
    .band { display: grid; grid-template-columns: 64px 1fr; gap: 6px 14px; padding: 12px; border-radius: 14px;
      background: var(--panel-2, rgba(255,255,255,.03)); border: 1px solid var(--line); }
    .level { grid-row: span 2; display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 2px; }
    .level b { font: 700 30px var(--heading); color: var(--accent); line-height: 1; }
    .level span { font-size: 10px; text-transform: uppercase; letter-spacing: .1em; color: var(--faint); }
    .cards { display: grid; grid-template-columns: repeat(auto-fill, minmax(230px, 1fr)); gap: 10px; }
    .card { display: flex; flex-direction: column; align-items: flex-start; gap: 4px; padding: 12px 14px; border-radius: 12px; text-align: left;
      border: 1px solid var(--line-strong); background: var(--bg-raised); color: var(--text); font: inherit; cursor: pointer; transition: border-color .12s, background .12s; }
    .card:hover { border-color: var(--accent); background: var(--hover); }
    .card.bad { border-color: var(--danger); }
    .card .name { font: 700 17px var(--heading); text-transform: uppercase; letter-spacing: .02em; }
    .card .meta { font-size: 12px; color: var(--muted); }
    .shape { display: flex; flex-wrap: wrap; gap: 4px; margin-top: 2px; }
    .shape i { font-style: normal; font-size: 11.5px; padding: 2px 8px; border-radius: 999px; background: rgba(255,255,255,.06); color: var(--text); }
    .boundary { display: grid; grid-template-columns: 64px 1fr 150px; gap: 14px; align-items: center; padding: 10px 12px; }
    .rail { display: flex; flex-direction: column; align-items: center; gap: 2px; font-size: 13px; }
    .rail .up { color: #34d399; } .rail .down { color: #f87171; }
    .links { display: flex; flex-direction: column; gap: 6px; }
    .links.inside { grid-column: 2; }
    .link { display: flex; gap: 10px; align-items: baseline; padding: 7px 12px; border-radius: 10px; font-size: 13px; line-height: 1.45;
      background: color-mix(in srgb, var(--k, #94a3b8) 9%, transparent); border-left: 3px solid var(--k, #94a3b8); }
    .link b { color: var(--k); font-size: 13px; width: 14px; flex: none; text-align: center; }
    [data-kind='up'] { --k: #34d399; } [data-kind='down'] { --k: #f87171; } [data-kind='playoff'] { --k: #fb923c; } [data-kind='joins'] { --k: #60a5fa; }
    .link.none { --k: var(--line-strong); color: var(--muted); }
    .balance { display: flex; flex-direction: column; gap: 2px; padding: 8px 12px; border-radius: 10px; border: 1px solid var(--line);
      font: 700 14px var(--heading); text-transform: uppercase; letter-spacing: .03em; }
    .balance .up { color: #34d399; } .balance .down { color: #f87171; }
    .balance small { font: 400 11px Inter, sans-serif; text-transform: none; letter-spacing: 0; color: var(--muted); }
    .balance.off { border-color: var(--warning, #f5b84b); }
    .balance.off small { color: var(--warning, #f5b84b); }
    .key { display: flex; flex-wrap: wrap; gap: 14px; margin-top: 14px; font-size: 12px; color: var(--muted); }
    .key b { color: var(--k); margin-right: 4px; }
    @media (max-width: 1100px) { .boundary { grid-template-columns: 40px 1fr; } .balance { grid-column: 2; flex-direction: row; gap: 12px; align-items: baseline; } }
  `,
})
export class PyramidView {
  readonly structure = input.required<CountryStructure>();
  /** Problems found per league id, so a card can show it has some. */
  readonly problemsOf = input<Record<string, number>>({});
  /** Bumped by the page after every change, so the picture is worked out again. */
  readonly version = input(0);
  readonly pick = output<string>();

  private readonly relations = computed(() => (this.version(), relationsOf(this.structure())));

  protected readonly bands = computed<Band[]>(() => {
    this.version();
    const s = this.structure();
    const levels = [...new Set(s.leagues.map(l => l.level))].sort((a, b) => a - b);
    return levels.map(level => ({
      level,
      leagues: s.leagues.filter(l => l.level === level).map(league => ({ league, shape: shapeOf(league), problems: this.problemsOf()[league.id] ?? 0 })),
      // what crosses from this level to the next, and what stays inside it (parallel leagues)
      links: this.relations().filter(r => r.levels[0] === level && r.levels[1] === level + 1).sort(byKind),
      inside: this.relations().filter(r => r.levels[0] === level && r.levels[1] === level),
    }));
  });

  protected hasBelow(level: number) {
    return this.structure().leagues.some(l => l.level === level + 1);
  }

  /** How many clubs cross the boundary under a level each season, each way. */
  protected balance(level: number) {
    const links = this.relations().filter(r => r.levels[0] === level && r.levels[1] === level + 1);
    if (!links.length || links.some(r => !r.counted)) return null;
    return { up: links.reduce((n, r) => n + r.up, 0), down: links.reduce((n, r) => n + r.down, 0) };
  }

  protected icon(r: Relation) { return relationIcon(r); }
}
