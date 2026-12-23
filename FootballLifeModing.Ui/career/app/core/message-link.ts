import { Router } from '@angular/router';
import { Message } from './models';

/**
 * Where a message points, if anywhere: the bid to answer, the player it is about, the club
 * waiting on you, the match. The inbox and the warning that stops the calendar both follow a
 * message the same way, so the rule lives here rather than in either of them.
 */
export function followMessage(router: Router, m: Message): void {
  const to = whereTo(m);
  if (to) void router.navigate([to.path], { queryParams: to.query });
}

/** What the button that follows it should say, or null when it points nowhere. */
export function followLabel(m: Message): string | null {
  return whereTo(m)?.label ?? null;
}

/** The screen a message belongs to: the one its subject is answered or read on. */
function whereTo(m: Message): { label: string; path: string; query?: Record<string, unknown> } | null {
  const d = m.data;
  if (m.linkKind === 'friendlies') return { label: 'Choose friendlies', path: '/fixtures', query: { friendlies: 1 } };
  if (m.linkKind === 'fixtures') return { label: 'Fixtures', path: '/fixtures' };
  if (d?.card === 'manager') return { label: 'His profile', path: '/world/manager', query: { id: d.managerId } };
  if (m.kind === 'offer') return { label: 'Answer the bid', path: '/transfers', query: { tab: 'offers', player: m.linkId } };
  // a man asking to leave, or unhappy, is answered in the dressing room, not on the transfer screen
  if (m.kind === 'dressing-room') return { label: 'Dressing room', path: '/dressing-room', query: m.linkId ? { player: m.linkId } : undefined };
  // an offer or a no is answered or read under Talks; the rest of the market's news on the Jobs home
  if (d?.card === 'job' && (d.stage === 'approach' || d.stage === 'offered' || d.stage === 'refused')) return { label: 'Talks', path: '/jobs/talking' };
  // your contract is read and answered on Jobs → Your career (docs/manager-contracts.md)
  if (d?.card === 'job' && (d.stage === 'expired' || d.stage.startsWith('contract-'))) return { label: 'Your contract', path: '/jobs/career' };
  if (m.linkKind === 'job' || d?.card === 'job') return { label: 'Jobs', path: '/jobs' };
  if (d?.card === 'match' && d.fixtureId) return { label: 'Match report', path: '/match/report', query: { fixture: d.fixtureId } };
  if (d?.card === 'history' && d.fixtureId) return { label: 'Match report', path: '/match/report', query: { fixture: d.fixtureId } };
  // the season's end opens its review, over the trophy cabinet (docs/history.md)
  if (d?.card === 'season' && d.season && d.clubId) return { label: 'Season review', path: '/manager/trophies', query: { review: d.season, club: d.clubId } };
  // a sponsor's proposal, review or clause is answered and read on the club's Finances screen
  if (m.kind === 'sponsor' || m.kind === 'finance') return { label: 'Club finances', path: '/club/finances' };
  if (d?.card === 'intake' || (d?.card === 'move' && (d.stage === 'promoted' || d.stage === 'youthReleased'))) return { label: 'Academy', path: '/academy' };
  // one of yours: his page is on the squad, not the market
  if ((d?.card === 'clause' || d?.card === 'circling' || d?.card === 'leaving' || d?.card === 'bids') && m.linkId) return { label: 'His page', path: '/squad', query: { player: m.linkId } };
  if (m.linkKind === 'player' && m.linkId) return { label: 'View player', path: '/transfers', query: { player: m.linkId } };
  switch (d?.card) {
    case 'draw': return { label: 'Fixtures', path: '/fixtures' };
    case 'deals': case 'refusals': return { label: 'Transfer Centre', path: '/transfer-centre' };
    case 'results': case 'movement': return { label: 'Leagues', path: '/world/leagues' };
    case 'award': case 'awards': case 'prize': return { label: 'Competition', path: '/competition' };
    case 'season': case 'objectives': case 'confidence': return { label: 'Board', path: '/club' };
    case 'staff': return { label: 'Staff', path: '/staff' };
    case 'scout': return { label: 'Scouting', path: '/scouting' };
    case 'reputation': return { label: 'Manager', path: '/manager' };
    case 'medical': case 'suitor': case 'circling': case 'leaving': return { label: 'Squad', path: '/squad' };
    case 'people': return d.tone === 'dev' ? { label: 'Development', path: '/development' } : { label: 'Squad', path: '/squad' };
  }
  if (m.kind === 'match') return { label: 'Fixtures', path: '/fixtures' };
  if (m.kind === 'board') return { label: 'Board', path: '/club' };
  return null;
}
