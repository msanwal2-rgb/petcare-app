/**
 * The Overview's business leaderboards (STATUS §3-MON, Phase 4). Like
 * ApiCharts, this imports Recharts and is imported only by the lazily loaded
 * monitoring page, so the library stays in that page's chunk.
 *
 * Each board is one series — horizontal bars, categorical blue, no legend
 * box (the title names it) — with a hover tooltip and a table view. The spend
 * chart is the one with two series: stacked, a legend, and a toggle for each.
 * Every bar opens that person's Activity, already filtered.
 */
import { useState } from "react";
import { Link, useNavigate } from "react-router";
import { Bar, BarChart, CartesianGrid, ResponsiveContainer, Tooltip, XAxis, YAxis } from "recharts";
import type { Leader, Spender } from "@/api/monitoring";
import { Panel } from "@/components/ui/Panel";
import { formatCents } from "@/lib/utils";
import { BUSINESS, CHART, formatCentsCompact, formatCount } from "./format";

const ROW = 28;

function heightFor(rows: number): number {
  return Math.max(rows, 1) * ROW + 28;
}

function activityHref(userId: string): string {
  return `/dashboard/admin/monitoring/activity?userId=${encodeURIComponent(userId)}&range=30d`;
}

/** A long name is cut on the axis; the tooltip and the table have it whole. */
function shortName(name: string): string {
  return name.length > 18 ? `${name.slice(0, 17)}…` : name;
}

function Card({ title, rows }: { title: string; rows: { label: string; value: string; color?: string }[] }) {
  return (
    <div className="rounded-xl border border-mist bg-white px-3 py-2 text-xs shadow-sm">
      <p className="mb-1 font-medium text-ink">{title}</p>
      {rows.map((r) => (
        <p key={r.label} className="flex items-center gap-2 text-charcoal/75">
          {r.color && <span aria-hidden className="h-2 w-2 rounded-sm" style={{ backgroundColor: r.color }} />}
          <span>{r.label}</span>
          <span className="ml-auto pl-3 font-mono text-ink">{r.value}</span>
        </p>
      ))}
      <p className="mt-1 text-[11px] text-charcoal/50">Click to see their activity</p>
    </div>
  );
}

function TableToggle({ asTable, onToggle }: { asTable: boolean; onToggle: () => void }) {
  return (
    <button type="button" onClick={onToggle} className="text-xs text-charcoal/55 hover:text-ink hover:underline">
      {asTable ? "Show as chart" : "Show as table"}
    </button>
  );
}

function Empty({ text }: { text: string }) {
  return <p className="py-8 text-center text-sm text-charcoal/55">{text}</p>;
}

const axisTick = { fill: CHART.axisText, fontSize: 11 };

