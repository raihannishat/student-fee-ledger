import { useEffect, useRef, useState, type FormEvent } from 'react';
import { Link, useParams } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { ApiError } from '../api/client';
import { api } from '../api/endpoints';
import type { Payment, StudentDetail } from '../api/types';
import { ErrorBanner, FieldError, FormError, Loading, useToast } from '../components/feedback';
import { NeedBranch } from '../components/NeedBranch';
import { useBranch } from '../lib/branch';
import { formatTaka, parseWholeTaka } from '../lib/money';
import { dhakaInputToIso, formatDate, formatDateTime, nowForDateTimeInput, todayInDhaka } from '../lib/time';
import { useIdempotencyKey } from '../lib/useIdempotencyKey';

export default function StudentDetailPage() {
  const { studentId = '' } = useParams();
  const student = useQuery({ queryKey: ['student', studentId], queryFn: () => api.student(studentId) });
  const [reversing, setReversing] = useState<Payment | null>(null);

  if (student.isLoading)
    return (
      <div className="page">
        <Loading />
      </div>
    );
  if (student.error) {
    return (
      <div className="page">
        <ErrorBanner error={student.error} onRetry={() => student.refetch()} />
        <Link to="/students">← Back to students</Link>
      </div>
    );
  }

  const s = student.data!;
  return (
    <div className="page">
      <Link to="/students" className="back-link">
        ← Students
      </Link>
      <div className="page-head">
        <div>
          <h1>{s.name}</h1>
          <div className="muted">
            <span className="mono">{s.mobile}</span> · {s.programName} · admitted at {s.branchName} on{' '}
            {formatDateTime(s.createdAt)}
          </div>
        </div>
      </div>

      <div className="stats">
        <Stat label="Payable" value={formatTaka(s.totalPayable)} />
        <Stat label="Paid" value={formatTaka(s.totalPaid)} />
        <Stat label="Due" value={formatTaka(s.due)} highlight={s.due > 0} />
      </div>

      <div className="grid-2">
        <FeeBreakdown student={s} />
        <TakePaymentForm student={s} />
      </div>

      <PaymentsTable student={s} onReverse={setReversing} />
      {reversing && <ReverseDialog payment={reversing} studentId={s.id} onClose={() => setReversing(null)} />}
    </div>
  );
}

function Stat({ label, value, highlight }: { label: string; value: string; highlight?: boolean }) {
  return (
    <div className={`stat ${highlight ? 'stat-due' : ''}`}>
      <div className="stat-label">{label}</div>
      <div className="stat-value">{value}</div>
    </div>
  );
}

function FeeBreakdown({ student: s }: { student: StudentDetail }) {
  return (
    <section className="card">
      <h2>Fees</h2>
      <table className="table">
        <thead>
          <tr>
            <th>Course</th>
            <th className="num">Fee</th>
          </tr>
        </thead>
        <tbody>
          {s.courses.map((c) => (
            <tr key={c.courseId}>
              <td>{c.name}</td>
              <td className="num">{formatTaka(c.fee)}</td>
            </tr>
          ))}
        </tbody>
        <tfoot>
          <tr>
            <td>Total fee</td>
            <td className="num">{formatTaka(s.totalFee)}</td>
          </tr>
          <tr>
            <td>Discount ({s.discountPercent}%)</td>
            <td className="num">− {formatTaka(s.totalDiscount)}</td>
          </tr>
          <tr className="total-row">
            <td>Payable</td>
            <td className="num">{formatTaka(s.totalPayable)}</td>
          </tr>
        </tfoot>
      </table>
    </section>
  );
}

