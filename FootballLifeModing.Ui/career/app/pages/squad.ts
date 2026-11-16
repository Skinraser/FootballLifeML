import { Component, computed, inject, signal } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { RouterLink } from '@angular/router';
import { reason, reasonShort, reasonTag, money, status } from '../core/format';
import { DressingRoomView, PlayerCard, SquadRow } from '../core/models';
import { CareerPage } from '../shared/career-page';
import { confirm, firstValue, openCareerDialog } from '../shared/dialogs';
import { NegotiationDialog, TalkData, TalkKind } from '../shared/negotiation-dialog';

/** The four columns of the depth chart, and which positions each one gathers. */
const LINES: { key: string; name: string; colour: string; of: string[]; roles: [string, string[]][] }[] = [
  { key: 'GK', name: 'Goalkeepers', colour: '#F5B83D', of: ['GK'], roles: [['Keepers', ['GK']]] },
  {
    key: 'DEF', name: 'Defenders', colour: '#5AA9FF', of: ['CB', 'LB', 'RB'],
    roles: [['Centre-backs', ['CB']], ['Full-backs', ['LB', 'RB']]],
  },
  {
    key: 'MID', name: 'Midfielders', colour: '#3DD9C1', of: ['DMF', 'CMF', 'LMF', 'RMF', 'AMF'],
    roles: [['Holding', ['DMF']], ['Central', ['CMF']], ['Wide & attacking', ['LMF', 'RMF', 'AMF']]],
  },
  {
    key: 'ATT', name: 'Forwards', colour: '#FF8C97', of: ['LWF', 'RWF', 'SS', 'CF'],
    roles: [['Wingers', ['LWF', 'RWF']], ['Strikers', ['SS', 'CF']]],
  },
];

/** The six sides of the radar, and the abilities each one averages. */
const RADAR: [string, string[]][] = [
  ['Attack', ['Offensive Awareness', 'Finishing', 'Heading']],
  ['Technique', ['Ball Control', 'Dribbling', 'Tight Possession', 'Curl']],
  ['Passing', ['Low Pass', 'Lofted Pass', 'Place Kicking']],
  ['Speed', ['Speed', 'Acceleration']],
  ['Physical', ['Physical Contact', 'Jump', 'Stamina', 'Balance']],
  ['Defence', ['Defensive Awareness', 'Ball Winning', 'Aggression']],
];

/**
 * The squad as the design canvas draws it: the shape of it across the top, a depth chart of four
 * columns under that, and the player you have picked opened out beside them.
 */
