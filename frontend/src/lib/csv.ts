import type { CollectionReport } from '../api/types';
import { formatDateTime } from './time';

function csvCell(value: string | number): string {
  const text = String(value);
  return /[",\r\n]/.test(text) ? `"${text.replace(/"/g, '""')}"` : text;
}

/** One row per payment and per reversal, with Bangladesh times, ready for Excel. */
export function collectionCsv(r: CollectionReport): string {
  const rows: (string | number)[][] = [
    ['Type', 'Receipt', 'Time (Bangladesh)', 'Student', 'Amount (Tk)', 'Original payment date', 'Reason'],
    ...r.payments.map((p) => ['Payment', p.receiptNo, formatDateTime(p.receivedAt), p.studentName, p.amount, '', '']),
    ...r.reversals.map((x) => [
      'Reversal',
      x.receiptNo,
      formatDateTime(x.reversedAt),
      x.studentName,
      -x.amount,
      x.paymentDate,
      x.reason,
    ]),
    [],
    ['Total collected', '', '', '', r.totalCollected, '', ''],
    ['Total reversed', '', '', '', -r.totalReversed, '', ''],
    ['Net cash', '', '', '', r.netCollection, '', ''],
  ];
  return rows.map((row) => row.map(csvCell).join(',')).join('\r\n');
}

/** Saves the report as a CSV file. The BOM makes Excel open it as UTF-8. */
export function downloadCollectionCsv(r: CollectionReport) {
  const blob = new Blob(['﻿' + collectionCsv(r)], { type: 'text/csv;charset=utf-8' });
  const url = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = `collection-${r.branchCode}-${r.date}.csv`;
  a.click();
  URL.revokeObjectURL(url);
}
