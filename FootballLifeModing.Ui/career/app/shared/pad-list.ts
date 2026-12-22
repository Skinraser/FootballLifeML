/**
 * The one list a pad screen moves through: its rows carry data-pad-row and sit inside a
 * data-pad-list. ▲ ▼ go to the row before or after, and stop at the ends rather than letting the
 * pad's spatial movement wander off into a panel that is only there to be read.
 */
export function listKey(e: KeyboardEvent, onMove?: (row: HTMLElement) => void): boolean {
  if (e.key !== 'ArrowDown' && e.key !== 'ArrowUp') return false;
  const here = e.currentTarget as HTMLElement;
  const list = here.closest('[data-pad-list]');
  if (!list) return false;
  const rows = Array.from(list.querySelectorAll<HTMLElement>('[data-pad-row]'));
  const i = rows.indexOf(here);
  const next = rows[Math.max(0, Math.min(rows.length - 1, i + (e.key === 'ArrowDown' ? 1 : -1)))];
  e.preventDefault();
  if (next && next !== here) {
    next.focus();
    next.scrollIntoView({ block: 'nearest' });
    onMove?.(next);
  }
  return true;
}

/** ▲ ▼ in a popup with a column of steppers: to the one before or after, stopping at the ends. */
export function stepperColumn(e: KeyboardEvent) {
  if ((e.key !== 'ArrowUp' && e.key !== 'ArrowDown') || e.defaultPrevented) return;
  const all = Array.from((e.currentTarget as HTMLElement).querySelectorAll<HTMLElement>('.stepper'));
  const at = all.indexOf(document.activeElement as HTMLElement);
  if (at < 0 || all.length < 2) return;
  e.preventDefault();
  const next = all[Math.max(0, Math.min(all.length - 1, at + (e.key === 'ArrowDown' ? 1 : -1)))];
  next.focus();
  next.scrollIntoView({ block: 'nearest' });
}

/**
 * Puts the focus on the first element the selectors find, as soon as it is drawn: at once when it
 * is there already, else on the next frames, for a screen still waiting on its data. Given several
 * selectors, the first that finds anything wins (a list is a preference, not document order).
 * Leaves the focus alone when something on the screen already has it, unless told to take it.
 */
export function padFocus(selector: string | string[], opts: { take?: boolean; root?: ParentNode } = {}) {
  let tries = 0;
  const wanted = Array.isArray(selector) ? selector : [selector];
  const go = () => {
    const root = opts.root ?? document;
    const el = wanted.map(s => root.querySelector<HTMLElement>(s)).find(x => !!x) ?? null;
    if (el) {
      const active = document.activeElement;
      const free = !active || active === document.body || !!opts.take;
      if (free) {
        el.focus();
        el.scrollIntoView({ block: 'nearest' });
      }
      return;
    }
    if (++tries < 40) requestAnimationFrame(go);
  };
  go();
}

/**
 * LT / RT on a screen that is read top to bottom (Board, Finances, Manager, Trophies): the
 * previous or next of its sections, scrolled to the top, with the focus moved onto its first
 * control when it has one, so the D-pad carries on from there.
 */
export function sectionStep(selector: string, step: number): boolean {
  // in the order they are seen, top to bottom, one a row: panels side by side are one stop
  const all: HTMLElement[] = [];
  for (const e of Array.from(document.querySelectorAll<HTMLElement>(selector))
    .filter(x => x.getClientRects().length > 0)
    .sort((x, y) => x.getBoundingClientRect().top - y.getBoundingClientRect().top)) {
    const last = all[all.length - 1];
    if (!last || Math.abs(e.getBoundingClientRect().top - last.getBoundingClientRect().top) > 8) all.push(e);
  }
  if (all.length < 2) return false;
  let box: HTMLElement | null = all[0].parentElement;
  while (box && !(box.scrollHeight > box.clientHeight + 4 && /auto|scroll/.test(getComputedStyle(box).overflowY))) box = box.parentElement;
  const top = box ? box.getBoundingClientRect().top : 0;
  let at = 0;
  all.forEach((e, i) => { if (e.getBoundingClientRect().top - top <= 24) at = i; });
  const atEnd = !!box && box.scrollTop + box.clientHeight >= box.scrollHeight - 4;
  // at the bottom the last sections never reach the top: going back starts from the last one shown
  if (atEnd && step < 0) at = all.findIndex(e => e.getBoundingClientRect().top - top > 24) === -1 ? all.length - 1 : all.findIndex(e => e.getBoundingClientRect().top - top > 24);
  const next = all[Math.max(0, Math.min(all.length - 1, at + step))];
  next.scrollIntoView({ block: 'start', behavior: 'smooth' });
  const first = next.querySelector<HTMLElement>('[data-pad-row], button:not([tabindex="-1"]), [tabindex="0"]');
  first?.focus({ preventScroll: true });
  return true;
}