@Component({
  selector: 'fl-squad',
  imports: [RouterLink],
  template: `
    <div class="squad">
      <!-- --------------------------------------------------- the shape of it -->
      <div class="strip">
        <div class="title">
          <span class="label team">First team · {{ rows().length }} players</span>
          <h1>Squad</h1>
          <p>Avg level <b class="n">{{ averages().level }}</b> · age <b class="n">{{ averages().age }}</b>
             · value <b class="n">{{ money(averages().value) }}</b></p>
          <a class="to-stats" routerLink="/squad/stats">Statistics by position ›</a>
        </div>

        @for (m of minis(); track m.title) {
          <section class="panel mini">
            <div class="mini-head"><span class="label">{{ m.title }}</span><span class="muted">{{ m.note }}</span></div>
            <div class="bars" role="img" [attr.aria-label]="m.aria">
              @for (b of m.bars; track b.key) {
                <div class="col">
                  <span class="n">{{ b.value }}</span>
                  <span class="bar" [style.height.%]="b.height" [style.background]="b.colour"></span>
                  <span class="key">{{ b.key }}</span>
                </div>
              }
            </div>
          </section>
        }

        <section class="panel warnings">
          <span class="label hot">Squad warnings</span>
          @for (w of warnings(); track w.text) {
            <div class="warn">
              <i [style.background]="w.colour" [style.boxShadow]="'0 0 0 3px ' + w.halo"></i>
              <span><b>{{ w.text }}</b> <span class="muted">{{ w.sub }}</span></span>
            </div>
          }
          @if (warnings().length === 0) { <p class="muted">Nothing to worry about today.</p> }
        </section>
      </div>

      <!-- ------------------------------------------------------- depth chart -->
      <div class="body">
        <section class="depth" aria-label="Depth chart">
          @for (c of columns(); track c.key) {
            <div class="panel line">
              <i class="rule" aria-hidden="true" [style.background]="c.colour" [style.boxShadow]="'0 0 18px ' + c.colour"></i>
              <div class="line-head">
                <div>
                  <h2>{{ c.name }}</h2>
                  <small>{{ c.count }} players</small>
                </div>
                <div class="ring" role="img" [attr.aria-label]="c.name + ' average level ' + c.avg"
                     [style.background]="'conic-gradient(' + c.colour + ' 0 ' + c.avg + '%, rgba(255,255,255,.08) ' + c.avg + '% 100%)'">
                  <span class="n">{{ c.avg }}</span>
                </div>
              </div>
              <div class="players">
                @for (g of c.groups; track g.role) {
                  <div class="role"><span class="label">{{ g.role }}</span><i></i></div>
                  @for (p of g.players; track p.id) {
                    <button class="pr" [class.on]="p.id === picked()" (click)="pick(p.id)"
                            [attr.aria-current]="p.id === picked()">
                      <span class="disc" [style.background]="'conic-gradient(' + c.colour + ' 0 ' + p.fitness + '%, rgba(255,255,255,.08) ' + p.fitness + '% 100%)'">
                        <span>{{ initials(p.name) }}</span>
                      </span>
                      <span class="who">
                        <span class="line1">
                          <span class="nm">{{ shortName(p.name) }}</span>
                          @if (p.slot) { <span class="xi">XI</span> }
                        </span>
                        <span class="line2">
                          @if (p.unavailable) {
                            <!-- why he cannot play matters more than his age does, so it takes the line -->
                            <span class="flag out" [title]="reason(p.unavailable)">{{ reasonTag(p.unavailable) }}</span>
                            <small class="why" [title]="reason(p.unavailable)">{{ reasonShort(p.unavailable) }}</small>
                          } @else {
                            <span>{{ p.age }} · {{ p.position }}</span>
                            @if (p.contractEnds && endingSoon(p)) { <span class="flag ends">ENDS</span> }
                          }
                        </span>
                      </span>
                      <span class="ovr n" [class]="tier(p.level)">{{ p.level }}</span>
                    </button>
                  }
                }
                @if (c.count === 0) { <p class="empty-state">Nobody here.</p> }
              </div>
            </div>
          }
        </section>

        <!-- ------------------------------------------------ the chosen player -->
        <aside class="panel man" aria-label="Selected player">
          @if (card(); as p) {
            <div class="man-head" [style.background]="'radial-gradient(420px 220px at 22% 40%, ' + glow(p) + ', transparent 70%)'">
              <span class="shirt n" aria-hidden="true">{{ p.level }}</span>
              <div class="man-top">
                <span class="disc big" [style.background]="'conic-gradient(from 220deg, ' + lineColour(p.position) + ', rgba(255,255,255,.25), ' + lineColour(p.position) + ')'">
                  <span>{{ initials(p.name) }}</span>
                </span>
                <div class="names">
                  <div class="line1">
                    <span class="pos" [style.background]="lineColour(p.position) + '22'" [style.color]="lineColour(p.position)">{{ p.position }}</span>
                    <span class="muted">{{ p.nation ?? 'No nationality' }} · {{ p.age }} yrs · {{ p.foot }} foot · {{ p.height }} cm</span>
                  </div>
                  <div class="first">{{ firstName(p.name) }}</div>
                  <h2>{{ lastName(p.name) }}</h2>
                  @if (p.unavailable) { <div class="out-line">{{ reason(p.unavailable) }}</div> }
                </div>
              </div>
              <div class="man-pills">
                <span class="pill" [class]="tier(p.level)"><b class="n">{{ p.level }}</b><small>OVR</small></span>
                @if (p.potential) { <span class="pill pot"><b class="n">{{ p.potential }}</b><small>POT</small></span> }
                <span class="spacer"></span>
                @if (p.contract) { <span class="role"><small>Role</small><b>{{ status(p.contract.status) }}</b></span> }
              </div>
            </div>

            <div class="man-body">
              <div class="shape">
                <svg class="radar" viewBox="0 0 200 200" role="img" [attr.aria-label]="'What ' + p.name + ' is good at'">
                  @for (g of radarGrid(); track $index) { <polygon [attr.points]="g" class="grid" /> }
                  <polygon [attr.points]="radar(p)" class="web" [style.fill]="lineColour(p.position) + '33'" [style.stroke]="lineColour(p.position)" />
                </svg>
                <div class="attrs">
                  @for (a of topAbilities(p); track a.label) {
                    <div class="attr">
                      <span>{{ a.label }}</span>
                      <span class="bar"><i [style.width.%]="a.value" [style.background]="barColour(a.value)"></i></span>
                      <span class="n">{{ a.value }}</span>
                    </div>
                  }
                </div>
              </div>

              <div class="stats">
                @for (s of stats(p); track s.key) {
                  <div class="stat"><div class="n">{{ s.value }}</div><div class="muted">{{ s.key }}</div></div>
                }
              </div>

              <div class="two">
                <div class="box">
                  <div class="box-head"><span class="label">Form · last five</span><span class="n good">{{ (row()?.form ?? 0).toFixed(1) }}</span></div>
                  <div class="meter"><i [style.width.%]="(row()?.form ?? 0) * 10" ></i></div>
                  <div class="muted small">Average match rating {{ row()?.rating?.toFixed(2) ?? '—' }} from {{ row()?.apps ?? 0 }} games</div>
                </div>
                <div class="box">
                  <div class="row-line"><span class="muted">Fitness</span><b class="n" [style.color]="fitColour(row()?.fitness ?? 0)">{{ row()?.fitness ?? 0 }}%</b></div>
                  <div class="meter"><i [style.width.%]="row()?.fitness ?? 0" [style.background]="fitColour(row()?.fitness ?? 0)"></i></div>
                  <div class="row-line"><span class="muted">Morale</span><b [style.color]="moodColour()">{{ mood() }}</b></div>
                </div>
              </div>

              @if (p.contract; as k) {
                <div class="box contract">
                  <div class="box-head">
                    <span class="label">Contract</span>
                    <span><b>{{ money(k.wage) }}</b><span class="muted"> / week · value </span><b>{{ money(p.value) }}</b></span>
                  </div>
                  <div class="years">
                    <div class="track"></div>
                    <div class="run" [style.width.%]="contractRun(k.starts, k.ends)"></div>
                    <div class="now" [style.left.%]="contractNow(k.starts, k.ends)"></div>
                  </div>
                  <div class="scale"><span>{{ k.starts.slice(0, 4) }}</span><span class="muted">signed</span><span>{{ k.ends.slice(0, 4) }}</span></div>
                </div>
              }

              <div class="buttons">
                <button class="btn-g" (click)="talk('renew')">Offer contract</button>
                <button class="btn-g" (click)="talk('loan-out')">Loan out</button>
                <button class="btn-g danger" (click)="release()">Release</button>
              </div>
            </div>
          } @else {
            <p class="empty-state">Choose a player from the depth chart.</p>
          }
        </aside>
      </div>
    </div>
  `,
  styles: `
    .squad { display: flex; flex-direction: column; gap: 18px; min-height: 100%; }
    .muted { color: var(--faint); font-size: 12px; }
    .small { font-size: 11px; }
    .label.hot { color: var(--pink); }
    .label.team { color: var(--good); }
    .spacer { flex: 1; }

    /* ---------------------------------------------------------- the top strip */
    .strip { display: flex; gap: 18px; height: 124px; flex: none; }
    .strip .title { flex: 0 0 290px; display: flex; flex-direction: column; justify-content: center; }
    .strip h1 { font-size: 46px; margin-top: 8px; }
    .strip .title p { margin: 8px 0 0; font-size: 13px; color: var(--faint); }
    .strip .title b { color: var(--text); font-size: 15px; }
    .strip .title .to-stats { margin-top: 8px; align-self: flex-start; font: 600 12px var(--body-font); color: var(--accent);
      text-decoration: none; }
    .strip .title .to-stats:hover { text-decoration: underline; }

    .mini { flex: 1; padding: 14px 18px; display: flex; flex-direction: column; gap: 8px; min-width: 0; }
    .mini-head { display: flex; justify-content: space-between; align-items: baseline; }
    .bars { flex: 1; display: grid; grid-auto-flow: column; grid-auto-columns: minmax(0, 1fr); gap: 6px; align-items: end; }
    .bars .col { display: flex; flex-direction: column; align-items: center; gap: 4px; height: 100%; justify-content: flex-end; }
    .bars .n { font-size: 13px; color: var(--text-2); }
    .bars .bar { width: 100%; border-radius: 5px 5px 2px 2px; min-height: 3px; }
    .bars .key { font-size: 10px; color: var(--faint); white-space: nowrap; }

    .warnings { flex: 1.1; padding: 14px 18px; display: flex; flex-direction: column; gap: 8px; min-width: 0; }
    .warn { display: flex; align-items: center; gap: 10px; font-size: 12px; }
    .warn i { width: 8px; height: 8px; border-radius: 50%; flex: none; }
    .warn b { font-weight: 600; }

    /* -------------------------------------------------------- the depth chart */
    .body { flex: 1; min-height: 0; display: flex; gap: 18px; }
    .depth { flex: 1; min-width: 0; display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 14px; }
    .line { display: flex; flex-direction: column; min-height: 0; padding: 0; }
    .line .rule { position: absolute; left: 0; right: 0; top: 0; height: 3px; }
    .line-head { display: flex; align-items: center; gap: 12px; padding: 16px 16px 10px; }
    .line-head > div { flex: 1; min-width: 0; }
    .line-head h2 { font-size: 22px; }
    .line-head small { display: block; font-size: 12px; color: var(--faint); margin-top: 4px; }
    .line-head .ring { width: 46px; height: 46px; border-radius: 50%; display: grid; place-items: center; flex: none; }
    .line-head .ring .n { width: 38px; height: 38px; border-radius: 50%; background: #111827; display: grid; place-items: center; font-size: 15px; }
    .players { flex: 1; overflow-y: auto; padding: 0 10px 10px; }
    .role { display: flex; align-items: center; gap: 8px; padding: 8px 6px 6px; }
    .role i { flex: 1; height: 1px; background: rgba(255, 255, 255, .06); }
    .role .label { font-size: 10px; }

    .pr { display: grid; grid-template-columns: 38px minmax(0, 1fr) 34px; gap: 10px; align-items: center; width: 100%;
      padding: 7px 8px; border: 1px solid transparent; border-radius: 12px; background: none; color: var(--text);
      text-align: left; font: inherit; cursor: pointer; }
    .pr:hover { background: rgba(255, 255, 255, .05); }
    .pr.on { background: rgba(245, 184, 61, .08); border-color: var(--accent-line); }
    .disc { width: 38px; height: 38px; border-radius: 50%; padding: 2px; box-sizing: border-box; display: grid; place-items: center; }
    .disc > span { width: 100%; height: 100%; border-radius: 50%; background: #1a2234; display: grid; place-items: center;
      font: 700 11px var(--body-font); color: var(--text-2); }
    .pr .line1 { display: flex; align-items: center; gap: 6px; min-width: 0; }
    .pr .nm { font-weight: 600; font-size: 13px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .pr .xi { font-size: 9px; font-weight: 700; letter-spacing: .08em; padding: 1px 5px; border-radius: 4px;
      background: var(--accent-soft); color: var(--accent); }
    .pr .line2 { display: flex; align-items: center; gap: 6px; margin-top: 3px; font-size: 11px; color: var(--faint); }
    .pr .flag { font-size: 9px; font-weight: 700; letter-spacing: .06em; padding: 1px 5px; border-radius: 4px; }
    .pr .flag.out { background: var(--danger-soft); color: var(--pink); }
    .out-line { margin-top: 6px; display: inline-block; padding: 3px 10px; border-radius: 999px;
      background: var(--danger-soft); color: var(--danger); font: 600 11.5px var(--body-font); }
    .pr .why { color: var(--danger); font-size: 10.5px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .pr .flag.ends { background: var(--warning-soft); color: var(--accent); }
    .pr .ovr { height: 34px; border-radius: 9px; display: grid; place-items: center; font-size: 18px; }

    .ovr.t90 { background: rgba(43, 182, 115, .18); color: #7fdca9; box-shadow: inset 0 0 0 1px rgba(43, 182, 115, .35); }
    .ovr.t80 { background: rgba(61, 217, 193, .16); color: #6fe6d3; box-shadow: inset 0 0 0 1px rgba(61, 217, 193, .32); }
    .ovr.t70 { background: rgba(245, 184, 61, .16); color: var(--accent); box-shadow: inset 0 0 0 1px rgba(245, 184, 61, .32); }
    .ovr.t60 { background: rgba(255, 162, 122, .14); color: #ffa27a; box-shadow: inset 0 0 0 1px rgba(255, 162, 122, .3); }
    .ovr.t50 { background: rgba(255, 92, 108, .14); color: var(--pink); box-shadow: inset 0 0 0 1px rgba(255, 92, 108, .3); }

    /* ------------------------------------------------------ the chosen player */
    .man { flex: 0 0 520px; display: flex; flex-direction: column; padding: 0; min-height: 0; }
    .man-head { position: relative; height: 196px; overflow: hidden; flex: none; }
    .man-head .shirt { position: absolute; right: 14px; top: -34px; font-size: 220px; line-height: 1; color: transparent;
      -webkit-text-stroke: 1.5px rgba(255, 255, 255, .12); }
    .man-top { position: absolute; left: 24px; top: 24px; right: 24px; display: flex; gap: 20px; align-items: center; }
    .disc.big { width: 104px; height: 104px; padding: 3px; flex: none; }
    .disc.big > span { background: radial-gradient(circle at 35% 30%, #26304a, #121a2c); font: 700 34px var(--heading); color: var(--text); }
    .names { flex: 1; min-width: 0; }
    .names .line1 { display: flex; gap: 8px; align-items: center; }
    .names .pos { font-size: 11px; font-weight: 700; letter-spacing: .1em; padding: 3px 8px; border-radius: 6px; }
    .names .first { font-size: 15px; color: var(--muted); margin-top: 10px; }
    .names h2 { font-size: 36px; margin-top: 2px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .man-pills { position: absolute; left: 24px; right: 24px; bottom: 16px; display: flex; gap: 8px; align-items: center; }
    .man-pills .pill { display: flex; align-items: baseline; gap: 6px; padding: 6px 12px; border-radius: 10px; }
    .man-pills .pill b { font-size: 24px; }
    .man-pills .pill small { font-size: 10px; font-weight: 700; letter-spacing: .1em; }
    .man-pills .pill.pot { background: rgba(139, 124, 255, .14); box-shadow: inset 0 0 0 1px rgba(139, 124, 255, .3); color: #b3a8ff; }
    .man-pills .pill.t90 { background: rgba(43, 182, 115, .18); color: #7fdca9; box-shadow: inset 0 0 0 1px rgba(43, 182, 115, .35); }
    .man-pills .pill.t80 { background: rgba(61, 217, 193, .16); color: #6fe6d3; box-shadow: inset 0 0 0 1px rgba(61, 217, 193, .32); }
    .man-pills .pill.t70 { background: rgba(245, 184, 61, .16); color: var(--accent); box-shadow: inset 0 0 0 1px rgba(245, 184, 61, .32); }
    .man-pills .pill.t60 { background: rgba(255, 162, 122, .14); color: #ffa27a; box-shadow: inset 0 0 0 1px rgba(255, 162, 122, .3); }
    .man-pills .pill.t50 { background: rgba(255, 92, 108, .14); color: var(--pink); box-shadow: inset 0 0 0 1px rgba(255, 92, 108, .3); }
    .man-pills .role { display: flex; flex-direction: column; justify-content: center; padding: 4px 12px; border-radius: 10px;
      background: var(--fill); }
    .man-pills .role small { font-size: 10px; color: var(--faint); }
    .man-pills .role b { font-size: 13px; font-weight: 600; }

    .man-body { flex: 1; min-height: 0; overflow-y: auto; padding: 16px 22px; display: flex; flex-direction: column; gap: 16px; }
    .shape { display: grid; grid-template-columns: 180px 1fr; gap: 18px; align-items: center; }
    .radar { width: 180px; height: 180px; }
    .radar .grid { fill: none; stroke: rgba(255, 255, 255, .08); stroke-width: 1; }
    .radar .web { stroke-width: 2; stroke-linejoin: round; }
    .attrs { display: flex; flex-direction: column; gap: 7px; }
    .attr { display: grid; grid-template-columns: 1fr 80px 30px; gap: 10px; align-items: center; font-size: 13px; color: var(--muted); }
    .attr .bar { height: 5px; border-radius: 3px; background: rgba(255, 255, 255, .07); overflow: hidden; }
    .attr .bar i { display: block; height: 100%; border-radius: 3px; }
    .attr .n { font-size: 15px; text-align: right; color: var(--text); }

    .stats { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 8px; }
    .stat { padding: 10px 12px; border-radius: 12px; background: rgba(255, 255, 255, .03); border: 1px solid var(--line); }
    .stat .n { font-size: 24px; line-height: 1; }
    .stat .muted { margin-top: 4px; }

    .two { display: grid; grid-template-columns: 1fr 1fr; gap: 14px; }
    .box { padding: 12px 14px; border-radius: 12px; background: rgba(255, 255, 255, .03); border: 1px solid var(--line);
      display: flex; flex-direction: column; gap: 8px; }
    .box-head { display: flex; justify-content: space-between; align-items: baseline; }
    .box-head .n.good { color: var(--good); font-size: 15px; }
    .row-line { display: flex; justify-content: space-between; font-size: 12px; }
    .meter { height: 5px; border-radius: 3px; background: rgba(255, 255, 255, .07); overflow: hidden; }
    .meter i { display: block; height: 100%; border-radius: 3px; background: var(--good); }

    .contract .years { position: relative; height: 22px; margin-top: 2px; }
    .contract .track { position: absolute; left: 0; right: 0; top: 9px; height: 4px; border-radius: 2px; background: rgba(255, 255, 255, .07); }
    .contract .run { position: absolute; left: 0; top: 9px; height: 4px; border-radius: 2px;
      background: linear-gradient(90deg, var(--info), var(--good)); }
    .contract .now { position: absolute; top: 4px; width: 14px; height: 14px; margin-left: -7px; border-radius: 50%;
      background: #f5f7fa; box-shadow: 0 0 0 4px rgba(245, 247, 250, .15); }
    .contract .scale { display: flex; justify-content: space-between; font-size: 11px; color: var(--faint); }

    .buttons { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 8px; margin-top: auto; }
    .btn-g { height: 42px; border-radius: 11px; border: 1px solid var(--line-strong); background: var(--fill);
      color: var(--text); font: 600 13px var(--body-font); cursor: pointer; }
    .btn-g:hover { background: rgba(255, 255, 255, .08); }
    .btn-g.danger { color: var(--pink); border-color: rgba(255, 92, 108, .35); }

    @media (max-width: 1500px) {
      .body { flex-direction: column; }
      .man { flex: none; }
      .depth { min-height: 420px; }
    }
  `,
})
export class SquadPage extends CareerPage {
  protected override readonly hints = 'A Open · LT / RT Tabs';
  private readonly dialog = inject(MatDialog);

