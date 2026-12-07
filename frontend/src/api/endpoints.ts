import { request } from './client';
import type {
  Branch,
  BranchDueReport,
  CollectionReport,
  Course,
  PaymentResult,
  Program,
  Receipt,
  ReceiptAudit,
  ReversalResult,
  StudentDetail,
  StudentPage,
} from './types';

export const api = {
  branches: () => request<Branch[]>('/branches'),
  createBranch: (name: string) => request<Branch>('/branches', { method: 'POST', body: { name } }),

  programs: () => request<Program[]>('/programs'),
  createProgram: (body: { name: string; courses: { name: string; fee: number }[] }) =>
    request<Program>('/programs', { method: 'POST', body }),
  updateCourseFee: (courseId: string, fee: number) =>
    request<Course>(`/courses/${courseId}`, { method: 'PATCH', body: { fee } }),

  students: (search: string, page: number, pageSize: number) => {
    const params = new URLSearchParams({ page: String(page), pageSize: String(pageSize) });
    if (search.trim()) params.set('search', search.trim());
    return request<StudentPage>(`/students?${params}`);
  },
  student: (id: string) => request<StudentDetail>(`/students/${id}`),
  createStudent: (body: {
    name: string;
    mobile: string;
    branchId: string;
    programId: string;
    courseIds: string[];
    discountPercent: number;
  }) => request<StudentDetail>('/students', { method: 'POST', body }),

  takePayment: (
    studentId: string,
    body: { branchId: string; amount: number; receivedAt?: string },
    idempotencyKey: string,
  ) => request<PaymentResult>(`/students/${studentId}/payments`, { method: 'POST', body, idempotencyKey }),

  reversePayment: (paymentId: string, body: { reason: string; branchId?: string }, idempotencyKey: string) =>
    request<ReversalResult>(`/payments/${paymentId}/reversal`, { method: 'POST', body, idempotencyKey }),

  collections: (branchId: string, date: string) =>
    request<CollectionReport>(`/branches/${branchId}/collections?date=${date}`),
  dues: (branchId: string) => request<BranchDueReport>(`/branches/${branchId}/dues`),
  receipt: (paymentId: string) => request<Receipt>(`/payments/${paymentId}`),
  receiptAudit: () => request<ReceiptAudit>('/receipts/audit'),
};
