import { describe, expect, it } from 'vitest';
import { uuid7 } from './uuid7';

describe('uuid7', () => {
  it('has version 7, the RFC variant and the timestamp first', () => {
    const at = Date.UTC(2026, 11, 7, 6, 0, 0, 123);
    const id = uuid7(at);
    expect(id).toMatch(/^[0-9a-f]{8}-[0-9a-f]{4}-7[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/);
    expect(parseInt(id.replace(/-/g, '').slice(0, 12), 16)).toBe(at);
  });

  it('sorts by time and is unique', () => {
    const start = Date.now();
    const ids = Array.from({ length: 500 }, (_, i) => uuid7(start + i));
    expect([...ids].sort()).toEqual(ids);
    expect(new Set(Array.from({ length: 10000 }, () => uuid7())).size).toBe(10000);
  });
});
