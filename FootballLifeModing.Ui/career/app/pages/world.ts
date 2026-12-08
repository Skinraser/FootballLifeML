import { Component, ElementRef, afterRenderEffect, computed, effect, inject, signal, viewChild } from '@angular/core';
import { DomSanitizer } from '@angular/platform-browser';
import { HttpClient } from '@angular/common/http';
import { Crest } from '@ui/shared/crest';
import { MatButtonModule } from '@angular/material/button';
import { Router } from '@angular/router';
import { Column, DataList } from '@ui/shared/data-list';
import { day } from '../core/format';
import { ClubRank, CompetitionState, CupPlaces, FifaRankRow, NationRankingView, NationRankRow, WorldCompetition, WorldLeagueRow, WorldStage } from '../core/models';
import { MAP_FILL, MAP_JUMPS, MAP_POS, MAP_REGIONS, MAP_VIEW, mapCodeOf, regionOf } from '../shared/world-map';

/** A row of the lists: DataList keys its rows by a number, the API by a competition id. */
type Row<T> = T & { key: number };
import { CareerPage } from '../shared/career-page';
import { TeamLink } from '../shared/team-link';
import { listKey, padFocus } from '../shared/pad-list';

/** 2026-11-04 → 4 Nov 2026: the lists carry two dates a row, so they leave the weekday out. */
function shortDay(iso: string | null | undefined): string {
  if (!iso) return '';
  return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { day: 'numeric', month: 'short', year: 'numeric' });
}

/** A coefficient as the bodies print it: three decimals, and nothing at all for a season not played. */
function fixed(v: number | undefined) {
  return v === undefined ? '' : v.toFixed(3);
}

const KINDS: Record<string, string> = {
  league: 'League', cup: 'Cup', playoff: 'Play-off', super_cup: 'Super cup', continental: 'Continental',
  national_team: 'National teams',
};

/**
 * The world on the career's day: every league, cup and continental competition the structure
 * files describe, which of them are being played, how far each one has got, and what comes next.
 * It loads again whenever the career moves on (CareerPage), so Continue shows the new day here too.
 */