  protected readonly rows = signal<SquadRow[]>([]);
  protected readonly room = signal<DressingRoomView | null>(null);
  protected readonly picked = signal<number | null>(null);
  protected readonly card = signal<PlayerCard | null>(null);
  protected readonly money = money;
  protected readonly reason = reason;
  protected readonly reasonTag = reasonTag;
  protected readonly reasonShort = reasonShort;
  protected readonly status = status;

  protected readonly row = computed(() => this.rows().find(r => r.id === this.picked()) ?? null);

  // ---------------------------------------------------------- the top strip

  protected readonly averages = computed(() => {
    const list = this.rows();
    if (!list.length) return { level: 0, age: 0, value: 0 };
    const avg = (f: (r: SquadRow) => number) => Math.round((list.reduce((n, r) => n + f(r), 0) / list.length) * 10) / 10;
    return { level: avg(r => r.level), age: avg(r => r.age), value: list.reduce((n, r) => n + r.value, 0) };
  });

  /** The three little charts: how the squad is spread by age, by level and by minutes. */
  protected readonly minis = computed(() => {
    const list = this.rows();
    const band = (name: string, of: (r: SquadRow) => boolean, colour: string) =>
      ({ key: name, value: list.filter(of).length, colour });
    const ages = [
      band('U21', r => r.age <= 21, '#3DD9C1'), band('22-25', r => r.age > 21 && r.age <= 25, '#5AA9FF'),
      band('26-29', r => r.age > 25 && r.age <= 29, '#F5B83D'), band('30+', r => r.age > 29, '#FF8C97'),
    ];
    const levels = [
      band('< 60', r => r.level < 60, '#FF8C97'), band('60s', r => r.level >= 60 && r.level < 70, '#FFA27A'),
      band('70s', r => r.level >= 70 && r.level < 80, '#F5B83D'), band('80+', r => r.level >= 80, '#3DD9C1'),
    ];
    const minutes = [...list].sort((a, b) => b.minutes - a.minutes).slice(0, 6)
      .map(r => ({ key: this.shortName(r.name).split(' ').pop() ?? '', value: Math.round(r.minutes / 90), colour: '#8B7CFF' }));
    const scale = (bars: { key: string; value: number; colour: string }[]) => {
      const top = Math.max(1, ...bars.map(b => b.value));
      return bars.map(b => ({ ...b, height: Math.max(4, Math.round((b.value / top) * 100)) }));
    };
    return [
      { title: 'By age', note: `${list.filter(r => r.age <= 23).length} under 24`, aria: 'The squad by age', bars: scale(ages) },
      { title: 'By level', note: `best ${Math.max(0, ...list.map(r => r.level))}`, aria: 'The squad by level', bars: scale(levels) },
      { title: 'Most played', note: 'matches', aria: 'Who has played most', bars: scale(minutes) },
    ];
  });

