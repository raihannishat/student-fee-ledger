import { useEffect, useState } from 'react';
import { Link, useNavigate, useSearchParams } from 'react-router-dom';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { api } from '../api/endpoints';
import { ErrorBanner, Loading } from '../components/feedback';
import { formatTaka } from '../lib/money';

const PAGE_SIZE = 25;

export default function StudentsPage() {
  const navigate = useNavigate();
  const [params, setParams] = useSearchParams();
  const search = params.get('q') ?? '';
  const page = Math.max(1, Number(params.get('page')) || 1);
  const [input, setInput] = useState(search);

  // Search as the user types, without a request per keystroke.
  useEffect(() => {
    const t = setTimeout(() => {
      if (input !== search) setParams(input ? { q: input } : {}, { replace: true });
    }, 300);
    return () => clearTimeout(t);
  }, [input, search, setParams]);

  const students = useQuery({
    queryKey: ['students', search, page],
    queryFn: () => api.students(search, page, PAGE_SIZE),
    placeholderData: keepPreviousData,
  });

  const totalPages = students.data ? Math.max(1, Math.ceil(students.data.total / PAGE_SIZE)) : 1;

  function goTo(p: number) {
    const next: Record<string, string> = { page: String(p) };
    if (search) next.q = search;
    setParams(next);
  }

  return (
    <div className="page">
      <div className="page-head">
        <h1>Students</h1>
        <Link to="/admission" className="btn btn-primary">
          New admission
        </Link>
      </div>

      <input
        className="search"
        type="search"
        placeholder="Search by name or mobile number"
        value={input}
        onChange={(e) => setInput(e.target.value)}
        aria-label="Search students"
      />

      {students.isLoading ? (
        <Loading />
      ) : students.error ? (
        <ErrorBanner error={students.error} onRetry={() => students.refetch()} />
      ) : students.data!.items.length === 0 ? (
        <p className="muted">{search ? `No students match "${search}".` : 'No students admitted yet.'}</p>
      ) : (
        <>
          <table className="table table-hover">
            <thead>
              <tr>
                <th>Name</th>
                <th>Mobile</th>
                <th>Program</th>
                <th>Admitted at</th>
                <th className="num">Payable</th>
                <th className="num">Paid</th>
                <th className="num">Due</th>
              </tr>
            </thead>
            <tbody>
              {students.data!.items.map((s) => (
                <tr key={s.id} onClick={() => navigate(`/students/${s.id}`)} className="clickable">
                  <td>
                    <Link to={`/students/${s.id}`} onClick={(e) => e.stopPropagation()}>
                      {s.name}
                    </Link>
                  </td>
                  <td className="mono">{s.mobile}</td>
                  <td>{s.programName}</td>
                  <td>{s.branchName}</td>
                  <td className="num">{formatTaka(s.totalPayable)}</td>
                  <td className="num">{formatTaka(s.totalPaid)}</td>
                  <td className={`num ${s.due > 0 ? 'due' : 'paid-up'}`}>{formatTaka(s.due)}</td>
                </tr>
              ))}
            </tbody>
          </table>
          <div className="pager">
            <span className="muted">
              {students.data!.total} student{students.data!.total === 1 ? '' : 's'}
              {students.isFetching && ' · updating…'}
            </span>
            <button className="btn btn-small" disabled={page <= 1} onClick={() => goTo(page - 1)}>
              Previous
            </button>
            <span>
              Page {page} of {totalPages}
            </span>
            <button className="btn btn-small" disabled={page >= totalPages} onClick={() => goTo(page + 1)}>
              Next
            </button>
          </div>
        </>
      )}
    </div>
  );
}
