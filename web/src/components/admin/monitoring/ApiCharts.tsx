/**
 * The API charts on the monitoring overview (STATUS §3-MON). The only module
 * that imports Recharts, and only the lazily loaded monitoring page imports
 * it — so the chart library ships in that page's chunk and nowhere else
 * (owner, 2026-11-28).
 *
 * Successes and failures are separate charts, as the client asked: a failure
 * spike is invisible on the same axis as thousands of successes. Latency is
 * its own chart too, never a second y-axis.
 */
import { useState } from "react";
import {
  Area,
  AreaChart,
  Bar,
  BarChart,
  CartesianGrid,
  Line,
  LineChart,
  ResponsiveContainer,
  Tooltip,
  XAxis,
  YAxis,
} from "recharts";
import type { ApiSeries, ApiSeriesPoint } from "@/api/monitoring";
import { Panel } from "@/components/ui/Panel";
import { CHART, bucketLabel, bucketTitle, formatCount, formatMs } from "./format";

const HEIGHT = 200;

function spanDays(series: ApiSeries): number {
  return (new Date(series.to).getTime() - new Date(series.from).getTime()) / 86_400_000;
}

function xAxis(series: ApiSeries) {
  const days = spanDays(series);
  return (
    <XAxis
      dataKey="at"
      tickFormatter={(v: string) => bucketLabel(v, series.bucket, days)}
      tickLine={false}
      axisLine={{ stroke: CHART.grid }}
      tick={{ fill: CHART.axisText, fontSize: 11 }}
      minTickGap={28}
      interval="preserveStartEnd"
    />
  );
}

function yAxis(format: (n: number) => string, width = 48) {
  return (
    <YAxis
      allowDecimals={false}
      tickFormatter={format}
      tickLine={false}
      axisLine={false}
      tick={{ fill: CHART.axisText, fontSize: 11 }}
      width={width}
    />
  );
}

/**
 * A line with gaps (no calls, no latency) draws nothing for a point with no
 * neighbour — so an isolated point gets its marker: 8px, ringed in the
 * surface colour. Points on a run of line get none.
 */
function isolatedDot(points: ApiSeriesPoint[]) {
  return function IsolatedDot(props: { cx?: number; cy?: number; index?: number }) {
    const i = props.index ?? -1;
    const here = points[i]?.p95Ms ?? null;
    const lonely =
      here !== null && (points[i - 1]?.p95Ms ?? null) === null && (points[i + 1]?.p95Ms ?? null) === null;
    if (!lonely || props.cx === undefined || props.cy === undefined) return <g key={`dot-${i}`} />;
    return (
      <circle
        key={`dot-${i}`}
        cx={props.cx}
        cy={props.cy}
        r={4}
        fill={CHART.latency}
        stroke={CHART.surface}
        strokeWidth={2}
      />
    );
  };
}

const grid = <CartesianGrid vertical={false} stroke={CHART.grid} strokeWidth={1} />;

interface TipRow {
  label: string;
  value: string;
  color?: string;
}

/** Values lead, labels follow; a short line keys each series. */
function TooltipCard({ title, rows }: { title: string; rows: TipRow[] }) {
  return (
    <div className="rounded-xl border border-mist bg-white px-3 py-2 text-xs shadow-sm">
      <p className="mb-1 text-charcoal/60">{title}</p>
      {rows.map((r) => (
        <div key={r.label} className="flex items-center gap-2 py-0.5">
          <span
            aria-hidden
            className="h-0.5 w-3 rounded-full"
            style={{ backgroundColor: r.color ?? "transparent" }}
          />
          <span className="font-mono font-semibold text-ink">{r.value}</span>
          <span className="text-charcoal/70">{r.label}</span>
        </div>
      ))}
    </div>
  );
}

function pointOf(payload: unknown): ApiSeriesPoint | undefined {
  const first = (payload as { payload?: ApiSeriesPoint }[] | undefined)?.[0];
  return first?.payload;
}

function Empty() {
  return (
    <div
      className="flex items-center justify-center rounded-xl bg-fog/60 text-sm text-charcoal/55"
      style={{ height: HEIGHT }}
    >
      No API calls in this window.
    </div>
  );
}

/** 1xx–3xx per bucket. One series, so no legend: the title names it. */
export function SuccessChart({ series }: { series: ApiSeries }) {
  return (
    <Panel
      title="Successful requests"
      action={<span className="text-xs text-charcoal/55">2xx and 3xx · {formatCount(series.summary.ok)}</span>}
    >
      {series.summary.requests === 0 ? (
        <Empty />
      ) : (
        <ResponsiveContainer width="100%" height={HEIGHT}>
          <AreaChart data={series.points} margin={{ top: 8, right: 8, bottom: 0, left: 0 }}>
            {grid}
            {xAxis(series)}
            {yAxis(formatCount)}
            <Tooltip
              cursor={{ stroke: CHART.axisText, strokeWidth: 1 }}
              content={({ active, payload }) => {
                const p = active ? pointOf(payload) : undefined;
                return p ? (
                  <TooltipCard
                    title={bucketTitle(p.at, series.bucket)}
                    rows={[{ label: "successful", value: formatCount(p.ok), color: CHART.success }]}
                  />
                ) : null;
              }}
            />
            <Area
              type="monotone"
              dataKey="ok"
              stroke={CHART.success}
              strokeWidth={2}
              fill={CHART.success}
              fillOpacity={0.12}
              dot={false}
              activeDot={{ r: 4, fill: CHART.success, stroke: CHART.surface, strokeWidth: 2 }}
              isAnimationActive={false}
            />
          </AreaChart>
        </ResponsiveContainer>
      )}
    </Panel>
  );
}

