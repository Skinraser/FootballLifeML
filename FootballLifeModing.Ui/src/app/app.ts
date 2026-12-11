import { Component, computed, inject } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { Pad, SECTIONS } from './core/pad';
import { Page } from './core/page';
import { Updates } from './core/updates';

/** "A Edit · LT / RT Tabs" → [{ button: 'A', cls: 'a', text: 'Edit' }, { button: 'LT / RT', cls: 'wide', text: 'Tabs' }] */
function parseHints(hints: string) {
  return hints.split('·').map(h => h.trim()).filter(h => h).map(h => {
    const m = /^((?:[A-Z]{1,5})(?: \/ [A-Z]{1,5})?) (.*)$/.exec(h);
    const button = m ? m[1] : h;
    const cls = { A: 'a', B: 'b', X: 'x', Y: 'y' }[button] ?? 'wide';
    return { button, cls, text: m ? m[2] : '' };
  });
}

/** The database's shell: the sections (LB / RB), the page, and the hint bar. */
@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  template: `
    <header class="top">
      <div class="brand">
        <span class="mark">FL<b>26</b></span>
        <span class="name">Database<small>The world</small></span>
      </div>
      <nav class="sections">
        <span class="pad-btn wide">LB</span>
        @for (s of sections; track s.path) {
          <a [routerLink]="s.path" routerLinkActive="active" [routerLinkActiveOptions]="{ exact: s.path === '/' }">{{ s.title }}</a>
        }
        <span class="pad-btn wide">RB</span>
      </nav>
      <span class="pad" [class.connected]="pad.status() !== 'No gamepad'">
        <i></i>{{ pad.status() }}
      </span>
    </header>
    <main class="content"><router-outlet /></main>
    <footer class="hints">
      @for (h of hints(); track $index) {
        <span class="hint"><span class="pad-btn" [class]="h.cls">{{ h.button }}</span>{{ h.text }}</span>
      }
      <span class="spacer"></span>
      <span class="hint muted">Keyboard: arrows, Enter, Esc, Ctrl+S, Ctrl+F, Ctrl+Tab</span>
    </footer>
  `,
  styleUrl: './app.scss',
})
export class App {
  protected readonly pad = inject(Pad);
  private readonly page = inject(Page);
  protected readonly sections = SECTIONS;
  protected readonly hints = computed(() => parseHints(this.page.actions().hints ?? ''));

  constructor() {
    this.pad.start();
    inject(Updates).watch();
  }
}
