import { describe, expect, it } from 'vitest';
import { dhakaInputToIso, formatDate, formatDateTime, nowForDateTimeInput, todayInDhaka } from './time';

describe('Dhaka time helpers', () => {
  it('uses the Dhaka date, not the computer date', () => {
    // 19:30 UTC on 7 Dec is 01:30 on 8 Dec in Dhaka.
    expect(todayInDhaka(new Date('2026-12-07T19:30:00Z'))).toBe('2026-12-08');
    expect(todayInDhaka(new Date('2026-12-07T17:59:00Z'))).toBe('2026-12-07');
  });

  it('formats instants in Dhaka time', () => {
    expect(formatDateTime('2026-12-07T04:42:00Z')).toMatch(/07 Dec 2026.*10:42/);
  });

  it('formats calendar dates without shifting the day', () => {
    expect(formatDate('2026-12-07')).toBe('07 Dec 2026');
  });

  it('reads datetime-local values as Dhaka wall-clock time', () => {
    expect(dhakaInputToIso('2026-12-07T10:30')).toBe('2026-12-07T10:30:00+06:00');
    expect(new Date(dhakaInputToIso('2026-12-07T10:30')).toISOString()).toBe('2026-12-07T04:30:00.000Z');
  });

  it('prefills the input with the current Dhaka time', () => {
    expect(nowForDateTimeInput(new Date('2026-12-07T18:05:00Z'))).toBe('2026-12-08T00:05');
  });
});
