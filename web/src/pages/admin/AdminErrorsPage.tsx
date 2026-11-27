import { Link, useSearchParams } from "react-router";
import { useState, type FormEvent } from "react";
import { ERROR_ORIGINS, getErrorGroups } from "@/api/monitoring";
import { ApiError } from "@/api/_client";
import { useAsync } from "@/hooks/useAsync";
import { useCursorPager } from "@/hooks/useCursorPager";
import { useSession } from "@/store/session";
import { AdminShell } from "@/components/admin/AdminShell";
import {
  ORIGIN_LABEL,
  errorStatusTone,
  formatCount,
  timeAgo,
} from "@/components/admin/monitoring/format";
import { EmptyState } from "@/components/EmptyState";
import { Button } from "@/components/ui/Button";
import { Input, Select } from "@/components/ui/Field";
import { SegmentedControl } from "@/components/ui/SegmentedControl";
import { Skeleton } from "@/components/ui/Skeleton";
import { StatusBadge } from "@/components/ui/StatusBadge";
import { cn } from "@/lib/utils";

/**
 * Errors — every problem the API, the jobs and the browser have hit (STATUS
 * §3-MON, Phase 2). Admin only.
 *
 * A problem is every occurrence of one bug, grouped by fingerprint. Open ones
 * first, last seen first: the thing to look at is at the top. Resolving one
 * that happens again reopens it on its own.
 */

const STATUS_TABS = [
  { value: "open", label: "Open" },
  { value: "resolved", label: "Resolved" },
  { value: "ignored", label: "Ignored" },
  { value: "all", label: "All" },
] as const;

type StatusTab = (typeof STATUS_TABS)[number]["value"];

function isStatusTab(value: string | null): value is StatusTab {
  return STATUS_TABS.some((t) => t.value === value);
}

const PAGE_SIZE = 25;

export default function AdminErrorsPage() {
  const { currentUser } = useSession();
  const [params, setParams] = useSearchParams();
  const [denied, setDenied] = useState(false);
  const pager = useCursorPager();

  const statusParam = params.get("status");
  const status: StatusTab = isStatusTab(statusParam) ? statusParam : "open";
  const origin = params.get("origin") ?? "";
  const q = params.get("q") ?? "";
  // The search box follows the URL when the URL changes (back, a link);
  // adjusted during render, which React prefers to an effect for this.
  const [draft, setDraft] = useState(q);
  const [draftFor, setDraftFor] = useState(q);
  if (draftFor !== q) {
    setDraftFor(q);
    setDraft(q);
  }

  const update = (changes: Record<string, string>) => {
    const next = new URLSearchParams(params);
    for (const [key, value] of Object.entries(changes)) {
      if (value) next.set(key, value);
      else next.delete(key);
    }
    pager.reset();
    setParams(next, { replace: true });
  };

  const search = (e: FormEvent) => {
    e.preventDefault();
    update({ q: draft.trim() });
  };

  const { data, loading } = useAsync(async () => {
    if (!currentUser) return null;
    try {
      return await getErrorGroups({
        status: status === "all" ? undefined : status,
        origin: origin || undefined,
        q: q || undefined,
        cursor: pager.cursor,
        limit: PAGE_SIZE,
      });
    } catch (e) {
      if (e instanceof ApiError && e.status === 403) {
        setDenied(true);
        return null;
      }
      throw e;
    }
  }, [currentUser?.id, status, origin, q, pager.cursor]);

  return (
    <AdminShell
      title="Errors"
      lede="Everything that broke — on the server, in background jobs, and in visitors' browsers."
      denied={denied}
    >
      <div className="mb-5 flex flex-wrap items-center gap-3">
        <SegmentedControl
          label="Status"
          segments={STATUS_TABS}
          value={status}
          onChange={(v) => update({ status: v === "open" ? "" : v })}
        />
        <div className="w-44">
          <Select aria-label="Origin" value={origin} onChange={(e) => update({ origin: e.target.value })}>
            <option value="">Every origin</option>
            {ERROR_ORIGINS.map((o) => (
              <option key={o} value={o}>
                {ORIGIN_LABEL[o]}
              </option>
            ))}
          </Select>
        </div>
        <form onSubmit={search} className="flex min-w-[240px] flex-1 gap-2 sm:max-w-md">
          <Input
            aria-label="Search titles"
            value={draft}
            onChange={(e) => setDraft(e.target.value)}
            placeholder="Search, e.g. NullReference or /booking"
          />
          <Button type="submit" size="sm" variant="outline">
            Search
          </Button>
        </form>
      </div>

      {!data && loading ? (
        <div className="space-y-2">
          {Array.from({ length: 6 }).map((_, i) => (
            <Skeleton key={i} className="h-[76px] w-full rounded-2xl" />
          ))}
        </div>
      ) : !data || data.items.length === 0 ? (
        <EmptyState
          title={status === "open" && !q && !origin ? "Nothing is broken" : "No errors match"}
          description={
            status === "open" && !q && !origin
              ? "No open errors. New ones appear here within a few seconds of happening."
              : "Try another status or origin, or clear the search."
          }
        />
      ) : (
        <div className={cn("transition-opacity", loading && "opacity-60")}>
          <p className="mb-2 font-mono text-sm text-charcoal/60">
            {data.totalCapped ? "10,000+" : formatCount(data.total)} problem{data.total === 1 ? "" : "s"}
          </p>
          <ul className="space-y-2">
            {data.items.map((g) => (
              <li key={g.fingerprint}>
                <Link
                  to={`/dashboard/admin/monitoring/errors/${g.fingerprint}`}
                  className="flex items-start gap-4 rounded-2xl border border-mist bg-white px-4 py-3 transition-colors hover:border-ink/40"
                >
                  <div className="min-w-0 flex-1">
                    <p className="line-clamp-2 break-words font-medium text-ink">{g.title}</p>
                    <p className="mt-1 flex flex-wrap items-center gap-x-2 gap-y-1 text-xs text-charcoal/60">
                      <span className="rounded-full bg-fog px-2 py-0.5 text-charcoal/75">{ORIGIN_LABEL[g.origin] ?? g.origin}</span>
                      {g.route && <span className="break-all font-mono">{g.route}</span>}
                      <span>· last seen {timeAgo(g.lastSeenAt)}</span>
                      <span>· first seen {timeAgo(g.firstSeenAt)}</span>
                    </p>
                  </div>
                  <div className="flex shrink-0 flex-col items-end gap-1.5">
                    <StatusBadge tone={errorStatusTone(g.status)} label={g.status} />
                    <span className="font-mono text-sm text-ink">
                      {formatCount(g.eventCount)}
                      <span className="ml-1 font-sans text-xs text-charcoal/55">×</span>
                    </span>
                  </div>
                </Link>
              </li>
            ))}
          </ul>

          {(pager.page > 0 || data.nextCursor) && (
            <div className="mt-4 flex items-center justify-center gap-3">
              <Button variant="outline" size="sm" disabled={pager.page === 0} onClick={pager.prev}>
                Previous
              </Button>
              <span className="font-mono text-xs text-charcoal/55">page {pager.page + 1}</span>
              <Button variant="outline" size="sm" disabled={!data.nextCursor} onClick={() => pager.next(data.nextCursor)}>
                Next
              </Button>
            </div>
          )}
        </div>
      )}
    </AdminShell>
  );
}
