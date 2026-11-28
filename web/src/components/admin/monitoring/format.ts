/**
 * Shared bits of the monitoring screens: the time ranges, number formats, and
 * the chart colours. No Recharts here, so the requests page can use it without
 * pulling the chart library into its chunk.
 */
import type { Segment } from "@/components/ui/SegmentedControl";

export type RangeKey = "1h" | "24h" | "7d" | "30d";

export const RANGES: readonly Segment<RangeKey>[] = [
  { value: "1h", label: "1 hour" },
  { value: "24h", label: "24 hours" },
  { value: "7d", label: "7 days" },
  { value: "30d", label: "30 days" },
];

const RANGE_MS: Record<RangeKey, number> = {
  "1h": 60 * 60 * 1000,
  "24h": 24 * 60 * 60 * 1000,
  "7d": 7 * 24 * 60 * 60 * 1000,
  "30d": 30 * 24 * 60 * 60 * 1000,
};

export const RANGE_PHRASE: Record<RangeKey, string> = {
  "1h": "previous hour",
  "24h": "previous 24 hours",
  "7d": "previous 7 days",
  "30d": "previous 30 days",
};

export function isRangeKey(value: string | null): value is RangeKey {
  return value === "1h" || value === "24h" || value === "7d" || value === "30d";
}

/** The window ending now. Rounded to the minute, so a re-render does not change the request. */
export function windowFor(range: RangeKey, now = Date.now()): { from: string; to: string } {
  const to = Math.ceil(now / 60_000) * 60_000;
  return { from: new Date(to - RANGE_MS[range]).toISOString(), to: new Date(to).toISOString() };
}

const COMPACT = new Intl.NumberFormat("en-US", { notation: "compact", maximumFractionDigits: 1 });
const WHOLE = new Intl.NumberFormat("en-US");

export function formatCount(n: number): string {
  return n >= 10_000 ? COMPACT.format(n) : WHOLE.format(n);
}

export function formatMs(ms: number | null | undefined): string {
  if (ms === null || ms === undefined) return "—";
  return ms >= 1000 ? `${(ms / 1000).toFixed(ms >= 10_000 ? 0 : 1)} s` : `${Math.round(ms)} ms`;
}

export function formatPercent(rate: number | null | undefined): string {
  if (rate === null || rate === undefined) return "—";
  const pct = rate * 100;
  return `${pct >= 99.95 || pct === 0 ? pct.toFixed(0) : pct.toFixed(pct >= 99 ? 2 : 1)}%`;
}

export function formatBytes(bytes: number | null): string {
  if (bytes === null) return "—";
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
  return `${(bytes / 1024 / 1024).toFixed(1)} MB`;
}

/**
 * Chart colours, validated with the dataviz palette checks against the white
 * panel (#ffffff). Success is categorical slot 1; the two failure classes are
 * the reserved status pair — 4xx "serious", 5xx "critical" — because they
 * are states, and they always appear with their labels. The 4xx orange is
 * under 3:1 on white, so the failures chart shows its numbers in the legend
 * and has a table view (the relief rule).
 */
export const CHART = {
  success: "#2a78d6",
  clientError: "#ec835a",
  serverError: "#d03b3b",
  latency: "#2a78d6",
  grid: "#e4e9e3",
  axisText: "#5f6b66",
  surface: "#ffffff",
} as const;

/** Tick label for a bucket start, at the precision its size deserves. */
export function bucketLabel(iso: string, bucket: "5m" | "1h" | "1d", spanDays: number): string {
  const d = new Date(iso);
  if (bucket === "1d") return d.toLocaleDateString(undefined, { month: "short", day: "numeric" });
  if (spanDays > 1.5) {
    return d.toLocaleString(undefined, { weekday: "short", hour: "numeric" });
  }
  return d.toLocaleTimeString(undefined, { hour: "numeric", minute: "2-digit" });
}

/** The full time a tooltip shows. */
export function bucketTitle(iso: string, bucket: "5m" | "1h" | "1d"): string {
  const d = new Date(iso);
  if (bucket === "1d") {
    return d.toLocaleDateString(undefined, { weekday: "short", month: "short", day: "numeric" });
  }
  return d.toLocaleString(undefined, {
    month: "short",
    day: "numeric",
    hour: "numeric",
    minute: "2-digit",
  });
}

export function statusTone(status: number): "active" | "muted" | "pending" | "failed" {
  if (status >= 500) return "failed";
  if (status >= 400) return "pending";
  if (status >= 300) return "muted";
  return "active";
}

const RELATIVE = new Intl.RelativeTimeFormat(undefined, { numeric: "auto" });

/** "3 minutes ago", "yesterday" — for when something was last seen. */
export function timeAgo(iso: string, now = Date.now()): string {
  const seconds = Math.round((new Date(iso).getTime() - now) / 1000);
  const abs = Math.abs(seconds);
  if (abs < 45) return "just now";
  if (abs < 3_600) return RELATIVE.format(Math.round(seconds / 60), "minute");
  if (abs < 86_400) return RELATIVE.format(Math.round(seconds / 3_600), "hour");
  if (abs < 30 * 86_400) return RELATIVE.format(Math.round(seconds / 86_400), "day");
  return new Date(iso).toLocaleDateString(undefined, { month: "short", day: "numeric", year: "numeric" });
}

export const ORIGIN_LABEL: Record<string, string> = {
  server: "Server",
  job: "Background job",
  browser: "Browser",
};

export function errorStatusTone(status: string): "failed" | "done" | "muted" {
  return status === "open" ? "failed" : status === "resolved" ? "done" : "muted";
}

/* ── The business section (Phase 4) ─────────────────────────────── */

/**
 * Chart colours for the leaderboards, validated with the dataviz palette
 * checks against the white panel: one series is categorical slot 1; the
 * stacked spend chart is slots 1 and 2 (ΔE 24.7 under protanopia, both
 * at least 3:1 on white).
 */
export const BUSINESS = {
  series: "#2a78d6",
  throughLeash: "#2a78d6",
  settledOffline: "#eb6834",
} as const;

const DOLLARS_COMPACT = new Intl.NumberFormat("en-US", {
  style: "currency",
  currency: "USD",
  notation: "compact",
  maximumFractionDigits: 1,
});

/** Cents as compact dollars for an axis: 125000 → "$1.3K". Exact amounts use formatCents. */
export function formatCentsCompact(cents: number): string {
  return DOLLARS_COMPACT.format(cents / 100);
}
