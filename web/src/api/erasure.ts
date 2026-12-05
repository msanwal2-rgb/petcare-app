import { ApiError, getJson, postJson } from "./_client";

/**
 * Deleting one's own account — API client (GDPR_PLAN.md Phase 3).
 *
 * The server decides everything: what is in the way, whether the password is
 * right, and what is deleted. This file only carries the answers.
 */

/** Something that has to finish, or be cancelled, before the account can go. */
export interface ErasureBlocker {
  kind: "booking" | "appointment" | "order" | "subscription" | "application" | "refund";
  count: number;
  message: string;
}

export interface ErasureStep {
  step: string;
  position: number;
  status: "pending" | "done";
  rowsDone: number;
  attempts: number;
  lastError: string | null;
  doneAt: string | null;
}

export type ErasureJobStatus =
  | "scheduled"
  | "running"
  | "pending_external"
  | "completed"
  | "cancelled"
  | "failed";

export interface ErasureJob {
  id: string;
  userId: string;
  source: "self" | "admin" | "retention" | "restore";
  status: ErasureJobStatus;
  requestedAt: string;
  dueAt: string;
  completedAt: string | null;
  cancelledAt: string | null;
  lastError: string | null;
  steps: ErasureStep[];
}

export interface ErasureOverview {
  blockers: ErasureBlocker[];
  /** How the person proves it is them: their password, or a sign-in in the last few minutes. */
  confirm: "password" | "recent_sign_in";
  recentSignIn: boolean;
}

export type ErasureWhen = "now" | "in_7_days";

export interface ErasureAccepted {
  job: ErasureJob;
  /** Development only: the cancel link the email carries. */
  devLink: string | null;
}

export function getErasureOverview(): Promise<ErasureOverview> {
  return getJson<ErasureOverview>("/me/erasure");
}

export function requestErasure(when: ErasureWhen, password?: string): Promise<ErasureAccepted> {
  return postJson<ErasureAccepted>("/me/erasure", { when, password: password || undefined });
}

/** The emailed link. Anonymous: the account cannot sign in while its deletion is scheduled. */
export function cancelErasure(token: string): Promise<{ ok: boolean }> {
  return postJson<{ ok: boolean }>("/auth/erasure/cancel", { token });
}

/** The blockers a 409 carries, or none. */
export function blockersOf(e: unknown): ErasureBlocker[] {
  if (!(e instanceof ApiError) || e.status !== 409) return [];
  const blockers = e.details?.blockers;
  return Array.isArray(blockers) ? (blockers as ErasureBlocker[]) : [];
}

export const ERASURE_STATUS_LABELS: Record<ErasureJobStatus, string> = {
  scheduled: "Scheduled",
  running: "In progress",
  pending_external: "Waiting on the payment provider or email",
  completed: "Completed",
  cancelled: "Cancelled",
  failed: "Failed — needs attention",
};

/** Who asked for the deletion, as the console says it. */
export const ERASURE_SOURCE_LABELS: Record<ErasureJob["source"], string> = {
  self: "The person",
  admin: "Staff",
  retention: "The retention rules (unused or unclaimed account)",
  restore: "Replayed after a backup was restored",
};