@Component({
  selector: 'fl-world',
  imports: [MatButtonModule, DataList, Crest, TeamLink],
  template: `
    <div class="screen world-screen">
      <div class="world-main">
      <section class="panel map-card">
        <div class="card-head">
          <h1 class="h">Football world</h1>
          <span class="muted sub">{{ subtitle() }}</span>
          <span class="spacer"></span>
          <div class="segs" role="group" aria-label="World view">
            @for (t of tabs; track t; let i = $index) {
              <button class="seg" tabindex="-1" [class.on]="tab() === i" [attr.aria-pressed]="tab() === i" (click)="selectTab(i)">{{ t }}</button>
            }
          </div>
        </div>

        @if (tab() === MAP) {
          <div class="map-wrap" (wheel)="onWheel($event)" (pointerdown)="onDown($event)" (pointermove)="onMove($event)"
               (pointerup)="onUp()" (pointerleave)="onUp()" (dblclick)="onDouble($event)">
            <div class="map" [innerHTML]="mapSvg()" [attr.data-vb]="viewBox()" #map></div>
            @for (p of pins(); track p.code) {
              <button class="pin" [class.on]="p.on" [style.left.px]="p.x" [style.top.px]="p.y"
                      [attr.aria-label]="p.name" [title]="p.name" (click)="sel.set(p.code)">
                @if (p.nationId) { <fl-crest kind="nations" [id]="p.nationId" [name]="p.name" [style.--crest-size.px]="p.size" />}
                @else { <span class="plain" [style.width.px]="p.size"></span> }
                @if (p.showCode) { <span class="code">{{ p.code }}</span> }
              </button>
            }
            @for (c of clusters(); track c.k) {
              <button class="pin cluster" [style.left.px]="c.x" [style.top.px]="c.y"
                      [attr.aria-label]="'Zoom to ' + c.k" (click)="go(c.z, c.cx, c.cy)">
                <span class="badge"><span class="n">{{ c.n }}</span>{{ c.k }} · zoom in</span>
              </button>
            }
            <div class="jumps">
              @for (j of jumps; track j.k) { <button (click)="go(j.z, j.cx, j.cy)">{{ j.k }}</button> }
            </div>
            <div class="zoomer">
              <button (click)="go(k() * 1.5, cx(), cy())" aria-label="Zoom in">+</button>
              <span class="n">{{ k().toFixed(1) }}x</span>
              <button (click)="go(k() / 1.5, cx(), cy())" aria-label="Zoom out">−</button>
              <button class="all" (click)="go(1, 620, 310)" aria-label="Show whole world">ALL</button>
            </div>
            @if (popup(); as pop) {
              <div class="pop" role="dialog" [attr.aria-label]="pop.name" [style.left.px]="pop.x" [style.top.px]="pop.y">
                <div class="pop-head">
                  @if (pop.nationId) { <fl-crest kind="nations" [id]="pop.nationId" [name]="pop.name" style="--crest-size: 34px" /> }
                  <div class="who"><div class="h">{{ pop.name }}</div><div class="muted">{{ pop.top }}</div></div>
                  <button class="x" (click)="sel.set('')" aria-label="Close">×</button>
                </div>
                <div class="pop-tiles">
                  <div class="tile"><span class="k">Leagues</span><b class="n gold">{{ pop.leagues.length }}</b></div>
                  <div class="tile"><span class="k">Clubs</span><b class="n teal">{{ pop.clubs }}</b></div>
                  <div class="tile"><span class="k">Scouted</span><b class="n purple">{{ pop.scouted }}%</b></div>
                </div>
                <div class="pop-list">
                  @for (l of pop.leagues.slice(0, 3); track l.id) {
                    <div class="pl"><span class="n i">{{ l.tier }}</span><span class="nm">{{ l.name }}</span><span class="n">{{ l.clubs }}</span></div>
                  }
                </div>
                <div class="pop-acts">
                  <button matButton="filled" (click)="openCountry(pop.id)">Open country</button>
                  <button matButton (click)="openLeague(pop.leagues[0])" [disabled]="!pop.leagues.length">Table</button>
                </div>
              </div>
            }
          </div>
          <div class="legend">
            @for (l of legend; track l.k) { <span><i [style.background]="l.c"></i>{{ l.k }}</span> }
            <span class="spacer"></span><span class="faint">Scroll to zoom, drag to move, click a country</span>
          </div>
        }

        @if (tab() === LEAGUES) {
          <div class="list-bar">
            <div class="segs small">
              @for (r of regions; track r.id) {
                <button class="seg" tabindex="-1" [class.on]="region() === r.id" (click)="region.set(r.id)">{{ r.k }}</button>
              }
            </div>
            <input class="search wide" type="search" placeholder="Country or league" [value]="query()"
                   (input)="query.set($any($event.target).value)" aria-label="Search for a country or league" />
            <span class="spacer"></span>
            <span class="muted">{{ leagueRows().length }} leagues · strongest first</span>
          </div>
          <div class="table-head"><span>Country</span><span>League</span><span class="c">Tier</span><span class="c">Clubs</span><span>Scouted</span><span>Leader</span><span></span></div>
          <div class="rows" data-pad-list>
            @for (r of leagueRows(); track r.id) {
              <div class="lrow" [class.mine]="r.yours" tabindex="0" data-pad-row (keydown)="listKey($event)"
                   (keydown.enter)="openLeague(r); $event.preventDefault()">
                <span class="country">
                  @if (r.nationId) { <fl-crest kind="nations" [id]="r.nationId" [name]="r.country" style="--crest-size: 17px" /> }
                  <b>{{ r.country }}</b>
                </span>
                <span class="league">
                  <span class="nm">{{ r.name }}</span>
                  @if (r.yours) { <em class="mine-tag">YOUR LEAGUE</em> }
                </span>
                <span class="n c tier" [class]="'n c tier t' + r.tier">Tier {{ r.tier }}</span>
                <span class="n c clubs">{{ r.clubs }}</span>
                <span class="scout"><i><b [style.width.%]="r.scouted"></b></i><span class="n">{{ r.scouted }}%</span></span>
                <span class="leader">
                  @if (r.leaderId) { <fl-crest kind="clubs" [id]="r.leaderId" [flTeam]="r.leaderId" [name]="r.leader" style="--crest-size: 16px" /> }
                  <span class="nm">{{ r.leader || '—' }}</span>
                </span>
                <span class="acts">
                  <button (click)="openLeague(r)">Table</button>
                  <button class="scout-btn" (click)="openScouting()">Scout</button>
                </span>
              </div>
            } @empty { <p class="empty-state">No leagues match that.</p> }
          </div>
        }

        @if (tab() === COUNTRIES) {
          <div class="country-split">
            <div class="country-list" data-pad-list>
              @for (c of countryList(); track c.id) {
                <button class="crow" data-pad-row [class.on]="c.id === selCountry()?.id" (keydown)="listKey($event)" (focus)="sel.set(c.code || c.id)"
                        (keydown.enter)="openCountry(c.id); $event.preventDefault()" (click)="sel.set(c.code || c.id)">
                  @if (c.nationId) { <fl-crest kind="nations" [id]="c.nationId" [name]="c.name" style="--crest-size: 22px" /> }
                  <span class="who"><b>{{ c.name }}</b><small>{{ c.top }}</small></span>
                  <span class="count">{{ c.leagues.length }}</span>
                </button>
              } @empty { <p class="empty-state">No countries.</p> }
            </div>
            @if (countryCard(); as c) {
              <div class="country-detail">
                <div class="cd-head">
                  @if (c.nationId) { <fl-crest kind="nations" [id]="c.nationId" [name]="c.name" style="--crest-size: 44px" /> }
                  <div><div class="h big">{{ c.name }}</div><div class="muted">{{ c.sub }}</div></div>
                  <span class="spacer"></span>
                  <button matButton="filled" (click)="openCountry(c.id)">Open country</button>
                </div>
                <div class="table-head country"><span>League</span><span class="c">Tier</span><span class="c">Clubs</span><span>Scouted</span><span>Leader</span><span></span></div>
                <div class="rows">
                  @for (r of c.leagues; track r.id) {
                    <div class="lrow country" [class.mine]="r.yours">
                      <span class="league"><span class="nm">{{ r.name }}</span>@if (r.yours) { <em class="mine-tag">YOUR LEAGUE</em> }</span>
                      <span class="n c tier" [class]="'n c tier t' + r.tier">Tier {{ r.tier }}</span>
                      <span class="n c clubs">{{ r.clubs }}</span>
                      <span class="scout"><i><b [style.width.%]="r.scouted"></b></i><span class="n">{{ r.scouted }}%</span></span>
                      <span class="leader">
                        @if (r.leaderId) { <fl-crest kind="clubs" [id]="r.leaderId" [flTeam]="r.leaderId" [name]="r.leader" style="--crest-size: 16px" /> }
                        <span class="nm">{{ r.leader || '—' }}</span>
                      </span>
                      <span class="acts"><button (click)="openLeague(r)">Table</button></span>
                    </div>
                  }
                </div>
              </div>
            }
          </div>
        }

        @if (tab() === BODIES) {
          <div class="filter-bar bodies">
            <div class="segments">
              <button tabindex="-1" [class.on]="body() === ''" (click)="body.set('')">All<small>{{ nationCount() }}</small></button>
              @for (b of nationBodies(); track b.id) {
                <button tabindex="-1" [class.on]="body() === b.id" (click)="body.set(b.id)">{{ b.name }}<small>{{ b.count }}</small></button>
              }
            </div>
            <span class="spacer"></span>
            <input class="search wide" type="search" placeholder="Competition" [value]="query()"
                   (input)="query.set($any($event.target).value)" aria-label="Search for a competition" />
          </div>

          <!-- one card a confederation, with every competition it runs under its own name -->
          <div class="countries">
            @for (g of nationGroups(); track g.id) {
              <section class="country-card">
                <span class="flag-strip plain"></span>
                <header>
                  <span class="name">{{ g.name }}</span>
                  <span class="comps">{{ g.comps.length }} comp{{ g.comps.length === 1 ? '' : 's' }}</span>
                </header>
                @for (part of g.parts; track part.k) {
                  <span class="part-label">{{ part.k }}</span>
                  @for (comp of part.comps; track comp.id) {
                    <button class="comp" (click)="open(comp)">
                      <fl-crest [kind]="comp.badgeKind" [id]="comp.badgeId" [name]="comp.name" style="--crest-size: 18px" />
                      <span class="comp-name">{{ comp.name }}</span>
                      <span class="where">{{ where(comp) }}</span>
                    </button>
                  }
                }
              </section>
            } @empty {
              <p class="empty-state">Nothing matches that.</p>
            }
          </div>
        }

        @if (tab() === RANKINGS) {
          <div class="list-bar">
            @for (r of rankings(); track key(r)) {
              <button class="seg" tabindex="-1" [class.on]="!fifaOn() && shownRanking() === r" (click)="pickRanking(r)">{{ r.bodyName }}{{ r.region ? ' ' + r.region : '' }}</button>
            }
            <button class="seg" tabindex="-1" [class.on]="fifaOn()" (click)="pickFifa()">FIFA world ranking</button>
          </div>
          @if (fifaOn()) {
            <div class="list-bar">
              @for (c of fifaConfederations(); track c) {
                <button class="seg" [class.on]="fifaConfederation() === c" (click)="fifaConfederation.set(c)">{{ c || 'All' }}</button>
              }
            </div>
            <app-data-list [items]="fifaRows()" [columns]="fifaColumns" [idOf]="fifaId"
                           [selectedId]="fifaYours()" (select)="noop()"
                           emptyText="The countries have not been ranked yet." />
            <p class="note">
              The ranking starts on FIFA's published table of 20 July 2026, and every international the world plays
              moves it by FIFA's own formula. The column beside the rank is the places gained or lost since then.
            </p>
          } @else {
          <app-data-list [items]="rankRows()" [columns]="rankColumns()" [idOf]="rankId"
                         [selectedId]="pickedRank() ?? yourRank()" (select)="toggleRank($event.key)"
                         emptyText="None of the structure files ranks its associations." />
          <p class="note">
            The last column is the season being played; the ones before it are the seasons the ranking still counts.
            The columns after it are the places the rank is worth — click a country to see where each of them
            enters, and click it again to close it.
          </p>
          }
        }
      </section>

      <!-- the canvas's right-hand column: what is on across the world, who is best, and the word
           going round -->
      <aside class="beside">
        <section class="panel">
          <span class="label">Continental &amp; international</span>
          <div class="conts">
            @for (c of bodyComps(); track c.id) {
              <button class="cont" (click)="open(c.row)">
                <fl-crest [kind]="c.row.badgeKind" [id]="c.row.badgeId" [name]="c.row.name" style="--crest-size: 36px" />
                <span class="what">
                  <b>{{ c.row.name }}</b>
                  <small>{{ c.stage }}</small>
                  <span class="bar"><i [style.width.%]="c.progress" [style.background]="c.colour"></i></span>
                </span>
                <small class="next">{{ c.next }}</small>
              </button>
            }
            @if (bodyComps().length === 0) { <p class="empty-state">Nothing continental is running.</p> }
          </div>
        </section>

        <section class="panel">
          <div class="head"><span class="label">World club ranking</span><span class="muted">squad strength</span></div>
          <div class="elo">
            @for (r of clubRanking(); track r.clubId) {
              <div class="elo-row" [class.mine]="r.yours">
                <span class="n rank">{{ r.rank }}</span>
                <fl-crest kind="clubs" [id]="r.clubId" [flTeam]="r.clubId" [name]="r.club" style="--crest-size: 16px" />
                <span class="nm" [flTeam]="r.clubId">{{ r.club }}</span>
                <span class="n val">{{ r.strength }}</span>
              </div>
            }
            @if (clubRanking().length === 0) { <p class="empty-state">The world has not been rated yet.</p> }
          </div>
        </section>

        <section class="panel grow">
          <span class="label">Around the world</span>
          <div class="news">
            @for (n of news(); track n.id) {
              <div class="item">
                <i></i>
                <div><div class="where">{{ shortDay(n.date) }}</div><div class="t">{{ n.subject }}</div></div>
              </div>
            }
            @if (news().length === 0) { <p class="empty-state">Nothing has happened yet.</p> }
          </div>
        </section>
      </aside>
      </div>

      <!-- what a rank buys: opened by clicking a country in the table and closed by clicking it
           again, a panel of its own, as the competition detail below is, so it is never clipped
           by the table's -->
      @if (tab() === RANKINGS && shownPlaces(); as p) {
        <section class="panel detail">
          <div class="panel-head">
            <h2 class="title">{{ p.nation }}<span class="sub">what its rank is worth</span></h2>
          </div>
          @if (p.places.length === 0) {
            <p class="note">No continental place: its confederation's access lists don't reach it.</p>
          } @else {
            <div class="cups">
              @for (c of p.places; track c.competitionId) {
                <section class="cup">
                  <h4>{{ c.competition }}<span class="count">{{ c.count }}</span></h4>
                  @for (e of c.entries; track $index) {
                    <div class="entry"><b>{{ e.label }}</b><span>{{ e.stage }}</span></div>
                  }
                </section>
              }
            </div>
          }
        </section>
      }

      @if (picked(); as c) {
        <section class="panel detail">
          <div class="panel-head">
            <h2 class="title">{{ c.name }}<span class="sub">{{ c.scope }} · {{ kind(c) }}</span></h2>
            <span class="spacer"></span>
            <span class="state" [class]="c.state">{{ status(c) }}</span>
            <button matButton (click)="picked.set(null)">Close</button>
          </div>
          <app-data-list [items]="stages()" [columns]="stageColumns" [idOf]="stageId"
                         emptyText="This competition has no dates in its structure file." />
        </section>
      }
    </div>
  `,
  styles: `
    /* --------------------------------------------- the map, the lists and the card that holds them */
    .map-card { display: flex; flex-direction: column; min-height: 0; gap: 0;
      background: radial-gradient(900px 600px at 50% 50%, rgba(20, 60, 100, .18), transparent 75%), var(--card-face); }
    .card-head { display: flex; align-items: center; gap: 14px; padding-bottom: 14px; }
    .card-head .h { font: 700 28px/1 var(--heading); margin: 0; }
    .card-head .sub { font-size: 12px; }
    .segs { display: flex; gap: 4px; padding: 4px; border-radius: 12px; background: rgba(255, 255, 255, .04); }
    .seg { font: 600 12px var(--body-font); padding: 8px 14px; border: 0; border-radius: 9px; cursor: pointer;
      background: transparent; color: var(--muted); }
    .seg.on { background: var(--accent); color: #1A1205; }
    .segs.small .seg { padding: 6px 11px; }

    .map-wrap { position: relative; flex: 1; min-height: 0; border-radius: 14px; overflow: hidden; cursor: grab;
      touch-action: none; user-select: none;
      background: radial-gradient(ellipse at 50% 50%, rgba(30, 60, 100, .18), transparent 70%); }
    .map-wrap:active { cursor: grabbing; }
    .map, .map :global(svg) { position: absolute; inset: 0; width: 100%; height: 100%; display: block; }
    .pin { position: absolute; transform: translate(-50%, -50%); border: 0; padding: 0; background: none; cursor: pointer;
      display: flex; flex-direction: column; align-items: center; gap: 3px; z-index: 3; }
    .pin.on { z-index: 6; filter: drop-shadow(0 0 10px rgba(245, 184, 61, .55)); }
    .pin .plain { aspect-ratio: 3 / 2; border-radius: 4px; background: var(--line-strong); }
    .pin .code { font: 700 9px var(--body-font); letter-spacing: .08em; padding: 1px 5px; border-radius: 4px;
      background: rgba(7, 10, 18, .8); color: var(--text); }
    .pin.cluster .badge { display: flex; align-items: center; gap: 8px; padding: 7px 12px 7px 8px; border-radius: 22px;
      background: rgba(14, 20, 34, .92); border: 1px solid var(--accent-line); font: 600 12px var(--body-font);
      color: var(--text); white-space: nowrap; box-shadow: 0 0 0 6px rgba(245, 184, 61, .12), 0 10px 22px rgba(0, 0, 0, .5); }
    .pin.cluster .n { width: 26px; height: 26px; border-radius: 50%; background: var(--accent); color: #1A1205;
      display: grid; place-items: center; font: 700 14px var(--heading); }
    .jumps { position: absolute; left: 14px; top: 14px; z-index: 8; display: flex; gap: 4px; padding: 4px;
      border-radius: 12px; background: rgba(11, 17, 29, .85); border: 1px solid var(--line); }
    .jumps button, .zoomer button { font: 600 11px var(--body-font); padding: 6px 10px; border: 0; border-radius: 8px;
      cursor: pointer; background: transparent; color: var(--muted); }
    .jumps button:hover, .zoomer button:hover { background: rgba(255, 255, 255, .06); color: var(--text); }
    .zoomer { position: absolute; right: 14px; bottom: 14px; z-index: 8; display: flex; flex-direction: column; gap: 4px;
      padding: 4px; border-radius: 12px; background: rgba(11, 17, 29, .85); border: 1px solid var(--line); text-align: center; }
    .zoomer button { width: 34px; height: 34px; background: rgba(255, 255, 255, .06); color: var(--text); font: 700 18px var(--body-font); }
    .zoomer .all { height: 30px; background: transparent; font: 600 10px var(--body-font); color: var(--faint); }
    .zoomer .n { font-size: 12px; color: var(--faint); }

    .pop { position: absolute; width: 330px; z-index: 10; padding: 16px; box-sizing: border-box; border-radius: 16px;
      background: linear-gradient(180deg, rgba(25, 33, 52, .97), rgba(14, 20, 34, .97)); border: 1px solid var(--line-strong);
      box-shadow: 0 24px 50px rgba(0, 0, 0, .6); }
    .pop-head { display: flex; align-items: center; gap: 12px; }
    .pop-head .who { flex: 1; min-width: 0; }
    .pop-head .h { font: 700 24px/1 var(--heading); }
    .pop-head .muted { font-size: 11px; margin-top: 4px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .pop .x { width: 28px; height: 28px; border: 0; border-radius: 8px; background: rgba(255, 255, 255, .06);
      color: var(--muted); cursor: pointer; font-size: 15px; }
    .pop-tiles { display: grid; grid-template-columns: repeat(3, 1fr); gap: 8px; margin-top: 14px; }
    .pop-tiles .tile { padding: 8px 10px; border-radius: 12px; background: rgba(255, 255, 255, .03); border: 1px solid var(--line); }
    .pop-tiles .k { display: block; font: 600 8px var(--body-font); letter-spacing: .16em; text-transform: uppercase; color: var(--faint); }
    .pop-tiles b { display: block; font: 700 20px var(--heading); margin-top: 3px; }
    .gold { color: var(--accent); } .teal { color: #6FE6D3; } .purple { color: #B3A8FF; }
    .pop-list { margin-top: 12px; }
    .pl { display: grid; grid-template-columns: 16px 1fr 30px; gap: 8px; align-items: center; padding: 5px 0;
      font-size: 12px; border-bottom: 1px solid var(--row-line); }
    .pl .i { color: var(--faint); } .pl .nm { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .pl span:last-child { text-align: right; }
    .pop-acts { display: flex; gap: 8px; margin-top: 12px; }
    .pop-acts button { flex: 1; }

    .legend { display: flex; gap: 20px; align-items: center; margin-top: 10px; font-size: 12px; color: var(--muted); }
    .legend span { display: flex; align-items: center; gap: 7px; }
    .legend i { width: 14px; height: 14px; border-radius: 4px; }
    .legend .faint { color: var(--faint); }

    .list-bar { display: flex; align-items: center; gap: 8px; padding-bottom: 12px; flex-wrap: wrap; }
    .table-head, .lrow { display: grid; grid-template-columns: 170px minmax(0, 1.2fr) 74px 58px 130px minmax(0, 1fr) 118px;
      column-gap: 14px; align-items: center; padding: 0 14px; }
    .table-head.country, .lrow.country { grid-template-columns: minmax(0, 1.2fr) 74px 58px 130px minmax(0, 1fr) 80px; }
    .table-head { height: 32px; font: 600 10px var(--body-font); letter-spacing: .16em; text-transform: uppercase;
      color: var(--faint); border-bottom: 1px solid var(--line); }
    .table-head .c, .lrow .c { text-align: center; }
    .rows { flex: 1; min-height: 0; overflow-y: auto; display: flex; flex-direction: column; gap: 2px; padding-top: 4px; }
    .lrow { min-height: 42px; border-radius: 9px; font-size: 13px; }
    .lrow:focus { outline: 2px solid var(--accent); outline-offset: -2px; background: rgba(245, 184, 61, .08); }
    .lrow:nth-child(even) { background: rgba(255, 255, 255, .018); }
    .lrow.mine { background: var(--accent-soft); }
    .lrow .country, .lrow .leader { display: flex; align-items: center; gap: 10px; min-width: 0; }
    .lrow .country b { font-weight: 600; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .lrow .league { display: flex; align-items: center; gap: 10px; min-width: 0; }
    .lrow .nm { white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .mine-tag { font: 700 9px var(--body-font); font-style: normal; letter-spacing: .08em; padding: 2px 6px;
      border-radius: 5px; background: var(--accent-soft); color: var(--accent); }
    .tier { padding: 3px 0; border-radius: 6px; font-size: 13px; background: rgba(255, 255, 255, .07); color: var(--muted); }
    .tier.t1 { background: var(--accent-soft); color: var(--accent); }
    .tier.t2 { background: rgba(90, 169, 255, .16); color: #8CC4FF; }
    .tier.t3 { background: rgba(139, 124, 255, .16); color: #B3A8FF; }
    .clubs { font-size: 15px; color: var(--muted); }
    .scout { display: flex; align-items: center; gap: 8px; }
    .scout i { flex: 1; height: 6px; border-radius: 3px; background: rgba(255, 255, 255, .06); display: block; }
    .scout i b { display: block; height: 100%; border-radius: 3px; background: #3DD9C1; }
    .scout .n { width: 38px; text-align: right; font-size: 13px; }
    .acts { display: flex; gap: 6px; justify-content: flex-end; }
    .acts button { font: 600 11px var(--body-font); padding: 5px 9px; border: 0; border-radius: 7px; cursor: pointer;
      background: rgba(255, 255, 255, .05); color: var(--text); }
    .acts .scout-btn { background: rgba(61, 217, 193, .1); color: #6FE6D3; }

    .country-split { flex: 1; min-height: 0; display: grid; grid-template-columns: 340px minmax(0, 1fr); gap: 16px; }
    .country-list { min-height: 0; overflow-y: auto; display: flex; flex-direction: column; gap: 4px; padding-right: 4px; }
    .crow { display: grid; grid-template-columns: 26px minmax(0, 1fr) auto; gap: 12px; align-items: center; width: 100%;
      padding: 10px 12px; border-radius: 11px; border: 1px solid transparent; background: rgba(255, 255, 255, .02);
      color: var(--text); font: inherit; text-align: left; cursor: pointer; }
    .crow.on { background: var(--accent-soft); border-color: var(--accent-line); }
    .crow .who { min-width: 0; }
    .crow .who b { display: block; font-weight: 600; font-size: 14px; }
    .crow .who small { display: block; font-size: 11px; color: var(--faint); margin-top: 2px;
      white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .crow .count { font: 600 11px var(--body-font); padding: 3px 8px; border-radius: 6px;
      background: rgba(255, 255, 255, .06); color: var(--muted); }
    .country-detail { min-height: 0; display: flex; flex-direction: column; border-radius: 14px;
      background: rgba(255, 255, 255, .025); border: 1px solid var(--line); padding: 18px 8px 8px; }
    .cd-head { display: flex; align-items: center; gap: 16px; padding: 0 14px 16px; }
    .cd-head .h.big { font: 700 30px/1 var(--heading); }
    .cd-head .muted { font-size: 12px; margin-top: 5px; }

    /* ------------------------------- the world, with what is on beside it (the canvas's column) */
    .world-main { display: grid; grid-template-columns: minmax(0, 1fr) 420px; gap: 18px; min-height: 0; }
    .world-main > .panel { min-height: 0; }
    .beside { display: flex; flex-direction: column; gap: 18px; min-height: 0; }
    /* the column beside the map does not scroll — the map is the height of the screen — so each
       panel in it scrolls on its own; without it the list of competitions and the world ranking
       simply stopped where the panel did. */
    .beside > .panel { display: flex; flex-direction: column; gap: 10px; min-height: 0; overflow: auto; }
    .beside > .panel.grow { flex: 1; min-height: 0; }
    .beside .head { display: flex; justify-content: space-between; align-items: baseline; }
    .beside .muted { color: var(--faint); font-size: 11px; }

    .conts { display: flex; flex-direction: column; gap: 8px; }
    .cont { display: grid; grid-template-columns: 36px minmax(0, 1fr) auto; gap: 12px; align-items: center;
      padding: 9px 12px; border: 1px solid var(--line); border-radius: 12px; background: rgba(255, 255, 255, .03);
      color: var(--text); font: inherit; text-align: left; cursor: pointer; }
    .cont:hover { background: rgba(255, 255, 255, .06); }
    .cont .what { min-width: 0; }
    .cont b { display: block; font-weight: 600; font-size: 13px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .cont small { display: block; font-size: 11px; color: var(--faint); margin-top: 2px; }
    .cont .bar { display: block; height: 3px; border-radius: 2px; background: rgba(255, 255, 255, .06); margin-top: 6px; }
    .cont .bar i { display: block; height: 100%; border-radius: 2px; }
    .cont .next { text-align: right; font-size: 11px; color: var(--faint); }

    .elo { display: flex; flex-direction: column; gap: 7px; }
    .elo-row { display: grid; grid-template-columns: 22px 16px minmax(0, 1fr) 48px; gap: 10px; align-items: center; font-size: 13px; }
    .elo-row .rank { color: var(--faint); }
    .elo-row .nm { white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .elo-row .val { text-align: right; }
    .elo-row.mine { color: var(--accent); font-weight: 700; }

    .news { display: flex; flex-direction: column; gap: 10px; overflow-y: auto; min-height: 0; }
    .news .item { display: grid; grid-template-columns: 22px 1fr; gap: 10px; align-items: start; }
    .news .item i { width: 8px; height: 8px; margin: 6px 0 0 6px; border-radius: 50%; background: var(--info); }
    .news .where { font-size: 10px; color: var(--faint); letter-spacing: .06em; }
    .news .t { font-size: 13px; margin-top: 3px; line-height: 1.35; }

    @media (max-width: 1400px) { .world-main { grid-template-columns: minmax(0, 1fr); } }
    .bodies { margin-bottom: 12px; }
    .bodies .spacer { flex: 1; }
    .search.wide { min-width: 260px; }

    .countries { display: grid; grid-template-columns: repeat(auto-fill, minmax(290px, 1fr)); gap: 12px;
      /* a scrolling grid stretches its rows to nothing without this: the row takes the card's height */
      grid-auto-rows: min-content; align-content: start; overflow: auto; min-height: 0; padding-bottom: 4px; }
    .country-card { position: relative; display: flex; flex-direction: column; padding: 11px 14px 11px 18px;
      border: 1px solid var(--line); border-radius: 7px; background: var(--panel); overflow: hidden; }
    .country-card.yours { border-color: rgba(53, 208, 127, .4); }
    .flag-strip { position: absolute; inset: 0 auto 0 0; width: 5px; height: 100%; object-fit: cover;
      filter: saturate(1.3) blur(1px); }
    .flag-strip.plain { background: var(--line-strong); }

    .country-card header { display: flex; align-items: baseline; gap: 10px; margin-bottom: 7px; }
    .country-card .name { padding: 0; border: 0; background: none; color: var(--text); cursor: pointer;
      font: 700 19px var(--heading); letter-spacing: .02em; }
    .country-card .name:hover { color: var(--accent); }
    .country-card span.name { cursor: default; }
    .country-card span.name:hover { color: var(--text); }
    .country-card .comps { margin-left: auto; font: 600 9px var(--body-font); text-transform: uppercase;
      letter-spacing: .11em; color: var(--faint); white-space: nowrap; }

    .country-card .comp { display: flex; align-items: baseline; gap: 10px; width: 100%; padding: 5px 0; border: 0;
      border-top: 1px solid var(--line); background: none; color: var(--text); text-align: left; font: inherit; cursor: pointer; }
    .country-card .comp:hover .comp-name { color: var(--accent); }
    .part-label { margin: 8px 0 2px; font: 600 9px var(--body-font); letter-spacing: .14em;
      text-transform: uppercase; color: var(--faint); }
    .country-card .comp { gap: 8px; }
    .comp-name { font-size: 12.5px; font-weight: 600; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .comp .where { margin-left: auto; font-size: 11.5px; color: var(--muted); white-space: nowrap; }

    .country-card .more { align-self: flex-start; margin-top: 5px; padding: 0; border: 0; background: none;
      color: var(--faint); font: inherit; font-size: 11px; cursor: pointer; }
    .country-card .more:hover { color: var(--accent); }
    .country-card .here { margin-top: 7px; font: 600 9.5px var(--body-font); text-transform: uppercase;
      letter-spacing: .1em; color: var(--good); }

    .hero-row { display: grid; grid-template-columns: repeat(auto-fit, minmax(230px, 1fr)); gap: 12px; margin-bottom: 12px; }
    .hero { position: relative; display: flex; flex-direction: column; gap: 6px; height: 130px; padding: 14px 16px; box-sizing: border-box;
      border: 1px solid var(--line); border-radius: var(--card-radius); color: var(--text); text-align: left; font: inherit;
      cursor: pointer; overflow: hidden; background: var(--card-face); box-shadow: var(--card-shadow); --body-tint: #5aa9ff; }
    /* the body's own colour as a light thrown across the card, rather than a block of it */
    .hero .band { position: absolute; inset: 0; background:
      radial-gradient(420px 220px at 88% 20%, color-mix(in srgb, var(--body-tint) 30%, transparent), transparent 70%); }
    .hero > :not(.band) { position: relative; }
    .hero:hover { border-color: var(--accent-line); }
    .hero.b-uefa { --body-tint: #5aa9ff; }
    .hero.b-conmebol { --body-tint: #f5b83d; }
    .hero.b-afc { --body-tint: #3dd9c1; }
    .hero.b-caf { --body-tint: #ff8c6b; }
    .hero.b-concacaf { --body-tint: #8b7cff; }
    .hero.b-fifa { --body-tint: #b3a8ff; }
    .hero .body { font: 600 11px var(--body-font); text-transform: uppercase; letter-spacing: .16em; color: var(--body-tint); }
    .hero b { font: 700 22px/1.05 var(--heading); max-width: 75%; }
    .hero .foot { margin-top: auto; }
    .hero .foot { display: flex; align-items: baseline; gap: 8px; margin-top: 2px; }
    .hero .foot i { font-style: normal; font-size: 11.5px; color: var(--muted); }
    .hero .foot .today { font-style: normal; font-size: 9.5px; text-transform: uppercase; letter-spacing: .1em;
      color: var(--accent-ink); background: var(--accent); padding: 1px 6px; border-radius: 3px; }
    .bodies { margin-bottom: 12px; }

    .world-screen { grid-template-rows: auto auto 1fr; }

    .spacer { flex: 1; }
    /* what a rank is worth, under the table it was read from */
    .cups { display: grid; grid-template-columns: repeat(auto-fill, minmax(240px, 1fr)); gap: 14px; padding: 4px 12px 12px; }
    .cup h4 { margin: 0 0 6px; font-size: 12px; text-transform: uppercase; letter-spacing: .06em; opacity: .75; display: flex; align-items: center; gap: 8px; }
    .cup h4 .count {
      margin-left: auto; font-size: 12px; font-variant-numeric: tabular-nums; color: var(--accent);
      background: var(--accent-soft); border-radius: 999px; padding: 1px 9px; letter-spacing: 0;
    }
    .entry { display: flex; align-items: baseline; gap: 10px; font-size: 13px; padding: 3px 0; border-top: 1px solid var(--line); }
    .entry b { font-weight: 600; white-space: nowrap; }
    .entry span { margin-left: auto; text-align: right; font-size: 12px; opacity: .7; }
    /* the tree of confederations and their countries, beside the competitions themselves */
    .world-split { display: grid; grid-template-columns: minmax(200px, 260px) minmax(0, 1fr); gap: 12px; min-height: 0; height: 100%; }
    .tree { overflow: auto; min-height: 0; padding-right: 4px; display: flex; flex-direction: column; gap: 1px; }
    .node {
      display: flex; align-items: center; gap: 6px; width: 100%; padding: 6px 8px; border: 0; border-radius: 6px;
      background: none; color: inherit; font: inherit; font-size: 13px; text-align: left; cursor: pointer;
    }
    .node:hover { background: rgba(255, 255, 255, 0.05); }
    .node.on { color: var(--accent); background: var(--accent-soft); font-weight: 600; }
    .node.body { font-weight: 600; text-transform: uppercase; letter-spacing: 0.04em; font-size: 12px; margin-top: 6px; }
    .node.own { padding-left: 26px; opacity: 0.85; font-style: italic; }
    .node.country { padding-left: 22px; }
    .node.country fl-crest { --crest-size: 18px; }
    .node .twist { width: 12px; opacity: 0.6; font-size: 10px; }
    .node .count { margin-left: auto; font-variant-numeric: tabular-nums; font-size: 11px; opacity: 0.55; }
    .note { margin: 10px 2px 0; font-size: 12px; opacity: 0.65; }
    .on { color: var(--accent); background: var(--accent-soft); }
    .detail { margin-top: 12px; }
    .state { margin-right: 8px; font-size: 12px; text-transform: uppercase; letter-spacing: 0.06em; }
    .state.underway { color: var(--accent); }
    .state.finished { opacity: 0.6; }
  `,
})
export class WorldPage extends CareerPage {
  private readonly router = inject(Router);

