/** Runs `work` once typing (or any burst of calls) pauses for `ms`. */
export function debounce(work: () => void, ms = 300): () => void {
  let timer: ReturnType<typeof setTimeout> | undefined;
  return () => {
    clearTimeout(timer);
    timer = setTimeout(work, ms);
  };
}
