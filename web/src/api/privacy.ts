import type { StatusTone } from "@/components/ui/StatusBadge";
import { deleteJson, downloadFile, getJson, patchJson, postJson, qs } from "./_client";

/**
 * The privacy rights — API client (GDPR_PLAN.md Phase 4).
 *
 * The person's side ("Your data", downloads, changing the email) and the
 * staff register. The server decides who may see and do what; every staff
 * view is audited there.
 */

export type PrivacyRequestType =
  | "access"
  | "portability"
  | "rectification"
  | "erasure"
  | "restriction"
  | "objection";

export type PrivacyRequestStatus = "open" | "completed" | "refused" | "withdrawn";
export type PrivacyChannel = "self_service" | "email" | "phone" | "post" | "in_person";
export type IdentityStatus = "unverified" | "verified" | "failed";
export type ExportFormat = "json" | "html";

export interface PrivacyRequest {
  id: string;
  type: PrivacyRequestType;
  channel: PrivacyChannel;
  details: string;
  receivedAt: string;
  dueAt: string;
  extendedAt: string | null;
  extensionReason: string;
  status: PrivacyRequestStatus;
  respondedAt: string | null;
  outcome: string;
  availableUntil: string | null;
  downloadedAt: string | null;
  /** A download is ready now. */
  downloadable: boolean;
}

export interface PrivacyOverview {
  email: string;
  pendingEmail: string | null;
  restrictedAt: string | null;
  objectedTo: string[];
  /** How the person proves it is them: their password, or a sign-in in the last few minutes. */
  confirm: "password" | "recent_sign_in";
  recentSignIn: boolean;
  requests: PrivacyRequest[];
}

export interface EmailChangeStarted {
  pendingEmail: string;
  /** Development only: the link the email carries. */
  devLink: string | null;
}

export const PRIVACY_TYPE_LABELS: Record<PrivacyRequestType, string> = {
  access: "A copy of your data",
  portability: "Your data to take elsewhere",
  rectification: "Correct something",
  erasure: "Delete the account",
  restriction: "Restrict use",
  objection: "Object to a use",
};

export const PRIVACY_STATUS_LABELS: Record<PrivacyRequestStatus, string> = {
  open: "Waiting for us",
  completed: "Answered",
  refused: "Refused",
  withdrawn: "Withdrawn",
};

export const PRIVACY_STATUS_TONES: Record<PrivacyRequestStatus, StatusTone> = {
  open: "pending",
  completed: "done",
  refused: "failed",
  withdrawn: "muted",
};

export const PRIVACY_CHANNEL_LABELS: Record<PrivacyChannel, string> = {
  self_service: "Their account",
  email: "Email",
  phone: "Phone",
  post: "Post",
  in_person: "In person",
};

export const IDENTITY_LABELS: Record<IdentityStatus, string> = {
  unverified: "Not checked yet",
  verified: "Verified",
  failed: "Could not verify",
};

/** The purposes on legitimate interest a person can object to (GDPR_PLAN.md B2). */
export const OBJECTABLE_PURPOSES: Record<string, string> = {
  P11: "Security, abuse prevention and rate limits",
  P12: "Error monitoring and reliability",
  P13: "Business activity log and staff audit",
  P14: "Admin business overview (leaderboards)",
};

// ── The person ───────────────────────────────────────────────────────────

export function getPrivacyOverview(): Promise<PrivacyOverview> {
  return getJson<PrivacyOverview>("/me/privacy");
}

export function createPrivacyRequest(
  type: Exclude<PrivacyRequestType, "erasure">,
  details?: string,
  password?: string,
): Promise<PrivacyRequest> {
  return postJson<PrivacyRequest>("/me/privacy-requests", {
    type,
    details: details || undefined,
    password: password || undefined,
  });
}

export function withdrawPrivacyRequest(id: string): Promise<PrivacyRequest> {
  return postJson<PrivacyRequest>(`/me/privacy-requests/${id}/withdraw`, {});
}

export function downloadMyData(id: string, format: ExportFormat): Promise<void> {
  return downloadFile(`/me/privacy-requests/${id}/download${qs({ format })}`, `leash-data.${format}`);
}

export function changeEmail(newEmail: string, password?: string): Promise<EmailChangeStarted> {
  return postJson<EmailChangeStarted>("/me/email", { newEmail, password: password || undefined });
}

export function cancelEmailChange(): Promise<void> {
  return deleteJson("/me/email/pending");
}

/** The emailed link. Anonymous: it may be opened on another device. */
export function confirmEmail(token: string): Promise<{ ok: boolean }> {
  return postJson<{ ok: boolean }>("/auth/email/confirm", { token });
}

// ── Staff ────────────────────────────────────────────────────────────────

export interface AdminPrivacyRequest {
  id: string;
  userId: string | null;
  userName: string | null;
  userEmail: string | null;
  contactEmail: string;
  type: PrivacyRequestType;
  channel: PrivacyChannel;
  details: string;
  receivedAt: string;
  identityStatus: IdentityStatus;
  dueAt: string;
  extendedAt: string | null;
  extensionReason: string;
  assignedTo: string | null;
  assignedName: string | null;
  status: PrivacyRequestStatus;
  respondedAt: string | null;
  outcome: string;
  availableUntil: string | null;
  downloadedAt: string | null;
  createdBy: string;
  overdue: boolean;
  restrictedAt: string | null;
  objectedTo: string[];
}

export interface AdminPrivacyPage {
  items: AdminPrivacyRequest[];
  total: number;
  openCount: number;
  overdueCount: number;
}

export type AdminPrivacyAction =
  | "verify_identity"
  | "identity_failed"
  | "assign"
  | "extend"
  | "complete"
  | "refuse"
  | "lift_restriction";

export function getPrivacyRegister(params: {
  status?: PrivacyRequestStatus;
  type?: PrivacyRequestType;
  userId?: string;
  page?: number;
  limit?: number;
}): Promise<AdminPrivacyPage> {
  return getJson<AdminPrivacyPage>(`/admin/privacy-requests${qs(params)}`);
}

export function getPrivacyRequest(id: string): Promise<AdminPrivacyRequest> {
  return getJson<AdminPrivacyRequest>(`/admin/privacy-requests/${id}`);
}

export function recordPrivacyRequest(body: {
  type: PrivacyRequestType;
  channel: Exclude<PrivacyChannel, "self_service">;
  userId?: string;
  contactEmail?: string;
  details?: string;
  receivedAt?: string;
}): Promise<AdminPrivacyRequest> {
  return postJson<AdminPrivacyRequest>("/admin/privacy-requests", body);
}

export function actOnPrivacyRequest(
  id: string,
  action: AdminPrivacyAction,
  extra: { reason?: string; outcome?: string; purpose?: string } = {},
): Promise<AdminPrivacyRequest> {
  return patchJson<AdminPrivacyRequest>(`/admin/privacy-requests/${id}`, { action, ...extra });
}

export function exportForRequest(id: string, format: ExportFormat): Promise<void> {
  return downloadFile(`/admin/privacy-requests/${id}/export${qs({ format })}`, `leash-data.${format}`);
}
