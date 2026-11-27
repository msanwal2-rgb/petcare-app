import { useEffect } from "react";
import { isRouteErrorResponse, useRouteError } from "react-router";
import { reportError } from "@/lib/errorReporting";
import { Button } from "@/components/ui/Button";

/**
 * What a visitor sees when a page crashes — instead of React Router's bare
 * "Unexpected Application Error!" (STATUS §3-MON, Phase 2). The crash is
 * reported to the error log once; the visitor gets a plain apology and two
 * ways on. A lazily loaded page that failed to download after a deploy is
 * the commonest cause, and "Try again" (a full reload) fixes it.
 *
 * Plain links rather than router navigation: whatever broke may be the
 * router's own state, and a full load starts clean.
 */
export default function RouteErrorPage() {
  const error = useRouteError();
  const notFound = isRouteErrorResponse(error) && error.status === 404;

  useEffect(() => {
    if (!isRouteErrorResponse(error)) reportError(error);
  }, [error]);

  return (
    <main className="flex min-h-screen items-center justify-center bg-fog px-4 py-16">
      <div className="w-full max-w-md rounded-3xl border border-mist bg-white p-8 text-center">
        <p className="font-mono text-xs uppercase tracking-widest text-leash">
          {notFound ? "Not found" : "Something broke"}
        </p>
        <h1 className="mt-2 text-2xl font-semibold tracking-tight text-ink">
          {notFound ? "There's nothing here" : "This page hit a problem"}
        </h1>
        <p className="mt-2 text-sm text-charcoal/70">
          {notFound
            ? "The link may be old, or the page may have moved."
            : "It's been reported to us. Trying again usually works; if it doesn't, head back home."}
        </p>
        <div className="mt-6 flex flex-wrap justify-center gap-3">
          {!notFound && (
            <Button variant="cta" onClick={() => window.location.reload()}>
              Try again
            </Button>
          )}
          <a
            href="/"
            className="inline-flex items-center rounded-full border border-mist px-5 py-2.5 text-sm font-medium text-ink transition-colors hover:border-ink"
          >
            Go home
          </a>
        </div>
      </div>
    </main>
  );
}