/**
 * 4xx under 5xx, stacked per bucket. The legend carries each class's total
 * (the 4xx orange is under 3:1 on white, so its number is always written
 * down), and "Show as table" lists every bucket that failed.
 */
export function FailureChart({ series }: { series: ApiSeries }) {
  const [asTable, setAsTable] = useState(false);
  const { clientErrors, serverErrors } = series.summary;
  const failing = series.points.filter((p) => p.clientErrors + p.serverErrors > 0);

  return (
    <Panel
      title="Failed requests"
      action={
        <button
          type="button"
          onClick={() => setAsTable((v) => !v)}
          className="text-xs text-charcoal/55 hover:text-ink hover:underline"
        >
          {asTable ? "Show as chart" : "Show as table"}
        </button>
      }
    >
      <ul className="mb-3 flex flex-wrap gap-x-5 gap-y-1 text-xs">
        <li className="flex items-center gap-2">
          <span aria-hidden className="h-2.5 w-2.5 rounded-sm" style={{ backgroundColor: CHART.clientError }} />
          <span className="font-mono font-semibold text-ink">{formatCount(clientErrors)}</span>
          <span className="text-charcoal/70">client errors (4xx)</span>
        </li>
        <li className="flex items-center gap-2">
          <span aria-hidden className="h-2.5 w-2.5 rounded-sm" style={{ backgroundColor: CHART.serverError }} />
          <span className="font-mono font-semibold text-ink">{formatCount(serverErrors)}</span>
          <span className="text-charcoal/70">server errors (5xx)</span>
        </li>
      </ul>

      {asTable ? (
        failing.length === 0 ? (
          <p className="py-6 text-center text-sm text-charcoal/55">No failures in this window.</p>
        ) : (
          <div className="max-h-[200px] overflow-auto">
            <table className="w-full text-left text-xs">
              <thead className="sticky top-0 bg-white text-charcoal/55">
                <tr>
                  <th className="py-1.5 font-medium">When</th>
                  <th className="py-1.5 text-right font-medium">4xx</th>
                  <th className="py-1.5 text-right font-medium">5xx</th>
                </tr>
              </thead>
              <tbody className="font-mono text-ink">
                {failing.map((p) => (
                  <tr key={p.at} className="border-t border-mist/60">
                    <td className="py-1.5 font-sans text-charcoal/80">{bucketTitle(p.at, series.bucket)}</td>
                    <td className="py-1.5 text-right">{formatCount(p.clientErrors)}</td>
                    <td className="py-1.5 text-right">{formatCount(p.serverErrors)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )
      ) : series.summary.requests === 0 ? (
        <Empty />
      ) : (
        <ResponsiveContainer width="100%" height={HEIGHT}>
          <BarChart
            data={series.points}
            margin={{ top: 8, right: 8, bottom: 0, left: 0 }}
            barCategoryGap="20%"
            maxBarSize={24}
          >
            {grid}
            {xAxis(series)}
            {yAxis(formatCount)}
            <Tooltip
              cursor={{ fill: "rgba(27, 59, 54, 0.05)" }}
              content={({ active, payload }) => {
                const p = active ? pointOf(payload) : undefined;
                return p ? (
                  <TooltipCard
                    title={bucketTitle(p.at, series.bucket)}
                    rows={[
                      { label: "server errors (5xx)", value: formatCount(p.serverErrors), color: CHART.serverError },
                      { label: "client errors (4xx)", value: formatCount(p.clientErrors), color: CHART.clientError },
                    ]}
                  />
                ) : null;
              }}
            />
            {/* The white stroke is the 2px surface gap between stacked segments. */}
            <Bar
              dataKey="clientErrors"
              stackId="failures"
              fill={CHART.clientError}
              stroke={CHART.surface}
              strokeWidth={1}
              isAnimationActive={false}
            />
            <Bar
              dataKey="serverErrors"
              stackId="failures"
              fill={CHART.serverError}
              stroke={CHART.surface}
              strokeWidth={1}
              radius={[4, 4, 0, 0]}
              isAnimationActive={false}
            />
          </BarChart>
        </ResponsiveContainer>
      )}
    </Panel>
  );
}

/** p95 per bucket; the tooltip adds the average. Gaps where nothing was called. */
export function LatencyChart({ series }: { series: ApiSeries }) {
  return (
    <Panel
      title="Response time (p95)"
      action={<span className="text-xs text-charcoal/55">95% of calls finished within</span>}
    >
      {series.summary.requests === 0 ? (
        <Empty />
      ) : (
        <ResponsiveContainer width="100%" height={HEIGHT}>
          <LineChart data={series.points} margin={{ top: 8, right: 8, bottom: 0, left: 0 }}>
            {grid}
            {xAxis(series)}
            {yAxis((n) => formatMs(n), 60)}
            <Tooltip
              cursor={{ stroke: CHART.axisText, strokeWidth: 1 }}
              content={({ active, payload }) => {
                const p = active ? pointOf(payload) : undefined;
                return p ? (
                  <TooltipCard
                    title={bucketTitle(p.at, series.bucket)}
                    rows={[
                      { label: "p95", value: formatMs(p.p95Ms), color: CHART.latency },
                      { label: "average", value: formatMs(p.avgMs) },
                      { label: "calls", value: formatCount(p.total) },
                    ]}
                  />
                ) : null;
              }}
            />
            <Line
              type="monotone"
              dataKey="p95Ms"
              stroke={CHART.latency}
              strokeWidth={2}
              strokeLinecap="round"
              strokeLinejoin="round"
              dot={isolatedDot(series.points)}
              activeDot={{ r: 4, fill: CHART.latency, stroke: CHART.surface, strokeWidth: 2 }}
              connectNulls={false}
              isAnimationActive={false}
            />
          </LineChart>
        </ResponsiveContainer>
      )}
    </Panel>
  );
}