  private readonly http = inject(HttpClient);
  private readonly sanitizer = inject(DomSanitizer);

  protected override readonly tabs = ['Map', 'Leagues', 'Countries', 'Confederations', 'Rankings'];
  protected readonly MAP = 0;
  protected readonly LEAGUES = 1;
  protected readonly COUNTRIES = 2;
  /** The competitions a confederation runs itself, rather than a country's own. */
  protected readonly BODIES = 3;
  /** The last tab is the rankings, not a state filter. */
  protected readonly RANKINGS = 4;

  // ------------------------------------------------------------------ the world's leagues and clubs

  protected readonly leagues = signal<WorldLeagueRow[]>([]);
  protected readonly clubRanking = signal<ClubRank[]>([]);
  protected readonly region = signal<'all' | 'europe' | 'world'>('all');
  protected readonly regions = [
    { id: 'all' as const, k: 'All' }, { id: 'europe' as const, k: 'Europe' }, { id: 'world' as const, k: 'Rest of world' },
  ];
  protected readonly legend = [
    { k: 'Your league', c: '#B98A2E' }, { k: 'Playable league', c: '#2D5A86' }, { k: 'Not in the save', c: '#1A2233' },
  ];
  protected readonly jumps = MAP_JUMPS;

  /** The leagues the list shows: the region chips and the search box narrow them. */
  protected readonly leagueRows = computed(() => {
    const q = this.query().trim().toLowerCase();
    const region = this.region();
    return this.leagues()
      .filter(r => region === 'all' || (region === 'europe' ? this.europe(r) : !this.europe(r)))
      .filter(r => !q || r.country.toLowerCase().includes(q) || r.name.toLowerCase().includes(q))
      .sort((a, b) => Number(b.yours) - Number(a.yours) || a.tier - b.tier || b.clubs - a.clubs
        || a.country.localeCompare(b.country));
  });