/** One leaderboard: a count, or cents. */
export function Leaderboard({
  title,
  caption,
  leaders,
  money,
  unit,
  empty,
}: {
  title: string;
  caption: string;
  leaders: Leader[];
  money?: boolean;
  /** For a count: "booking" → "3 bookings". */
  unit?: string;
  empty: string;
}) {
  const [asTable, setAsTable] = useState(false);
  const navigate = useNavigate();
  const format = (v: number) => (money ? formatCents(v) : `${formatCount(v)} ${unit ?? ""}${v === 1 ? "" : "s"}`.trim());
  const data = leaders.map((l) => ({ ...l, label: shortName(l.name) }));

  return (
    <Panel title={title} action={leaders.length > 0 && <TableToggle asTable={asTable} onToggle={() => setAsTable((v) => !v)} />}>
      <p className="-mt-1 mb-3 text-xs text-charcoal/55">{caption}</p>
      {leaders.length === 0 ? (
        <Empty text={empty} />
      ) : asTable ? (
        <table className="w-full text-left text-xs">
          <thead className="text-charcoal/55">
            <tr>
              <th className="py-1.5 font-medium">#</th>
              <th className="py-1.5 font-medium">Who</th>
              <th className="py-1.5 text-right font-medium">{money ? "Amount" : "Count"}</th>
            </tr>
          </thead>
          <tbody>
            {leaders.map((l, i) => (
              <tr key={l.userId} className="border-t border-mist/60">
                <td className="py-1.5 font-mono text-charcoal/55">{i + 1}</td>
                <td className="py-1.5">
                  <Link to={activityHref(l.userId)} className="text-ink hover:underline">
                    {l.name}
                  </Link>
                </td>
                <td className="py-1.5 text-right font-mono text-ink">{format(l.value)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      ) : (
        <ResponsiveContainer width="100%" height={heightFor(data.length)}>
          <BarChart data={data} layout="vertical" margin={{ top: 0, right: 12, bottom: 0, left: 0 }} barCategoryGap={4}>
            <CartesianGrid horizontal={false} stroke={CHART.grid} />
            <XAxis
              type="number"
              allowDecimals={false}
              tickFormatter={(v: number) => (money ? formatCentsCompact(v) : formatCount(v))}
              tickLine={false}
              axisLine={{ stroke: CHART.grid }}
              tick={axisTick}
            />
            <YAxis type="category" dataKey="label" width={128} tickLine={false} axisLine={false} tick={axisTick} interval={0} />
            <Tooltip
              cursor={{ fill: "rgba(27, 59, 54, 0.05)" }}
              content={({ active, payload }) => {
                const l = active ? (payload?.[0]?.payload as Leader | undefined) : undefined;
                return l ? <Card title={l.name} rows={[{ label: title.toLowerCase(), value: format(l.value), color: BUSINESS.series }]} /> : null;
              }}
            />
            <Bar
              dataKey="value"
              fill={BUSINESS.series}
              maxBarSize={24}
              radius={[0, 4, 4, 0]}
              cursor="pointer"
              isAnimationActive={false}
              onClick={(entry: { payload?: Leader }) => entry.payload && navigate(activityHref(entry.payload.userId))}
            />
          </BarChart>
        </ResponsiveContainer>
      )}
    </Panel>
  );
}

/**
 * Owners who spend most: through Leash (net of refunds) and settled offline
 * (completed care), stacked. Either part can be switched off; the ranking
 * stays by the total, so a bar never jumps rows when a part is hidden.
 */
export function SpendChart({ spenders }: { spenders: Spender[] }) {
  const [asTable, setAsTable] = useState(false);
  const [show, setShow] = useState({ leash: true, offline: true });
  const navigate = useNavigate();
  const data = spenders.map((s) => ({ ...s, label: shortName(s.name) }));

  const toggle = (key: "leash" | "offline") =>
    setShow((s) => {
      const next = { ...s, [key]: !s[key] };
      return next.leash || next.offline ? next : s;   // never both off
    });

  const parts = [
    { key: "leash" as const, label: "Through Leash", color: BUSINESS.throughLeash, total: spenders.reduce((n, s) => n + s.throughLeashCents, 0) },
    { key: "offline" as const, label: "Settled offline", color: BUSINESS.settledOffline, total: spenders.reduce((n, s) => n + s.settledOfflineCents, 0) },
  ];

  return (
    <Panel title="Owners who spend most" action={spenders.length > 0 && <TableToggle asTable={asTable} onToggle={() => setAsTable((v) => !v)} />}>
      <p className="-mt-1 mb-3 text-xs text-charcoal/55">
        Through Leash is the store, Leash Plus and adoption fees, less refunds. Settled offline is completed care at its
        booked price, paid to the vet or caretaker directly — completed counts as paid. Both by booking date.
      </p>

      {/* The legend is also the toggle: each part names its colour and its total. */}
      <ul className="mb-3 flex flex-wrap gap-2 text-xs" aria-label="Show or hide each part">
        {parts.map((p) => (
          <li key={p.key}>
            <button
              type="button"
              aria-pressed={show[p.key]}
              onClick={() => toggle(p.key)}
              className={
                "inline-flex items-center gap-2 rounded-full border px-3 py-1 transition-colors " +
                (show[p.key] ? "border-mist bg-white text-ink" : "border-dashed border-mist bg-fog/50 text-charcoal/50")
              }
            >
              <span aria-hidden className="h-2.5 w-2.5 rounded-sm" style={{ backgroundColor: show[p.key] ? p.color : "transparent", outline: `1px solid ${p.color}` }} />
              {p.label}
              <span className="font-mono">{formatCents(p.total)}</span>
            </button>
          </li>
        ))}
      </ul>

      {spenders.length === 0 ? (
        <Empty text="Nobody spent anything in this window." />
      ) : asTable ? (
        <table className="w-full text-left text-xs">
          <thead className="text-charcoal/55">
            <tr>
              <th className="py-1.5 font-medium">#</th>
              <th className="py-1.5 font-medium">Owner</th>
              <th className="py-1.5 text-right font-medium">Through Leash</th>
              <th className="py-1.5 text-right font-medium">Settled offline</th>
              <th className="py-1.5 text-right font-medium">Total</th>
            </tr>
          </thead>
          <tbody className="font-mono text-ink">
            {spenders.map((s, i) => (
              <tr key={s.userId} className="border-t border-mist/60">
                <td className="py-1.5 text-charcoal/55">{i + 1}</td>
                <td className="py-1.5 font-sans">
                  <Link to={activityHref(s.userId)} className="hover:underline">
                    {s.name}
                  </Link>
                </td>
                <td className="py-1.5 text-right">{formatCents(s.throughLeashCents)}</td>
                <td className="py-1.5 text-right">{formatCents(s.settledOfflineCents)}</td>
                <td className="py-1.5 text-right">{formatCents(s.totalCents)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      ) : (
        <ResponsiveContainer width="100%" height={heightFor(data.length)}>
          <BarChart data={data} layout="vertical" margin={{ top: 0, right: 12, bottom: 0, left: 0 }} barCategoryGap={4}>
            <CartesianGrid horizontal={false} stroke={CHART.grid} />
            <XAxis type="number" tickFormatter={formatCentsCompact} tickLine={false} axisLine={{ stroke: CHART.grid }} tick={axisTick} />
            <YAxis type="category" dataKey="label" width={128} tickLine={false} axisLine={false} tick={axisTick} interval={0} />
            <Tooltip
              cursor={{ fill: "rgba(27, 59, 54, 0.05)" }}
              content={({ active, payload }) => {
                const s = active ? (payload?.[0]?.payload as Spender | undefined) : undefined;
                return s ? (
                  <Card
                    title={s.name}
                    rows={[
                      { label: "through Leash", value: formatCents(s.throughLeashCents), color: BUSINESS.throughLeash },
                      { label: "settled offline", value: formatCents(s.settledOfflineCents), color: BUSINESS.settledOffline },
                      { label: "total", value: formatCents(s.totalCents) },
                    ]}
                  />
                ) : null;
              }}
            />
            {/* The white stroke is the surface gap between the two segments; the
                rounded data end goes on whichever segment is outermost. */}
            {show.leash && (
              <Bar
                dataKey="throughLeashCents"
                stackId="spend"
                fill={BUSINESS.throughLeash}
                stroke={CHART.surface}
                strokeWidth={1}
                maxBarSize={24}
                radius={show.offline ? 0 : [0, 4, 4, 0]}
                cursor="pointer"
                isAnimationActive={false}
                onClick={(entry: { payload?: Spender }) => entry.payload && navigate(activityHref(entry.payload.userId))}
              />
            )}
            {show.offline && (
              <Bar
                dataKey="settledOfflineCents"
                stackId="spend"
                fill={BUSINESS.settledOffline}
                stroke={CHART.surface}
                strokeWidth={1}
                maxBarSize={24}
                radius={[0, 4, 4, 0]}
                cursor="pointer"
                isAnimationActive={false}
                onClick={(entry: { payload?: Spender }) => entry.payload && navigate(activityHref(entry.payload.userId))}
              />
            )}
          </BarChart>
        </ResponsiveContainer>
      )}
    </Panel>
  );
}