  protected readonly warnings = computed(() => {
    const list = this.rows();
    const out: { text: string; sub: string; colour: string; halo: string }[] = [];
    const hurt = list.filter(r => r.unavailable);
    if (hurt.length) out.push({ text: `${hurt.length} unavailable`, sub: hurt.map(p => this.shortName(p.name)).slice(0, 3).join(', '), colour: '#FF5C6C', halo: 'rgba(255,92,108,.18)' });
    const ending = list.filter(r => this.endingSoon(r));
    if (ending.length) out.push({ text: `${ending.length} contract${ending.length === 1 ? '' : 's'} ending`, sub: 'they leave on a free unless they sign', colour: '#F5B83D', halo: 'rgba(245,184,61,.18)' });
    const tired = list.filter(r => r.fitness < 70);
    if (tired.length) out.push({ text: `${tired.length} under 70% fit`, sub: 'rest them or risk a knock', colour: '#FFA27A', halo: 'rgba(255,162,122,.18)' });
    const unhappy = (this.room()?.players ?? []).filter(p => p.unhappy || p.asked);
    if (unhappy.length) out.push({ text: `${unhappy.length} unhappy`, sub: unhappy.map(p => this.shortName(p.name)).slice(0, 3).join(', '), colour: '#8B7CFF', halo: 'rgba(139,124,255,.18)' });
    for (const l of LINES) {
      const n = this.rows().filter(r => l.of.includes(r.position)).length;
      if (n < (l.key === 'GK' ? 2 : 4)) out.push({ text: `Thin at ${l.name.toLowerCase()}`, sub: `only ${n} in the squad`, colour: '#5AA9FF', halo: 'rgba(90,169,255,.18)' });
    }
    return out.slice(0, 5);
  });