  /** Whether a league is played in Europe, which is what the region chips sort by. */
  private europe(r: WorldLeagueRow) {
    return this.all().find(c => c.scopeId === r.countryId)?.bodyId === 'uefa';
  }

  /** One line a country for the Countries tab: its divisions, top one first. */
  protected readonly countryList = computed(() => {
    const q = this.query().trim().toLowerCase();
    const seen = new Map<string, { id: string; name: string; nationId: number | null; code: string; leagues: WorldLeagueRow[] }>();
    for (const r of this.leagues()) {
      const found = seen.get(r.countryId)
        ?? seen.set(r.countryId, {
          id: r.countryId, name: r.country, nationId: r.nationId,
          code: mapCodeOf(r.country), leagues: [],
        }).get(r.countryId)!;
      found.leagues.push(r);
    }
    return [...seen.values()]
      .filter(c => !q || c.name.toLowerCase().includes(q))
      .map(c => {
        const leagues = [...c.leagues].sort((a, b) => a.tier - b.tier);
        const clubs = leagues.reduce((n, l) => n + l.clubs, 0);
        const scouted = leagues.length ? Math.round(leagues.reduce((n, l) => n + l.scouted, 0) / leagues.length) : 0;
        return {
          ...c, leagues, clubs, scouted, top: leagues[0]?.name ?? '',
          sub: `${leagues.length} division${leagues.length === 1 ? '' : 's'} · ${clubs} clubs · ${scouted}% scouted`,
        };
      })
      .sort((a, b) => Number(b.leagues.some(l => l.yours)) - Number(a.leagues.some(l => l.yours)) || a.name.localeCompare(b.name));
  });

