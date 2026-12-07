import { Link, useParams } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import { api } from '../api/endpoints';
import { ErrorBanner, Loading } from '../components/feedback';
import { formatTaka } from '../lib/money';
import { formatDateTime } from '../lib/time';

export default function ReceiptPage() {
  const { paymentId = '' } = useParams();
  const receipt = useQuery({ queryKey: ['receipt', paymentId], queryFn: () => api.receipt(paymentId) });

  if (receipt.isLoading)
    return (
      <div className="page">
        <Loading />
      </div>
    );
  if (receipt.error) {
    return (
      <div className="page">
        <ErrorBanner error={receipt.error} onRetry={() => receipt.refetch()} />
      </div>
    );
  }

  const r = receipt.data!;
  return (
    <div className="page">
      <div className="actions no-print">
        <Link to={`/students/${r.studentId}`} className="btn">
          ← Back to student
        </Link>
        <button type="button" className="btn btn-primary" onClick={() => window.print()}>
          Print receipt
        </button>
      </div>

      <article className="receipt card">
        {r.reversal && <div className="receipt-void">REVERSED</div>}
        <header className="receipt-head">
          <div>
            <div className="receipt-title">Money receipt</div>
            <div className="muted">
              {r.branchName} branch (code {r.branchCode})
            </div>
          </div>
          <div className="receipt-no">
            <div className="muted">Receipt no.</div>
            <div className="mono">{r.receiptNo}</div>
          </div>
        </header>

        <dl className="receipt-grid">
          <dt>Received from</dt>
          <dd>{r.studentName}</dd>
          <dt>Mobile</dt>
          <dd className="mono">{r.studentMobile}</dd>
          <dt>Program</dt>
          <dd>{r.programName}</dd>
          <dt>Date and time</dt>
          <dd>{formatDateTime(r.receivedAt)} (Bangladesh time)</dd>
        </dl>

        <div className="receipt-amount">
          <span>Amount received</span>
          <strong>{formatTaka(r.amount)}</strong>
        </div>

        <dl className="receipt-grid receipt-balance">
          <dt>Total payable</dt>
          <dd>{formatTaka(r.totalPayable)}</dd>
          <dt>Paid to date</dt>
          <dd>{formatTaka(r.totalPaid)}</dd>
          <dt>Due now</dt>
          <dd>{formatTaka(r.due)}</dd>
        </dl>

        {r.reversal && (
          <div className="banner banner-error">
            Reversed on {formatDateTime(r.reversal.reversedAt)}: “{r.reversal.reason}”. This receipt is no longer valid.
          </div>
        )}

        <footer className="receipt-foot">
          <span className="muted">Printed {formatDateTime(new Date())}</span>
          <span className="signature">Cashier's signature</span>
        </footer>
      </article>
    </div>
  );
}
