import { useEffect, useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { api } from '../api/endpoints';
import { ErrorBanner, Loading } from '../components/feedback';
import { useBranch } from '../lib/branch';
import { formatTaka } from '../lib/money';

export default function DueReportPage() {
  const { branches, branch } = useBranch();
  const [branchId, setBranchId] = useState(branch?.id ?? '');

  useEffect(() => {
    if (!branchId && branch) setBranchId(branch.id);
  }, [branch, branchId]);

  const report = useQuery({
    queryKey: ['dues', branchId],
    queryFn: () => api.dues(branchId),
    enabled: Boolean(branchId),
  });

  return (
    <div className="page">
      <h1>Due report</h1>
      <p className="muted">Outstanding dues of students admitted at a branch, by program. Updated live.</p>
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
      </div>

      {!branchId ? (
        <p className="muted">Select a branch.</p>
      ) : report.isLoading ? (
        <Loading />
      ) : report.error ? (
        <ErrorBanner error={report.error} onRetry={() => report.refetch()} />
      ) : (
        <>
          <div className="stats">
            <div className="stat">
              <div className="stat-label">Students</div>
              <div className="stat-value">{report.data!.studentCount}</div>
            </div>
            <div className="stat">
              <div className="stat-label">Paid so far</div>
              <div className="stat-value">{formatTaka(report.data!.totalPaid)}</div>
            </div>
            <div className="stat stat-due">
              <div className="stat-label">Total due</div>
              <div className="stat-value">{formatTaka(report.data!.totalDue)}</div>
            </div>
          </div>
          <section className="card">
            {report.data!.programs.length === 0 ? (
              <p className="muted">No students have been admitted at this branch yet.</p>
            ) : (
              <table className="table">
                <thead>
                  <tr>
                    <th>Program</th>
                    <th className="num">Students</th>
                    <th className="num">With due</th>
                    <th className="num">Payable</th>
                    <th className="num">Paid</th>
                    <th className="num">Due</th>
                  </tr>
                </thead>
                <tbody>
                  {report.data!.programs.map((p) => (
                    <tr key={p.programId}>
                      <td>{p.programName}</td>
                      <td className="num">{p.studentCount}</td>
                      <td className="num">{p.studentsWithDue}</td>
                      <td className="num">{formatTaka(p.totalPayable)}</td>
                      <td className="num">{formatTaka(p.totalPaid)}</td>
                      <td className="num due">{formatTaka(p.totalDue)}</td>
                    </tr>
                  ))}
                </tbody>
                <tfoot>
                  <tr className="total-row">
                    <td>Total</td>
                    <td className="num">{report.data!.studentCount}</td>
                    <td />
                    <td className="num">{formatTaka(report.data!.totalPayable)}</td>
                    <td className="num">{formatTaka(report.data!.totalPaid)}</td>
                    <td className="num">{formatTaka(report.data!.totalDue)}</td>
                  </tr>
                </tfoot>
              </table>
            )}
          </section>
        </>
      )}
    </div>
  );
}