  /** Which country you have pointed at: its code, or its id. Nothing until you pick one. */
  protected readonly sel = signal('');

  /**
   * The country you picked, and only that. The map opens on the world rather than on wherever you
   * happen to work: a flag lights up and a card opens because you clicked it, not before.
   */
  protected readonly selCountry = computed(() => {
    const want = this.sel();
    if (!want) return null;
    return this.countryList().find(c => c.code === want || c.id === want) ?? null;
  });

  /** The Countries tab always has a country open on the right, so it falls back to the first. */
  protected readonly countryCard = computed(() => this.selCountry() ?? this.countryList()[0] ?? null);

  // --------------------------------------------------------------------------------------- the map

  /** How far in the map is, and on what — the drawing's own coordinates. */
  protected readonly k = signal(1);
  protected readonly cx = signal(620);
  protected readonly cy = signal(310);
  private readonly svg = signal('');
  protected readonly mapSvg = computed(() => this.sanitizer.bypassSecurityTrustHtml(this.svg()));
  private readonly mapBox = viewChild<ElementRef<HTMLElement>>('map');
  private drag: { x: number; y: number; w: number; h: number; cx: number; cy: number; moved: boolean } | null = null;

  protected readonly subtitle = computed(() =>
    this.tab() === this.MAP
      ? 'Scroll or double-click to zoom · drag to move'
      : `${this.countryList().length} countries · ${this.leagues().length} leagues · ${this.running()} competitions running`);

  /** The window on the drawing: what the zoom and the dragging come to. */
  private readonly view = computed(() => {
    const k = this.k(), w = MAP_VIEW.width / k, h = MAP_VIEW.height / k;
    return { w, h, x: this.cx() - w / 2, y: this.cy() - h / 2 };
  });

  protected readonly viewBox = computed(() => {
    const v = this.view();
    return `${v.x.toFixed(1)} ${v.y.toFixed(1)} ${v.w.toFixed(1)} ${v.h.toFixed(1)}`;
  });

  /** The size the map is drawn at, which the pins are placed against. */
  private readonly size = signal({ w: 1346, h: 673 });

  private toPx(p: [number, number]): [number, number] {
    const v = this.view(), s = this.size();
    return [((p[0] - v.x) / v.w) * s.w, ((p[1] - v.y) / v.h) * s.h];
  }

  /**
   * A part of the map opens when you are far enough into it: at the world's own scale 150 flags
   * are a smear, so each part shows a badge with how many countries of the save are in it.
   */
  private readonly opened = computed(() => {
    if (this.k() < 2.6) return new Set<string>();
    const v = this.view();
    return new Set(MAP_REGIONS
      .filter(r => r.x1 < v.x + v.w && r.x2 > v.x && r.y1 < v.y + v.h && r.y2 > v.y && this.k() >= r.z * 0.5)
      .map(r => r.k));
  });

  /** The badges that stand in for a part's flags until the map is zoomed into it. */
  protected readonly clusters = computed(() => {
    if (this.tab() !== this.MAP) return [];
    const open = this.opened();
    const counts = new Map<string, number>();
    for (const c of this.countryList()) {
      const region = c.code ? regionOf(c.code) : '';
      if (region && !open.has(region)) counts.set(region, (counts.get(region) ?? 0) + 1);
    }
    return MAP_REGIONS
      .filter(r => counts.has(r.k))
      .map(r => {
        const [x, y] = this.toPx([(r.x1 + r.x2) / 2, (r.y1 + r.y2) / 2]);
        return { k: r.k, n: counts.get(r.k) ?? 0, x: Math.round(x), y: Math.round(y), z: r.z,
                 cx: (r.x1 + r.x2) / 2, cy: (r.y1 + r.y2) / 2 };
      })
      .filter(c => c.x > 20 && c.x < this.size().w - 20 && c.y > 20 && c.y < this.size().h - 20);
  });

  /** The countries of this save that the drawing can place, as flags on the map. */
  protected readonly pins = computed(() => {
    const s = this.size();
    const big = this.k() >= 4;
    const open = this.opened();
    return this.countryList()
      .filter(c => c.code && MAP_POS[c.code] && open.has(regionOf(c.code)))
      .map(c => {
        const [x, y] = this.toPx(MAP_POS[c.code]);
        const on = c.code === this.selCountry()?.code;
        return {
          code: c.code, name: c.name, nationId: c.nationId, x: Math.round(x), y: Math.round(y), on,
          size: on ? 34 : big ? 26 : 22, showCode: big && !on,
        };
      })
      .filter(p => p.x > -20 && p.x < s.w + 20 && p.y > -20 && p.y < s.h + 20);
  });

  /** The card that opens on the country you clicked, beside its flag. */
  protected readonly popup = computed(() => {
    const c = this.selCountry();
    if (!c || !c.code || !MAP_POS[c.code] || this.tab() !== this.MAP) return null;
    const pin = this.pins().find(p => p.code === c.code);
    if (!pin) return null;
    const s = this.size();
    let x = pin.x + 26;
    if (x + 330 > s.w) x -= 392;
    const y = Math.max(8, Math.min(pin.y - 60, s.h - 330));
    return { ...c, x: Math.round(x), y: Math.round(y) };
  });

