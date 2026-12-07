import { describe, expect, it } from 'vitest';
import { formatTaka, parseWholeTaka, previewDiscount } from './money';

describe('money helpers', () => {
  it('formats taka', () => {
    expect(formatTaka(12750)).toBe('Tk 12,750');
    expect(formatTaka(-2500)).toBe('−Tk 2,500');
  });

  it('accepts only whole taka', () => {
    expect(parseWholeTaka('2,500')).toBe(2500);
    expect(parseWholeTaka(' 300 ')).toBe(300);
    expect(parseWholeTaka('12.5')).toBeNull();
    expect(parseWholeTaka('-5')).toBeNull();
    expect(parseWholeTaka('abc')).toBeNull();
  });

  it('rounds the discount half up like the server', () => {
    expect(previewDiscount(875, 10)).toBe(88);
    expect(previewDiscount(1001, 12.5)).toBe(125);
    expect(previewDiscount(999, 33.33)).toBe(333);
    expect(previewDiscount(15000, 15)).toBe(2250);
  });
});