  // -------------------------------------------------------- the depth chart

  protected readonly columns = computed(() =>
    LINES.map(l => {
      const players = this.rows().filter(r => l.of.includes(r.position));
      const avg = players.length ? Math.round(players.reduce((n, r) => n + r.level, 0) / players.length) : 0;
      return {
        key: l.key, name: l.name, colour: l.colour, count: players.length, avg,
        groups: l.roles
          .map(([role, of]) => ({ role, players: players.filter(p => of.includes(p.position)).sort((a, b) => b.level - a.level) }))
          .filter(g => g.players.length > 0),
      };
    }));

  protected lineColour(position: string): string {
    return LINES.find(l => l.of.includes(position))?.colour ?? '#8A94A8';
  }

  protected glow(p: PlayerCard): string {
    return this.lineColour(p.position) + '33';
  }

  protected tier(level: number): string {
    return level >= 85 ? 't90' : level >= 75 ? 't80' : level >= 65 ? 't70' : level >= 55 ? 't60' : 't50';
  }

  protected barColour(value: number): string {
    return value >= 80 ? '#3DD9C1' : value >= 65 ? '#F5B83D' : value >= 50 ? '#FFA27A' : '#FF8C97';
  }

  protected fitColour(value: number): string {
    return value >= 85 ? '#3DD9C1' : value >= 70 ? '#F5B83D' : '#FF8C97';
  }

