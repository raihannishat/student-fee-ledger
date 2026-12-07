const taka = new Intl.NumberFormat('en-US', { maximumFractionDigits: 0 });

/** "Tk 12,750" */
export function formatTaka(amount: number): string {
  const sign = amount < 0 ? '−' : '';
  return `${sign}Tk ${taka.format(Math.abs(amount))}`;
}

/** Parses a whole-taka amount typed by a user. Returns null for anything that is not a positive whole number. */
export function parseWholeTaka(input: string): number | null {
  const cleaned = input.replace(/,/g, '').trim();
  if (!/^\d+$/.test(cleaned)) return null;
  const value = Number(cleaned);
  return Number.isSafeInteger(value) ? value : null;
}

/** Same rounding rule as the backend: half up to whole taka, on the total. */
export function previewDiscount(totalFee: number, percent: number): number {
  return Math.floor((totalFee * Math.round(percent * 100)) / 10000 + 0.5);
}
