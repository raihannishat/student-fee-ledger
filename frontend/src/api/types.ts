/**
 * API types, generated from the backend's OpenAPI document (see schema.ts and `npm run api:types`),
 * so the UI and the API cannot drift apart silently: a changed response breaks the TypeScript build.
 */
import type { components } from './schema';

type Schemas = components['schemas'];

export type Branch = Schemas['BranchDto'];
export type Course = Schemas['CourseDto'];
export type Program = Schemas['ProgramDto'];
export type StudentListItem = Schemas['StudentListItemDto'];
export type StudentPage = Schemas['StudentListItemDtoPagedResult'];
export type StudentDetail = Schemas['StudentDetailDto'];
export type Payment = Schemas['PaymentDto'];
export type Reversal = Schemas['ReversalDto'];
export type PaymentResult = Schemas['PaymentResult'];
export type ReversalResult = Schemas['ReversalResult'];
export type CollectionReport = Schemas['CollectionReportDto'];
export type BranchDueReport = Schemas['BranchDueReportDto'];
export type Receipt = Schemas['ReceiptDto'];
export type ReceiptAudit = Schemas['ReceiptAuditDto'];

export type CreateProgramRequest = Schemas['CreateProgramRequest'];
export type CreateStudentRequest = Schemas['CreateStudentRequest'];
export type TakePaymentRequest = Schemas['TakePaymentRequest'];
export type ReversePaymentRequest = Schemas['ReversePaymentRequest'];