  protected endingSoon(r: SquadRow): boolean {
    const season = this.state.info()?.season ?? '';
    const by = Number(season.slice(0, 4)) + 1;
    return !!r.contractEnds && Number(r.contractEnds.slice(-4)) <= by;
  }

  // ------------------------------------------------------- the chosen player

  /** The three rings behind the radar, drawn once. */
  protected readonly radarGrid = computed(() =>
    [0.33, 0.55, 0.78, 1].map(scale => this.polygon(RADAR.map(() => scale * 100))));

  protected radar(p: PlayerCard): string {
    const by = new Map(p.abilities.map(a => [a.label, a.value]));
    return this.polygon(RADAR.map(([, keys]) => {
      const vals = keys.map(k => by.get(k) ?? 0).filter(v => v > 0);
      return vals.length ? vals.reduce((a, b) => a + b, 0) / vals.length : 0;
    }));
  }

  /** Six points around a circle of 200, at the share of 100 each value is. */
  private polygon(values: number[]): string {
    return values.map((v, i) => {
      const angle = (Math.PI * 2 * i) / values.length - Math.PI / 2;
      const r = (Math.max(0, Math.min(100, v)) / 100) * 86;
      return `${(100 + Math.cos(angle) * r).toFixed(1)},${(100 + Math.sin(angle) * r).toFixed(1)}`;
    }).join(' ');
  }