function TakePaymentForm({ student }: { student: StudentDetail }) {
  const { branch } = useBranch();
  const queryClient = useQueryClient();
  const toast = useToast();
  const [amount, setAmount] = useState('');
  const [useCustomTime, setUseCustomTime] = useState(false);
  const [receivedAt, setReceivedAt] = useState(nowForDateTimeInput);
  const [localError, setLocalError] = useState('');
  const [lastPayment, setLastPayment] = useState<{ id: string; receiptNo: string } | null>(null);
  const [key, renewKey] = useIdempotencyKey();
  // React disables the button only after a re-render; this stops a fast second click before that.
  const inFlight = useRef(false);

  const pay = useMutation({
    mutationFn: (value: number) =>
      api.takePayment(
        student.id,
        {
          branchId: branch!.id,
          amount: value,
          receivedAt: useCustomTime ? dhakaInputToIso(receivedAt) : undefined,
        },
        key,
      ),
    onSuccess: (result) => {
      renewKey();
      setLastPayment({ id: result.payment.id, receiptNo: result.payment.receiptNo });
      setAmount('');
      setUseCustomTime(false);
      if (!result.replayed)
        toast(`Payment received · Receipt ${result.payment.receiptNo} · ${formatTaka(result.payment.amount)}`);
      invalidateAfterMoneyChange(queryClient, student.id);
    },
    onError: (error) => {
      // The server has decided; a different submission next time needs a new key.
      if (error instanceof ApiError && error.status >= 400 && error.status < 500) renewKey();
    },
  });

  // Changing what is being submitted makes it a new operation.
  function change(update: () => void) {
    update();
    if (!pay.isPending) renewKey();
    setLocalError('');
  }

  function submit(e: FormEvent) {
    e.preventDefault();
    if (pay.isPending || inFlight.current) return;
    const value = parseWholeTaka(amount);
    if (value === null || value <= 0) {
      setLocalError('Enter the amount as a whole number of taka, e.g. 2500.');
      return;
    }
    if (value > student.due) {
      setLocalError(`Amount cannot be more than the due of ${formatTaka(student.due)}.`);
      return;
    }
    if (inFlight.current) return;
    inFlight.current = true;
    pay.mutate(value, { onSettled: () => (inFlight.current = false) });
  }

  if (!branch) {
    return (
      <section className="card">
        <h2>Take payment</h2>
        <NeedBranch action="take a payment" />
      </section>
    );
  }

  const today = todayInDhaka();
  return (
    <section className="card">
      <h2>Take payment</h2>
      {lastPayment && (
        <div className="banner banner-success">
          <span>
            Receipt <span className="mono">{lastPayment.receiptNo}</span> saved.
          </span>
          <Link className="btn btn-small" to={`/receipts/${lastPayment.id}`}>
            Print receipt
          </Link>
        </div>
      )}
      {student.due === 0 ? (
        <div className="banner banner-success">Fully paid. Nothing is due.</div>
      ) : (
        <form onSubmit={submit}>
          <p className="muted">
            Receiving at <strong>{branch.name}</strong>. Due: <strong>{formatTaka(student.due)}</strong>
          </p>
          <div className="field">
            <label htmlFor="amount">Amount (Tk)</label>
            <div className="inline-form">
              <input
                id="amount"
                inputMode="numeric"
                value={amount}
                onChange={(e) => change(() => setAmount(e.target.value))}
                placeholder="e.g. 2500"
                autoComplete="off"
              />
              <button
                type="button"
                className="btn btn-ghost"
                onClick={() => change(() => setAmount(String(student.due)))}
              >
                Full due
              </button>
            </div>
            <FieldError error={pay.error} field="amount" />
          </div>

          <label className="checkbox">
            <input
              type="checkbox"
              checked={useCustomTime}
              onChange={(e) =>
                change(() => {
                  setUseCustomTime(e.target.checked);
                  setReceivedAt(nowForDateTimeInput());
                })
              }
            />
            <span>Money was received earlier today</span>
          </label>
          {useCustomTime && (
            <div className="field">
              <label htmlFor="receivedAt">Time received (Bangladesh time)</label>
              <input
                id="receivedAt"
                type="datetime-local"
                value={receivedAt}
                min={`${today}T00:00`}
                max={nowForDateTimeInput()}
                onChange={(e) => change(() => setReceivedAt(e.target.value))}
              />
              <FieldError error={pay.error} field="receivedAt" />
            </div>
          )}

          {localError && <div className="banner banner-error">{localError}</div>}
          <FormError error={pay.error} />
          <button className="btn btn-primary" disabled={pay.isPending}>
            {pay.isPending ? 'Saving…' : 'Take payment'}
          </button>
        </form>
      )}
    </section>
  );
}

