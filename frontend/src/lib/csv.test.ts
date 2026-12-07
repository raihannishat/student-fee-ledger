import { describe, expect, it } from 'vitest';
import { collectionCsv } from './csv';

describe('collectionCsv', () => {
  it('lists payments and reversals with totals and escapes text', () => {
    const csv = collectionCsv({
      branchId: 'b',
      branchName: 'Dhanmondi',
      branchCode: 101,
      date: '2026-12-07',
      paymentCount: 1,
      totalCollected: 3000,
      reversalCount: 1,
      totalReversed: 3000,
      netCollection: 0,
      payments: [
        {
          paymentId: 'p',
          receiptNo: '1010000001',
          studentId: 's',
          studentName: 'Rahim',
          amount: 3000,
          receivedAt: '2026-12-07T05:33:00Z',
        },
      ],
      reversals: [
        {
          reversalId: 'r',
          paymentId: 'p',
          receiptNo: '1010000001',
          studentId: 's',
          studentName: 'Rahim',
          amount: 3000,
          reason: 'Wrong, "typo"',
          reversedAt: '2026-12-07T05:40:00Z',
          paymentDate: '2026-12-07',
        },
      ],
    });

    const lines = csv.split('\r\n');
    expect(lines[0]).toBe('Type,Receipt,Time (Bangladesh),Student,Amount (Tk),Original payment date,Reason');
    expect(lines[1]).toContain('Payment,1010000001,"07 Dec 2026, 11:33');
    expect(lines[2]).toContain('-3000,2026-12-07,"Wrong, ""typo"""');
    expect(lines[lines.length - 1]).toBe('Net cash,,,,0,,');
  });
});
