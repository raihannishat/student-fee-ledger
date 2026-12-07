import { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import { api } from '../api/endpoints';
import { ErrorBanner, Loading } from '../components/feedback';
import { useBranch } from '../lib/branch';
import { formatTaka } from '../lib/money';
import { formatDate, formatDateTime, todayInDhaka } from '../lib/time';
import { downloadCollectionCsv } from '../lib/csv';
import type { CollectionReport } from '../api/types';

export default function CollectionsPage() {
  const { branches, branch } = useBranch();
  const [branchId, setBranchId] = useState(branch?.id ?? '');
  const [date, setDate] = useState(todayInDhaka);

  // Follow the header branch until the user picks something else here.
  useEffect(() => {
    if (!branchId && branch) setBranchId(branch.id);
  }, [branch, branchId]);

  const report = useQuery({
    queryKey: ['collections', branchId, date],
    queryFn: () => api.collections(branchId, date),
    enabled: Boolean(branchId && date),
  });

  return (
    <div className="page">
      <h1>Daily collection</h1>
      <div className="filters no-print">
        <label className="field">
          <span>Branch</span>
          <select value={branchId} onChange={(e) => setBranchId(e.target.value)}>
            <option value="">Select a branch</option>
            {branches.map((b) => (
              <option key={b.id} value={b.id}>
                {b.name} ({b.code})
              </option>
            ))}
          </select>
        </label>
        <label className="field">
          <span>Date (Bangladesh)</span>
          <input type="date" value={date} max={todayInDhaka()} onChange={(e) => setDate(e.target.value)} />
        </label>
        {report.data && (
          <>
            <button type="button" className="btn" onClick={() => window.print()}>
              Print
            </button>
            <button type="button" className="btn" onClick={() => downloadCollectionCsv(report.data!)}>
              Download CSV
            </button>
          </>
        )}
      </div>

      {!branchId ? (
        <p className="muted">Select a branch to see its collection.</p>
      ) : !date ? (
        <p className="muted">Select a date.</p>
      ) : report.isLoading ? (
        <Loading />
      ) : report.error ? (
        <ErrorBanner error={report.error} onRetry={() => report.refetch()} />
      ) : (
        <CollectionReportView report={report.data!} />
      )}
    </div>
  );
}

function CollectionReportView({ report: r }: { report: CollectionReport }) {
  return (
    <>
      <h2 className="print-title">
        {r.branchName} ({r.branchCode}) — {formatDate(r.date)}
      </h2>
      <div className="stats">
        <div className="stat">
          <div className="stat-label">Collected ({r.paymentCount} receipts)</div>
          <div className="stat-value">{formatTaka(r.totalCollected)}</div>
        </div>
        <div className="stat">
          <div className="stat-label">Reversed ({r.reversalCount})</div>
          <div className="stat-value">{formatTaka(r.totalReversed)}</div>
        </div>
        <div className="stat stat-net">
          <div className="stat-label">Net cash for the day</div>
          <div className="stat-value">{formatTaka(r.netCollection)}</div>
        </div>
      </div>

      <section className="card">
        <h2>Payments received</h2>
        {r.payments.length === 0 ? (
          <p className="muted">No payments on this day.</p>
        ) : (
          <table className="table">
            <thead>
              <tr>
                <th>Receipt</th>
                <th>Time</th>
                <th>Student</th>
                <th className="num">Amount</th>
              </tr>
            </thead>
            <tbody>
              {r.payments.map((p) => (
                <tr key={p.paymentId}>
                  <td className="mono">{p.receiptNo}</td>
                  <td>{formatDateTime(p.receivedAt)}</td>
                  <td>
                    <Link to={`/students/${p.studentId}`}>{p.studentName}</Link>
                  </td>
                  <td className="num">{formatTaka(p.amount)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </section>

      <section className="card">
        <h2>Reversals made on this day</h2>
        <p className="muted">
          Counted on the day of the reversal, at the branch that took the original payment. Earlier days' reports do not
          change.
        </p>
        {r.reversals.length === 0 ? (
          <p className="muted">No reversals on this day.</p>
        ) : (
          <table className="table">
            <thead>
              <tr>
                <th>Receipt</th>
                <th>Paid on</th>
                <th>Reversed at</th>
                <th>Student</th>
                <th>Reason</th>
                <th className="num">Amount</th>
              </tr>
            </thead>
            <tbody>
              {r.reversals.map((x) => (
                <tr key={x.reversalId}>
                  <td className="mono">{x.receiptNo}</td>
                  <td>{formatDate(x.paymentDate)}</td>
                  <td>{formatDateTime(x.reversedAt)}</td>
                  <td>
                    <Link to={`/students/${x.studentId}`}>{x.studentName}</Link>
                  </td>
                  <td>{x.reason}</td>
                  <td className="num">{formatTaka(x.amount)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </section>
    </>
  );
}
