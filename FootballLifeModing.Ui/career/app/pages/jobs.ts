import { Component, computed, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { Crest } from '@ui/shared/crest';
import { day } from '../core/format';
import { JobOffer, JobsView, Spell, Vacancy } from '../core/models';
import { CareerPage } from '../shared/career-page';
import { PageHead } from '../shared/page-head';

/**
 * The manager market: the jobs open around the world, what you and a club have said to each
 * other, and the spells you have had. The world keeps no managers of its own, so a job is open
 * because the club is doing badly, and one nobody takes is filled by somebody unnamed.
 */
@Component({
  selector: 'fl-jobs',
  imports: [Crest, MatButtonModule, PageHead],
  template: `
    @if (jobs(); as j) {
      <div class="screen jobs">
        <fl-page-head eyebrow="Manager market" heading="Jobs"
                      [text]="j.vacancies.length + ' job' + (j.vacancies.length === 1 ? '' : 's') + ' open around the world, and what the papers are saying.'">
          <span class="chip">Your reputation · {{ j.reputation }}</span>
          <span class="chip">Jobs up to {{ j.ceiling }} will look at you</span>
          <label class="only"><input type="checkbox" [checked]="onlyMine()" (change)="setOnlyMine($any($event.target).checked)" />
            Only jobs I can get</label>
        </fl-page-head>

        <div class="filter-bar">
          <div class="segments plain">
            @for (t of tabs; track t; let i = $index) {
              <button [class.on]="tab() === i" (click)="selectTab(i)">{{ t }}<small>{{ counts(j)[i] }}</small></button>
            }
          </div>
          <span class="spacer"></span>
          <span class="chip" [class.good]="j.managing" [class.warn]="!j.managing">
            {{ j.managing ? 'Manager of ' + j.club : 'Between jobs since ' + day(j.unemployedSince) }}</span>
          @if (j.country) { <span class="chip good">Manager of {{ j.country }}</span> }
        </div>

        <div class="jobs-split">
          <!-- every job open, as the canvas lays them out in cards -->
          <section class="cards" aria-label="Open jobs">
            @if (tab() === 0) {
              <!-- one list for every job, clubs and countries, a confederation at a time -->
              @for (g of groups(j); track g.name) {
                <h3 class="conf">{{ g.name }}<small>{{ g.jobs.length }} open{{ g.nations ? ' · ' + g.nations + ' national' : '' }}</small></h3>
              @for (v of g.jobs; track v.clubId) {
                <button class="job-card panel" [class.on]="v.clubId === picked()" [class.nation]="v.kind === 'nation'" (click)="picked.set(v.clubId)">
                  <div class="top">
                    <fl-crest kind="clubs" [id]="v.clubId" [name]="v.club" style="--crest-size: 44px" />
                    <span class="who"><b>{{ v.club }}</b><small>{{ where(v) }}</small></span>
                    <span class="tag" [style.background]="v.tagBg" [style.color]="v.tagFg">{{ v.tag }}</span>
                  </div>
                  <div class="figures">
                    <div><span class="label">Job size</span><b class="n">{{ v.size }}</b></div>
                    <div><span class="label">Reach</span><b class="n info">{{ v.reach }}</b></div>
                    <div><span class="label">Closes</span><b class="n">{{ v.closes }}</b></div>
                  </div>
                  <p class="why">{{ v.reason }}</p>
                  <div class="chance">
                    <span class="muted">Your assistant</span><b [style.color]="v.colour">{{ v.say }}</b>
                  </div>
                </button>
              }
              } @empty {
                <p class="empty-state">No jobs are open just now. A club's falls open when its season goes badly wrong,
                  a country's when it keeps losing to sides it should beat.</p>
              }
            }
          </section>

          <section class="panel list" [class.hidden]="tab() === 0">
            <div class="panel-head">
              <h2 class="title">{{ tabs[tab()] }}<span class="sub">{{ counts(j)[tab()] }}</span></h2>
            </div>
            <div class="scroller">
              @switch (tab()) {
                @case (1) {
                  @for (o of talkingOf(j); track o.id) {
                    <button class="job" [class.on]="o.id === pickedOffer()" (click)="pickedOffer.set(o.id)">
                      <fl-crest kind="clubs" [id]="o.clubId" [name]="o.club" style="--crest-size: 30px" />
                      <span class="body"><b>{{ o.club }}</b><small>{{ o.job === 'nation' ? 'National team' : o.competition }}</small></span>
                      <span class="chip" [class.good]="o.kind === 'approach'">{{ o.kind === 'approach' ? 'Offered to you' : 'You applied' }}</span>
                    </button>
                  } @empty { <p class="empty-state">You are not talking to anybody.</p> }
                }
                @case (2) {
                  <table class="plain">
                    <thead><tr><th>Club</th><th>From</th><th>To</th><th class="num">P</th><th class="num">W–D–L</th><th>How it ended</th></tr></thead>
                    <tbody>
                      @for (s of spellsOf(j); track s.started + s.club) {
                        <tr>
                          <td>{{ s.club }}@if (s.kind === 'nation') {<small class="muted"> · national team</small>}</td><td>{{ day(s.started) }}</td><td>{{ s.ended ? day(s.ended) : '–' }}</td>
                          <td class="num">{{ s.record.played }}</td>
                          <td class="num">{{ s.record.won }}–{{ s.record.drawn }}–{{ s.record.lost }}</td>
                          <td class="muted">{{ s.ended ? s.why : 'in the job' }}</td>
                        </tr>
                      } @empty { <tr><td colspan="6" class="muted">No spells yet.</td></tr> }
                    </tbody>
                  </table>
                }
              }
            </div>
          </section>

          <!-- the one you are reading -->
          <section class="panel scroll detail">
            @switch (tab()) {
              @case (0) {
                @if (vacancy(); as v) {
                  <div class="club-banner">
                    <fl-crest kind="clubs" [id]="v.clubId" [name]="v.club" style="--crest-size: 62px" />
                    <div>
                      <span class="eyebrow">{{ v.confederation ? v.confederation + ' · ' : '' }}{{ where(v) }}</span>
                      <h2>{{ v.club }}</h2>
                    </div>
                    <span class="verdict" [style.color]="verdictColour(v)" [style.border-color]="verdictColour(v)">{{ verdictWord(v) }}</span>
                  </div>
                  <p class="why-tile">{{ v.reason }}.</p>
                  <!-- what the board will weigh, as your assistant reads it: the club decides on these, not a roll -->
                  <div class="weigh">
                    <span class="label">What they will weigh</span>
                    @for (f of v.factors ?? []; track f.label) {
                      <div class="factor" [class]="'factor ' + f.tone">
                        <span class="key">{{ f.label }}</span><span class="txt">{{ f.read }}</span>
                      </div>
                    }
                    @if (v.read) { <p class="assistant">{{ v.read }}</p> }
                  </div>
                  <div class="tiles">
                    <div class="tile rule-info"><span>Job size</span><b>{{ v.reputation }}</b><small>wants a manager of about this</small></div>
                    <div class="tile rule-accent"><span>Your reputation</span><b class="accent">{{ j.reputation }}</b>
                      <small>you can reach up to {{ j.ceiling }}</small></div>
                    <div class="tile" [class.good]="v.verdict === 'yes'" [class.bad]="v.verdict === 'no'"><span>They would answer</span>
                      <b class="small">{{ v.decides ? day(v.decides) : '—' }}</b></div>
                    <div class="tile rule-purple"><span>They appoint by</span><b class="small">{{ day(v.closes) }}</b></div>
                  </div>
                  <div class="actions">
                    @if (v.talking) {
                      <p class="muted">You are already talking to them.</p>
                    } @else if (v.turnedDownUntil) {
                      <p class="muted">They turned you down lately, and will not read another application from you
                        before {{ day(v.turnedDownUntil) }}.</p>
                    } @else if (!v.within) {
                      <p class="muted">Out of your reach for now — a job of {{ v.reputation }} against your {{ j.ceiling }}.
                        Reputation is most of that reach, and a board that is delighted with you and a reputation that is
                        climbing widen it; come back to this one when both are.</p>
                    } @else {
                      <button matButton="filled" (click)="apply(v)">Apply for this job</button>
                    }
                  </div>
                } @else { <p class="empty-state">Pick a job to read about it.</p> }
              }
              @case (1) {
                @if (offer(); as o) {
                  <div class="club-banner">
                    <fl-crest kind="clubs" [id]="o.clubId" [name]="o.club" style="--crest-size: 62px" />
                    <div>
                      <span class="eyebrow">{{ o.job === 'nation' ? 'National team' : o.competition }}</span>
                      <h2>{{ o.club }}</h2>
                      <p>{{ o.note }}</p>
                    </div>
                  </div>
                  <p class="muted">{{ o.kind === 'application' ? 'They answer by ' + day(o.by) : 'On the table until ' + day(o.by) }}.</p>
                  @if (o.kind === 'approach') {
                    <div class="actions">
                      <button matButton="filled" (click)="accept(o)">Take the job</button>
                      <button matButton="outlined" (click)="decline(o)">Turn it down</button>
                    </div>
                  }
                } @else { <p class="empty-state">Pick one to read it.</p> }
              }
              @case (2) {
                <div class="panel-head"><h2 class="title">Leave your club</h2></div>
                @if (j.managing) {
                  <p class="muted">Resigning leaves you out of work. The world plays on without you, {{ j.club }} look for somebody
                    else, and you take another job when one comes.</p>
                  <div class="actions">
                    @if (confirm() === 'club') {
                      <button matButton="filled" class="danger-button" (click)="resign('club')">Press again to resign</button>
                      <button matButton="outlined" (click)="confirm.set(null)">Stay</button>
                    } @else {
                      <button matButton="outlined" class="danger-button" (click)="confirm.set('club')">Resign</button>
                    }
                  </div>
                } @else {
                  <p class="muted">You have no club to leave.</p>
                }
                @if (j.country) {
                  <div class="panel-head"><h2 class="title">Leave your country</h2></div>
                  <p class="muted">Resigning hands {{ j.country }} back to its association. Your club job is not touched.</p>
                  <div class="actions">
                    @if (confirm() === 'nation') {
                      <button matButton="filled" class="danger-button" (click)="resign('nation')">Press again to resign</button>
                      <button matButton="outlined" (click)="confirm.set(null)">Stay</button>
                    } @else {
                      <button matButton="outlined" class="danger-button" (click)="confirm.set('nation')">Resign</button>
                    }
                  </div>
                }
              }
            }
          </section>

          <!-- what the papers say -->
          <aside class="paper brief">
            <h2 class="masthead">In brief</h2>
            <span class="strap">What's been said about the job market</span>
            <hr />
            <h3 class="rumours">Rumours & links <i>{{ vacancies(j).length }}</i></h3>
            @for (v of vacancies(j).slice(0, 6); track v.clubId) {
              <article class="story">
                <span class="source">{{ v.competition ?? 'The wire' }}<em>{{ day(v.closes) }}</em></span>
                <h4>{{ headline(v, j) }}</h4>
              </article>
            } @empty {
              <p class="quiet">Nothing doing. Every club in the world is happy with its manager — for now.</p>
            }
          </aside>
        </div>
      </div>
    }
  `,
  styles: `
    .conf { grid-column: 1 / -1; display: flex; align-items: baseline; gap: 10px; margin: 6px 0 -4px;
      font: 700 18px var(--heading); text-transform: uppercase; letter-spacing: .06em; }
    .conf:not(:first-child) { margin-top: 14px; }
    .conf small { font: 500 12px var(--body-font); text-transform: none; letter-spacing: 0; color: var(--faint); }
    .job-card.nation { background-image: linear-gradient(135deg, rgba(140, 196, 255, .07), transparent 60%); }
    /* ----------------------------------------- the job market, as the canvas lays it out */
    .jobs-split { display: grid; grid-template-columns: minmax(0, 1fr) minmax(420px, 520px);
      grid-template-rows: minmax(0, 1.5fr) minmax(0, 1fr); gap: 18px; min-height: 0; }
    .jobs-split > .detail { grid-column: 2; grid-row: 1; min-height: 0; }
    .jobs-split > .brief { grid-column: 2; grid-row: 2; min-height: 0; overflow: auto; }
    .jobs-split > .cards { grid-row: 1 / span 2; }
    .cards { display: grid; grid-template-columns: repeat(auto-fill, minmax(260px, 1fr)); grid-auto-rows: min-content;
      gap: 14px; overflow-y: auto; min-height: 0; align-content: start; }
    .job-card { display: flex; flex-direction: column; gap: 12px; padding: 16px; text-align: left; cursor: pointer;
      color: var(--text); font: inherit; }
    .job-card.on { border-color: rgba(245, 184, 61, .55); box-shadow: 0 0 0 3px rgba(245, 184, 61, .14), var(--card-shadow); }
    .job-card .top { display: flex; align-items: center; gap: 12px; }
    .job-card .who { flex: 1; min-width: 0; }
    .job-card .who b { display: block; font: 700 20px var(--heading); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .job-card .who small { display: block; font-size: 12px; color: var(--faint); margin-top: 4px;
      white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .job-card .tag { font-size: 10px; font-weight: 700; letter-spacing: .1em; padding: 3px 8px; border-radius: 6px; white-space: nowrap; }
    .job-card .figures { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 8px; }
    .job-card .figures b { display: block; margin-top: 3px; font-size: 18px; }
    .job-card .figures .info { color: #8cc4ff; }
    .job-card .why { margin: 0; font-size: 12px; color: var(--muted); line-height: 1.4;
      display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; overflow: hidden; }
    .job-card .chance { margin-top: auto; }
    .job-card .chance { display: flex; justify-content: space-between; align-items: baseline; font-size: 11px; color: var(--faint); }
    .job-card .chance b { font-size: 13px; }
    .list.hidden { display: none; }

    .club-banner .verdict { margin-left: auto; padding: 6px 12px; border: 1px solid; border-radius: 8px; white-space: nowrap;
      font: 700 14px var(--heading); text-transform: uppercase; letter-spacing: .06em; }
    .weigh { display: flex; flex-direction: column; gap: 6px; margin-top: 14px; }
    .factor { display: grid; grid-template-columns: 96px 1fr; gap: 12px; padding: 7px 10px; border-radius: 8px;
      background: rgba(255, 255, 255, .03); border-left: 3px solid var(--line-strong); font-size: 12.5px; line-height: 1.4; }
    .factor .key { color: var(--faint); font-size: 11px; text-transform: uppercase; letter-spacing: .08em; padding-top: 1px; }
    .factor.good { border-left-color: #3DD9C1; }
    .factor.bad { border-left-color: #FF8C97; }
    .weigh .assistant { margin: 6px 0 0; font-size: 13px; color: var(--text); font-style: italic; }
    .why-tile { margin: 0; padding: 12px 14px; border-radius: 12px; background: rgba(255, 255, 255, .03);
      border: 1px solid var(--line); font-size: 13px; color: var(--muted); line-height: 1.5; }

    /* One column is one column: without putting the panels back in it, the ones sent to column 2
       made a second column of their own, the list was squeezed to nothing and the panel with
       "Apply for this job" at the foot of it stood off the side of the window. */
    @media (max-width: 1400px) {
      .jobs-split { grid-template-columns: minmax(0, 1fr); grid-template-rows: minmax(0, 1.1fr) minmax(0, 1fr); }
      .jobs-split > .cards { grid-column: 1; grid-row: 1; }
      .jobs-split > .detail { grid-column: 1; grid-row: 2; }
      .jobs-split > .brief { display: none; }
    }
    .jobs { grid-template-rows: auto auto 1fr; }
    .three { display: grid; grid-template-columns: minmax(260px, 1fr) minmax(0, 1.5fr) minmax(280px, 1fr); gap: 14px; min-height: 0; }
    .spacer { flex: 1; }
    .only { display: flex; align-items: center; gap: 7px; font-size: 12.5px; color: var(--muted); cursor: pointer; }

    .list { display: flex; flex-direction: column; min-height: 0; padding: 12px; }
    .scroller { overflow: auto; min-height: 0; }
    .job { display: grid; grid-template-columns: 30px 1fr auto; gap: 10px; align-items: center; width: 100%; padding: 8px;
      border: 0; border-bottom: 1px solid var(--line); background: none; color: var(--text); text-align: left; font: inherit; cursor: pointer; }
    .job:hover { background: var(--hover); }
    .job.on { background: var(--panel-3); box-shadow: inset 3px 0 0 var(--accent); }
    .job b { display: block; font-size: 13px; font-weight: 600; }
    .job small { display: block; font-size: 11.5px; color: var(--muted); }
    .job .fit { padding: 2px 8px; border: 1px solid var(--line-strong); border-radius: 4px; font: 600 10.5px var(--body-font);
      text-transform: uppercase; letter-spacing: .06em; color: var(--muted); white-space: nowrap; }
    .job .fit.strong { color: var(--good); border-color: rgba(53, 208, 127, .45); }
    .job .fit.possible { color: var(--info); border-color: rgba(74, 140, 255, .45); }
    .job .fit.long { color: var(--warning); border-color: rgba(255, 159, 67, .45); }

    .club-banner { display: flex; align-items: center; gap: 16px; padding: 16px 18px; margin-bottom: 14px; border-radius: 8px;
      background: linear-gradient(100deg, #1d3f2c, #16233f 72%); }
    .club-banner .eyebrow { font: 600 9.5px var(--body-font); text-transform: uppercase; letter-spacing: .12em; color: var(--muted); }
    .club-banner h2 { margin: 2px 0 4px; font: 700 34px/1 var(--heading); }
    .club-banner p { margin: 0; color: var(--muted); font-size: 13px; }
    .tiles .tile b.small { font-size: 16px; }

    /* the press column */
    .brief { overflow: auto; min-height: 0; }
    .brief .masthead { font: 700 40px/1 var(--heading); }
    .brief .strap { font-family: var(--serif); font-style: italic; font-size: 13px; color: var(--paper-muted); }
    .brief hr { border-top: 2px solid var(--paper-ink); }
    .brief .rumours { display: flex; align-items: center; gap: 8px; margin: 0 0 10px; padding: 5px 9px; background: var(--paper-red);
      color: var(--paper); font: 700 15px var(--heading); text-transform: uppercase; letter-spacing: .05em; }
    .brief .rumours i { margin-left: auto; font-style: normal; font-size: 12px; }
    .brief .story { padding: 9px 0; border-bottom: 1px solid var(--paper-line); }
    .brief .source { display: flex; justify-content: space-between; gap: 8px; font: 600 9px var(--body-font);
      text-transform: uppercase; letter-spacing: .1em; color: var(--paper-red); }
    .brief .source em { font-style: normal; color: var(--paper-muted); }
    .brief h4 { margin: 4px 0 0; font: 700 15px var(--heading); text-transform: uppercase; letter-spacing: -.01em; }
    .brief .quiet { color: var(--paper-muted); font-style: italic; }

    @media (max-width: 1400px) { .three { grid-template-columns: minmax(240px, 1fr) minmax(0, 1.4fr); } .brief { display: none; } }
  `,
})
export class JobsPage extends CareerPage {
  protected override readonly tabs = ['Open jobs', 'Talking', 'Spells'];
  protected override readonly hints = 'X Apply · A Pick';
  protected readonly jobs = signal<JobsView | null>(null);
  protected readonly picked = signal<number | null>(null);
  protected readonly pickedOffer = signal<number | null>(null);
  /** Which resignation is waiting for its second press. */
  protected readonly confirm = signal<'club' | 'nation' | null>(null);
  protected readonly onlyMine = signal(false);
  protected readonly day = day;

  protected readonly vacancy = computed(() => this.jobs()?.vacancies.find(v => v.clubId === this.picked()) ?? null);
  protected readonly offer = computed(() => this.jobs()?.talking.find(o => o.id === this.pickedOffer()) ?? null);

  /** The confederations in the order the world lists them; a job with none goes last. */
  private static readonly order = ['UEFA', 'CONMEBOL', 'CONCACAF', 'CAF', 'AFC'];

  protected counts(j: JobsView): number[] {
    return [this.vacancies(j).length, this.talkingOf(j).length, this.spellsOf(j).length];
  }

  /** Every open job, in the order the cards show them: by confederation, countries before clubs. */
  protected vacancies(j: JobsView): Vacancy[] {
    const shown = this.onlyMine() ? j.vacancies.filter(v => v.within) : j.vacancies;
    return this.grouped(shown).flatMap(g => g.jobs);
  }

  /** The open jobs as cards, a confederation at a time. */
  protected groups(j: JobsView) {
    const shown = this.onlyMine() ? j.vacancies.filter(v => v.within) : j.vacancies;
    return this.grouped(shown).map(g => ({ ...g, jobs: this.vacancyCards(j, g.jobs) }));
  }

  /** The open jobs a confederation at a time, each its countries first and then its clubs, biggest first. */
  private grouped(shown: Vacancy[]) {
    const rank = (c: string) => { const i = JobsPage.order.indexOf(c); return i < 0 ? JobsPage.order.length : i; };
    const by = new Map<string, Vacancy[]>();
    for (const v of shown) {
      const name = v.confederation || 'Elsewhere';
      by.set(name, [...(by.get(name) ?? []), v]);
    }
    return [...by.entries()]
      .sort(([a], [b]) => rank(a) - rank(b) || a.localeCompare(b))
      .map(([name, vs]) => {
        const sorted = [...vs].sort((a, b) => (a.kind === 'nation' ? 0 : 1) - (b.kind === 'nation' ? 0 : 1) || b.reputation - a.reputation);
        return { name, nations: sorted.filter(v => v.kind === 'nation').length, jobs: sorted };
      });
  }

  /** Where a job is: a club's league and country, or just "National team". */
  protected where(v: Vacancy): string {
    if (v.kind === 'nation') return 'National team';
    return (v.competition ?? '') + (v.nation ? (v.competition ? ' · ' : '') + v.nation : '');
  }

  protected talkingOf(j: JobsView): JobOffer[] {
    return j.talking;
  }

  protected spellsOf(j: JobsView): Spell[] {
    return j.spells;
  }

  /** Your assistant's read, in a word or two. */
  protected verdictWord(v: Vacancy): string {
    if (v.talking) return 'Talking';
    if (!v.within) return 'Out of reach';
    if (v.turnedDownUntil) return 'Turned you down';
    return v.verdict === 'yes' ? "They'll have you" : v.verdict === 'close' ? 'Close call' : 'Not yet';
  }

  protected verdictColour(v: Vacancy): string {
    if (v.talking) return '#B3A8FF';
    if (!v.within || v.turnedDownUntil || v.verdict === 'no') return '#FF8C97';
    return v.verdict === 'yes' ? '#3DD9C1' : '#F5B83D';
  }

  /** Every open job as a card, in the order the canvas reads them: the likeliest first. */
  protected vacancyCards(j: JobsView, vs: Vacancy[]) {
    return vs.map(v => {
      return {
        ...v,
        say: this.verdictWord(v), colour: this.verdictColour(v),
        size: v.reputation,
        reach: j.ceiling,
        closes: this.dayMonth(v.closes),
        tag: v.talking ? 'TALKING' : v.within ? 'IN REACH' : 'OUT OF REACH',
        tagBg: v.talking ? 'rgba(139,124,255,.15)' : v.within ? 'rgba(61,217,193,.15)' : 'rgba(255,255,255,.06)',
        tagFg: v.talking ? '#B3A8FF' : v.within ? '#6FE6D3' : '#9AA4B6',
      };
    });
  }

  protected dayMonth(iso: string | null | undefined): string {
    if (!iso) return '—';
    return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { day: 'numeric', month: 'short' });
  }

  /** A line of the kind a paper would run about a job being open. */
  protected headline(v: Vacancy, j: JobsView): string {
    const club = v.club.toUpperCase();
    if (v.talking) return `${club} ARE TALKING TO ${(j.managing ? j.club ?? '' : 'AN OUT-OF-WORK COACH').toUpperCase()}`;
    if (v.within) return `${club} LOOK FOR A NEW MANAGER AFTER ${v.reason.toUpperCase()}`;
    return `${club} WANT A BIG NAME — A MANAGER OF ${v.reputation} AND UP`;
  }

  /**
   * Narrows the list to the jobs within reach, and moves the reading off a job the list no longer
   * shows: the page on the right is always one of the jobs on the left.
   */
  protected setOnlyMine(only: boolean) {
    this.onlyMine.set(only);
    const j = this.jobs();
    if (!j) return;
    const shown = this.vacancies(j);
    if (!shown.some(v => v.clubId === this.picked())) this.picked.set(shown[0]?.clubId ?? null);
  }

  protected override async load() {
    const j = await this.api.jobs();
    this.jobs.set(j);
    this.confirm.set(null);
    const shown = this.vacancies(j);
    if (!shown.some(v => v.clubId === this.picked())) this.picked.set(shown[0]?.clubId ?? null);
    const talks = this.talkingOf(j);
    if (!talks.some(o => o.id === this.pickedOffer())) this.pickedOffer.set(talks[0]?.id ?? null);
  }

  /** X applies for the job you are reading, or takes the offer you are reading. */
  protected override primary() {
    const v = this.vacancy();
    const o = this.offer();
    if (this.tab() === 0 && v && v.within && !v.talking && !v.turnedDownUntil) void this.apply(v);
    if (this.tab() === 1 && o && o.kind === 'approach') void this.accept(o);
  }

  protected async apply(v: Vacancy) {
    await this.act(() => this.api.applyForJob(v.clubId));
  }

  protected async accept(o: JobOffer) {
    await this.act(() => this.api.acceptJob(o.id));
  }

  protected async decline(o: JobOffer) {
    await this.act(() => this.api.declineJob(o.id));
  }

  protected async resign(kind: 'club' | 'nation') {
    await this.act(() => this.api.resign(kind));
  }

  private async act(call: () => Promise<{ message: string }>) {
    let said = '';
    const ok = await this.notify.guard(async () => { said = (await call()).message; });
    if (ok && said) this.notify.info(said);
    await this.state.changed();
  }
}
