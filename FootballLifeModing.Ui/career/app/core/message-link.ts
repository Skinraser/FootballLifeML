import { Router } from '@angular/router';
import { Message } from './models';

/**
 * Where a message points, if anywhere: the bid to answer, the player it is about, the club
 * waiting on you, the match. The inbox and the warning that stops the calendar both follow a
 * message the same way, so the rule lives here rather than in either of them.
 */
export function followMessage(router: Router, m: Message): void {
  if (m.kind === 'offer') void router.navigate(['/transfers'], { queryParams: { tab: 'offers', player: m.linkId } });
  // a man asking to leave, or unhappy, is answered in the dressing room, not on the transfer screen
  else if (m.kind === 'dressing-room' && m.linkKind === 'player' && m.linkId)
    void router.navigate(['/dressing-room'], { queryParams: { player: m.linkId } });
  else if (m.linkKind === 'player' && m.linkId) void router.navigate(['/transfers'], { queryParams: { player: m.linkId } });
  else if (m.linkKind === 'job') void router.navigateByUrl('/jobs');
  // a sponsor's proposal, review or clause is answered and read on the club's Finances screen
  else if (m.kind === 'sponsor') void router.navigateByUrl('/club/finances');
  else if (m.kind === 'match') void router.navigateByUrl('/fixtures');
}

/** What the button that follows it should say, or null when it points nowhere. */
export function followLabel(m: Message): string | null {
  if (m.kind === 'offer') return 'Answer the bid';
  if (m.linkKind === 'job') return 'Answer them';
  if (m.kind === 'sponsor') return 'Club finances';
  if (m.kind === 'dressing-room' && m.linkKind === 'player') return 'Dressing room';
  if (m.linkKind === 'player') return 'View player';
  return m.linkKind ? 'Open' : null;
}
