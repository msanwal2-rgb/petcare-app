/**
 * POST /client-errors — the web app reporting its own crash (STATUS §3-MON,
 * Phase 2). Fire and forget: `keepalive`, so a report sent as the page
 * unloads still arrives; never throws, never awaited, never retried. The API
 * rate-limits, validates and scrubs it.
 */
import { API_PREFIX, BASE } from "./_client";

export interface ClientErrorReport {
  message: string;
  name?: string;
  stack?: string;
  componentStack?: string;
  /** The page, a path on this site with its query. */
  page: string;
}

const cut = (value: string | undefined, max: number) =>
  value === undefined ? undefined : value.length > max ? value.slice(0, max) : value;

export function reportClientError(report: ClientErrorReport): void {
  try {
    void fetch(`${BASE}${API_PREFIX}/client-errors`, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      // Kept well under keepalive's 64 KB.
      body: JSON.stringify({
        message: cut(report.message, 2_000),
        name: cut(report.name, 200),
        stack: cut(report.stack, 8_000),
        componentStack: cut(report.componentStack, 4_000),
        page: cut(report.page, 1_000),
      }),
      credentials: "include",
      keepalive: true,
    }).catch(() => {
      /* nowhere to report a failed report */
    });
  } catch {
    /* the reporter must never be the next crash */
  }
}
