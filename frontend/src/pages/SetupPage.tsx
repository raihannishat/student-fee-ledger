import { useState, type FormEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api } from '../api/endpoints';
import type { Course } from '../api/types';
import { ErrorBanner, FieldError, FormError, Loading, useToast } from '../components/feedback';
import { useBranch } from '../lib/branch';
import { formatTaka, parseWholeTaka } from '../lib/money';
import { formatDateTime } from '../lib/time';
import { useSingleFlight } from '../lib/useSingleFlight';

export default function SetupPage() {
  return (
    <div className="page">
      <h1>Setup</h1>
      <p className="muted">Admin: create branches and programs, and change course fees.</p>
      <div className="grid-2">
        <BranchesSection />
        <NewProgramSection />
      </div>
      <ProgramsSection />
    </div>
  );
}

function BranchesSection() {
  const { branches, isLoading, error } = useBranch();
  const queryClient = useQueryClient();
  const toast = useToast();
  const [name, setName] = useState('');
  const guard = useSingleFlight();

  const create = useMutation({
    mutationFn: () => api.createBranch(name.trim()),
    onSuccess: (branch) => {
      setName('');
      toast(`Branch "${branch.name}" created with code ${branch.code}.`);
      queryClient.invalidateQueries({ queryKey: ['branches'] });
    },
  });

  function submit(e: FormEvent) {
    e.preventDefault();
    guard((done) => create.mutate(undefined, { onSettled: done }));
  }

  return (
    <section className="card">
      <h2>Branches</h2>
      <form onSubmit={submit} className="inline-form">
        <div className="field grow">
          <label htmlFor="branch-name">New branch name</label>
          <input id="branch-name" value={name} onChange={(e) => setName(e.target.value)} placeholder="e.g. Dhanmondi" />
          <FieldError error={create.error} field="name" />
        </div>
        <button className="btn btn-primary" disabled={create.isPending || !name.trim()}>
          {create.isPending ? 'Creating…' : 'Create branch'}
        </button>
      </form>
      <FormError error={create.error} />

      {isLoading ? (
        <Loading />
      ) : error ? (
        <ErrorBanner error={error} />
      ) : branches.length === 0 ? (
        <p className="muted">No branches yet.</p>
      ) : (
        <table className="table">
          <thead>
            <tr>
              <th>Code</th>
              <th>Name</th>
              <th>Created</th>
            </tr>
          </thead>
          <tbody>
            {branches.map((b) => (
              <tr key={b.id}>
                <td className="mono">{b.code}</td>
                <td>{b.name}</td>
                <td className="muted">{formatDateTime(b.createdAt)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </section>
  );
}

type CourseRow = { name: string; fee: string };

function NewProgramSection() {
  const queryClient = useQueryClient();
  const toast = useToast();
  const [name, setName] = useState('');
  const [courses, setCourses] = useState<CourseRow[]>([{ name: '', fee: '' }]);
  const [localError, setLocalError] = useState('');
  const guard = useSingleFlight();

  const create = useMutation({
    mutationFn: () =>
      api.createProgram({
        name: name.trim(),
        courses: courses.map((c) => ({ name: c.name.trim(), fee: parseWholeTaka(c.fee) ?? -1 })),
      }),
    onSuccess: (program) => {
      toast(`Program "${program.name}" created with ${program.courses.length} course(s).`);
      setName('');
      setCourses([{ name: '', fee: '' }]);
      queryClient.invalidateQueries({ queryKey: ['programs'] });
    },
  });

  function update(i: number, patch: Partial<CourseRow>) {
    setCourses((rows) => rows.map((r, idx) => (idx === i ? { ...r, ...patch } : r)));
  }

  function submit(e: FormEvent) {
    e.preventDefault();
    if (create.isPending) return;
    const badFee = courses.findIndex((c) => parseWholeTaka(c.fee) === null);
    if (badFee >= 0) {
      setLocalError(`Course ${badFee + 1}: enter the fee as a whole number of taka (e.g. 5000).`);
      return;
    }
    setLocalError('');
    guard((done) => create.mutate(undefined, { onSettled: done }));
  }

  return (
    <section className="card">
      <h2>New program</h2>
      <form onSubmit={submit}>
        <div className="field">
          <label htmlFor="program-name">Program name</label>
          <input
            id="program-name"
            value={name}
            onChange={(e) => setName(e.target.value)}
            placeholder="e.g. Web Development - Spring 2027 Batch"
          />
          <FieldError error={create.error} field="name" />
        </div>

        <div className="field">
          <label>Courses</label>
          {courses.map((c, i) => (
            <div key={i} className="course-row">
              <input
                aria-label={`Course ${i + 1} name`}
                placeholder="Course name"
                value={c.name}
                onChange={(e) => update(i, { name: e.target.value })}
              />
              <input
                aria-label={`Course ${i + 1} fee`}
                placeholder="Fee (Tk)"
                inputMode="numeric"
                value={c.fee}
                onChange={(e) => update(i, { fee: e.target.value })}
              />
              <button
                type="button"
                className="btn btn-ghost"
                onClick={() => setCourses((rows) => rows.filter((_, idx) => idx !== i))}
                disabled={courses.length === 1}
                aria-label={`Remove course ${i + 1}`}
              >
                ✕
              </button>
              <div className="course-row-errors">
                <FieldError error={create.error} field={`courses[${i}].name`} />
                <FieldError error={create.error} field={`courses[${i}].fee`} />
              </div>
            </div>
          ))}
          <FieldError error={create.error} field="courses" />
          <button
            type="button"
            className="btn btn-ghost"
            onClick={() => setCourses((r) => [...r, { name: '', fee: '' }])}
          >
            + Add course
          </button>
        </div>

        {localError && <div className="banner banner-error">{localError}</div>}
        <FormError error={create.error} />
        <button className="btn btn-primary" disabled={create.isPending || !name.trim()}>
          {create.isPending ? 'Creating…' : 'Create program'}
        </button>
      </form>
    </section>
  );
}

function ProgramsSection() {
  const programs = useQuery({ queryKey: ['programs'], queryFn: api.programs });

  return (
    <section className="card">
      <h2>Programs and course fees</h2>
      <p className="muted">
        A fee change applies to new admissions only. Students already admitted keep the fee they enrolled with.
      </p>
      {programs.isLoading ? (
        <Loading />
      ) : programs.error ? (
        <ErrorBanner error={programs.error} onRetry={() => programs.refetch()} />
      ) : programs.data!.length === 0 ? (
        <p className="muted">No programs yet.</p>
      ) : (
        programs.data!.map((p) => (
          <div key={p.id} className="program-block">
            <h3>{p.name}</h3>
            <table className="table">
              <thead>
                <tr>
                  <th>Course</th>
                  <th className="num">Current fee</th>
                  <th>Change fee</th>
                </tr>
              </thead>
              <tbody>
                {p.courses.map((c) => (
                  <CourseFeeRow key={c.id} course={c} />
                ))}
              </tbody>
            </table>
          </div>
        ))
      )}
    </section>
  );
}

function CourseFeeRow({ course }: { course: Course }) {
  const queryClient = useQueryClient();
  const toast = useToast();
  const [fee, setFee] = useState('');
  const [localError, setLocalError] = useState('');
  const guard = useSingleFlight();

  const save = useMutation({
    mutationFn: (value: number) => api.updateCourseFee(course.id, value),
    onSuccess: (updated) => {
      setFee('');
      toast(`${updated.name}: fee is now ${formatTaka(updated.fee)}.`);
      queryClient.invalidateQueries({ queryKey: ['programs'] });
    },
  });

  function submit(e: FormEvent) {
    e.preventDefault();
    const value = parseWholeTaka(fee);
    if (value === null) {
      setLocalError('Enter a whole number of taka.');
      return;
    }
    setLocalError('');
    guard((done) => save.mutate(value, { onSettled: done }));
  }

  return (
    <tr>
      <td>{course.name}</td>
      <td className="num">{formatTaka(course.fee)}</td>
      <td>
        <form onSubmit={submit} className="inline-form compact">
          <input
            aria-label={`New fee for ${course.name}`}
            inputMode="numeric"
            placeholder="New fee"
            value={fee}
            onChange={(e) => setFee(e.target.value)}
          />
          <button className="btn btn-small" disabled={save.isPending || !fee.trim()}>
            {save.isPending ? 'Saving…' : 'Save'}
          </button>
        </form>
        {localError && <div className="field-error">{localError}</div>}
        {save.error && <div className="field-error">{(save.error as Error).message}</div>}
      </td>
    </tr>
  );
}
