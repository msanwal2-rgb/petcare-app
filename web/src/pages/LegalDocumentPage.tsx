import { Link, useParams, useSearchParams } from "react-router";
import { ApiError } from "@/api/_client";
import {
  getLegalDocument,
  getLegalVersions,
  LEGAL_KIND_LABELS,
  LEGAL_KIND_PATHS,
  type LegalKind,
} from "@/api/legal";
import { useAsync } from "@/hooks/useAsync";
import { Markdown } from "@/components/legal/Markdown";
import { EmptyState } from "@/components/EmptyState";
import { Skeleton } from "@/components/ui/Skeleton";
import { cn, formatDate } from "@/lib/utils";

const KINDS: Record<string, LegalKind> = {
  terms: "terms",
  privacy: "privacy_notice",
  cookies: "cookie_policy",
};

/**
 * A published legal document (GDPR_PLAN.md Phase 2): the version in effect,
 * or an earlier one (`?version=`), with every published version listed. A
 * version still pending legal review says so at the top. Drafts never reach
 * this page; the API does not serve them.
 */
export default function LegalDocumentPage() {
  const { doc: slug = "" } = useParams();
  const [params] = useSearchParams();
  const kind = KINDS[slug];
  const asked = Number(params.get("version")) || undefined;

  const { data, loading, error } = useAsync(async () => {
    if (!kind) return null;
    const [doc, versions] = await Promise.all([getLegalDocument(kind, asked), getLegalVersions(kind)]);
    return { doc, versions };
  }, [kind, asked]);

  if (!kind || (error instanceof ApiError && error.status === 404)) {
    return (
      <div className="mx-auto max-w-2xl px-4 py-16 sm:px-6">
        <EmptyState
          title="Not published yet"
          description="This document has not been published. Contact us if you need it."
          actionLabel="Back to home"
          actionHref="/"
        />
      </div>
    );
  }

  return (
    <div className="mx-auto grid w-full max-w-5xl gap-8 px-4 py-10 sm:px-6 lg:grid-cols-[1fr_14rem]">
      <article className="min-w-0 text-sm text-charcoal/90">
        {loading || !data ? (
          <div className="space-y-3">
            <Skeleton className="h-8 w-64" />
            <Skeleton className="h-96 w-full rounded-2xl" />
          </div>
        ) : (
          <>
            {data.doc.legalReview === "pending" && (
              <p role="note" className="mb-4 rounded-xl border border-marigold/40 bg-marigold/10 px-4 py-2 text-xs font-medium text-ink">
                DRAFT — PENDING LEGAL REVIEW. This version has not been approved by a lawyer yet.
              </p>
            )}
            <p className="font-mono text-xs uppercase tracking-widest text-leash">
              {LEGAL_KIND_LABELS[kind]} · version {data.doc.version}
              {data.doc.status === "superseded" && " · no longer in effect"}
            </p>
            <p className="mt-1 text-xs text-charcoal/60">
              In effect from {formatDate(data.doc.effectiveAt)}
              {data.doc.changeSummary && ` · ${data.doc.changeSummary}`}
            </p>
            <Markdown source={data.doc.body} className="mt-4" />
          </>
        )}
      </article>

      <aside className="text-sm">
        <h2 className="text-xs font-semibold uppercase tracking-widest text-charcoal/60">Versions</h2>
        <ul className="mt-2 space-y-1">
          {data?.versions.map((v) => (
            <li key={v.id}>
              <Link
                to={`${LEGAL_KIND_PATHS[kind]}${v.status === "current" ? "" : `?version=${v.version}`}`}
                className={cn(
                  "block rounded-lg px-2 py-1.5 hover:bg-mist/40",
                  v.id === data.doc.id ? "bg-mist/50 font-medium text-ink" : "text-charcoal/70",
                )}
              >
                Version {v.version}
                <span className="block text-xs text-charcoal/50">
                  {v.status === "current" ? "In effect since" : "From"} {formatDate(v.effectiveAt)}
                </span>
              </Link>
            </li>
          ))}
        </ul>
        <h2 className="mt-6 text-xs font-semibold uppercase tracking-widest text-charcoal/60">Other documents</h2>
        <ul className="mt-2 space-y-1">
          {(Object.keys(LEGAL_KIND_PATHS) as LegalKind[])
            .filter((k) => k !== kind)
            .map((k) => (
              <li key={k}>
                <Link to={LEGAL_KIND_PATHS[k]} className="text-leash hover:underline">
                  {LEGAL_KIND_LABELS[k]}
                </Link>
              </li>
            ))}
        </ul>
      </aside>
    </div>
  );
}
