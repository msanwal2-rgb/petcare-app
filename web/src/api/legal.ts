import type { StatusTone } from "@/components/ui/StatusBadge";
import { deleteJson, getJson, patchJson, postJson, putJson, qs } from "./_client";

/**
 * Notices, acceptances and consents — API client (GDPR_PLAN.md Phase 2).
 *
 * Public: the published documents. The person: what they still owe (the
 * update prompt) and their consents. Staff: drafts, publishing, who has not
 * accepted. The server decides every rule; nothing here is trusted.
 */

export type LegalKind = "terms" | "privacy_notice" | "cookie_policy";
export type LegalReview = "pending" | "approved";
/** draft is stored; scheduled, current and superseded are worked out from the dates. */
export type LegalStatus = "draft" | "scheduled" | "current" | "superseded";

export const LEGAL_KIND_LABELS: Record<LegalKind, string> = {
  terms: "Terms of service",
  privacy_notice: "Privacy notice",
  cookie_policy: "Cookie policy",
};

/** The public page of each kind. */
export const LEGAL_KIND_PATHS: Record<LegalKind, string> = {
  terms: "/legal/terms",
  privacy_notice: "/legal/privacy",
  cookie_policy: "/legal/cookies",
};

export const LEGAL_STATUS_LABELS: Record<LegalStatus, string> = {
  draft: "Draft",
  scheduled: "Scheduled",
  current: "In effect",
  superseded: "Superseded",
};

export const LEGAL_STATUS_TONES: Record<LegalStatus, StatusTone> = {
  draft: "pending",
  scheduled: "active",
  current: "progress",
  superseded: "muted",
};

export interface LegalDocumentSummary {
  id: string;
  kind: LegalKind;
  language: string;
  version: number;
  title: string;
  status: LegalStatus;
  legalReview: LegalReview;
  materialChange: boolean;
  changeSummary: string;
  effectiveAt: string;
  publishedAt: string;
}

export interface LegalDocument extends LegalDocumentSummary {
  /** Markdown. */
  body: string;
}

export interface CurrentLegal {
  terms: LegalDocumentSummary | null;
  privacyNotice: LegalDocumentSummary | null;
  cookiePolicy: LegalDocumentSummary | null;
  minimumAge: number;
  /** What a version still pending legal review is marked with. */
  pendingReviewBanner: string;
}

/** What signup, Google sign-up and a guest booking send. Neither part is consent. */
export interface LegalAgreement {
  termsId: string | null;
  noticeId: string | null;
  ageConfirmed: boolean;
}

export interface PendingLegal {
  kind: LegalKind;
  action: "accept" | "acknowledge";
  documentId: string;
  version: number;
  title: string;
  legalReview: LegalReview;
  changeSummary: string;
  /** They accepted (acknowledged) an earlier version. */
  isUpdate: boolean;
  needsAgeConfirmation: boolean;
}

export interface TermsAcceptance {
  documentId: string;
  kind: LegalKind;
  version: number;
  title: string;
  acceptedAt: string;
  source: string;
  confirmedMinimumAge: number | null;
}

export interface NoticeAcknowledgement {
  documentId: string;
  version: number;
  title: string;
  shownAt: string;
  acknowledgedAt: string;
  source: string;
}

export interface LegalStatusResponse {
  pending: PendingLegal[];
  minimumAge: number;
  acceptances: TermsAcceptance[];
  acknowledgements: NoticeAcknowledgement[];
}

export interface ConsentRecord {
  id: string;
  purpose: string;
  noticeVersion: number | null;
  grantedAt: string;
  source: string;
  withdrawnAt: string | null;
  withdrawalSource: string | null;
}

export interface ConsentPurpose {
  key: string;
  purposeId: string;
  name: string;
  description: string;
  /** Leash asks for it. Withdrawing works either way. */
  offered: boolean;
  granted: boolean;
  grantedAt: string | null;
}

export interface Consents {
  purposes: ConsentPurpose[];
  history: ConsentRecord[];
}

export const LEGAL_SOURCE_LABELS: Record<string, string> = {
  signup: "Signing up",
  google_signup: "Signing up with Google",
  guest_booking: "Booking as a guest",
  update_prompt: "When the document changed",
  your_data: "Your data",
};

// ── Public ────────────────────────────────────────────────────────────────

export function getCurrentLegal(): Promise<CurrentLegal> {
  return getJson<CurrentLegal>("/legal/current");
}

