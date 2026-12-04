import { useEffect, useRef, useState } from "react";
import { Link } from "react-router";
import { useLinkToken } from "@/lib/linkToken";
import { cancelErasure } from "@/api/erasure";
import { ApiError } from "@/api/_client";
import { ButtonLink } from "@/components/ui/Button";

/**
 * The emailed "keep my account" link (GDPR_PLAN.md Phase 3). Unguarded: the
 * account cannot sign in while its deletion is scheduled, so the token is the
 * credential. Afterwards the person signs in as before.
 */
export default function CancelDeletionPage() {
  const token = useLinkToken();
  const [state, setState] = useState<"loading" | "ok" | "too_late" | "error">(
    token ? "loading" : "error",
  );
  const ran = useRef(false);

  useEffect(() => {
    // Single-use: a StrictMode double-invoke would spend it and then fail.
    if (ran.current || !token) return;
    ran.current = true;
    cancelErasure(token)
      .then(() => setState("ok"))
      .catch((e) => setState(e instanceof ApiError && e.status === 409 ? "too_late" : "error"));
  }, [token]);

  return (
    <div className="mx-auto flex w-full max-w-md flex-1 flex-col justify-center px-4 py-16 text-center sm:px-6">
      {state === "loading" && <p className="text-sm text-charcoal/60">Cancelling the deletion…</p>}

      {state === "ok" && (
        <>
          <div className="mx-auto flex h-12 w-12 items-center justify-center rounded-full bg-leash/15 text-2xl">
            ✓
          </div>
          <h1 className="mt-4 text-2xl font-semibold text-ink">Your account is staying</h1>
          <p className="mt-1 text-sm text-charcoal/60">
            We won’t delete it. Sign in as usual to pick up where you left off.
          </p>
          <ButtonLink to="/login" variant="cta" className="mt-6">
            Log in
          </ButtonLink>
        </>
      )}

      {state === "too_late" && (
        <>
          <h1 className="text-2xl font-semibold text-ink">Too late to cancel</h1>
          <p className="mt-1 text-sm text-charcoal/60">
            Your account is already being deleted. If you think this is a mistake, contact support.
          </p>
          <p className="mt-6 text-sm">
            <Link to="/support" className="font-medium text-leash hover:underline">
              Contact support
            </Link>
          </p>
        </>
      )}

      {state === "error" && (
        <>
          <h1 className="text-2xl font-semibold text-ink">Link invalid</h1>
          <p className="mt-1 text-sm text-charcoal/60">
            This link is invalid, has been used, or has expired.
          </p>
          <p className="mt-6 text-sm">
            <Link to="/login" className="font-medium text-leash hover:underline">
              Go to log in
            </Link>
          </p>
        </>
      )}
    </div>
  );
}
