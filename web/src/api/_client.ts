/**
 * Shared fetch helper for the API client layer.
 *
 * Every function in src/api goes through here. Ported from the reference
 * project's lib/api/_client.ts with one change: the base URL.
 *
 * ── Where the API is ─────────────────────────────────────────────────
 *
 * public/config.js (`apiBaseUrl`) — in development and when deployed alike.
 * It is a plain file next to index.html, so a deployed copy can be edited on
 * the server without a rebuild. VITE_API_BASE_URL is the build-time fallback;
 * empty means "same origin as this page" (the API serving the SPA itself).
 *
 * The API must list this site in Cors:Origins. Different ports on one host
 * are same-site, so the Lax session cookie still travels; on different
 * domains, set Auth:CrossSiteCookie on the API as well — see deploy/README.md.
 */

declare global {
  interface Window {
    LEASH_CONFIG?: { apiBaseUrl?: string; stripePublishableKey?: string };
  }
}

export const BASE = (
  window.LEASH_CONFIG?.apiBaseUrl ||
  import.meta.env.VITE_API_BASE_URL ||
  ""
).replace(/\/$/, "");

/** Every endpoint lives under /api/v1 — see BUILD_PLAN.md §8a. */
export const API_PREFIX = "/api/v1";

/**
 * One refused field of a 400: the JSON path of the field, the message for the
 * person, a code from the server's published list (`/config` →
 * `rules.issueCodes`: `required`, `too_long`, `out_of_range`, `invalid_type`…)
 * and, where the rule has them, its numbers (`{ min: 1, max: 400 }`).
 * VALIDATION_PLAN.md V1.
 */
export type ApiIssue = {
  path: string;
  message: string;
  code: string;
  params?: Record<string, unknown>;
};

/**
 * A failed request, carrying the server's own message and status.
 *
 * `issues` is populated on a 400 from the validation filter; `details` carries
 * the structured extras some endpoints attach to a 409 or 502 (the re-quoted
 * cart, the product that sold out, the order whose payment could not start).
 * Every 409's `details.code` says which refusal it is (`/config` →
 * `rules.conflictCodes`). Both are part of the error envelope contract — see
 * REQUIREMENTS.md §2.1.
 */
export class ApiError extends Error {
  status: number;
  issues?: ApiIssue[];
  details?: Record<string, unknown>;

  constructor(
    message: string,
    status: number,
    issues?: ApiIssue[],
    details?: Record<string, unknown>,
  ) {
    super(message);
    this.name = "ApiError";
    this.status = status;
    this.issues = issues;
    this.details = details;
  }
}

/**
 * Asks a write to check its body and save nothing (VALIDATION_PLAN.md V4):
 * `204` if it would pass, else the very 400 or 409 the write would give. See
 * `checkJson`.
 */
const VALIDATE_ONLY = "X-Leash-Validate-Only";

async function request<T>(
  method: string,
  path: string,
  body?: unknown,
  validateOnly = false,
): Promise<T> {
  const headers: Record<string, string> = {};
  if (body !== undefined) headers["Content-Type"] = "application/json";
  if (validateOnly) headers[VALIDATE_ONLY] = "true";
  const res = await fetch(`${BASE}${API_PREFIX}${path}`, {
    method,
    headers,
    body: body !== undefined ? JSON.stringify(body) : undefined,
    cache: "no-store",
    // Sends the session cookie when the API is on another address. On the
    // same address it behaves exactly like the default.
    credentials: "include",
  });

  if (!res.ok) throw await failure(res);

  if (res.status === 204) return undefined as T;
  return (await res.json()) as T;
}

/** The error envelope of a failed response, as an ApiError. */
async function failure(res: Response): Promise<ApiError> {
  let message = `Request failed (${res.status})`;
  let issues: ApiIssue[] | undefined;
  let details: Record<string, unknown> | undefined;
  try {
    const data = await res.json();
    if (data?.error) message = data.error;
    if (Array.isArray(data?.issues)) issues = data.issues;
    // Anything beyond error/issues is an endpoint-specific extra.
    const { error: _e, issues: _i, ...rest } = data ?? {};
    if (Object.keys(rest).length > 0) details = rest;
  } catch {
    /* non-JSON error body */
  }
  // New terms not accepted yet (GDPR_PLAN.md Phase 2): the update prompt
  // (LegalUpdatePrompt) opens wherever the person is, and the page still gets
  // its error to show.
  if (res.status === 409 && details?.code === "terms_required") {
    window.dispatchEvent(new Event("leash:terms-required"));
  }
  return new ApiError(message, res.status, issues, details);
}

/**
 * GET a file and hand it to the browser as a download, under the name the
 * server gave it. Fetched rather than linked so a refusal (an expired
 * download) arrives as an ApiError the page can explain.
 */
export async function downloadFile(path: string, fallbackName: string): Promise<void> {
  const res = await fetch(`${BASE}${API_PREFIX}${path}`, { cache: "no-store", credentials: "include" });
  if (!res.ok) throw await failure(res);

  const disposition = res.headers.get("Content-Disposition") ?? "";
  const name =
    /filename\*=UTF-8''([^;]+)/i.exec(disposition)?.[1] ??
    /filename="?([^";]+)"?/i.exec(disposition)?.[1] ??
    fallbackName;

  const url = URL.createObjectURL(await res.blob());
  try {
    const a = document.createElement("a");
    a.href = url;
    a.download = decodeURIComponent(name);
    document.body.appendChild(a);
    a.click();
    a.remove();
  } finally {
    // After the click has been handled; revoking at once can cancel it in some browsers.
    setTimeout(() => URL.revokeObjectURL(url), 1000);
  }
}

/** GET returning the parsed body (whatever it is, including null). */
export function getJson<T>(path: string): Promise<T> {
  return request<T>("GET", path);
}

/** GET that maps a 404 to `null` (for "detail or null" endpoints). */
export async function getJsonOrNull<T>(path: string): Promise<T | null> {
  try {
    return await request<T>("GET", path);
  } catch (e) {
    if (e instanceof ApiError && e.status === 404) return null;
    throw e;
  }
}

export function postJson<T>(path: string, body: unknown): Promise<T> {
  return request<T>("POST", path, body);
}

export function patchJson<T>(path: string, body: unknown): Promise<T> {
  return request<T>("PATCH", path, body);
}

export function putJson<T>(path: string, body: unknown): Promise<T> {
  return request<T>("PUT", path, body);
}

/**
 * Send a write as a check only: the server runs the write's rules and saves
 * nothing. Resolves when it would pass; throws the `ApiError` the write would
 * (a 400's `issues`, a 409's `details.code`). Every write checks its body's
 * shape this way; `POST /bookings`, `/appointments` and the two guest writes
 * check their database rules too (lead time, open hours, what is offered).
 * For a multi-step form, before the step that sends.
 */
export function checkJson(method: "POST" | "PUT" | "PATCH", path: string, body: unknown): Promise<void> {
  return request<void>(method, path, body, true);
}

/** DELETE, for endpoints that answer 204 (or whose answer the caller ignores). */
export function deleteJson(path: string, body?: unknown): Promise<void> {
  return request<void>("DELETE", path, body);
}

/** Build a query string from defined params only. */
export function qs(params: Record<string, unknown>): string {
  const entries = Object.entries(params).filter(
    ([, v]) => v !== undefined && v !== null && v !== "",
  );
  if (entries.length === 0) return "";
  const sp = new URLSearchParams();
  for (const [k, v] of entries) sp.set(k, String(v));
  return `?${sp.toString()}`;
}