  protected topAbilities(p: PlayerCard) {
    return [...p.abilities].sort((a, b) => b.value - a.value).slice(0, 6);
  }

  protected stats(p: PlayerCard) {
    const r = this.row();
    return [
      { key: 'Apps', value: r?.apps ?? 0 },
      { key: 'Goals', value: p.goals },
      { key: 'Assists', value: p.assists },
      { key: 'Rating', value: r?.rating?.toFixed(2) ?? '—' },
    ];
  }

  protected readonly mood = computed(() =>
    this.room()?.players.find(p => p.id === this.picked())?.mood ?? 'settled');

  protected moodColour(): string {
    const m = this.mood();
    return m === 'furious' || m === 'unhappy' ? '#FF8C97' : m === 'restless' ? '#F5B83D' : '#6FE6D3';
  }

  protected contractRun(starts: string, ends: string): number {
    const a = Date.parse(starts + 'T12:00:00'), b = Date.parse(ends + 'T12:00:00');
    return b > a ? 100 : 0;
  }

  protected contractNow(starts: string, ends: string): number {
    const a = Date.parse(starts + 'T12:00:00'), b = Date.parse(ends + 'T12:00:00');
    const now = Date.parse((this.state.info()?.date ?? starts) + 'T12:00:00');
    return b > a ? Math.max(0, Math.min(100, ((now - a) / (b - a)) * 100)) : 0;
  }

