import { NavLink, Navigate, Route, Routes } from 'react-router-dom';
import { useBranch } from './lib/branch';
import { ErrorBoundary } from './components/feedback';
import SetupPage from './pages/SetupPage';
import AdmissionPage from './pages/AdmissionPage';
import StudentsPage from './pages/StudentsPage';
import StudentDetailPage from './pages/StudentDetailPage';
import CollectionsPage from './pages/CollectionsPage';
import DueReportPage from './pages/DueReportPage';
import ReceiptPage from './pages/ReceiptPage';
import ReceiptAuditPage from './pages/ReceiptAuditPage';

function BranchPicker() {
  const { branches, branch, setBranchId, isLoading, error } = useBranch();
  if (error) return <span className="header-warning">Branches could not be loaded</span>;
  return (
    <label className="branch-picker">
      <span>Branch</span>
      <select
        value={branch?.id ?? ''}
        onChange={(e) => setBranchId(e.target.value)}
        disabled={isLoading || branches.length === 0}
        aria-label="Your branch"
      >
        <option value="">{branches.length === 0 && !isLoading ? 'No branches yet' : 'Select your branch'}</option>
        {branches.map((b) => (
          <option key={b.id} value={b.id}>
            {b.name} ({b.code})
          </option>
        ))}
      </select>
    </label>
  );
}

export default function App() {
  return (
    <>
      <header className="header">
        <div className="header-inner">
          <div className="brand">Fee Ledger</div>
          <nav className="nav">
            <NavLink to="/students">Students</NavLink>
            <NavLink to="/admission">Admission</NavLink>
            <NavLink to="/collections">Daily collection</NavLink>
            <NavLink to="/dues">Due report</NavLink>
            <NavLink to="/audit">Receipt audit</NavLink>
            <NavLink to="/setup">Setup</NavLink>
          </nav>
          <BranchPicker />
        </div>
      </header>
      <main>
        <ErrorBoundary>
          <Routes>
            <Route path="/" element={<Navigate to="/students" replace />} />
            <Route path="/setup" element={<SetupPage />} />
            <Route path="/admission" element={<AdmissionPage />} />
            <Route path="/students" element={<StudentsPage />} />
            <Route path="/students/:studentId" element={<StudentDetailPage />} />
            <Route path="/collections" element={<CollectionsPage />} />
            <Route path="/dues" element={<DueReportPage />} />
            <Route path="/receipts/:paymentId" element={<ReceiptPage />} />
            <Route path="/audit" element={<ReceiptAuditPage />} />
            <Route path="*" element={<div className="page">Page not found.</div>} />
          </Routes>
        </ErrorBoundary>
      </main>
    </>
  );
}