  constructor() {
    super();
    // the silhouette is an asset rather than a string in the bundle: 178 shapes of coastline
    void this.http.get('world-map.svg', { responseType: 'text' }).subscribe({
      next: svg => this.svg.set(svg), error: () => this.svg.set(''),
    });
    // the drawing is coloured where the save has a league, and gold where you work. It is painted
    // after the view has been written, since the silhouette arrives as markup rather than as nodes
    // Angular itself made
    afterRenderEffect(() => {
      this.svg();
      const box = this.mapBox()?.nativeElement;
      const host = box?.querySelector('svg');
      if (!box || !host) return;
      const rect = box.getBoundingClientRect();
      if (rect.width > 0 && (rect.width !== this.size().w || rect.height !== this.size().h)) {
        this.size.set({ w: rect.width, h: rect.height });
      }
      host.setAttribute('viewBox', this.viewBox());
      // the home nations share one shape, so a country is painted under the shape that holds it
      const shape = (code: string) => MAP_FILL[code] ?? code;
      const mine = new Set(this.leagues().filter(r => r.yours).map(r => shape(mapCodeOf(r.country))));
      const played = new Set(this.countryList().map(c => shape(c.code)).filter(c => c));
      for (const path of Array.from(host.querySelectorAll<SVGPathElement>('[data-c]'))) {
        const code = path.dataset['c'] ?? '';
        path.setAttribute('fill', mine.has(code) ? '#B98A2E' : played.has(code) ? '#2D5A86' : '#1A2233');
      }
    });
  }

  protected go(k: number, cx: number, cy: number) {
    const next = Math.max(1, Math.min(10, k));
    const w = MAP_VIEW.width / next, h = MAP_VIEW.height / next;
    this.k.set(next);
    this.cx.set(Math.max(w / 2, Math.min(MAP_VIEW.width - w / 2, cx)));
    this.cy.set(Math.max(h / 2, Math.min(MAP_VIEW.height - h / 2, cy)));
  }

  protected onWheel(e: WheelEvent) {
    e.preventDefault();
    const box = (e.currentTarget as HTMLElement).getBoundingClientRect();
    this.size.set({ w: box.width, h: box.height });
    const fx = (e.clientX - box.left) / box.width, fy = (e.clientY - box.top) / box.height;
    const v = this.view();
    const px = v.x + fx * v.w, py = v.y + fy * v.h;
    const k = Math.max(1, Math.min(10, this.k() * (e.deltaY < 0 ? 1.25 : 0.8)));
    const w = MAP_VIEW.width / k, h = MAP_VIEW.height / k;
    this.go(k, px - fx * w + w / 2, py - fy * h + h / 2);
  }

  protected onDown(e: PointerEvent) {
    const box = (e.currentTarget as HTMLElement).getBoundingClientRect();
    this.size.set({ w: box.width, h: box.height });
    this.drag = { x: e.clientX, y: e.clientY, w: box.width, h: box.height, cx: this.cx(), cy: this.cy(), moved: false };
  }

  protected onMove(e: PointerEvent) {
    const d = this.drag;
    if (!d) return;
    const dx = e.clientX - d.x, dy = e.clientY - d.y;
    if (!d.moved && Math.abs(dx) + Math.abs(dy) < 4) return;
    d.moved = true;
    const v = this.view();
    this.go(this.k(), d.cx - (dx / d.w) * v.w, d.cy - (dy / d.h) * v.h);
  }

  protected onUp() {
    this.drag = null;
  }

  protected onDouble(e: MouseEvent) {
    const box = (e.currentTarget as HTMLElement).getBoundingClientRect();
    const fx = (e.clientX - box.left) / box.width, fy = (e.clientY - box.top) / box.height;
    const v = this.view();
    this.go(this.k() * 2, v.x + fx * v.w, v.y + fy * v.h);
  }

  /** A league opens on its country's screen, with that league chosen. */
  protected openLeague(r: WorldLeagueRow | undefined) {
    if (r) void this.router.navigate(['/world/country'], { queryParams: { scope: r.countryId, competition: r.id } });
  }

  protected openScouting() {
    void this.router.navigate(['/scouting']);
  }
  protected override readonly hints = 'A Open · ▲ ▼ List · LT / RT View · View Region, confederation or ranking';
  protected readonly listKey = listKey;
  protected override readonly hasThird = true;

  /** View: the tab's own filter, one step on: the region, the confederation or the ranking. */
  protected override third() {
    const t = this.tab();
    if (t === this.LEAGUES) {
      const i = this.regions.findIndex(r => r.id === this.region());
      this.region.set(this.regions[(i + 1) % this.regions.length].id);
    } else if (t === this.BODIES) {
      const ids = ['', ...this.nationBodies().map(b => b.id)];
      this.body.set(ids[(ids.indexOf(this.body()) + 1) % ids.length]);
    } else if (t === this.RANKINGS) {
      const all = this.rankings();
      const at = this.fifaOn() ? all.length : all.findIndex(r => r === this.shownRanking());
      const next = (at + 1) % (all.length + 1);
      if (next === all.length) void this.pickFifa(); else this.pickRanking(all[next]);
    } else return;
    this.focusTab();
  }

  /** The tab's list takes the focus when the tab or its filter changes. */
  private focusTab() {
    requestAnimationFrame(() => padFocus([
      '.rows [data-pad-row]', '.country-list [data-pad-row]', '.countries .comp', '.map-card [data-list] [tabindex="0"]', '.map-card .pin',
    ], { take: true }));
  }
  protected readonly day = day;

  private readonly all = signal<Row<WorldCompetition>[]>([]);
  protected readonly date = signal('');
  protected readonly scope = signal('');
  protected readonly picked = signal<Row<WorldCompetition> | null>(null);
  protected readonly stages = signal<Row<WorldStage>[]>([]);

  /** Every competition is listed, whatever state it is in; the State column says which. */
  /** Every competition is listed whatever state it is in; the tabs are views, not filters. */
  private readonly states: (CompetitionState | null)[] = [null, null, null, null, null];

  protected readonly rankings = signal<NationRankingView[]>([]);
  protected readonly ranking = signal('');

  /** The ranking being shown: the one picked, or the first that has a table. */
  protected readonly shownRanking = computed(() => {
    const all = this.rankings();
    return all.find(r => this.key(r) === this.ranking()) ?? all[0] ?? null;
  });

  protected readonly rankRows = computed(() =>
    (this.shownRanking()?.rows ?? []).map((r, key) => ({ ...r, key })));

  /** Rank, how far it has moved, the country, a column a season, and the coefficient. */
  protected readonly rankColumns = computed<Column<Row<NationRankRow>>[]>(() => {
    const columns = this.shownRanking()?.columns ?? [];
    return [
      { label: '#', value: r => r.rank, width: '48px', align: 'end' },
      { label: '', value: r => (r.moved > 0 ? `+${r.moved}` : r.moved < 0 ? `${r.moved}` : ''), width: '48px', align: 'center', kind: 'muted' },
      {
        label: 'Association', value: r => r.nation, width: '2.2fr',
        crest: r => ({ kind: 'nations' as const, id: r.nationId || null, name: r.nation }),
      },
      ...columns.map((label, i) => ({
        label, value: (r: Row<NationRankRow>) => fixed(r.values[i]), width: '1fr', align: 'end' as const,
        // the season being played is the live one, the ones before it are history
        kind: (i === columns.length - 1 ? 'text' : 'muted') as 'text' | 'muted',
      })),
      { label: 'Coefficient', value: r => fixed(r.total), width: '1.2fr', align: 'end', kind: 'strong' },
      // a column a cup: how many clubs of the association it takes, blank where it takes none
      ...(this.shownRanking()?.competitions ?? []).map(cup => ({
        label: cup.short,
        value: (r: Row<NationRankRow>) => (r.places ?? []).find(p => p.competitionId === cup.id)?.count || '',
        width: '80px',
        align: 'end' as const,
      })),
    ];
  });

  /**
   * The country whose places are spelled out below the table. Nothing is open until a country
   * is clicked, in every confederation alike, and clicking the open one again closes it.
   */
  protected readonly pickedRank = signal<number | null>(null);

  protected readonly shownPlaces = computed<{ nation: string; places: CupPlaces[] } | null>(() => {
    const at = this.pickedRank();
    if (at === null) return null;
    const row = this.rankRows().find(r => r.key === at);
    return row ? { nation: row.nation, places: row.places ?? [] } : null;
  });

  protected toggleRank(key: number) {
    this.pickedRank.update(open => (open === key ? null : key));
  }

  protected readonly rankId = (r: Row<NationRankRow>) => r.key;
  protected readonly yourRank = computed(() => this.rankRows().find(r => r.yours)?.key ?? null);

  /** A body may rank its regions apart (AFC's west and east), so a ranking needs both ids. */
  protected key(r: NationRankingView) {
    return `${r.bodyId}/${r.rankingId}`;
  }

  protected pickRanking(r: NationRankingView) {
    this.fifaOn.set(false);
    this.ranking.set(this.key(r));
    this.pickedRank.set(null);
  }

  // ------------------------------------------------------------------ FIFA's ranking of the countries

