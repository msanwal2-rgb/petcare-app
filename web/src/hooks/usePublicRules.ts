import { getPublicConfig } from "@/api/config";
import type { PublicConfig, PublicRules } from "@/types";
import { useAsync } from "./useAsync";

let cached: Promise<PublicConfig> | null = null;

/**
 * `GET /config`, once per page load. A failure is not remembered, so the
 * next caller asks again.
 */
export function loadPublicConfig(): Promise<PublicConfig> {
  cached ??= getPublicConfig().catch((e: unknown) => {
    cached = null;
    throw e;
  });
  return cached;
}

/**
 * The numbers behind the server's rules (VALIDATION_PLAN.md V5): lead time,
 * the late-cancellation window, slots per day. Read these rather than
 * hard-coding a number the server owns. Null until loaded, and if the
 * request fails; copy that quotes a number should then leave it out.
 */
export function usePublicRules(): PublicRules | null {
  const { data } = useAsync(
    () => loadPublicConfig().then((c) => c.rules ?? null).catch(() => null),
    [],
  );
  return data;
}
