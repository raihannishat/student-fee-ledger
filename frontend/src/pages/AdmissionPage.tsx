import { useMemo, useState, type FormEvent } from 'react';
import { Link } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api } from '../api/endpoints';
import type { StudentDetail } from '../api/types';
import { ErrorBanner, FieldError, FormError, Loading } from '../components/feedback';
import { NeedBranch } from '../components/NeedBranch';
import { useBranch } from '../lib/branch';
import { formatTaka, previewDiscount } from '../lib/money';
import { useSingleFlight } from '../lib/useSingleFlight';

export default function AdmissionPage() {
  const { branch } = useBranch();
  const [admitted, setAdmitted] = useState<StudentDetail | null>(null);

  return (
    <div className="page">
      <h1>Admission</h1>
      {!branch ? (
        <NeedBranch action="admit a student" />
      ) : admitted ? (
        <AdmissionResult student={admitted} onNext={() => setAdmitted(null)} />
      ) : (
        <AdmissionForm branchId={branch.id} branchName={branch.name} onAdmitted={setAdmitted} />
      )}
    </div>
  );
}

function AdmissionForm(props: { branchId: string; branchName: string; onAdmitted: (s: StudentDetail) => void }) {
  const queryClient = useQueryClient();
  const programs = useQuery({ queryKey: ['programs'], queryFn: api.programs });
  const [name, setName] = useState('');
  const [mobile, setMobile] = useState('');
  const [programId, setProgramId] = useState('');
  const [courseIds, setCourseIds] = useState<string[]>([]);
  const [discount, setDiscount] = useState('0');
  const guard = useSingleFlight();

  const program = programs.data?.find((p) => p.id === programId);
  const discountValue = Number(discount);
  const discountValid = discount.trim() !== '' && /^\d{1,3}(\.\d{1,2})?$/.test(discount.trim()) && discountValue <= 100;

  const preview = useMemo(() => {
    if (!program) return null;
    const total = program.courses.filter((c) => courseIds.includes(c.id)).reduce((sum, c) => sum + c.fee, 0);
    const disc = discountValid ? previewDiscount(total, discountValue) : 0;
    return { total, discount: disc, payable: total - disc };
  }, [program, courseIds, discountValid, discountValue]);

  const create = useMutation({
    mutationFn: () =>
      api.createStudent({
        name: name.trim(),
        mobile: mobile.trim(),
        branchId: props.branchId,
        programId,
        courseIds,
        discountPercent: discountValue,
      }),
    onSuccess: (student) => {
      queryClient.invalidateQueries({ queryKey: ['students'] });
      props.onAdmitted(student);
    },
  });

  function toggleCourse(id: string) {
    setCourseIds((ids) => (ids.includes(id) ? ids.filter((x) => x !== id) : [...ids, id]));
  }

  function submit(e: FormEvent) {
    e.preventDefault();
    if (!discountValid) return;
    guard((done) => create.mutate(undefined, { onSettled: done }));
  }

  if (programs.isLoading) return <Loading />;
  if (programs.error) return <ErrorBanner error={programs.error} onRetry={() => programs.refetch()} />;
  if (programs.data!.length === 0)
    return (
      <div className="card">
        No programs yet. <Link to="/setup">Create a program</Link> first.
      </div>
    );

  return (
    <form className="card form-narrow" onSubmit={submit}>
      <p className="muted">
        Admitting at <strong>{props.branchName}</strong>.
      </p>

      <div className="field">
        <label htmlFor="name">Student name</label>
        <input id="name" value={name} onChange={(e) => setName(e.target.value)} autoComplete="off" />
        <FieldError error={create.error} field="name" />
      </div>

      <div className="field">
        <label htmlFor="mobile">Mobile number</label>
        <input
          id="mobile"
          value={mobile}
          onChange={(e) => setMobile(e.target.value)}
          placeholder="01XXXXXXXXX"
          inputMode="tel"
          autoComplete="off"
        />
        <FieldError error={create.error} field="mobile" />
      </div>

      <div className="field">
        <label htmlFor="program">Program</label>
        <select
          id="program"
          value={programId}
          onChange={(e) => {
            setProgramId(e.target.value);
            setCourseIds([]);
          }}
        >
          <option value="">Select a program</option>
          {programs.data!.map((p) => (
            <option key={p.id} value={p.id}>
              {p.name}
            </option>
          ))}
        </select>
        <FieldError error={create.error} field="programId" />
      </div>

      {program && (
        <fieldset className="field">
          <legend>Courses</legend>
          {program.courses.map((c) => (
            <label key={c.id} className="checkbox">
              <input type="checkbox" checked={courseIds.includes(c.id)} onChange={() => toggleCourse(c.id)} />
              <span>{c.name}</span>
              <span className="muted">{formatTaka(c.fee)}</span>
            </label>
          ))}
          <FieldError error={create.error} field="courseIds" />
        </fieldset>
      )}

      <div className="field">
        <label htmlFor="discount">Discount (%)</label>
        <input
          id="discount"
          value={discount}
          onChange={(e) => setDiscount(e.target.value)}
          inputMode="decimal"
          className="input-short"
        />
        {!discountValid && <div className="field-error">Enter 0 to 100, with at most 2 decimal places.</div>}
        <FieldError error={create.error} field="discountPercent" />
      </div>

      {preview && courseIds.length > 0 && (
        <div className="summary">
          <div>
            <span>Total fee</span>
            <strong>{formatTaka(preview.total)}</strong>
          </div>
          <div>
            <span>Discount</span>
            <strong>{formatTaka(preview.discount)}</strong>
          </div>
          <div>
            <span>Payable</span>
            <strong>{formatTaka(preview.payable)}</strong>
          </div>
        </div>
      )}

      <FormError error={create.error} />
      <button className="btn btn-primary" disabled={create.isPending || !discountValid}>
        {create.isPending ? 'Saving…' : 'Save admission'}
      </button>
    </form>
  );
}

function AdmissionResult({ student, onNext }: { student: StudentDetail; onNext: () => void }) {
  return (
    <div className="card form-narrow">
      <div className="banner banner-success">
        {student.name} has been admitted to {student.programName}.
      </div>
      <table className="table">
        <thead>
          <tr>
            <th>Course</th>
            <th className="num">Fee</th>
          </tr>
        </thead>
        <tbody>
          {student.courses.map((c) => (
            <tr key={c.courseId}>
              <td>{c.name}</td>
              <td className="num">{formatTaka(c.fee)}</td>
            </tr>
          ))}
        </tbody>
        <tfoot>
          <tr>
            <td>Total fee</td>
            <td className="num">{formatTaka(student.totalFee)}</td>
          </tr>
          <tr>
            <td>Discount ({student.discountPercent}%)</td>
            <td className="num">− {formatTaka(student.totalDiscount)}</td>
          </tr>
          <tr className="total-row">
            <td>Payable</td>
            <td className="num">{formatTaka(student.totalPayable)}</td>
          </tr>
        </tfoot>
      </table>
      <div className="actions">
        <Link className="btn btn-primary" to={`/students/${student.id}`}>
          Open student &amp; take payment
        </Link>
        <button type="button" className="btn" onClick={onNext}>
          Admit another student
        </button>
      </div>
    </div>
  );
}
