import { Link, useSearchParams } from "react-router";
import { useMemo, useState } from "react";
import {
  API_SOURCES,
  getApiRoutes,
  getApiSeries,
  type ApiRouteStat,
  type ApiSummary,
} from "@/api/monitoring";
import { ApiError } from "@/api/_client";
import { useAsync } from "@/hooks/useAsync";
import { useSession } from "@/store/session";
import { AdminShell } from "@/components/admin/AdminShell";
import { FailureChart, LatencyChart, SuccessChart } from "@/components/admin/monitoring/ApiCharts";
import {
  RANGES,
  RANGE_PHRASE,
  formatCount,
  formatMs,
  formatPercent,
  isRangeKey,
  windowFor,
  type RangeKey,
} from "@/components/admin/monitoring/format";
import { Panel } from "@/components/ui/Panel";
import { SegmentedControl } from "@/components/ui/SegmentedControl";
import { Select } from "@/components/ui/Field";
import { Skeleton } from "@/components/ui/Skeleton";
import { cn } from "@/lib/utils";

/**
 * Monitoring — how the API is doing (STATUS §3-MON, Phase 1). Admin only.
 *
 * The filters sit in one row and scope everything under them. The tiles lead
 * with what someone checks first — is it up, is it failing, is it slow — each
 * against the same span before it. Below them, successes and failures on
 * separate charts (a spike of 500s would vanish on the same axis as the
 * successes), latency, and the routes ranked so the one to look at is near
 * the top. Every route links into the request log, already filtered.
 */

type RouteSort = "busiest" | "failing" | "slowest";

const ROUTE_SORTS = [
  { value: "busiest", label: "Busiest" },
  { value: "failing", label: "Most failures" },
  { value: "slowest", label: "Slowest" },
] as const;

function sortRoutes(routes: ApiRouteStat[], sort: RouteSort): ApiRouteStat[] {
  const copy = [...routes];
  if (sort === "failing") {
    copy.sort((a, b) => b.serverErrors + b.clientErrors - (a.serverErrors + a.clientErrors) || b.requests - a.requests);
  } else if (sort === "slowest") {
    copy.sort((a, b) => (b.p95Ms ?? 0) - (a.p95Ms ?? 0) || b.maxMs - a.maxMs);
  }
  return copy;
}

/** "+12% vs previous 24 hours" — neutral ink: whether more is better depends on the tile. */
function change(now: number, before: number): string | null {
  if (before === 0) return null;
  const pct = ((now - before) / before) * 100;
  if (Math.abs(pct) < 0.5) return "no change";
  return `${pct > 0 ? "+" : "−"}${Math.abs(pct).toFixed(pct > -10 && pct < 10 ? 1 : 0)}%`;
}

function Tile({ label, value, delta, hint }: { label: string; value: string; delta: string | null; hint: string }) {
  return (
    <div className="rounded-2xl border border-mist bg-white px-4 py-3.5">
      <p className="text-xs text-charcoal/60">{label}</p>
      <p className="mt-1 text-2xl font-semibold tracking-tight text-ink">{value}</p>
      <p className="mt-0.5 text-xs text-charcoal/55">{delta ? `${delta} vs ${hint}` : `nothing to compare in the ${hint}`}</p>
    </div>
  );
}

function Tiles({ summary, previous, range }: { summary: ApiSummary; previous: ApiSummary; range: RangeKey }) {
  const hint = RANGE_PHRASE[range];
  const rateDelta =
    summary.successRate !== null && previous.successRate !== null
      ? `${summary.successRate >= previous.successRate ? "+" : "−"}${Math.abs((summary.successRate - previous.successRate) * 100).toFixed(1)} pts`
      : null;

  return (
    <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
      <Tile label="API calls" value={formatCount(summary.requests)} delta={change(summary.requests, previous.requests)} hint={hint} />
      <Tile label="Success rate" value={formatPercent(summary.successRate)} delta={rateDelta} hint={hint} />
      <Tile label="Server errors (5xx)" value={formatCount(summary.serverErrors)} delta={change(summary.serverErrors, previous.serverErrors)} hint={hint} />
      <Tile
        label="Response time, p95"
        value={formatMs(summary.p95Ms)}
        delta={summary.p95Ms !== null && previous.p95Ms !== null ? change(summary.p95Ms, previous.p95Ms) : null}
        hint={hint}
      />
    </div>
  );
}

