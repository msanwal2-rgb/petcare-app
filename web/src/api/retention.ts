import type { StatusTone } from "@/components/ui/StatusBadge";
import { getJson } from "./_client";

/**
 * Retention — API client (GDPR_PLAN.md Phase 5). Read only: the job runs on
 * the server every 6 hours, and nothing here can start, stop or change it.
 */

export interface RetentionRule {
  name: string;
  what: string;
  period: string;
  /** The decision that set the period (GDPR_PLAN.md Part B). */
  decision: string;
  decisionOpen: boolean;
}

export type RetentionRunStatus = "running" | "completed" | "failed";

export interface RetentionRun {
  id: string;
  startedAt: string;
  finishedAt: string | null;
  status: RetentionRunStatus;
  /** Rows each rule changed, by rule name. */
  counts: Record<string, number>;
  /** Rule names and error types only. */
  error: string | null;
}

export interface RetentionOverview {
  rules: RetentionRule[];
  runs: RetentionRun[];
  register: { enabled: boolean; entries: number; financeHolds: number; providerPending: number };
  /** Erased accounts a restored backup brought back. Anything but 0 means a restore was not reconciled. */
  accountsBack: number;
}

export const RETENTION_RUN_LABELS: Record<RetentionRunStatus, string> = {
  running: "Running",
  completed: "Completed",
  failed: "Some rules failed",
};

export const RETENTION_RUN_TONES: Record<RetentionRunStatus, StatusTone> = {
  running: "progress",
  completed: "done",
  failed: "failed",
};

export function getRetention(): Promise<RetentionOverview> {
  return getJson<RetentionOverview>("/admin/retention");
}
