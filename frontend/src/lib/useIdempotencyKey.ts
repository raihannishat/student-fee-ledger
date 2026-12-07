import { useCallback, useState } from 'react';
import { uuid7 } from './uuid7';

/**
 * One key per intended operation. A retry of the same operation (double click, network error)
 * reuses the key, so the server performs it at most once. Call renew() once it has succeeded,
 * or when the user changes what they are submitting.
 */
export function useIdempotencyKey() {
  const [key, setKey] = useState(() => uuid7());
  const renew = useCallback(() => setKey(uuid7()), []);
  return [key, renew] as const;
}
