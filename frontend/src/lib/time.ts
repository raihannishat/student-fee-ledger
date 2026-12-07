/**
 * All dates and times are shown in Bangladesh time, whatever time zone the cashier's computer uses.
 * Bangladesh has no daylight saving time, so the offset is always +06:00.
 */
export const DHAKA_TZ = 'Asia/Dhaka';
const DHAKA_OFFSET = '+06:00';

const dateTimeFormat = new Intl.DateTimeFormat('en-GB', {
  timeZone: DHAKA_TZ,
  day: '2-digit',
  month: 'short',
  year: 'numeric',
  hour: '2-digit',
  minute: '2-digit',
  hour12: true,
});

const dateFormat = new Intl.DateTimeFormat('en-GB', {
  timeZone: DHAKA_TZ,
  day: '2-digit',
  month: 'short',
  year: 'numeric',
});

// en-CA gives YYYY-MM-DD and 24h parts that are easy to reassemble.
const partsFormat = new Intl.DateTimeFormat('en-CA', {
  timeZone: DHAKA_TZ,
  year: 'numeric',
  month: '2-digit',
  day: '2-digit',
  hour: '2-digit',
  minute: '2-digit',
  hourCycle: 'h23',
});

function dhakaParts(instant: Date) {
  const parts = Object.fromEntries(partsFormat.formatToParts(instant).map((p) => [p.type, p.value]));
  return parts as Record<'year' | 'month' | 'day' | 'hour' | 'minute', string>;
}

/** "07 Dec 2026, 10:42 am" in Dhaka time. */
export function formatDateTime(iso: string | Date): string {
  return dateTimeFormat.format(typeof iso === 'string' ? new Date(iso) : iso);
}

/** Formats a calendar date ("2026-12-07") without shifting it through any time zone. */
export function formatDate(isoDate: string): string {
  const [y, m, d] = isoDate.split('-').map(Number);
  return dateFormat.format(new Date(Date.UTC(y, m - 1, d, 6)));
}

/** Today's date in Dhaka as YYYY-MM-DD. */
export function todayInDhaka(now: Date = new Date()): string {
  const p = dhakaParts(now);
  return `${p.year}-${p.month}-${p.day}`;
}

/** Current Dhaka wall-clock time in the format a datetime-local input expects (YYYY-MM-DDTHH:mm). */
export function nowForDateTimeInput(now: Date = new Date()): string {
  const p = dhakaParts(now);
  return `${p.year}-${p.month}-${p.day}T${p.hour}:${p.minute}`;
}

/** Reads a datetime-local value as Dhaka wall-clock time and returns an ISO string with the Dhaka offset. */
export function dhakaInputToIso(value: string): string {
  const withSeconds = value.length === 16 ? `${value}:00` : value;
  return `${withSeconds}${DHAKA_OFFSET}`;
}
