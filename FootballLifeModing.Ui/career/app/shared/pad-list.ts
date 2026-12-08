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