function PaymentsTable({ student, onReverse }: { student: StudentDetail; onReverse: (p: Payment) => void }) {
  return (
    <section className="card">
      <h2>Payments and reversals</h2>
      {student.payments.length === 0 ? (
        <p className="muted">No payments yet.</p>
      ) : (
        <table className="table">
          <thead>
            <tr>
              <th>Receipt</th>
              <th>Received</th>
              <th>Branch</th>
              <th className="num">Amount</th>
              <th>Status</th>
              <th />
            </tr>
          </thead>
          <tbody>
            {student.payments.map((p) => (
              <tr key={p.id} className={p.reversal ? 'reversed' : ''}>
                <td className="mono">
                  <Link to={`/receipts/${p.id}`} title="Open printable receipt">
                    {p.receiptNo}
                  </Link>
                </td>
                <td>{formatDateTime(p.receivedAt)}</td>
                <td>{p.branchName}</td>
                <td className="num">{formatTaka(p.amount)}</td>
                <td>
                  {p.reversal ? (
                    <div>
                      <span className="tag tag-reversed">Reversed</span>{' '}
                      <span className="muted">
                        {formatDateTime(p.reversal.reversedAt)} — “{p.reversal.reason}”
                      </span>
                    </div>
                  ) : (
                    <span className="tag">Paid</span>
                  )}
                </td>
                <td className="num">
                  {!p.reversal && (
                    <button type="button" className="btn btn-small btn-danger" onClick={() => onReverse(p)}>
                      Reverse
                    </button>
                  )}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </section>
  );
}

function ReverseDialog({ payment, studentId, onClose }: { payment: Payment; studentId: string; onClose: () => void }) {
  const { branch } = useBranch();
  const queryClient = useQueryClient();
  const toast = useToast();
  const [reason, setReason] = useState('');
  const [key, renewKey] = useIdempotencyKey();
  const inFlight = useRef(false);

  // Escape closes the dialog, unless a reversal is being saved.
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape' && !inFlight.current) onClose();
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [onClose]);

  const reverse = useMutation({
    mutationFn: () => api.reversePayment(payment.id, { reason: reason.trim(), branchId: branch?.id }, key),
    onSuccess: (result) => {
      if (!result.replayed)
        toast(
          `Receipt ${result.reversal.receiptNo} reversed · ${formatTaka(result.reversal.amount)} added back to due`,
        );
      invalidateAfterMoneyChange(queryClient, studentId);
      onClose();
    },
    onError: (error) => {
      if (error instanceof ApiError && error.code === 'ALREADY_REVERSED') {
        invalidateAfterMoneyChange(queryClient, studentId);
      } else if (error instanceof ApiError && error.status >= 400 && error.status < 500) {
        renewKey();
      }
    },
  });

  function submit(e: FormEvent) {
    e.preventDefault();
    if (reverse.isPending || inFlight.current || !reason.trim()) return;
    inFlight.current = true;
    reverse.mutate(undefined, { onSettled: () => (inFlight.current = false) });
  }

  return (
    <div className="modal-backdrop" role="presentation" onClick={() => !reverse.isPending && onClose()}>
      <form
        className="modal"
        role="dialog"
        aria-modal="true"
        aria-labelledby="reverse-title"
        onClick={(e) => e.stopPropagation()}
        onSubmit={submit}
      >
        <h2 id="reverse-title">Reverse receipt {payment.receiptNo}</h2>
        <p>
          {formatTaka(payment.amount)} received on {formatDate(payment.businessDate)} at {payment.branchName}. The
          amount will be added back to the student's due. This cannot be undone.
        </p>
        <div className="field">
          <label htmlFor="reason">Reason (required)</label>
          <textarea
            id="reason"
            rows={3}
            value={reason}
            onChange={(e) => setReason(e.target.value)}
            placeholder="e.g. Entered for the wrong student"
            autoFocus
          />
          <FieldError error={reverse.error} field="reason" />
        </div>
        <FormError error={reverse.error} />
        <div className="actions">
          <button className="btn btn-danger" disabled={reverse.isPending || !reason.trim()}>
            {reverse.isPending ? 'Reversing…' : 'Reverse payment'}
          </button>
          <button type="button" className="btn" onClick={onClose} disabled={reverse.isPending}>
            Cancel
          </button>
        </div>
      </form>
    </div>
  );
}

function invalidateAfterMoneyChange(queryClient: ReturnType<typeof useQueryClient>, studentId: string) {
  queryClient.invalidateQueries({ queryKey: ['student', studentId] });
  queryClient.invalidateQueries({ queryKey: ['students'] });
  queryClient.invalidateQueries({ queryKey: ['collections'] });
  queryClient.invalidateQueries({ queryKey: ['dues'] });
}
