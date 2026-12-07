import { useQuery } from '@tanstack/react-query';
import { api } from '../api/endpoints';
import { ErrorBanner, Loading } from '../components/feedback';
import { formatDateTime } from '../lib/time';

export default function ReceiptAuditPage() {
  const audit = useQuery({ queryKey: ['receipt-audit'], queryFn: api.receiptAudit, staleTime: 0 });

  return (
    <div className="page">
      <div className="page-head">
        <div>
          <h1>Receipt audit</h1>
          <p className="muted">
            Checks every branch: receipt numbers 1 to N must all exist exactly once. A missing number is a warning sign
            of money taken off the books.
          </p>
        </div>
        <button type="button" className="btn" onClick={() => audit.refetch()} disabled={audit.isFetching}>
          {audit.isFetching ? 'Checking…' : 'Run check again'}
        </button>
      </div>

      {audit.isLoading ? (
        <Loading label="Checking receipts…" />
      ) : audit.error ? (
        <ErrorBanner error={audit.error} onRetry={() => audit.refetch()} />
      ) : (
        <>
          <div className={`banner ${audit.data!.allOk ? 'banner-success' : 'banner-error'}`}>
            {audit.data!.allOk
              ? 'All branches: no missing and no duplicate receipt numbers.'
              : 'Some receipt numbers are missing. See the branches marked below.'}
            <span className="muted">Checked {formatDateTime(audit.data!.checkedAt)}</span>
          </div>
          <section className="card">
            <table className="table">
              <thead>
                <tr>
                  <th>Branch</th>
                  <th>First receipt</th>
                  <th>Last receipt</th>
                  <th className="num">Issued</th>
                  <th className="num">Recorded</th>
                  <th className="num">Reversed</th>
                  <th>Result</th>
                </tr>
              </thead>
              <tbody>
                {audit.data!.branches.map((b) => (
                  <tr key={b.branchId}>
                    <td>
                      {b.branchName} ({b.branchCode})
                    </td>
                    <td className="mono">{b.firstReceipt ?? '—'}</td>
                    <td className="mono">{b.lastReceipt ?? '—'}</td>
                    <td className="num">{b.lastIssuedSequence}</td>
                    <td className="num">{b.receiptCount}</td>
                    <td className="num">{b.reversedCount}</td>
                    <td>
                      {b.ok ? (
                        <span className="tag">No gaps</span>
                      ) : (
                        <div>
                          <span className="tag tag-reversed">{b.missingCount} missing</span>{' '}
                          <span className="mono muted">{b.missingReceipts.join(', ')}</span>
                        </div>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </section>
        </>
      )}
    </div>
  );
}