  // ------------------------------------------------------------------ doing

  protected async pick(id: number) {
    this.picked.set(id);
    await this.notify.guard(async () => this.card.set(await this.api.player(id)));
  }

  protected async talk(kind: TalkKind) {
    const p = this.card();
    if (!p) return;
    const ref = openCareerDialog<NegotiationDialog, TalkData, boolean>(
      this.dialog, NegotiationDialog, { kind, card: p, yourClub: this.state.info()?.club ?? null });
    if (await firstValue(ref.afterClosed())) await this.reload();
  }

  protected async release() {
    const p = this.card();
    if (!p) return;
    const yes = await confirm(this.dialog, {
      title: `Release ${p.name}?`,
      text: `He leaves the club today and becomes a free agent. His wages of ${money(p.wage)} a week come off the bill, `
        + 'and you get no fee for him.',
      confirm: 'Release him', cancel: 'Keep him', danger: true,
    });
    if (!yes) return;
    await this.notify.guard(async () => {
      await this.api.release(p.id);
      this.notify.info(`${p.name} has left the club`);
      await this.reload();
    });
  }

  private async reload() {
    await this.load();
    await this.state.refresh();
  }

  protected async load() {
    const [rows, room] = await Promise.all([this.api.squad(), this.api.dressingRoom().catch(() => null)]);
    this.rows.set(rows);
    this.room.set(room);
    const keep = rows.find(r => r.id === this.picked()) ?? rows.find(r => r.slot) ?? rows[0];
    if (keep) await this.pick(keep.id);
  }

  // ------------------------------------------------------------------ names

  protected initials(name: string): string {
    const parts = name.split(' ').filter(Boolean);
    return ((parts[0]?.[0] ?? '') + (parts[parts.length - 1]?.[0] ?? '')).toUpperCase();
  }

  protected shortName(name: string): string {
    const parts = name.split(' ').filter(Boolean);
    return parts.length > 1 ? `${parts[0][0]}. ${parts.slice(1).join(' ')}` : name;
  }

  protected firstName(name: string): string {
    const parts = name.split(' ').filter(Boolean);
    return parts.length > 1 ? parts.slice(0, -1).join(' ') : '';
  }

  protected lastName(name: string): string {
    const parts = name.split(' ').filter(Boolean);
    return parts[parts.length - 1] ?? name;
  }
}
