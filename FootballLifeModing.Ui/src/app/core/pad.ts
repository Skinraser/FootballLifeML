import { HttpClient } from '@angular/common/http';
import { Injectable, InjectionToken, inject, signal } from '@angular/core';
import { Location } from '@angular/common';
import { NavigationEnd, Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { Page } from './page';

export interface Section {
  path: string;
  title: string;
}

/** The database's sections. */
export const SECTIONS: Section[] = [
  { path: '/', title: 'Database' },
  { path: '/nations', title: 'Nations' },
  { path: '/leagues', title: 'Leagues' },
  { path: '/clubs', title: 'Clubs' },
  { path: '/players', title: 'Players' },
  { path: '/structures', title: 'Structures' },
  { path: '/additions', title: 'Additions' },
  { path: '/changes', title: 'Changes' },
];

/** The sections LB / RB step through; an app provides its own (the career has its own set). */
export const PAD_SECTIONS = new InjectionToken<() => Section[]>('pad sections', { factory: () => () => SECTIONS });

const FOCUSABLE = 'button:not([disabled]), a[href], input:not([disabled]), textarea:not([disabled]), select:not([disabled]), [tabindex]:not([tabindex="-1"])';

/**
 * The gamepad. The desktop shell reads the pad (SDL) and streams presses here; they are turned
 * into what the keyboard already does, so every control behaves the same under both:
 * directions are arrow keys for the focused control (a list, an open drop-down), A is Enter,
 * B is Escape. When the focused control doesn't use an arrow, focus moves to the nearest
 * control in that direction. Presses are ignored while the window isn't the active one, so
 * FL26 can have the pad.
 */
@Injectable({ providedIn: 'root' })
export class Pad {
  private readonly router = inject(Router);
  private readonly page = inject(Page);
  private readonly http = inject(HttpClient);
  private readonly sections = inject(PAD_SECTIONS);

  private readonly location = inject(Location);

  readonly status = signal('No gamepad');

  /** Whether there is a screen of this app to go back to (LS, Alt+←): not before the first move. */
  readonly canGoBack = signal(false);

  /** What Start does when the app gives it a global meaning (the career: continue); otherwise it saves, like X. */
  onStart?: () => void;

  start() {
    const events = new EventSource('/api/pad/events');
    events.onmessage = e => this.press(e.data);
    events.onopen = () => this.refreshStatus();
    setInterval(() => this.refreshStatus(), 3000);
    window.addEventListener('keydown', e => this.keyboard(e), { capture: true });
    // Angular numbers each navigation in the history entry it writes: past the first, there is
    // a screen of ours behind this one
    this.router.events.subscribe(e => {
      if (e instanceof NavigationEnd) this.canGoBack.set((history.state?.navigationId ?? 1) > 1);
    });
    // the focus ring only for pad and keyboard use, not for the mouse
    window.addEventListener('mousedown', () => document.body.classList.remove('pad-mode'), { capture: true });
  }

  private async refreshStatus() {
    try {
      this.status.set((await firstValueFrom(this.http.get<{ status: string }>('/api/pad'))).status);
    } catch {
      this.status.set('No gamepad');
    }
  }

  /** The keyboard twins of the pad's global buttons. */
  private keyboard(e: KeyboardEvent) {
    if (!e.isTrusted) return;
    document.body.classList.add('pad-mode');
    const mod = e.ctrlKey || e.metaKey;
    if (mod && e.key === 'Tab') this.section(e.shiftKey ? -1 : 1);
    else if (mod && e.key.toLowerCase() === 's') this.page.actions().save?.();
    else if (mod && e.key.toLowerCase() === 'f') this.focus('[data-search]');
    else if (e.altKey && e.key === 'ArrowLeft') this.goBack();
    else return;
    e.preventDefault();
    e.stopPropagation();
  }

  press(button: string) {
    if (!document.hasFocus()) return;
    document.body.classList.add('pad-mode');
    switch (button) {
      case 'Up': this.direction('ArrowUp'); break;
      case 'Down': this.direction('ArrowDown'); break;
      case 'Left': this.direction('ArrowLeft'); break;
      case 'Right': this.direction('ArrowRight'); break;
      case 'A': this.confirm(); break;
      case 'B': this.back(); break;
      case 'X': this.page.actions().save?.(); break;
      case 'Start': if (this.onStart) this.onStart(); else this.page.actions().save?.(); break;
      case 'Y': if (this.page.actions().secondary) this.page.actions().secondary!(); else this.focus('[data-search]'); break;
      case 'LB': this.section(-1); break;
      case 'RB': this.section(1); break;
      case 'LT': if (!this.page.actions().tab?.(-1)) this.key('PageUp'); break;
      case 'RT': if (!this.page.actions().tab?.(1)) this.key('PageDown'); break;
      case 'PageUp': this.key('PageUp'); break;
      case 'PageDown': this.key('PageDown'); break;
      case 'LS': this.goBack(); break;
      case 'View': if (this.page.actions().view) this.page.actions().view!(); else this.focus('.sections a.active') || this.focus('.sections a'); break;
    }
  }

  section(step: number) {
    const sections = this.sections();
    if (sections.length === 0) return;
    const path = '/' + (this.router.url.split(/[/?#]/)[1] ?? '');
    const i = Math.max(0, sections.findIndex(s => s.path === path));
    const next = sections[(i + step + sections.length) % sections.length];
    this.router.navigateByUrl(next.path);
  }

  /** Sends a key to the focused element; true if something used it. */
  key(key: string): boolean {
    const target = (document.activeElement as HTMLElement | null) ?? document.body;
    const e = new KeyboardEvent('keydown', { key, code: key, bubbles: true, cancelable: true });
    target.dispatchEvent(e);
    return e.defaultPrevented;
  }

  private direction(key: string) {
    const el = document.activeElement as HTMLElement | null;
    // left / right change a number in place
    if (el instanceof HTMLInputElement && el.type === 'number' && (key === 'ArrowLeft' || key === 'ArrowRight')) {
      if (key === 'ArrowLeft') el.stepDown(); else el.stepUp();
      el.dispatchEvent(new Event('input', { bubbles: true }));
      el.dispatchEvent(new Event('change', { bubbles: true }));
      return;
    }
    if (this.key(key)) return;
    this.move(key);
  }

  private confirm() {
    if (this.key('Enter')) return;
    const el = document.activeElement as HTMLElement | null;
    if (!el || el === document.body) return;
    if (el instanceof HTMLInputElement && el.type !== 'checkbox' && el.type !== 'radio') return;   // typing stays in the field
    el.click();
  }

  /**
   * LS, the left stick pressed in: the screen you came from. A popup open over the screen is closed first, as B closes it,
   * since going back underneath it would leave it standing over a screen it no longer belongs to.
   */
  goBack() {
    if (document.querySelector('.cdk-overlay-pane, dialog[open]')) { this.back(); return; }
    if (this.canGoBack()) this.location.back();
  }

  private back() {
    const overlayOpen = !!document.querySelector('.cdk-overlay-pane');
    if (this.key('Escape') || overlayOpen) return;
    const active = document.activeElement;
    const list = document.querySelector<HTMLElement>('[data-list] [tabindex="0"], [data-list]');
    if (list && !list.contains(active)) this.focusElement(list);
  }

  focus(selector: string): boolean {
    const el = document.querySelector<HTMLElement>(selector);
    if (!el) return false;
    this.focusElement(el.matches(FOCUSABLE) ? el : el.querySelector<HTMLElement>(FOCUSABLE) ?? el);
    return true;
  }

  private focusElement(el: HTMLElement) {
    el.focus();
    el.scrollIntoView({ block: 'nearest', inline: 'nearest' });
  }

  /** Focuses the nearest control in a direction, by where the controls are on screen. */
  private move(key: string) {
    // inside an open drop-down or dialog, only its own controls count
    const panes = document.querySelectorAll<HTMLElement>('.cdk-overlay-pane');
    const scope: ParentNode = panes.length ? panes[panes.length - 1] : document;
    const current = document.activeElement as HTMLElement | null;
    const from = current && current !== document.body ? current.getBoundingClientRect() : new DOMRect(0, 0, 0, 0);
    let best: HTMLElement | null = null;
    let bestScore = Infinity;
    for (const el of Array.from(scope.querySelectorAll<HTMLElement>(FOCUSABLE))) {
      if (el === current || el.closest('[inert], [aria-hidden="true"]')) continue;
      const r = el.getBoundingClientRect();
      if (r.width === 0 || r.height === 0) continue;
      const score = Pad.score(from, r, key);
      if (score < bestScore) {
        best = el;
        bestScore = score;
      }
    }
    if (best) this.focusElement(best);
  }

  /** Distance along the direction, with sideways offset weighed heavier; Infinity if it isn't that way. */
  private static score(from: DOMRect, to: DOMRect, key: string): number {
    const fc = { x: from.left + from.width / 2, y: from.top + from.height / 2 };
    const tc = { x: to.left + to.width / 2, y: to.top + to.height / 2 };
    let along: number;
    let side: number;
    switch (key) {
      case 'ArrowDown': if (to.top < from.bottom - 2) return Infinity; along = to.top - from.bottom; side = Math.abs(tc.x - fc.x); break;
      case 'ArrowUp': if (to.bottom > from.top + 2) return Infinity; along = from.top - to.bottom; side = Math.abs(tc.x - fc.x); break;
      case 'ArrowRight': if (to.left < from.right - 2) return Infinity; along = to.left - from.right; side = Math.abs(tc.y - fc.y); break;
      default: if (to.right > from.left + 2) return Infinity; along = from.left - to.right; side = Math.abs(tc.y - fc.y); break;
    }
    return Math.max(0, along) + side * 2;
  }
}
