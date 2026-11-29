import { Directive, inject, input } from '@angular/core';
import { Router } from '@angular/router';

/**
 * A club's name or crest that opens the club's own page (/team): its squad, its matches, where it
 * stands. Put on anything that names a club — a table row's club, a fixture's side, a transfer's
 * buyer — so any club met anywhere in the world is one click from its squad.
 *
 *   <span [flTeam]="row.clubId">{{ row.club }}</span>
 *
 * It stops the click there, so a row that opens something else when clicked still does so
 * everywhere but on the name.
 */
@Directive({
  selector: '[flTeam]',
  host: {
    '[class.team-link]': '!!flTeam()',
    '[attr.role]': 'flTeam() ? "link" : null',
    '[attr.tabindex]': 'flTeam() ? 0 : null',
    '[attr.title]': 'flTeam() ? "Open the club" : null',
    '(click)': 'open($event)',
    '(keydown.enter)': 'open($event)',
  },
})
export class TeamLink {
  private readonly router = inject(Router);
  readonly flTeam = input<number | null | undefined>(null);

  protected open(e: Event) {
    const id = this.flTeam();
    if (!id || id <= 0) return;
    e.stopPropagation();
    e.preventDefault();
    void this.router.navigate(['/team'], { queryParams: { id } });
  }
}
