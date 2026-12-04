import { useEffect, useRef, useState } from "react";
import { Link } from "react-router";
import { useLinkToken } from "@/lib/linkToken";
import { confirmEmail } from "@/api/privacy";
import { getCurrentUser } from "@/api/users";
import { ApiError } from "@/api/_client";
import { useSession } from "@/store/session";
import { ButtonLink } from "@/components/ui/Button";

/**
 * The link sent to a new email address (GDPR_PLAN.md Phase 4). Unguarded: it
 * may be opened on another device, and the token proves the inbox. A browser
 * that is signed in picks up the new address straight away.
 */
export default function ConfirmEmailPage() {
  const token = useLinkToken();
  const { currentUser, setUser } = useSession();
  const [state, setState] = useState<"loading" | "ok" | "taken" | "error">(token ? "loading" : "error");
  const ran = useRef(false);

  useEffect(() => {
    // Single-use: a StrictMode double-invoke would spend it and then fail.
    if (ran.current || !token) return;
    ran.current = true;
    confirmEmail(token)
      .then(() => setState("ok"))
      .catch((e) => setState(e instanceof ApiError && e.status === 409 ? "taken" : "error"));
  }, [token]);

  // Once, when it succeeds, so a signed-in browser shows the new address.
  const refreshed = useRef(false);
  useEffect(() => {
    if (state !== "ok" || !currentUser || refreshed.current) return;
    refreshed.current = true;
    getCurrentUser().then(setUser).catch(() => {});
  }, [state, currentUser, setUser]);

  return (
    <div className="mx-auto flex w-full max-w-md flex-1 flex-col justify-center px-4 py-16 text-center sm:px-6">
      {state === "loading" && <p className="text-sm text-charcoal/60">Confirming your new email…</p>}

      {state === "ok" && (
        <>
          <div className="mx-auto flex h-12 w-12 items-center justify-center rounded-full bg-leash/15 text-2xl">
            ✓
          </div>
          <h1 className="mt-4 text-2xl font-semibold text-ink">Your email is changed</h1>
          <p className="mt-1 text-sm text-charcoal/60">
            Use it to sign in from now on. We’ve let your old address know.
          </p>
          <ButtonLink to={currentUser ? "/account/data" : "/login"} variant="cta" className="mt-6">
            {currentUser ? "Back to your data" : "Log in"}
          </ButtonLink>
        </>
      )}

      {state === "taken" && (
        <>
          <h1 className="text-2xl font-semibold text-ink">That email is taken</h1>
          <p className="mt-1 text-sm text-charcoal/60">
            Another account started using it in the meantime, so your email hasn’t changed.
          </p>
          <p className="mt-6 text-sm">
            <Link to="/account/data" className="font-medium text-leash hover:underline">
              Try another address
            </Link>
          </p>
        </>
      )}

      {state === "error" && (
        <>
          <h1 className="text-2xl font-semibold text-ink">Link invalid</h1>
          <p className="mt-1 text-sm text-charcoal/60">
            This link is invalid, has been used, was replaced by a newer one, or has expired.
          </p>
          <p className="mt-6 text-sm">
            <Link to="/account/data" className="font-medium text-leash hover:underline">
              Go to your data
            </Link>
          </p>
        </>
      )}
    </div>
  );
}