  protected readonly fifaOn = signal(false);
  protected readonly fifa = signal<FifaRankRow[]>([]);
  /** '' for every country, or one confederation's. */
  protected readonly fifaConfederation = signal('');
  protected readonly fifaConfederations = computed(() =>
    ['', ...[...new Set(this.fifa().map(r => r.confederation).filter(c => c))].sort()]);
  protected readonly fifaRows = computed(() => {
    const c = this.fifaConfederation();
    return this.fifa().filter(r => !c || r.confederation === c);
  });
  protected readonly fifaYours = computed(() => this.fifa().find(r => r.yours)?.id ?? null);
  protected readonly fifaId = (r: FifaRankRow) => r.id;

  /** Rank, places moved since the published table, the country, its confederation, points, matches. */
  protected readonly fifaColumns: Column<FifaRankRow>[] = [
    { label: '#', value: r => r.rank, width: '48px', align: 'end' },
    { label: '', value: r => (r.moved > 0 ? `+${r.moved}` : r.moved < 0 ? `${r.moved}` : ''), width: '48px', align: 'center', kind: 'muted' },
    {
      label: 'Country', value: r => r.team, width: '2.4fr',
      crest: r => ({ kind: 'nations' as const, id: r.nationId || null, name: r.team }),
    },
    { label: 'Confederation', value: r => r.confederation, width: '1.2fr', kind: 'muted' },
    { label: 'Played', value: r => r.played, width: '80px', align: 'end', kind: 'muted' },
    { label: 'Points', value: r => r.points.toFixed(2), width: '1fr', align: 'end', kind: 'strong' },
  ];

  protected async pickFifa() {
    this.fifaOn.set(true);
    this.pickedRank.set(null);
    if (this.fifa().length === 0) this.fifa.set(await this.api.fifaRanking().catch(() => []));
  }

  protected noop() {}

  protected override async load() {
    // the right-hand column always wants the ranking and the news, whichever tab is open
    if (this.rankings().length === 0) this.rankings.set(await this.api.worldRankings().catch(() => []));
    void this.api.inbox().then(list => this.news.set(
      list.filter(m => m.kind === 'news').slice(0, 6).map(m => ({ id: m.id, date: m.date, subject: m.subject })),
    )).catch(() => undefined);
    void this.api.worldOverview(8).then(o => {
      this.leagues.set(o.leagues);
      this.clubRanking.set(o.you && !o.ranking.some(r => r.yours) ? [...o.ranking, o.you] : o.ranking);
    }).catch(() => undefined);
    const view = await this.api.world();
    this.date.set(view.date);
    this.all.set(view.competitions.map((c, key) => ({ ...c, key })));
    const still = this.picked();
    if (still) await this.pick(this.all().find(c => c.id === still.id) ?? null);
  }

  /**
   * A competition opens where it belongs: a country's league or cup on its country's screen, with
   * that competition chosen, and a confederation's own on the world competition screen — it
   * belongs to no country, so there is no country screen to open it on.
   */
  protected open(c: Row<WorldCompetition>) {
    if (c.scopeId && c.bodyId && c.scopeId === c.bodyId) {
      void this.router.navigate(['/world/body'], { queryParams: { id: c.bodyId, competition: c.id } });
      return;
    }
    void this.router.navigate(['/world/country'], { queryParams: { scope: c.scopeId, competition: c.id } });
  }

  /** A country opens its own screen, which reads its whole season rather than one division's. */
  protected openCountry(scope: string) {
    void this.router.navigate(['/world/country'], { queryParams: { scope } });
  }

  protected override primary() {
    const c = this.picked();
    if (c) this.open(c);
  }

  protected override selectTab(i: number) {
    super.selectTab(i);
    this.picked.set(null);
    this.focusTab();
    if (i === this.RANKINGS && this.rankings().length === 0) void this.load();
  }

  protected setScope(id: string) {
    this.scope.set(id);
    this.picked.set(null);
  }

  protected async pick(c: Row<WorldCompetition> | null) {
    this.picked.set(c);
    this.stages.set([]);
    if (!c) return;
    try {
      const view = await this.api.worldCompetition(c.id, this.date());
      this.stages.set(view.stages.map((s, key) => ({ ...s, key })));
    } catch (e) {
      this.notify.error(e);
    }
  }

  /** Which confederations are opened out in the tree. */
  protected readonly expanded = signal<ReadonlySet<string>>(new Set<string>());

  /**
   * Whether a competition belongs where the tree is pointing: nowhere in particular, a whole
   * confederation ("body:uefa"), or one country — or one confederation's own competitions, whose
   * scope is the body itself.
   */
  private in(c: WorldCompetition, scope: string) {
    if (scope === '') return true;
    if (scope.startsWith('body:')) return c.bodyId === scope.slice(5);
    return c.scopeId === scope;
  }

  /** The tab's competitions, where the tree is pointing. */
  /**
   * The continental competitions that are running, biggest confederations first: the four
   * cards across the top of the world screen. A club competition, not a national-team one —
   * those have their own rhythm and are not what you check the world for.
   */
  protected readonly continental = computed(() => {
    const order = ['uefa', 'conmebol', 'concacaf', 'afc', 'caf', 'fifa'];
    const all = this.all().filter(c => c.kind === 'continental');
    const live = all.filter(c => c.state === 'underway');
    return (live.length ? live : all)
      .sort((a, b) => {
        const ia = order.indexOf(a.bodyId), ib = order.indexOf(b.bodyId);
        return (ia < 0 ? 99 : ia) - (ib < 0 ? 99 : ib) || (b.level ?? 0) - (a.level ?? 0);
      })
      .slice(0, 4);
  });

  /** Which confederation's countries are shown; '' is all of them. */
  protected readonly body = signal('');
  protected readonly query = signal('');

  /** The confederations, with how many countries each has — what the chips count. */
  /** How many of them are being played right now, which is what the page head counts. */
  protected readonly running = computed(() => this.all().filter(c => c.state === 'underway').length);

  // --------------------------------------------- what is on across the world (the right column)

  /** The continental and international competitions, with how far each has got. */
  protected readonly bodyComps = computed(() =>
    this.all()
      .filter(c => c.kind === 'continental' || c.kind === 'national_team')
      .sort((a, b) => (a.state === 'underway' ? 0 : 1) - (b.state === 'underway' ? 0 : 1))
      .slice(0, 6)
      .map(row => ({
        id: row.id, row,
        stage: row.stage ?? row.nextStage ?? 'not under way',
        progress: row.stages > 0 ? Math.round(((row.stageNumber ?? 0) / row.stages) * 100) : 0,
        colour: row.kind === 'national_team' ? '#FF8C97' : row.bodyId === 'uefa' ? '#5AA9FF' : '#8B7CFF',
        next: row.playingToday ? 'today' : this.shortDay(row.nextDate ?? row.starts),
      })));

  /** The associations at the top of whichever ranking the files keep, and where you stand. */
  protected readonly topNations = computed(() => {
    const ranking = this.shownRanking();
    const mine = this.state.info()?.nation;
    if (!ranking) return [];
    return ranking.rows.slice(0, 7).map((r, i) => ({
      rank: r.rank || i + 1,
      name: r.nation,
      nationId: r.nationId || null,
      value: Math.round(r.total * 100) / 100,
      mine: r.nation === mine,
    }));
  });

  /** What the world has been saying: the news the inbox has filed. */
  protected readonly news = signal<{ id: number; date: string; subject: string }[]>([]);

  protected shortDay(iso: string | null | undefined): string {
    if (!iso) return '';
    // the year only when it is not this one: a Nations League written as "starts 5 Sep" in October
    // reads as next month, when it is a year after that
    const today = this.state.info()?.date?.slice(0, 4);
    const year = iso.slice(0, 4) !== today;
    return new Date(iso + 'T12:00:00').toLocaleDateString('en-GB', { day: 'numeric', month: 'short', ...(year ? { year: 'numeric' } : {}) });
  }

  protected readonly bodies = computed(() => {
    const seen = new Map<string, { id: string; name: string; countries: Set<string> }>();
    for (const c of this.ofTab()) {
      if (!c.bodyId || c.scopeId === c.bodyId) continue;
      const found = seen.get(c.bodyId) ?? seen.set(c.bodyId, { id: c.bodyId, name: c.body, countries: new Set() }).get(c.bodyId)!;
      found.countries.add(c.scopeId);
    }
    return [...seen.values()]
      .map(b => ({ id: b.id, name: b.name, countries: b.countries.size }))
      .sort((a, b) => b.countries - a.countries || a.name.localeCompare(b.name));
  });

  /**
   * One card a country: its competitions, the three or four worth naming on the card, and
   * whether your club plays there. Your own country comes first, then the busiest.
   */
  protected readonly countries = computed(() => {
    const q = this.query().trim().toLowerCase();
    const body = this.body();
    const mine = this.state.info()?.nation ?? '';

    const byCountry = new Map<string, { id: string; name: string; nationId: number | null; all: Row<WorldCompetition>[] }>();
    for (const c of this.ofTab()) {
      // a confederation's own competitions belong to the cards at the top, not to a country
      if (!c.scopeId || c.scopeId === c.bodyId) continue;
      if (body && c.bodyId !== body) continue;
      const found = byCountry.get(c.scopeId)
        ?? byCountry.set(c.scopeId, { id: c.scopeId, name: c.scope, nationId: c.nationId, all: [] }).get(c.scopeId)!;
      found.all.push(c);
    }

    return [...byCountry.values()]
      .filter(c => !q || c.name.toLowerCase().includes(q) || c.all.some(x => x.name.toLowerCase().includes(q)))
      .map(c => {
        // a league before a cup, and the higher tier first: what a country is known by
        const all = [...c.all].sort((a, b) =>
          (a.kind === 'league' ? 0 : 1) - (b.kind === 'league' ? 0 : 1) || (a.level ?? 9) - (b.level ?? 9) || a.name.localeCompare(b.name));
        return { ...c, all, shown: all.slice(0, 4), yours: c.name === mine };
      })
      .sort((a, b) => Number(b.yours) - Number(a.yours) || b.all.length - a.all.length || a.name.localeCompare(b.name));
  });

