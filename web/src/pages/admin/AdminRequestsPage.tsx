import { Link, useSearchParams } from "react-router";
import { Fragment, useEffect, useMemo, useState, type FormEvent } from "react";
import {
  API_SOURCES,
  HTTP_METHODS,
  getApiRequests,
  type ApiRequestFilters,
  type ApiRequestRow,
} from "@/api/monitoring";
import { ApiError } from "@/api/_client";
import { useAsync } from "@/hooks/useAsync";
import { useCursorPager } from "@/hooks/useCursorPager";
import { useSession } from "@/store/session";
import { AdminShell } from "@/components/admin/AdminShell";
import {
  RANGES,
  formatBytes,
  formatCount,
  formatMs,
  isRangeKey,
  statusTone,
  windowFor,
  type RangeKey,
} from "@/components/admin/monitoring/format";
import { EmptyState } from "@/components/EmptyState";
import { Button } from "@/components/ui/Button";
import { Field, Input, Select } from "@/components/ui/Field";
import { SegmentedControl } from "@/components/ui/SegmentedControl";
import { Skeleton } from "@/components/ui/Skeleton";
import { StatusBadge } from "@/components/ui/StatusBadge";
import { cn } from "@/lib/utils";

/**
 * The request log (STATUS §3-MON, Phase 1). Admin only.
 *
 * Every filter lives in the URL, so a filtered view is a link that can be
 * sent to someone — the monitoring page's route table links here that way.
 * The choice controls apply as soon as they change; the typed ones on
 * "Apply", so a half-typed IP address is not a request. Newest first, 50 a
 * page, "Newer / Older" over the API's cursor; the count stops at 10,000.
 */

const PAGE_SIZE = 50;

type Outcome = "all" | "failed" | "2" | "4" | "5";

const OUTCOMES = [
  { value: "all", label: "All" },
  { value: "failed", label: "Failures" },
  { value: "2", label: "2xx" },
  { value: "4", label: "4xx" },
  { value: "5", label: "5xx" },
] as const;

const TEXT_FILTERS = ["route", "userId", "ip", "minDurationMs"] as const;
type TextFilter = (typeof TEXT_FILTERS)[number];

const TIME = new Intl.DateTimeFormat(undefined, {
  month: "short",
  day: "numeric",
  hour: "numeric",
  minute: "2-digit",
  second: "2-digit",
});

function isOutcome(value: string | null): value is Outcome {
  return OUTCOMES.some((o) => o.value === value);
}

function sourceLabel(source: string): string {
  return source === "ios" ? "iOS" : source.charAt(0).toUpperCase() + source.slice(1);
}

function Detail({ row }: { row: ApiRequestRow }) {
  const fields: [string, string][] = [
    ["Path", row.path + (row.query ? `?${row.query}` : "")],
    ["Route", row.route || "(no matching route)"],
    ["When", new Date(row.occurredAt).toLocaleString()],
    ["Status", String(row.status)],
    ["Duration", formatMs(row.durationMs)],
    ["Sent / received", `${formatBytes(row.requestBytes)} / ${formatBytes(row.responseBytes)}`],
    ["User", row.user ? `${row.user.name || "(no name)"} · ${row.user.email || row.user.id}` : "Signed out"],
    ["IP address", row.ip ?? "—"],
    ["Source", sourceLabel(row.source) + (row.appVersion ? ` · app ${row.appVersion}` : "")],
    ["User agent", row.userAgent || "—"],
    ["Request id", row.requestId || "—"],
  ];

  return (
    <dl className="grid gap-x-6 gap-y-2 px-3 py-3 text-xs sm:grid-cols-2">
      {fields.map(([label, value]) => (
        <div key={label} className="min-w-0">
          <dt className="text-charcoal/55">{label}</dt>
          <dd className="break-all font-mono text-ink">{value}</dd>
        </div>
      ))}
      {row.user && (
        <div className="sm:col-span-2">
          <Link to={`/dashboard/admin/users/${row.user.id}`} className="text-xs text-leash hover:underline">
            Open this user →
          </Link>
        </div>
      )}
    </dl>
  );
}

