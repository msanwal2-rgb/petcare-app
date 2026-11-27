/**
 * Browser crash reporting (STATUS §3-MON, Phase 2; owner, 2026-11-28).
 *
 * Three ways in: the route error page (a component threw while rendering —
 * React Router catches it), `window.onerror` (a handler or timer threw), and
 * `unhandledrejection` (a promise failed and nothing caught it). Each goes to
 * `reportError`, which sends at most ten distinct errors per page load.
 *
 * Not reported, because they are not bugs in this app or are already
 * recorded elsewhere: an `ApiError` (the API's own request log has the call),
 * a network failure (offline is not a bug), an aborted fetch, the browser's
 * ResizeObserver loop notice, an opaque "Script error." from another origin,
 * and anything thrown from a browser extension.
 *
 * Nothing about the user is added here; the page is sent with its query, and
 * the API redacts secret-looking parameters and scrubs the text.
 */
import { ApiError } from "@/api/_client";
import { reportClientError } from "@/api/clientErrors";

const MAX_PER_PAGE_LOAD = 10;
let sent = 0;
const seen = new Set<string>();

interface Normalised {
  name: string;
  message: string;
  stack: string;
}

function normalise(error: unknown): Normalised {
  if (error instanceof Error) {
    return { name: error.name || "Error", message: error.message || String(error), stack: error.stack ?? "" };
  }
  if (typeof error === "string") return { name: "Error", message: error, stack: "" };
  try {
    return { name: "Error", message: JSON.stringify(error) ?? String(error), stack: "" };
  } catch {
    return { name: "Error", message: String(error), stack: "" };
  }
}

function ignorable(error: unknown, e: Normalised): boolean {
  if (error instanceof ApiError) return true;
  if (e.name === "AbortError") return true;
  if (/^(Failed to fetch|NetworkError|Load failed)/.test(e.message)) return true;
  if (e.message.startsWith("ResizeObserver loop")) return true;
  if (e.message === "Script error." && !e.stack) return true;
  if (/(chrome|moz|safari(-web)?)-extension:\/\//.test(e.stack)) return true;
  return false;
}

export function reportError(error: unknown, componentStack?: string): void {
  if (sent >= MAX_PER_PAGE_LOAD) return;

  const e = normalise(error);
  if (ignorable(error, e)) return;

  // React's StrictMode runs effects twice in development, and a crash in a
  // render loop repeats: the same error is reported once.
  const key = `${e.name}|${e.message}|${e.stack.split("\n")[1] ?? ""}`;
  if (seen.has(key)) return;
  seen.add(key);
  sent += 1;

  reportClientError({
    name: e.name,
    message: e.message,
    stack: e.stack,
    componentStack,
    page: window.location.pathname + window.location.search,
  });
}

let installed = false;

/** Listen for errors nothing else caught. Called once, from main.tsx. */
export function installErrorReporting(): void {
  if (installed) return;
  installed = true;

  window.addEventListener("error", (event) => {
    // A failed <img> or <script> load also fires "error", with no error object.
    if (!event.error && !event.message) return;
    reportError(event.error ?? event.message);
  });

  window.addEventListener("unhandledrejection", (event) => {
    reportError(event.reason);
  });
}