function RoutesTable({ routes, range, source }: { routes: ApiRouteStat[]; range: RangeKey; source: string }) {
  const [sort, setSort] = useState<RouteSort>("busiest");
  const rows = useMemo(() => sortRoutes(routes, sort), [routes, sort]);

  return (
    <Panel
      title="Routes"
      action={<SegmentedControl size="sm" label="Sort routes" segments={ROUTE_SORTS} value={sort} onChange={setSort} />}
    >
      {rows.length === 0 ? (
        <p className="py-6 text-center text-sm text-charcoal/55">No API calls in this window.</p>
      ) : (
        <div className="-mx-5 overflow-x-auto px-5">
          <table className="w-full min-w-[640px] text-left text-sm">
            <thead className="text-xs text-charcoal/55">
              <tr>
                <th className="pb-2 font-medium">Route</th>
                <th className="pb-2 text-right font-medium">Calls</th>
                <th className="pb-2 text-right font-medium">4xx</th>
                <th className="pb-2 text-right font-medium">5xx</th>
                <th className="pb-2 text-right font-medium">Avg</th>
                <th className="pb-2 text-right font-medium">p95</th>
                <th className="pb-2 text-right font-medium">Slowest</th>
              </tr>
            </thead>
            <tbody className="font-mono text-[13px] text-ink">
              {rows.map((r) => {
                const params = new URLSearchParams({ range, method: r.method });
                if (r.route) params.set("route", r.route);
                if (source) params.set("source", source);
                return (
                  <tr key={`${r.method} ${r.route}`} className="border-t border-mist/70">
                    <td className="py-2 pr-3">
                      <Link
                        to={`/dashboard/admin/monitoring/requests?${params.toString()}`}
                        className="group inline-flex items-baseline gap-2 hover:underline"
                      >
                        <span className="w-12 shrink-0 text-[11px] font-semibold text-charcoal/60">{r.method}</span>
                        <span className="break-all">{r.route || "(no matching route)"}</span>
                      </Link>
                    </td>
                    <td className="py-2 text-right">{formatCount(r.requests)}</td>
                    <td className={cn("py-2 text-right", r.clientErrors === 0 && "text-charcoal/35")}>{formatCount(r.clientErrors)}</td>
                    <td className={cn("py-2 text-right", r.serverErrors === 0 ? "text-charcoal/35" : "font-semibold")}>{formatCount(r.serverErrors)}</td>
                    <td className="py-2 text-right">{formatMs(r.avgMs)}</td>
                    <td className="py-2 text-right">{formatMs(r.p95Ms)}</td>
                    <td className="py-2 text-right">{formatMs(r.maxMs)}</td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}
    </Panel>
  );
}

export default function AdminMonitoringPage() {
  const { currentUser } = useSession();
  const [params, setParams] = useSearchParams();
  const [denied, setDenied] = useState(false);

  const rangeParam = params.get("range");
  const range: RangeKey = isRangeKey(rangeParam) ? rangeParam : "24h";
  const source = params.get("source") ?? "";

  const update = (key: string, value: string) => {
    const next = new URLSearchParams(params);
    if (value) next.set(key, value);
    else next.delete(key);
    setParams(next, { replace: true });
  };

  const { data, loading } = useAsync(async () => {
    if (!currentUser) return null;
    const filters = { ...windowFor(range), source: source || undefined };
    try {
      const [series, routes] = await Promise.all([getApiSeries(filters), getApiRoutes(filters)]);
      return { series, routes: routes.items };
    } catch (e) {
      if (e instanceof ApiError && e.status === 403) {
        setDenied(true);
        return null;
      }
      throw e;
    }
  }, [currentUser?.id, range, source]);

  return (
    <AdminShell
      title="Monitoring"
      lede="How the API is doing: traffic, failures and response times."
      denied={denied}
    >
      <div className="mb-5 flex flex-wrap items-center gap-3">
        <SegmentedControl label="Time range" segments={RANGES} value={range} onChange={(v) => update("range", v)} />
        <div className="w-44">
          <Select aria-label="Source" value={source} onChange={(e) => update("source", e.target.value)}>
            <option value="">Every source</option>
            {API_SOURCES.map((s) => (
              <option key={s} value={s}>
                {s === "ios" ? "iOS" : s === "unknown" ? "Unknown" : s.charAt(0).toUpperCase() + s.slice(1)}
              </option>
            ))}
          </Select>
        </div>
        <Link
          to={`/dashboard/admin/monitoring/requests?range=${range}${source ? `&source=${source}` : ""}`}
          className="ml-auto text-sm text-charcoal/60 hover:text-ink hover:underline"
        >
          Open the request log →
        </Link>
      </div>

      {!data && loading ? (
        <div className="space-y-4">
          <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
            {Array.from({ length: 4 }).map((_, i) => (
              <Skeleton key={i} className="h-[92px] rounded-2xl" />
            ))}
          </div>
          <div className="grid gap-4 lg:grid-cols-2">
            <Skeleton className="h-[270px] rounded-2xl" />
            <Skeleton className="h-[270px] rounded-2xl" />
          </div>
        </div>
      ) : data ? (
        // While a new range loads, the previous render stays and dims, so the
        // page does not jump.
        <div className={cn("space-y-4 transition-opacity", loading && "opacity-60")}>
          {data.series.droppedByThisServer > 0 && (
            <p className="rounded-xl border border-marigold/40 bg-marigold/10 px-4 py-2.5 text-sm text-charcoal/80">
              This server could not record {formatCount(data.series.droppedByThisServer)} API call
              {data.series.droppedByThisServer === 1 ? "" : "s"} since it started (its queue was full or the database
              was unreachable). Those calls are missing from the charts.
            </p>
          )}
          <Tiles summary={data.series.summary} previous={data.series.previous} range={range} />
          <div className="grid gap-4 lg:grid-cols-2">
            <SuccessChart series={data.series} />
            <FailureChart series={data.series} />
          </div>
          <LatencyChart series={data.series} />
          <RoutesTable routes={data.routes} range={range} source={source} />
        </div>
      ) : null}
    </AdminShell>
  );
}