export default function AdminRequestsPage() {
  const { currentUser } = useSession();
  const [params, setParams] = useSearchParams();
  const [denied, setDenied] = useState(false);
  const [open, setOpen] = useState<number | null>(null);
  const pager = useCursorPager();

  const rangeParam = params.get("range");
  const range: RangeKey = isRangeKey(rangeParam) ? rangeParam : "24h";
  const outcomeParam = params.get("outcome");
  const outcome: Outcome = isOutcome(outcomeParam) ? outcomeParam : "all";
  const method = params.get("method") ?? "";
  const source = params.get("source") ?? "";
  const applied: Record<TextFilter, string> = {
    route: params.get("route") ?? "",
    userId: params.get("userId") ?? "",
    ip: params.get("ip") ?? "",
    minDurationMs: params.get("minDurationMs") ?? "",
  };

  // The typed filters, as typed — sent on Apply.
  const [draft, setDraft] = useState(applied);
  const appliedKey = TEXT_FILTERS.map((k) => applied[k]).join("|");
  // eslint-disable-next-line react-hooks/exhaustive-deps
  useEffect(() => setDraft(applied), [appliedKey]);

  // The window is pinned when the filters change, so paging through it does
  // not slide it under the cursor; "Refresh" re-reads up to now.
  const filterKey = [range, outcome, method, source, appliedKey].join("|");
  const [refreshed, setRefreshed] = useState(0);
  // eslint-disable-next-line react-hooks/exhaustive-deps
  const span = useMemo(() => windowFor(range), [filterKey, refreshed]);

  // Back to the first page in the same event as the change, so one change is
  // one request — not one with the old page's cursor and then another.
  const restart = () => {
    pager.reset();
    setOpen(null);
  };

  const update = (changes: Record<string, string>) => {
    const next = new URLSearchParams(params);
    for (const [key, value] of Object.entries(changes)) {
      if (value) next.set(key, value);
      else next.delete(key);
    }
    restart();
    setParams(next, { replace: true });
  };

  const refresh = () => {
    restart();
    setRefreshed((n) => n + 1);
  };

  const apply = (e: FormEvent) => {
    e.preventDefault();
    update({ ...draft, minDurationMs: draft.minDurationMs.replace(/\D/g, "") });
  };

  const { data, loading, error } = useAsync(async () => {
    if (!currentUser) return null;
    const filters: ApiRequestFilters = {
      ...span,
      failed: outcome === "failed" ? true : undefined,
      statusClass: outcome === "2" || outcome === "4" || outcome === "5" ? Number(outcome) : undefined,
      method: method || undefined,
      source: source || undefined,
      route: applied.route.trim() || undefined,
      userId: applied.userId.trim() || undefined,
      ip: applied.ip.trim() || undefined,
      minDurationMs: applied.minDurationMs ? Number(applied.minDurationMs) : undefined,
      cursor: pager.cursor,
      limit: PAGE_SIZE,
    };
    try {
      return await getApiRequests(filters);
    } catch (e) {
      if (e instanceof ApiError && e.status === 403) {
        setDenied(true);
        return null;
      }
      throw e;
    }
  }, [currentUser?.id, span, pager.cursor]);

  const badFilter = error instanceof ApiError && error.status === 400 ? error : null;
  const fieldError = (name: string) => badFilter?.issues?.find((i) => i.path === name)?.message;
  const anyTyped = TEXT_FILTERS.some((k) => applied[k]);

  return (
    <AdminShell
      title="API requests"
      lede="Every call to the API: what was asked, how it went, who asked and from where."
      denied={denied}
    >
      <div className="space-y-3">
        <div className="flex flex-wrap items-center gap-3">
          <SegmentedControl label="Time range" segments={RANGES} value={range} onChange={(v) => update({ range: v })} />
          <SegmentedControl label="Outcome" segments={OUTCOMES} value={outcome} onChange={(v) => update({ outcome: v === "all" ? "" : v })} />
          <div className="w-40">
            <Select aria-label="Method" value={method} onChange={(e) => update({ method: e.target.value })}>
              <option value="">Any method</option>
              {HTTP_METHODS.map((m) => (
                <option key={m} value={m}>
                  {m}
                </option>
              ))}
            </Select>
          </div>
          <div className="w-40">
            <Select aria-label="Source" value={source} onChange={(e) => update({ source: e.target.value })}>
              <option value="">Every source</option>
              {API_SOURCES.map((s) => (
                <option key={s} value={s}>
                  {sourceLabel(s)}
                </option>
              ))}
            </Select>
          </div>
        </div>

        <form onSubmit={apply} className="grid gap-3 sm:grid-cols-2 lg:grid-cols-[2fr_1fr_1fr_1fr_auto] lg:items-end">
          <Field label="Route" htmlFor="req-route" error={fieldError("route")}>
            <Input
              id="req-route"
              value={draft.route}
              onChange={(e) => setDraft({ ...draft, route: e.target.value })}
              placeholder="/api/v1/pets/{id}"
            />
          </Field>
          <Field label="User id" htmlFor="req-user" error={fieldError("userId")}>
            <Input id="req-user" value={draft.userId} onChange={(e) => setDraft({ ...draft, userId: e.target.value })} placeholder="u1" />
          </Field>
          <Field label="IP address" htmlFor="req-ip" error={fieldError("ip")}>
            <Input id="req-ip" value={draft.ip} onChange={(e) => setDraft({ ...draft, ip: e.target.value })} placeholder="203.0.113.7" />
          </Field>
          <Field label="Slower than (ms)" htmlFor="req-ms" error={fieldError("minDurationMs")}>
            <Input
              id="req-ms"
              inputMode="numeric"
              value={draft.minDurationMs}
              onChange={(e) => setDraft({ ...draft, minDurationMs: e.target.value })}
              placeholder="1000"
            />
          </Field>
          <div className="flex gap-2">
            <Button type="submit" size="sm">
              Apply
            </Button>
            {anyTyped && (
              <Button
                type="button"
                variant="outline"
                size="sm"
                onClick={() => update({ route: "", userId: "", ip: "", minDurationMs: "" })}
              >
                Clear
              </Button>
            )}
          </div>
        </form>
      </div>

      <div className="mt-5">
        {badFilter && !fieldError("route") && !fieldError("userId") && !fieldError("ip") && !fieldError("minDurationMs") && (
          <p className="mb-3 text-sm text-leash" role="alert">
            {badFilter.issues?.[0]?.message ?? badFilter.message}
          </p>
        )}

        {!data && loading ? (
          <div className="space-y-2">
            {Array.from({ length: 8 }).map((_, i) => (
              <Skeleton key={i} className="h-11 w-full rounded-xl" />
            ))}
          </div>
        ) : !data || data.items.length === 0 ? (
          <EmptyState
            title="No API calls match"
            description="Try a longer time range, or clear a filter."
          />
        ) : (
          <div className={cn("transition-opacity", loading && "opacity-60")}>
            <div className="mb-2 flex items-center justify-between gap-3">
              <p className="font-mono text-sm text-charcoal/60">
                {data.totalCapped ? "10,000+" : formatCount(data.total)} call{data.total === 1 ? "" : "s"}
              </p>
              <button type="button" onClick={refresh} className="text-xs text-charcoal/55 hover:text-ink hover:underline">
                Refresh
              </button>
            </div>

            <div className="overflow-x-auto rounded-2xl border border-mist bg-white">
              <table className="w-full min-w-[760px] text-left text-sm">
                <thead className="border-b border-mist text-xs text-charcoal/55">
                  <tr>
                    <th className="px-3 py-2.5 font-medium">When</th>
                    <th className="px-3 py-2.5 font-medium">Request</th>
                    <th className="px-3 py-2.5 font-medium">Status</th>
                    <th className="px-3 py-2.5 text-right font-medium">Time</th>
                    <th className="px-3 py-2.5 font-medium">Who</th>
                    <th className="px-3 py-2.5 font-medium">Source</th>
                  </tr>
                </thead>
                <tbody>
                  {data.items.map((row) => {
                    const expanded = open === row.id;
                    return (
                      <Fragment key={row.id}>
                        <tr
                          className={cn(
                            "cursor-pointer border-t border-mist/60 align-top transition-colors first:border-t-0 hover:bg-fog/60",
                            expanded && "bg-fog/60",
                          )}
                          onClick={() => setOpen(expanded ? null : row.id)}
                        >
                          <td className="whitespace-nowrap px-3 py-2 font-mono text-xs text-charcoal/70">
                            <button
                              type="button"
                              aria-expanded={expanded}
                              className="text-left hover:underline"
                              onClick={(e) => {
                                e.stopPropagation();
                                setOpen(expanded ? null : row.id);
                              }}
                            >
                              {TIME.format(new Date(row.occurredAt))}
                            </button>
                          </td>
                          <td className="px-3 py-2">
                            <span className="mr-2 font-mono text-[11px] font-semibold text-charcoal/60">{row.method}</span>
                            <span className="break-all font-mono text-[13px] text-ink">{row.path}</span>
                          </td>
                          <td className="px-3 py-2">
                            <StatusBadge tone={statusTone(row.status)} label={String(row.status)} />
                          </td>
                          <td className="whitespace-nowrap px-3 py-2 text-right font-mono text-xs text-ink">{formatMs(row.durationMs)}</td>
                          <td className="max-w-[220px] truncate px-3 py-2 text-xs text-charcoal/80">
                            {row.user ? row.user.email || row.user.id : <span className="text-charcoal/45">signed out</span>}
                            <span className="block font-mono text-[11px] text-charcoal/50">{row.ip ?? ""}</span>
                          </td>
                          <td className="px-3 py-2 text-xs text-charcoal/70">
                            {sourceLabel(row.source)}
                            {row.appVersion && <span className="block font-mono text-[11px] text-charcoal/50">{row.appVersion}</span>}
                          </td>
                        </tr>
                        {expanded && (
                          <tr className="bg-fog/40">
                            <td colSpan={6}>
                              <Detail row={row} />
                            </td>
                          </tr>
                        )}
                      </Fragment>
                    );
                  })}
                </tbody>
              </table>
            </div>

            <div className="mt-4 flex items-center justify-center gap-3">
              <Button variant="outline" size="sm" disabled={pager.page === 0} onClick={pager.prev}>
                Newer
              </Button>
              <span className="font-mono text-xs text-charcoal/55">page {pager.page + 1}</span>
              <Button
                variant="outline"
                size="sm"
                disabled={!data.nextCursor}
                onClick={() => pager.next(data.nextCursor)}
              >
                Older
              </Button>
            </div>
          </div>
        )}
      </div>
    </AdminShell>
  );
}