  /**
   * The competitions a body runs under its own name rather than a country's: the national-team
   * ones (a Nations League, a World Cup qualifying campaign), a confederation's super cup, and
   * FIFA's own. A competition is one of these when its scope is the body itself, which is how
   * the country cards tell them apart and leave them out.
   */
  private readonly ownComps = computed(() =>
    this.ofTab().filter(c => c.scopeId && c.bodyId && c.scopeId === c.bodyId));

  protected readonly nationCount = computed(() => this.ownComps().length);

  /** The confederations that run any, with how many each runs — what the chips count. */
  protected readonly nationBodies = computed(() => {
    const seen = new Map<string, { id: string; name: string; count: number }>();
    for (const c of this.ownComps()) {
      const found = seen.get(c.bodyId) ?? seen.set(c.bodyId, { id: c.bodyId, name: c.body || c.scope, count: 0 }).get(c.bodyId)!;
      found.count++;
    }
    return [...seen.values()].sort((a, b) => b.count - a.count || a.name.localeCompare(b.name));
  });

  /** One card a confederation: everything it runs itself, the national-team ones first. */
  protected readonly nationGroups = computed(() => {
    const q = this.query().trim().toLowerCase();
    const body = this.body();
    const byBody = new Map<string, { id: string; name: string; comps: Row<WorldCompetition>[] }>();
    for (const c of this.ownComps()) {
      if (body && c.bodyId !== body) continue;
      if (q && !c.name.toLowerCase().includes(q) && !(c.body || c.scope).toLowerCase().includes(q)) continue;
      const found = byBody.get(c.bodyId)
        ?? byBody.set(c.bodyId, { id: c.bodyId, name: c.body || c.scope, comps: [] }).get(c.bodyId)!;
      found.comps.push(c);
    }
    const order = ['uefa', 'conmebol', 'concacaf', 'afc', 'caf', 'ofc', 'fifa'];
    return [...byBody.values()]
      .map(g => {
        // a body runs two different things: the cups its clubs play for, and its national-team
        // competitions. They are read apart, so the card keeps them apart
        const clubs = g.comps.filter(c => c.kind !== 'national_team')
          .sort((a, b) => (a.kind === 'continental' ? 0 : 1) - (b.kind === 'continental' ? 0 : 1) || a.name.localeCompare(b.name));
        const nations = g.comps.filter(c => c.kind === 'national_team').sort((a, b) => a.name.localeCompare(b.name));
        return {
          ...g,
          parts: [
            { k: 'Club competitions', comps: clubs },
            { k: 'National teams', comps: nations },
          ].filter(p => p.comps.length > 0),
        };
      })
      .sort((a, b) => {
        const ia = order.indexOf(a.id), ib = order.indexOf(b.id);
        return (ia < 0 ? 99 : ia) - (ib < 0 ? 99 : ib) || a.name.localeCompare(b.name);
      });
  });

  /** What a competition's row says on the right: where its season has got to. */
  protected where(c: WorldCompetition): string {
    if (c.state === 'finished') return 'season over';
    if (c.state === 'upcoming') return `starts ${shortDay(c.starts)}`;
    return this.round(c) || 'under way';
  }

  protected readonly shown = computed(() => {
    const want = this.states[this.tab()];
    const scope = this.scope();
    return this.all().filter(c => (want === null || c.state === want) && this.in(c, scope));
  });

  /** The competitions of this tab, whatever the tree is pointing at: what the counts count. */
  private readonly ofTab = computed(() => {
    const want = this.states[this.tab()] ?? null;
    return this.all().filter(c => want === null || c.state === want);
  });

  protected shownIn(scope: string) {
    return this.ofTab().filter(c => this.in(c, scope)).length;
  }

  /**
   * The world by confederation, then by country: FIFA's own competitions last, since they are
   * nobody's confederation. A confederation's own cups are a node of their own above its
   * countries, so the Champions League is read where its clubs are.
   */
  protected readonly tree = computed(() => {
    const byBody = new Map<string, WorldCompetition[]>();
    for (const c of this.ofTab()) {
      const id = c.bodyId || 'other';
      (byBody.get(id) ?? byBody.set(id, []).get(id)!).push(c);
    }
    return [...byBody].map(([id, list]) => {
      const countries = new Map<string, { id: string; name: string; nationId: number | null; total: number }>();
      for (const c of list) {
        if (c.scopeId === id) continue; // the body's own competitions, not a country's
        const found = countries.get(c.scopeId);
        if (found) found.total++;
        else countries.set(c.scopeId, { id: c.scopeId, name: c.scope, nationId: c.nationId, total: 1 });
      }
      return {
        id,
        ownId: id,
        name: list[0].body || id.toUpperCase(),
        kind: list[0].bodyKind,
        total: list.length,
        own: list.filter(c => c.scopeId === id).length,
        countries: [...countries.values()].sort((a, b) => a.name.localeCompare(b.name)),
      };
    }).sort((a, b) =>
      // FIFA is not a confederation, so it sits at the end rather than among them
      (a.kind === 'world' ? 1 : 0) - (b.kind === 'world' ? 1 : 0) || a.name.localeCompare(b.name));
  });

  /** A confederation opens out, and the list shows everything played under it. */
  protected pickBody(b: { id: string }) {
    this.expanded.update(set => {
      const next = new Set(set);
      if (!next.delete(b.id)) next.add(b.id);
      return next;
    });
    this.setScope(`body:${b.id}`);
  }

  protected readonly heading = computed(() => {
    const n = this.shown().length;
    const today = this.shown().filter(c => c.playingToday).length;
    switch (this.tab()) {
      case 0: return `${n} competitions${today ? `, ${today} playing today` : ''}`;
      case this.BODIES: {
        const shown = this.nationGroups().reduce((sum, g) => sum + g.comps.length, 0);
        return `${shown} competition${shown === 1 ? '' : 's'} the confederations run themselves`;
      }
      case this.RANKINGS: {
        const r = this.shownRanking();
        return r ? `${r.name} · ${r.rows.length} associations` : 'No confederation ranks its associations in these files';
      }
      default: return `${n} competitions`;
    }
  });

  protected readonly emptyText = computed(() => 'Nothing here.');

  protected readonly idOf = (c: Row<WorldCompetition>) => c.key;
  protected readonly stageId = (s: Row<WorldStage>) => s.key;

  protected kind(c: WorldCompetition) {
    return KINDS[c.kind] ?? c.kind;
  }

  protected status(c: WorldCompetition) {
    return c.state === 'underway' ? (c.playingToday ? 'Playing today' : 'Underway') : c.state === 'upcoming' ? 'Not started' : 'Finished';
  }

  protected readonly columns: Column<Row<WorldCompetition>>[] = [
    {
      // a league wears its own logo; a cup has none of its own, so it wears its country's flag
      label: 'Competition', value: c => c.name, width: '3.4fr',
      crest: c => ({ kind: c.badgeKind, id: c.badgeId, name: c.name }),
    },
    { label: 'Where', value: c => c.scope, width: '1.4fr', kind: 'muted', crest: c => ({ kind: 'nations', id: c.nationId, name: c.scope }) },
    { label: 'Kind', value: c => this.kind(c), width: '1fr', kind: 'muted' },
    // the tabs used to sort these apart; the badge says it a row at a time instead
    // wide enough for the longest badge, since a clipped pill reads as a mistake
    { label: 'State', value: c => this.status(c), width: '112px', kind: 'badge' },
    { label: 'Tier', value: c => c.level ?? '', width: '56px', align: 'center', kind: 'muted' },
    { label: 'Round', value: c => this.round(c), width: '2fr' },
    { label: 'Next', value: c => this.next(c), width: '1.6fr', kind: 'muted' },
    { label: 'Ends', value: c => shortDay(c.ends), width: '1.2fr', kind: 'muted' },
  ];

  /** Where a competition has got to: the round, and how many there are. */
  protected round(c: WorldCompetition) {
    if (c.state === 'upcoming') return `starts ${shortDay(c.starts)}`;
    if (c.state === 'finished') return 'decided';
    if (!c.stage) return '';
    return c.stageNumber ? `${c.stage} (${c.stageNumber}/${c.stages})` : c.stage;
  }

  private next(c: WorldCompetition) {
    // a competition that hasn't started says so under Round already
    if (c.state !== 'underway') return '';
    if (c.playingToday) return 'playing today';
    return c.nextStage ? `${c.nextStage} · ${shortDay(c.nextDate)}` : 'nothing left to play';
  }

  protected readonly stageColumns: Column<Row<WorldStage>>[] = [
    { label: 'Round', value: s => s.name, width: '2fr' },
    { label: 'Date', value: s => day(s.date), width: '1.6fr' },
    { label: 'Second leg', value: s => day(s.endDate), width: '1.6fr', kind: 'muted' },
    {
      label: 'State', width: '1fr',
      value: s => (s.state === 'underway' ? 'playing' : s.state === 'upcoming' ? 'to come' : 'played'),
      kind: 'muted',
    },
  ];
}
