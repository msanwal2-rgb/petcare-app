import type { FieldValues, Path, UseFormSetError } from "react-hook-form";
import { ApiError } from "@/api/_client";

/**
 * The server's refusals, shown where they belong (VALIDATION_PLAN.md V6).
 *
 * The API owns every rule. A form here only checks that required fields are
 * filled in, so nobody waits for a round trip to learn that; everything else
 * (lengths, ranges, formats, dates, what a provider offers) is the server's,
 * and its 400 names the field: `{ path: "vetContact.name", message, code }`.
 * These helpers put each message under its field, and say whatever is left
 * in words rather than "Validation failed".
 *
 * A mobile app does the same with the same `path`s; nothing here is a rule.
 */

/**
 * Server path → form field, for fields named differently on the form
 * (`"vetContact.name": "vetName"`). Paths not listed match a field of the same
 * name, then their parent: `allergies[3]` lands on `allergies`,
 * `address.city` on `address` if there is no `address.city`.
 */
export type FieldMap = Record<string, string>;

/** The form field `path` belongs to, or null. */
function fieldFor(path: string, fields: ReadonlySet<string>, map: FieldMap): string | null {
  let p = path;
  for (;;) {
    if (p in map) return map[p];
    if (fields.has(p)) return p;
    const parent = p.replace(/(\[\d+\]|\.[^.[\]]+)$/, "");
    if (parent === p || parent === "") return null;
    p = parent;
  }
}

export interface ServerProblems {
  /** One message per field the form shows, the first the server gave. */
  fields: Record<string, string>;
  /** What could not be put on a field, in words; null when nothing is left. */
  other: string | null;
}

/**
 * A failed write's problems, split between the form's `fields` and the rest.
 * A 409 or any other refusal is all "rest": its message is the server's.
 */
export function serverProblems(
  error: unknown,
  fields: readonly string[],
  map: FieldMap = {},
): ServerProblems {
  if (!(error instanceof ApiError) || !error.issues?.length) {
    return { fields: {}, other: errorMessage(error) };
  }
  const known = new Set(fields);
  const placed: Record<string, string> = {};
  const rest: string[] = [];
  for (const issue of error.issues) {
    const field = fieldFor(issue.path, known, map);
    if (field === null) rest.push(issue.message);
    else if (!(field in placed)) placed[field] = issue.message;
  }
  return { fields: placed, other: rest.length > 0 ? sentences(rest) : null };
}

/**
 * Put a failed write's 400 issues on a react-hook-form form, focusing the
 * first. Returns what is left for a toast, or null when every problem is on
 * a field (or the error was not a refusal at all — see `errorMessage`).
 */
export function applyServerIssues<T extends FieldValues>(
  error: unknown,
  setError: UseFormSetError<T>,
  fields: readonly Path<T>[],
  map: FieldMap = {},
): string | null {
  const { fields: placed, other } = serverProblems(error, fields, map);
  let first = true;
  for (const [name, message] of Object.entries(placed)) {
    setError(name as Path<T>, { type: "server", message }, { shouldFocus: first });
    first = false;
  }
  return other;
}

/**
 * The words for a failed request, for a toast or an alert: a 400's own
 * messages rather than "Validation failed", a refusal's message, or
 * `fallback` when the request never got an answer.
 */
export function errorMessage(error: unknown, fallback = "Please try again."): string {
  if (error instanceof ApiError) {
    return error.issues?.length ? sentences(error.issues.map((i) => i.message)) : error.message;
  }
  return fallback;
}

/** The `details.code` of a refusal (a 409's), or undefined. */
export function refusalCode(error: unknown): string | undefined {
  if (!(error instanceof ApiError)) return undefined;
  const code = error.details?.code;
  return typeof code === "string" ? code : undefined;
}

/** Messages as one run of sentences: "A. B." whether or not each ends in a stop. */
function sentences(messages: string[]): string {
  return [...new Set(messages)].map((m) => (/[.!?]$/.test(m) ? m : `${m}.`)).join(" ");
}
