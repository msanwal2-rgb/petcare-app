/**
 * The admin monitoring area (STATUS §3-MON) — admin only; the API checks the
 * role on every call and answers 403 otherwise.
 */
import { getJson, qs } from "./_client";

export const API_SOURCES = ["web", "ios", "android", "mobile", "unknown"] as const;
export type ApiSource = (typeof API_SOURCES)[number];

export const HTTP_METHODS = ["GET", "POST", "PUT", "PATCH", "DELETE"] as const;

export interface MonitoringUser {
  id: string;
  name: string;
  email: string;
}

/** One API call. Never a body, a cookie or an Authorization header; secret query values arrive as "[redacted]". */
export interface ApiRequestRow {
  id: number;
  occurredAt: string;
  method: string;
  /** The route template, e.g. /api/v1/pets/{id}; empty when nothing matched. */
  route: string;
  path: string;
  query: string;
  status: number;
  durationMs: number;
  requestBytes: number | null;
  responseBytes: number | null;
  user: MonitoringUser | null;
  ip: string | null;
  userAgent: string;
  source: ApiSource;
  appVersion: string;
  requestId: string;
}

export interface ApiRequestPage {
  items: ApiRequestRow[];
  nextCursor: string | null;
  /** Counted no further than 10,000 — see totalCapped. */
  total: number;
  totalCapped: boolean;
}

export interface ApiRequestFilters {
  from?: string;
  to?: string;
  status?: number;
  statusClass?: number;
  failed?: boolean;
  method?: string;
  route?: string;
  userId?: string;
  ip?: string;
  source?: string;
  minDurationMs?: number;
  cursor?: string | null;
  limit?: number;
}

/** GET /admin/monitoring/requests -> the request log, newest first. */
export function getApiRequests(filters: ApiRequestFilters): Promise<ApiRequestPage> {
  return getJson<ApiRequestPage>(`/admin/monitoring/requests${qs({ ...filters })}`);
}

export interface ApiSeriesPoint {
  at: string;
  /** 1xx–3xx. */
  ok: number;
  clientErrors: number;
  serverErrors: number;
  total: number;
  avgMs: number | null;
  /** Estimated: the upper bound of the duration bucket where 95% of requests are reached. */
  p95Ms: number | null;
}

export interface ApiSummary {
  requests: number;
  ok: number;
  clientErrors: number;
  serverErrors: number;
  successRate: number | null;
  avgMs: number | null;
  p95Ms: number | null;
}

export interface ApiSeries {
  bucket: "5m" | "1h" | "1d";
  from: string;
  to: string;
  points: ApiSeriesPoint[];
  summary: ApiSummary;
  /** The same span immediately before. */
  previous: ApiSummary;
  /** Calls this API server could not record since it started. */
  droppedByThisServer: number;
}

export interface ApiStatsFilters {
  from?: string;
  to?: string;
  source?: string;
}

/** GET /admin/monitoring/api-series -> the success and failure charts. */
export function getApiSeries(filters: ApiStatsFilters): Promise<ApiSeries> {
  return getJson<ApiSeries>(`/admin/monitoring/api-series${qs({ ...filters })}`);
}

export interface ApiRouteStat {
  method: string;
  route: string;
  requests: number;
  clientErrors: number;
  serverErrors: number;
  avgMs: number | null;
  p95Ms: number | null;
  maxMs: number;
}

/** GET /admin/monitoring/api-routes -> the 50 busiest routes. */
export function getApiRoutes(filters: ApiStatsFilters): Promise<{ items: ApiRouteStat[] }> {
  return getJson<{ items: ApiRouteStat[] }>(`/admin/monitoring/api-routes${qs({ ...filters })}`);
}
