import { useCallback, useRef } from 'react';

/**
 * Runs a submit at most once at a time. React disables a button only after it re-renders,
 * which is too late for a fast double click; this check is synchronous.
 * Usage: guard((done) => mutation.mutate(vars, { onSettled: done }))
 */
export function useSingleFlight() {
  const busy = useRef(false);
  return useCallback((run: (done: () => void) => void) => {
    if (busy.current) return;
    busy.current = true;
    run(() => {
      busy.current = false;
    });
  }, []);
}