export function getLegalDocument(kind: LegalKind, version?: number): Promise<LegalDocument> {
  return getJson<LegalDocument>(`/legal/${kind}${qs({ version })}`);
}

export function getLegalVersions(kind: LegalKind): Promise<LegalDocumentSummary[]> {
  return getJson<LegalDocumentSummary[]>(`/legal/${kind}/versions`);
}

// ── The person ───────────────────────────────────────────────────────────

export function getMyLegal(): Promise<LegalStatusResponse> {
  return getJson<LegalStatusResponse>("/me/legal");
}

export function respondLegal(input: {
  termsId?: string;
  noticeId?: string;
  ageConfirmed?: boolean;
}): Promise<LegalStatusResponse> {
  return postJson<LegalStatusResponse>("/me/legal", input);
}

export function getConsents(): Promise<Consents> {
  return getJson<Consents>("/me/consents");
}

export function setConsent(purpose: string, granted: boolean): Promise<Consents> {
  return putJson<Consents>(`/me/consents/${encodeURIComponent(purpose)}`, { granted });
}

/**
 * Fired by the API client when a request was refused because the terms
 * changed (409 <c>terms_required</c>); the update prompt listens for it.
 */
export const TERMS_REQUIRED_EVENT = "leash:terms-required";

// ── Staff ────────────────────────────────────────────────────────────────

export interface AdminLegalRow {
  id: string;
  kind: LegalKind;
  language: string;
  version: number | null;
  title: string;
  status: LegalStatus;
  legalReview: LegalReview;
  approvalReference: string;
  materialChange: boolean;
  changeSummary: string;
  effectiveAt: string | null;
  createdAt: string;
  createdByName: string | null;
  updatedAt: string;
  publishedAt: string | null;
  publishedByName: string | null;
  /** Acceptances (terms) or acknowledgements (notice) of this version. */
  recorded: number;
}

export interface AdminLegalDocument {
  document: AdminLegalRow;
  body: string;
}

export interface LegalOutstanding {
  kind: LegalKind;
  requiredVersion: number | null;
  outstanding: number;
}

export interface AdminLegalOverview {
  documents: AdminLegalRow[];
  outstanding: LegalOutstanding[];
  minimumAge: number;
  minimumAgeByCountry: Record<string, number>;
  language: string;
  consentPurposes: ConsentPurpose[];
}

export interface AdminLegalOutstandingPage {
  kind: LegalKind;
  requiredVersion: number | null;
  total: number;
  users: { userId: string; name: string; createdAt: string; lastLoginAt: string | null }[];
}

export interface AdminUserLegal {
  acceptances: TermsAcceptance[];
  acknowledgements: NoticeAcknowledgement[];
  consents: ConsentRecord[];
}

export function getAdminLegal(): Promise<AdminLegalOverview> {
  return getJson<AdminLegalOverview>("/admin/legal");
}

export function getAdminLegalDocument(id: string): Promise<AdminLegalDocument> {
  return getJson<AdminLegalDocument>(`/admin/legal/${encodeURIComponent(id)}`);
}

export function getLegalOutstanding(kind: LegalKind, offset = 0, limit = 50): Promise<AdminLegalOutstandingPage> {
  return getJson<AdminLegalOutstandingPage>(`/admin/legal/outstanding${qs({ kind, offset, limit })}`);
}

export function createLegalDraft(input: {
  kind: LegalKind;
  title?: string;
  body?: string;
  fromRepositoryDraft?: boolean;
}): Promise<AdminLegalDocument> {
  return postJson<AdminLegalDocument>("/admin/legal", input);
}

export function updateLegalDraft(
  id: string,
  input: { title?: string; body?: string; changeSummary?: string },
): Promise<AdminLegalDocument> {
  return patchJson<AdminLegalDocument>(`/admin/legal/${encodeURIComponent(id)}`, input);
}

export function deleteLegalDraft(id: string): Promise<void> {
  return deleteJson(`/admin/legal/${encodeURIComponent(id)}`);
}

export function publishLegal(
  id: string,
  input: {
    legalReview: LegalReview;
    approvalReference?: string;
    materialChange: boolean;
    changeSummary?: string;
    effectiveAt?: string;
  },
): Promise<AdminLegalDocument> {
  return postJson<AdminLegalDocument>(`/admin/legal/${encodeURIComponent(id)}/publish`, input);
}

export function getAdminUserLegal(userId: string): Promise<AdminUserLegal> {
  return getJson<AdminUserLegal>(`/admin/users/${encodeURIComponent(userId)}/legal`);
}
