import { useEffect, useState } from "react";

/**
 * The token of an emailed link — verify-email, reset-password, set-password.
 *
 * The link carries it in the fragment (`/reset-password#token=…`), which a
 * browser never sends to a server: so it does not reach the web server's access
 * log, a proxy, a tunnel, or a Referer header (GDPR_PLAN.md G21). A token in a
 * log is a working sign-in until it expires.
 *
 * Links sent before the change put it in the query string (`?token=…`); those
 * still work until they expire.
 *
 * Once read, the token is removed from the address bar, so it is not left in
 * the browser's history either. Read in a state initialiser and removed in an
 * effect: StrictMode re-runs the effect but keeps the state, so the second run
 * cannot find the address already cleaned and lose the token.
 */
export function useLinkToken(): string | null {
  const [token] = useState(readLinkToken);

  useEffect(() => {
    if (token) window.history.replaceState(window.history.state, "", window.location.pathname);
  }, [token]);

  return token;
}

function readLinkToken(): string | null {
  const fromFragment = new URLSearchParams(window.location.hash.slice(1)).get("token");
  if (fromFragment) return fromFragment;
  return new URLSearchParams(window.location.search).get("token");
}
